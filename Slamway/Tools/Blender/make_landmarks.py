"""Meridian City's landmarks: tower, gasholder, power station, clock tower, exchange and the flyover's pylon.
blender -b -P Tools/Blender/make_landmarks.py -- [names] [--render]     Run Tools/Textures/landmark_textures.py first.
Metres, origin on the ground in the middle. Built facing -Y, which becomes Unity's +Z. Each FBX holds _LOD0, _LOD1 and _LOD2."""
import importlib.util
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "Art", "Models", "Landmarks")
TEXTURES = os.path.join(ROOT, "Assets", "Art", "Textures", "Surfaces")
PREVIEWS = os.environ.get("LANDMARK_PREVIEWS", os.path.join(ROOT, "Tools", "Previews"))
sheet = importlib.util.spec_from_file_location("landmark_textures", os.path.join(HERE, "..", "Textures", "landmark_textures.py"))
layout = importlib.util.module_from_spec(sheet)
sheet.loader.exec_module(layout)
STRIPS, PANELS, SIZE = layout.STRIPS, layout.PANELS, layout.SIZE

# ---------------------------------------------------------------- settings
TILE = 8.0                                  # metres to one repeat of the brick and stone
SLOTS = ["LandmarkTrim", "LandmarkBrick", "LandmarkStone"]
BUDGET = {0: 25000, 1: 9000, 2: 2000}
# ----------------------------------------------------------------
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def V(x, y, z):
    return Vector((x, y, z))


class Build:
    """Collects faces. Everything has its own corners, so edges stay crisp and bevels carry the flat faces' normals."""

    def __init__(self, level):
        self.level, self.verts, self.normals, self.uvs, self.faces, self.slots = level, [], [], [], [], []
        self.turn = Matrix.Identity(4)
        self.random = random.Random(7)

    # ------------------------------------------------ texture places
    def uv(self, kind, u, v, w, h):
        """u and v in metres from the bottom left of a face w by h."""
        if kind in ("brick", "stone"):
            return u / TILE, v / TILE
        if kind in STRIPS:
            first, rows, along, up = STRIPS[kind]
            share = v / max(h, up)
            return u / along, 1 - (first + 1.5 + (rows - 3) * (1 - share)) / SIZE
        x0, y0, cols, rows = PANELS[kind]
        return (x0 + 2 + (cols - 4) * u / w) / SIZE, 1 - (y0 + 2 + (rows - 4) * (1 - v / h)) / SIZE

    def add(self, kind, points, uvs, normals=None):
        if (points[1] - points[0]).cross(points[2] - points[0]).length + (points[-1] - points[0]).cross(points[2] - points[0]).length < 1e-6:
            return
        n = normals or [(points[1] - points[0]).cross(points[2] - points[0]).normalized()] * len(points)
        at = len(self.verts)
        spin = self.turn.to_3x3()
        self.verts += [self.turn @ p for p in points]
        self.normals += [(spin @ q).normalized() for q in n]
        self.uvs += uvs
        self.faces.append(tuple(range(at, at + len(points))))
        self.slots.append({"brick": 1, "stone": 2}.get(kind, 0))

    # ------------------------------------------------ shapes
    def face(self, kind, corner, right, up, w, h, u0=0., v0=0., normal=None):
        """A flat face from its bottom left corner, as seen from the front."""
        p = [corner, corner + right * w, corner + right * w + up * h, corner + up * h]
        self.add(kind, p, [self.uv(kind, u + (u0 if kind not in PANELS else 0), v + (v0 if kind in ("brick", "stone") else 0), w, h) for u, v in ((0, 0), (w, 0), (w, h), (0, h))], normal and [normal] * 4)

    def rows(self, kind, corner, right, up, w, h, step, u0=0., shuffle=0.):
        """A tall wall from a strip, one row of it at a time. Shuffle slides each row along by a whole number of bays."""
        n = max(1, round(h / step))
        for i in range(n):
            slide = u0 + (self.random.randrange(16) * shuffle if shuffle else 0)
            self.face(kind, corner + up * (h * i / n), right, up, w, h / n, slide)

    def side(self, kind, corner, right, up, w, h):
        """A block's face, laid so the grain of a strip or panel runs along the longer way."""
        if kind in ("brick", "stone") or (kind in STRIPS) == (w >= h) or kind in ("tower", "rust", "copper"):
            c = corner
            u0 = (c.x + c.y) if kind in ("brick", "stone") else 0
            self.face(kind, c, right, up, w, h, u0, c.z)
        else:
            self.face(kind, corner + right * w, up, -right, h, w)

    def block(self, kind, centre, size, bevel=0., skip="b", turn=None):
        """A box, with bevelled edges on the nearest version. skip leaves out faces: t b l r f k (front is -Y)."""
        if turn is None:
            turn = Matrix.Identity(3)
        c, s = Vector(centre), Vector(size) / 2
        b = min(bevel, min(s) * .8) if self.level == 0 else 0
        ax = [turn @ X, turn @ Y, turn @ Z]
        at = lambda x, y, z: c + ax[0] * x + ax[1] * y + ax[2] * z
        table = {"f": (1, -1, 0, 1, 2, 1), "k": (1, 1, 0, -1, 2, 1), "r": (0, 1, 1, 1, 2, 1), "l": (0, -1, 1, -1, 2, 1), "t": (2, 1, 0, 1, 1, 1), "b": (2, -1, 0, -1, 1, 1)}
        for key, (n, ns, r, rs, u, us) in table.items():
            if key in skip:
                continue
            o = [0, 0, 0]
            o[n], o[r], o[u] = s[n] * ns, -(s[r] - b) * rs, -(s[u] - b) * us
            self.side(kind, at(*o), ax[r] * rs, ax[u] * us, 2 * (s[r] - b), 2 * (s[u] - b))
        if not b:
            return
        hidden = {(1, -1): "f", (1, 1): "k", (0, 1): "r", (0, -1): "l", (2, 1): "t", (2, -1): "b"}
        for a in range(3):                          # the twelve edges, along axis a
            m, n = [i for i in range(3) if i != a]
            for sm in (-1, 1):
                for sn in (-1, 1):
                    if hidden[(m, sm)] in skip or hidden[(n, sn)] in skip:
                        continue
                    pts, nor = [], []
                    for end, on_m in ((-1, True), (1, True), (1, False), (-1, False)):
                        o = [0, 0, 0]
                        o[a] = (s[a] - b) * end
                        o[m] = sm * (s[m] if on_m else s[m] - b)
                        o[n] = sn * (s[n] - b if on_m else s[n])
                        pts.append(at(*o))
                        nor.append(ax[m] * sm if on_m else ax[n] * sn)
                    if (pts[1] - pts[0]).cross(pts[2] - pts[0]).dot(nor[0] + nor[2]) < 0:
                        pts.reverse(); nor.reverse()
                    long = 2 * (s[a] - b)
                    u = [0, long, long, 0] if (pts[1] - pts[0]).length > b * 1.5 else [0, 0, long, long]
                    v = [0, 0, b, b] if (pts[1] - pts[0]).length > b * 1.5 else [0, b, b, 0]
                    self.add(kind, pts, [self.uv(kind, x, y, max(long, .01), max(b, .01) if kind in PANELS else .5) for x, y in zip(u, v)], nor)

    def beam(self, kind, a, b, wide, deep=None, ends=False, up=None):
        """A bar between two points."""
        a, b, deep = Vector(a), Vector(b), deep or wide
        along = b - a
        long = along.length
        along.normalize()
        hint = up or (Z if abs(along.z) < .95 else Y)
        right = along.cross(hint).normalized()
        top = right.cross(along)
        for n, r, w, d in ((right, top, deep, wide), (-right, -top, deep, wide), (top, -right, wide, deep), (-top, right, wide, deep)):
            p = a + n * d / 2 - r * w / 2
            q = [p, p + r * w, p + r * w + along * long, p + along * long]
            if (q[1] - q[0]).cross(q[2] - q[0]).dot(n) < 0:
                q = [q[1], q[0], q[3], q[2]]
            if kind in STRIPS:
                t = [self.uv(kind, 0, 0, long, w), self.uv(kind, 0, STRIPS[kind][3], long, w), self.uv(kind, long, STRIPS[kind][3], long, w), self.uv(kind, long, 0, long, w)]
            else:
                t = [self.uv(kind, 0, 0, w, long), self.uv(kind, w, 0, w, long), self.uv(kind, w, long, w, long), self.uv(kind, 0, long, w, long)]
            self.add(kind, q, t)
        if ends:
            for p, n in ((a, -along), (b, along)):
                r = right if n.dot(along) < 0 else -right
                if r.cross(top).dot(n) < 0:
                    r = -r
                self.face(kind, p - r * wide / 2 - top * deep / 2, r, top, wide, deep)

    def flat(self, kind, a, b, wide, out):
        """A thin bar seen from both sides: lacing and tie rods."""
        a, b = Vector(a), Vector(b)
        r = (b - a).cross(Vector(out)).normalized() * wide / 2
        long = (b - a).length
        up = STRIPS[kind][3] if kind in STRIPS else long
        t = [self.uv(kind, 0, 0, long, up), self.uv(kind, 0, up, long, up), self.uv(kind, long, up, long, up), self.uv(kind, long, 0, long, up)]
        p = [a - r, a + r, b + r, b - r]
        self.add(kind, p, t)
        self.add(kind, p[::-1], t[::-1])

    def lathe(self, profile, seg, centre=(0, 0, 0), smooth=False, turn=0., first=0., last=2 * math.pi, panels=0):
        """Spins (radius, height, kind) rings about an upright axis. The kind is for the band above it."""
        c = Vector(centre)
        cut = []
        for (r0, z0, kind), (r1, z1, _) in zip(profile, profile[1:]):
            d = Vector((r1 - r0, z1 - z0))
            cut.append(Vector((d.y, -d.x)).normalized() if d.length > 1e-6 else Vector((1, 0)))
        whole = last - first > 6.28
        for i, ((r0, z0, kind), (r1, z1, _)) in enumerate(zip(profile, profile[1:])):
            if kind is None:
                continue
            low = (cut[i] + cut[i - 1]).normalized() if smooth and i else cut[i]
            high = (cut[i] + cut[i + 1]).normalized() if smooth and i + 1 < len(cut) else cut[i]
            slope, wide = math.hypot(r1 - r0, z1 - z0), max(r0, r1) * (last - first)
            period = TILE if kind in ("brick", "stone") else STRIPS[kind][2] if kind in STRIPS else 1
            long = max(1, round(wide / period)) * period if whole and kind not in PANELS else wide
            for s in range(seg):
                a0, a1 = (first + turn + (last - first) * k / seg for k in (s, s + 1))
                d0, d1 = V(math.sin(a0), -math.cos(a0), 0), V(math.sin(a1), -math.cos(a1), 0)
                pts = [c + d0 * r0 + Z * z0, c + d1 * r0 + Z * z0, c + d1 * r1 + Z * z1, c + d0 * r1 + Z * z1]
                nor = [d0 * low.x + Z * low.y, d1 * low.x + Z * low.y, d1 * high.x + Z * high.y, d0 * high.x + Z * high.y]
                if kind in PANELS:
                    n = seg / max(1, panels or seg)
                    u0, u1, w = s % n, s % n + 1, n
                    uv = [self.uv(kind, u, v, w, slope) for u, v in ((u0, 0), (u1, 0), (u1, slope), (u0, slope))]
                else:
                    u0, u1 = long * s / seg, long * (s + 1) / seg
                    v0 = z0 if kind in ("brick", "stone") else 0
                    uv = [self.uv(kind, u, v, long, slope) for u, v in ((u0, v0), (u1, v0), (u1, v0 + slope), (u0, v0 + slope))]
                keep = [0, 1, 2, 3] if r0 > 1e-4 and r1 > 1e-4 else ([0, 1, 2] if r1 <= 1e-4 else [0, 2, 3])
                self.add(kind, [pts[k] for k in keep], [uv[k] for k in keep], [nor[k] for k in keep])

    def arch(self, wall, pane, corner, right, w, h, half, sill, spring, deep, out, pier=.0, seg=8):
        """One bay of wall, w by h, with a round-headed opening set back into it."""
        up, mid = Z, w / 2
        if self.level == 2:
            deep = .03                              # no reveals are made this far off, so no gaps either
        inn = -out * deep
        u0, v0 = corner.x + corner.y, corner.z
        P = lambda u, v: corner + right * u + up * v
        T = lambda u, v: self.uv(wall, u + u0, v + v0, w, h)
        def quad(*c):
            self.add(wall, [P(*q) for q in c], [T(*q) for q in c])
        quad((0, 0), (mid - half, 0), (mid - half, h), (0, h))
        quad((mid + half, 0), (w, 0), (w, h), (mid + half, h))
        quad((mid - half, 0), (mid + half, 0), (mid + half, sill), (mid - half, sill))
        seg = seg if self.level == 0 else 4 if self.level == 1 else 2
        arc = [(mid - half * math.cos(math.pi * i / seg), spring + half * math.sin(math.pi * i / seg)) for i in range(seg + 1)]
        for a, b in zip(arc, arc[1:]):
            quad(a, b, (b[0], h), (a[0], h))
        # The glass, then the reveal round it.
        self.face(pane, P(mid - half, sill) + inn, right, up, 2 * half, spring - sill)
        for a, b in zip(arc, arc[1:]):
            c = (mid, spring)
            tall = spring - sill
            self.add(pane, [P(*c) + inn, P(*b) + inn, P(*a) + inn], [self.uv(pane, q[0] - mid + half, q[1] - spring, 2 * half, tall) for q in (c, b, a)])
        if self.level < 2:
            edge = [(mid - half, sill)] + arc + [(mid + half, sill), (mid - half, sill)]
            for a, b in zip(edge, edge[1:]):
                pts = [P(*a), P(*a) + inn, P(*b) + inn, P(*b)]
                long = (pts[3] - pts[0]).length
                self.add(wall, pts, [self.uv(wall, x, y, 1, 1) for x, y in ((0, 0), (deep, 0), (deep, long), (0, long))])

    def lamp(self, kind, centre, r):
        """A small glowing block."""
        self.block(kind, centre, (r * 2, r * 2, r * 2), skip="")

    def finish(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([tuple(v) for v in self.verts], [], self.faces)
        for slot in SLOTS:
            mesh.materials.append(bpy.data.materials.get(slot) or bpy.data.materials.new(slot))
        mesh.polygons.foreach_set("material_index", self.slots)
        uv = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            for loop, vertex in zip(poly.loop_indices, poly.vertices):
                uv.data[loop].uv = self.uvs[vertex]
        mesh.shade_smooth()
        mesh.normals_split_custom_set_from_vertices([tuple(n) for n in self.normals])
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj


def quarters(b):
    """The four sides: turns the builder so each can be made as if it were the front."""
    for i in range(4):
        b.turn = Matrix.Rotation(math.pi / 2 * i, 4, "Z")
        yield i
    b.turn = Matrix.Identity(4)


def wall_box(b, kind, x0, x1, y0, y1, z0, z1, sides="fklr", roof=None):
    """Plain walls at true brick scale, and a roof."""
    if "f" in sides: b.face(kind, V(x0, y0, z0), X, Z, x1 - x0, z1 - z0, x0, z0)
    if "k" in sides: b.face(kind, V(x1, y1, z0), -X, Z, x1 - x0, z1 - z0, -x1, z0)
    if "r" in sides: b.face(kind, V(x1, y0, z0), Y, Z, y1 - y0, z1 - z0, y0, z0)
    if "l" in sides: b.face(kind, V(x0, y1, z0), -Y, Z, y1 - y0, z1 - z0, -y1, z0)
    if roof: b.face(roof, V(x0, y0, z1), X, Y, x1 - x0, y1 - y0)


def band(b, kind, hx, hy, z, tall, out, bevel=.12, centre=(0, 0)):
    """A string course or cornice round a rectangle."""
    b.block(kind, (centre[0], centre[1], z + tall / 2), (2 * (hx + out), 2 * (hy + out), tall), bevel, skip="")


# ================================================================ the landmarks
def meridian_tower(b):
    near, mid = b.level == 0, b.level < 2
    # Podium with a tall arcade.
    P, high = 29, 17
    for _ in quarters(b):
        if mid:
            for i in range(9):
                x = -P + 1.7 + i * (2 * P - 3.4) / 9
                w = (2 * P - 3.4) / 9
                b.arch("stone", "door" if i == 4 else "window" if i % 3 else "dark", V(x, -P + .6, 0), X, w, high, 1.9, 0 if i == 4 else 1.6, 10.6, 1.1, -Y, seg=6)
            for i in range(10):
                x = -P + 1.7 + i * (2 * P - 3.4) / 9
                b.block("stone", (x, -P + .2, high / 2), (1.5, 1.6, high), .14, skip="bk")
        else:
            b.face("stone", V(-P, -P, 0), X, Z, 2 * P, high)
            b.face("window", V(-P + 3, -P - .05, 2), X, Z, 2 * P - 6, 11)
    band(b, "stone", P, P, high, 1.6, .7)
    if mid:
        band(b, "stone", P, P, high + 1.6, 1.4, -.5)
    # Three cross-shaped tiers of offices, each with stone fins that run on past the roof.
    for a, c, z0, z1, gap in ((23, 15, 18, 118, 6), (18, 12, 118, 174, 6), (13, 9, 174, 206, 6)):
        for _ in quarters(b):
            step = 8 if b.level < 2 else 16
            b.rows("tower", V(-c, -a, z0), X, Z, 2 * c, z1 - z0, step, 0 if c % 2 == 0 else 1, 2)
            for s in (-1, 1):
                b.rows("tower", V(c, -a, z0) if s > 0 else V(-c, -c, z0), Y if s > 0 else -Y, Z, a - c, z1 - z0, step, 0, 2)
            b.face("roof", V(-c, -a, z1), X, Y, 2 * c, a - c + 1)
            top = z1 + 2.6
            n = round(2 * c / gap)
            if mid:
                for i in range(n + 1):
                    x = -c + 2 * c * i / n
                    corner = i in (0, n)
                    w, d, extra = (1.7, 1.5, 1.6) if corner else (.8, 1.0, 0)
                    b.block("stone", (x, -a - d / 2 + .35, (z0 + top + extra) / 2), (w, d, top + extra - z0), .1, skip="bk" if not corner else "b")
                for s in (-1, 1):
                    b.block("stone", (s * a, -c, (z0 + top) / 2), (1.3, 1.3, top - z0), .1)
            b.block("stone", (0, -a + .2, z1 + .5), (2 * c, .8, 3), .1)
            for s in (-1, 1):
                b.block("stone", (s * (c + .0), -(a + c) / 2, z1 + .5), (.8, a - c, 3), 0)
            # A line of light washing up under each parapet.
            b.face("warm", V(-c + 1, -a - .12, z1 - 1.7), X, Z, 2 * c - 2, .45)
    # The crown: a broad glass lantern between four bronze horns that stand clear of it.
    base, tip = 206, 262
    for _ in quarters(b):
        for i in range(3):
            b.face("lantern", V(-9 + i, -9 + i, base + i * 9), X, Z, 18 - 2 * i, 9)
            b.face("roof", V(-9 + i, -9 + i, base + i * 9 + 9), X, Y, 18 - 2 * i, 1)
        b.face("copper", V(-6, -6, base + 27), X, (Z * 7 + Y * 4).normalized(), 12, math.hypot(7, 4))
        if mid:
            for i in range(4):
                b.block("bronze", (0, -9.6 + min(i, 3) * 1.0, base + i * 9), (20.5 - 2 * i, 1.4, 1.3), .1, skip="")
            for x in (-6, -3, 0, 3, 6):
                b.beam("bronze", V(x, -9.9, base - 2), V(x * .72, -6.9, base + 30 - abs(x) * .8), .5, 1.7)
    for i in range(4):
        b.turn = Matrix.Rotation(math.pi / 4 + math.pi / 2 * i, 4, "Z")
        line = [(-20.5, base - 26, 3.2), (-19.6, base - 2, 4.6), (-16.4, base + 22, 3.8), (-13.2, base + 40, 2.4), (-11.8, tip, .5)]      # outside edge, height, depth
        half = [1.1, 1.1, .95, .7, .25]
        for j, ((y0, z0, d0), (y1, z1, d1)) in enumerate(zip(line, line[1:])):
            w0, w1 = half[j], half[j + 1]
            e0, e1, long = y0 + d0 * 1.5, y1 + d1 * 1.5, z1 - z0
            for s in (-1, 1):
                p = [V(s * w0, y0, z0), V(s * w0, e0, z0), V(s * w1, e1, z1), V(s * w1, y1, z1)]
                t = [b.uv("bronze", u, v, 8, long) for u, v in ((0, 0), (d0 * 1.5, 0), (d1 * 1.5, long), (0, long))]
                b.add("bronze", p if s > 0 else p[::-1], t if s > 0 else t[::-1])
            t = [b.uv("bronze", u, v, 2.2, long) for u, v in ((0, 0), (2.2, 0), (2.2, long), (0, long))]
            b.add("bronze", [V(-w0, y0, z0), V(w0, y0, z0), V(w1, y1, z1), V(-w1, y1, z1)], t)
            b.add("bronze", [V(w0, e0, z0), V(-w0, e0, z0), V(-w1, e1, z1), V(w1, e1, z1)], t)
            if j:                               # a line of light up the inside, seen across the gap
                b.add("warm", [V(.2, e0 + .05, z0), V(-.2, e0 + .05, z0), V(-.12, e1 + .05, z1), V(.12, e1 + .05, z1)], [b.uv("warm", .5, .5, 1, 1)] * 4)
                b.add("warm", [V(-.2, y0 - .05, z0), V(.2, y0 - .05, z0), V(.12, y1 - .05, z1), V(-.12, y1 - .05, z1)], [b.uv("warm", .5, .5, 1, 1)] * 4)
        if mid:
            b.beam("bronze", V(0, -15, base + 26), V(0, -3, base + 29), .6, 1.0)
    b.turn = Matrix.Identity(4)
    b.lathe([(2.4, base + 32, "bronze"), (1.5, base + 44, "bronze"), (.6, base + 50, "steel"), (.25, base + 72, "steel"), (0, base + 72.5, None)], 8 if mid else 4)
    for z in (base + 50, base + 72):
        b.lamp("red", (0, 0, z), .7)


def gasholder(b):
    near, mid = b.level == 0, b.level < 2
    R, high, n = 33.0, 58.0, 16
    seg = (64, 32, 16)[b.level]
    # Brick tank wall, then the lifts of the bell inside one another.
    b.lathe([(R + 1.6, 0, "brick"), (R + 1.6, 4, "stone"), (R + 1.9, 4, "stone"), (R + 1.9, 4.6, "stone"), (R - 1.8, 4.6, None)], seg)
    lifts = [(30.0, 4, 17), (29.0, 17, 30), (28.0, 30, 41)]
    for r, z0, z1 in lifts:
        rows = max(1, round((z1 - z0) / 4)) if mid else 1
        b.lathe([(r, z0 + (z1 - z0) * i / rows, "rust") for i in range(rows + 1)], seg)
        b.lathe([(r + .5, z1 - 1.1, "steel"), (r + .5, z1, "steel"), (r - 1.2, z1, None)], seg)
        if mid:
            for i in range(n * 2 if near else n):
                a = 2 * math.pi * i / (n * 2 if near else n)
                d = V(math.sin(a), -math.cos(a), 0)
                b.beam("steel", d * (r + .15) + Z * z0, d * (r + .15) + Z * z1, .35, .3, up=d)
    dome = [(28 * math.cos(t), 41 + 5.0 * math.sin(t), "rust") for t in (0, .35, .7, 1.05, 1.35)] + [(0, 46.0, None)]
    b.lathe(dome if mid else [dome[0], dome[2], dome[-1]], seg, smooth=True)
    if mid:
        b.lathe([(1.6, 45.6, "steel"), (1.6, 47.2, "steel"), (0, 47.6, None)], 10)
    # Sixteen lattice columns and four rings of girders, braced with rods.
    rings = [16.5, 31, 45, high]
    foot = lambda i: V(math.sin(2 * math.pi * i / n), -math.cos(2 * math.pi * i / n), 0)
    for i in range(n):
        d, e = foot(i), foot(i + 1)
        t = Z.cross(d)
        b.block("stone", d * R + Z * 5.2, (2.4, 2.4, 1.6), .1, turn=Matrix.Rotation(2 * math.pi * i / n, 3, "Z"))
        width = lambda z: 1.0 - .4 * z / high
        if b.level == 2:
            b.beam("steel", d * R + Z * 5, d * R + Z * high, 1.1, up=d)
        else:
            for s in (-1, 1):
                for o in ((-1, 1) if near else (0,)):
                    b.beam("steel", d * (R + o * .55) + t * s * width(0) + Z * 5, d * (R + o * .45) + t * s * width(high) + Z * high, .26 if near else .4, .26 if near else .9, up=d)
            steps = 18 if near else 9
            for k in range(steps):
                z0, z1 = 5 + (high - 5) * k / steps, 5 + (high - 5) * (k + 1) / steps
                s = 1 if k % 2 else -1
                for o in ((-1, 1) if near else (0,)):
                    b.flat("steel", d * (R + o * .5) + t * s * width(z0) + Z * z0, d * (R + o * .5) - t * s * width(z1) + Z * z1, .16, d)
                if near:
                    b.flat("steel", d * (R - .5 * s) + t * width(z0) + Z * z0, d * (R + .5 * s) + t * width(z1) + Z * z1, .14, t)
                    b.flat("steel", d * (R - .5 * s) - t * width(z0) + Z * z0, d * (R + .5 * s) - t * width(z1) + Z * z1, .14, t)
            b.block("steel", d * R + Z * (high + .5), (2.0, 2.0, 1.0), .08, skip="", turn=Matrix.Rotation(2 * math.pi * i / n, 3, "Z"))
            if near:
                b.lathe([(.55, high + 1, "steel"), (.3, high + 1.9, "steel"), (0, high + 2.3, None)], 6, d * R)
        for level, z in enumerate(rings):
            tall = 1.5 if level < 3 else 1.9
            p, q = d * R, e * R
            mids = ((d + e) / 2).normalized()
            if b.level == 2:
                b.flat("steel", p + Z * z, q + Z * z, tall, mids)
                continue
            for o in (0, 1):
                b.beam("steel", p + Z * (z - o * tall), q + Z * (z - o * tall), .55 if near else .5, .28)
            k = 8 if near else 4
            for j in range(k):
                u, v = p.lerp(q, j / k), p.lerp(q, (j + 1) / k)
                b.flat("steel", u + Z * (z - (tall if j % 2 else 0)), v + Z * (z - (0 if j % 2 else tall)), .17, mids)
            below = 5 if level == 0 else rings[level - 1]
            for u, v in ((p, q), (q, p)):
                b.flat("steel", u + Z * below, v + Z * (z - tall), .16, mids)
    if near:                                    # a stair up the bell and its landing rail
        for k in range(48):
            a0, a1 = 1.9 + k * .035, 1.9 + (k + 1) * .035
            z0, z1 = 5 + k * .52, 5 + (k + 1) * .52
            p, q = V(math.sin(a0), -math.cos(a0), 0) * 31.0, V(math.sin(a1), -math.cos(a1), 0) * 31.0
            b.flat("steel", p + Z * z0, q + Z * z1, .4, p.normalized())
            b.flat("steel", p + Z * (z0 + 1.1), q + Z * (z1 + 1.1), .07, p.normalized())
    for i in range(0, n, 4):
        b.lamp("red", foot(i) * R + Z * (high + 1.6), .55)
    if mid:
        for i in range(n):
            b.lamp("warm", foot(i) * (R + .9) + Z * 15, .22)
            if i % 2:
                b.lamp("warm", foot(i) * (R + .9) + Z * 43.6, .22)


def chimney(b, x, y, high, r0, r1, seg):
    at = lambda t: r0 + (r1 - r0) * t
    rows = [0, .12, .3, .5, .7, .86] if b.level < 2 else [0, .86]
    base = 12
    span = high - base
    b.block("brick", (x, y, base / 2), (r0 * 2.35, r0 * 2.35, base), .2)
    band(b, "stone", r0 * 1.175, r0 * 1.175, base, .9, .35, centre=(x, y))
    ring = [(at(t), base + span * t, "brick") for t in rows] + [(at(.86), base + span * .86, "soot"), (at(.95), base + span * .95, "soot"), (at(.95) + .5, base + span * .955, "soot"), (at(1) + .55, high, "soot"), (at(1) - .5, high, "soot"), (at(1) - .5, high - 4, None)]
    b.lathe(ring, seg, (x, y, 0), smooth=False)
    if b.level < 2:
        for t in [k / 9 for k in range(1, 9)]:
            z = base + span * t
            b.lathe([(at(t) + .12, z, "steel"), (at(t) + .12, z + .4, None)], seg, (x, y, 0))
    if b.level == 0:                            # ladder
        for s in (-.28, .28):
            b.beam("steel", V(x + s, y - at(0) - .35, base), V(x + s, y - at(1) - .75, high), .1)
        for k in range(44):
            t = k / 44
            b.flat("steel", V(x - .28, y - at(t) - .35 - .4 * t, base + span * t), V(x + .28, y - at(t) - .35 - .4 * t, base + span * t), .1, Y)
    for i in range(4):
        a = math.pi / 2 * i + math.pi / 4
        for t in ((.52, 1.0) if b.level < 2 else (1.0,)):
            b.lamp("red", (x + math.sin(a) * (at(t) + .7), y - math.cos(a) * (at(t) + .7), base + span * t - .6), .5)


def power_station(b):
    near, mid = b.level == 0, b.level < 2
    # Turbine hall along the front: ten great arched windows.
    x0, x1, y0, y1, h = -50, 50, -40, -14, 25
    n, w = 10, 10
    for i in range(n):
        b.arch("brick", "pane", V(x0 + i * w, y0, 0), X, w, h, 2.7, 3.2, 16.5, .9, -Y, seg=8)
    for i in range(3 if mid else 0):
        b.arch("brick", "pane", V(x1, y0 + i * 26 / 3, 0), Y, 26 / 3, h, 2.3, 3.2, 16.5, .9, X, seg=8)
        b.arch("brick", "pane", V(x0, y1 - i * 26 / 3, 0), -Y, 26 / 3, h, 2.3, 3.2, 16.5, .9, -X, seg=8)
    if not mid:
        wall_box(b, "brick", x0, x1, y0, y1, 0, h, "lr")
        for i in range(3):
            b.face("pane", V(x1 + .05, y0 + 2 + i * 8.6, 3.2), Y, Z, 4.6, 15)
            b.face("pane", V(x0 - .05, y1 - 2 - i * 8.6, 3.2), -Y, Z, 4.6, 15)
    if mid:
        for i in range(n + 1):
            b.block("brick", (x0 + i * w, y0 - .1, h / 2), (1.9, 1.5, h), .12, skip="bk")
            if near:
                b.block("stone", (x0 + i * w, y0 - .15, 1.0), (2.3, 1.9, 2.0), .12, skip="bk")
                b.block("stone", (x0 + i * w, y0 - .2, h - 2.6), (2.2, 1.8, .7), .08, skip="k")
        for i in range(n):
            b.block("stone", (x0 + (i + .5) * w, y0 - .2, 3.0), (6.2, .8, .45), .06, skip="k")
            if near:
                b.block("stone", (x0 + (i + .5) * w, y0 - .15, 19.7), (.9, .7, 1.5), .06, skip="k")
    band(b, "stone", 50, 13, h, 1.3, .8, centre=(0, -27))
    # Pitched glass and sheet roof with a vent along the ridge.
    for s, y in ((-1, y0 + 1), (1, y1 - 1)):
        ridge = V(0, -27 + s * 3, h + 7.5)
        up = (V(0, ridge.y - y, ridge.z - h - 1.3))
        right = X if s < 0 else -X
        parts = [("rust", 0, .45), ("pane", .45, .8), ("rust", .8, 1)] if mid else [("rust", 0, 1)]
        for kind, a, c in parts:
            k = 12 if kind == "pane" else 1
            for j in range(k):
                b.face(kind, V(-49 if s < 0 else 49, y, h + 1.3) + up * a + right * (98 * j / k), right, up.normalized(), 98 / k, up.length * (c - a))
    b.block("louvre", (0, -27, h + 8.6), (94, 6.4, 3.0), 0)
    b.block("roof", (0, -27, h + 10.3), (95, 7.4, .4), 0, skip="")
    for s in (-1, 1):
        p = [V(s * 49, y0 + 1, h + 1.3), V(s * 49, y1 - 1, h + 1.3), V(s * 49, -24, h + 8.8), V(s * 49, -30, h + 8.8)]
        t = [b.uv("brick", q.y, q.z, 1, 1) for q in p]
        b.add("brick", p if s > 0 else p[::-1], t if s > 0 else t[::-1])
    # Boiler house, much taller, behind.
    X1, Y0, Y1, H = 39, -14, 29, 46
    wall_box(b, "brick", -X1, X1, Y0, Y1, 0, H, roof="roof")
    slits = 9
    for i in range(slits):
        x = -X1 + (i + .5) * 2 * X1 / slits
        for y, out, r in ((Y0, -1, X), (Y1, 1, -X)):
            corner = V(x - out * -1.5 * 1, y + out * .06, 0)
            c = V(x - 1.6, y + out * .06, 0) if out < 0 else V(x + 1.6, y + out * .06, 0)
            low = h + 8 if out < 0 else 12
            if out < 0 or mid:
                b.face("pane", c + Z * low, r, Z, 3.2, H - 7 - low)
                b.face("louvre", c + Z * (H - 6.4), r, Z, 3.2, 3.4)
        if mid and i:
            xx = -X1 + i * 2 * X1 / slits
            for y, out in ((Y0, -1), (Y1, 1)):
                b.block("brick", (xx, y + out * .4, H / 2), (2.6, 1.4, H), .12, skip="b")
    for s in (-1, 1):
        for i in range(4 if mid else 0):
            y = Y0 + (i + .5) * (Y1 - Y0) / 4
            c = V(s * (X1 + .06), y - s * 1.6, 18)
            b.face("pane", c, Y * s, Z, 3.2, H - 25)
            b.block("brick", (s * (X1 + .4), Y0 + i * (Y1 - Y0) / 4, H / 2), (1.4, 2.6, H), .12)
    band(b, "stone", X1, (Y1 - Y0) / 2, H - 2.6, .8, .9, centre=(0, (Y0 + Y1) / 2))
    band(b, "stone", X1, (Y1 - Y0) / 2, H, 1.4, 1.0, centre=(0, (Y0 + Y1) / 2))
    b.face("roof", V(-X1, Y0, H + 1.45), X, Y, 2 * X1, Y1 - Y0)
    if mid:
        for x in (-26, -9, 9, 26):              # roof vents and hoppers
            b.block("louvre", (x, 2, H + 3.4), (9, 14, 4), 0)
            b.block("rust", (x, 2, H + 5.7), (10, 15, .6), .08, skip="")
            b.lathe([(1.3, H + 6, "steel"), (1.3, H + 9.5, "steel"), (1.9, H + 9.8, "steel"), (0, H + 11, None)], 10, (x, 14, -4.5))
    # Flues to the two chimneys that still stand.
    for x in (-24, 24):
        chimney(b, x, 38.5, 108, 5.2, 3.3, (28, 16, 10)[b.level])
        if mid:
            b.block("rust", (x, 31.5, 21), (6, 8, 7), .15, skip="")
            b.block("rust", (x, 31.5, 9), (3.4, 5, 18), .1)
    # Switch house, with a coal conveyor climbing from it to the bunkers.
    wall_box(b, "brick", 39, 55, -13, 16, 0, 15, "fkr", "roof")
    band(b, "stone", 8, 14.5, 15, 1.0, .5, centre=(47, 1.5))
    for i in range(3 if mid else 0):
        b.face("louvre", V(40.6 + i * 4.8, -13.06, 7), X, Z, 3.6, 5)
        b.face("pane", V(55.06, -11 + i * 9, 5), Y, Z, 5, 7)
    b.face("door", V(43.5, -13.08, 0), X, Z, 5, 5.5) if mid else None
    a, c = V(50, 24, 7), V(33, 8, H + 6)
    b.beam("rust", a, c, 4.2, 4.4, ends=True)
    b.block("rust", (50, 24, 5.5), (8, 8, 11), .12)
    b.block("rust", (30, 6, H + 5), (12, 9, 9), .15)
    if mid:
        for t in (.25, .5):
            p = a.lerp(c, t)
            for s in (-1, 1):
                b.beam("steel", V(p.x + s * 3.2, p.y + s * 2, 0), p + V(s * 1.2, 0, -1.8), .5)
            b.beam("steel", V(p.x - 2.6, p.y - 1.6, p.z * .45), V(p.x + 2.6, p.y + 1.6, p.z * .45), .35)
        # Water tanks and pipes on the other side.
        for y in (-6, 6, 18):
            b.lathe([(4.6, 0, "rust"), (4.6, 4, "rust"), (4.6, 8, "rust"), (4.6, 11, "rust"), (0, 12.6, None)], 24 if near else 12, (-46.5, y, 0))
            b.beam("steel", V(-46.5, y, 12), V(-38, y, 20), .7)
        for x in range(-45, 50, 10 if near else 20):
            b.lamp("warm", (x + (5 if near else 10) - 5, y0 - 1.1, 6.2), .22)


def clock_tower(b):
    near, mid = b.level == 0, b.level < 2
    # A low hall round the foot.
    H, h = 14.5, 11
    for _ in quarters(b):
        if mid:
            for i in range(5):
                w = 2 * H / 5
                b.arch("brick", "door" if i == 2 else "pane", V(-H + i * w, -H, 0), X, w, h, 1.5, 0 if i == 2 else 1.6, 6, .6, -Y, seg=8)
            for i in range(6):
                b.block("stone", (-H + i * 2 * H / 5, -H, h / 2), (.9, .8, h), .08)
            b.block("stone", (0, -H - .1, .6), (2 * H, .5, 1.2), .08)
        else:
            b.face("brick", V(-H, -H, 0), X, Z, 2 * H, h)
            for i in (0, 1, 3, 4):
                b.face("pane", V(-H + i * 5.8 + 1.4, -H - .05, 1.6), X, Z, 3, 5.4)
        b.add("copper", [V(-H, -H, h + .8), V(H, -H, h + .8), V(6, -6, h + 6), V(-6, -6, h + 6)], [b.uv("copper", u, v, 29, 10) for u, v in ((0, 0), (29, 0), (20.5, 10), (8.5, 10))])
    band(b, "stone", H, H, h, .9, .55)
    # The shaft: brick, stone corners, a slit of windows up each side.
    S, top = 5.6, 45
    for _ in quarters(b):
        b.face("brick", V(-S, -S, h), X, Z, 2 * S, top - h, 0, h)
        for z in (18, 24.5, 31, 37.5):
            b.face("window" if z != 24.5 else "dark", V(-1.15, -S - .06, z), X, Z, 2.3, 4.4)
            if near:
                b.block("stone", (0, -S - .15, z - .2), (3.0, .5, .35), .05)
        if mid:
            z, i = h, 0
            while near and z < top - .8:           # quoins, long and short
                w = 1.5 if i % 2 else 1.0
                b.block("stone", (-S + w / 2 - .12, -S - .02, z + .42), (w, .3, .78), .05, skip="bkt")
                b.block("stone", (S - w / 2 + .12, -S - .02, z + .42), (w, .3, .78), .05, skip="bkt")
                z, i = z + .85, i + 1
            for x in (-2.9, 2.9):
                b.block("brick", (x, -S - .15, (h + top) / 2 + 2), (.9, .5, top - h - 6), .05)
    band(b, "stone", S, S, top - .2, 1.1, .7)
    # Clock stage in stone.
    C, z0, z1 = 6.0, 45.5, 56.5
    for _ in quarters(b):
        b.face("stone", V(-C, -C, z0), X, Z, 2 * C, z1 - z0, 0, z0)
        r = 4.5
        seg = 32 if near else 16 if mid else 8
        zc = (z0 + z1) / 2 + .1
        ring = [V(math.sin(2 * math.pi * k / seg), 0, math.cos(2 * math.pi * k / seg)) for k in range(seg)]
        for k in range(seg):
            p, q = ring[k], ring[(k + 1) % seg]
            o = V(0, -C - .1, zc)
            b.add("clock", [o, o + q * r, o + p * r], [b.uv("clock", .5 + v.x * .49, .5 + v.z * .49, 1, 1) for v in (V(0, 0, 0), q, p)])
            if mid:
                pts = [o + p * r, o + q * r, o + q * (r + .5) - Y * .45, o + p * (r + .5) - Y * .45]
                b.add("bronze", pts[::-1], [b.uv("bronze", *u, 1, 1) for u in ((1, 1), (1, 0), (0, 0), (0, 1))])
                pts = [o + p * (r + .5) - Y * .45, o + q * (r + .5) - Y * .45, o + q * (r + .75) + Y * .1, o + p * (r + .75) + Y * .1]
                b.add("bronze", pts[::-1], [b.uv("bronze", *u, 1, 1) for u in ((1, 1), (1, 0), (0, 0), (0, 1))])
        if mid:
            for s in (-1, 1):
                b.block("stone", (s * C, -C, (z0 + z1) / 2), (1.5, 1.5, z1 - z0), .12)
    band(b, "stone", C, C, z1, 1.1, 1.0)
    # Belfry with louvred arches, then a copper spire with four little ones.
    B, z2, z3 = 5.3, z1 + 1.1, z1 + 9.6
    for _ in quarters(b):
        for i in range(2):
            b.arch("stone", "louvre", V(-B + i * B, -B, z2), X, B, z3 - z2, 1.6, .8, 4.9, .6, -Y, seg=8)
        if mid:
            for x in (-B, 0, B):
                b.block("stone", (x, -B, (z2 + z3) / 2), (1.0, .9, z3 - z2), .08)
    band(b, "stone", B, B, z3, 1.0, 1.1)
    for i in range(4):
        a = math.pi / 4 + math.pi / 2 * i
        p = V(math.sin(a), -math.cos(a), 0) * 7.6
        if mid:
            b.lathe([(.95, z3 + 1, "stone"), (.95, z3 + 3.2, "stone"), (1.2, z3 + 3.4, "copper"), (0, z3 + 7.2, None)], 8, p)
    spire = [(7.6, z3 + 1, "copper"), (5.4, z3 + 5, "copper"), (3.3, z3 + 11, "copper"), (2.2, z3 + 16, "lantern"), (2.2, z3 + 18.6, "copper"), (2.7, z3 + 18.8, "copper"), (0, z3 + 25, None)]
    if not mid:
        spire = [spire[0], spire[2], spire[3], spire[4], spire[6]]
    b.lathe(spire, 8 if mid else 4, turn=math.pi / 8 if mid else math.pi / 4, panels=8)
    b.lathe([(.16, z3 + 24.6, "steel"), (.08, z3 + 29.5, None)], 6 if mid else 3)
    b.lamp("red", (0, 0, z3 + 29.5), .3)


def exchange_dome(b):
    near, mid = b.level == 0, b.level < 2
    W, h = 31, 18
    # Hall with tall windows between pilasters.
    for side in quarters(b):
        front = side == 0
        n = 11
        w = 2 * W / n
        b.face("stone", V(-W, -W, 0), X, Z, 2 * W, h, side * 3)
        for i in range(n):
            x = -W + (i + .5) * w
            b.face(b.random.choice(("window", "dark", "dark")), V(x - 1.6, -W - .08, 2.6), X, Z, 3.2, 6.4)
            b.face(b.random.choice(("window", "dark")), V(x - 1.3, -W - .08, 11), X, Z, 2.6, 4.2)
        if mid:
            for i in range(n + 1):
                x = -W + i * w
                b.block("stone", (x, -W - .1, h / 2), (1.3, 1.0, h), .1, skip="bk" if 0 < i < n else "b")
        b.block("stone", (0, -W - .2, .9), (2 * W + .8, .9, 1.8), .12)
    band(b, "stone", W, W, h, 1.5, 1.2)
    band(b, "stone", W, W, h + 1.5, 1.6, .0)
    b.face("roof", V(-W, -W, h + 3.15), X, Y, 2 * W, 2 * W)
    # Portico: eight columns, steps and a pediment.
    front = -W - 3.2
    for i in range(3 if mid else 1):
        b.block("stone", (0, front - .1 + i * .5, .3 + i * .45), (30 - i, 5 - i * .8, .6), .06)
    seg = (14, 8, 4)[b.level]
    for i in range(8):
        x = -12.6 + i * 3.6
        if mid:
            b.lathe([(.98, 1.4, "stone"), (.98, 1.9, "stone"), (.80, 2.1, "stone"), (.76, 8, "stone"), (.66, 14.2, "stone"), (1.0, 14.9, "stone")] + [(1.0, 15.1, None)], seg, (x, front, 0), smooth=False)
        else:
            b.lathe([(.78, 1.4, "stone"), (.7, 15.1, None)], seg, (x, front, 0))
    b.block("stone", (0, front + .8, 16.2), (28.4, 4.0, 2.2), .12, skip="")
    y = front - 1.4
    p = [V(-14.8, y, 17.3), V(14.8, y, 17.3), V(0, y, 22.6)]
    b.add("stone", p, [b.uv("stone", q.x, q.z, 1, 1) for q in p])
    for s in (-1, 1):
        lean = V(s * 14.8, 0, -5.3).normalized()
        mid_p = V(s * 7.4, y + 1.6, 20.1)
        turn = Matrix.Rotation(math.atan2(5.3, 14.8) * s, 3, "Y")
        b.block("stone", mid_p, (16.2, 4.4, .8), .1, skip="", turn=turn)
    # Drum with its own ring of columns, and the dome.
    D, z0, z1 = 20.5, h + 3, 35
    seg = (48, 24, 12)[b.level]
    b.lathe([(D + 2.4, z0, "stone"), (D + 2.4, z0 + 2.4, "stone"), (D - 1.2, z0 + 2.4, None)], seg)
    b.lathe([(D - 1.2, z0 + 2.4, "stone"), (D - 1.2, z1, None)], seg)
    bays = 24
    for i in range(bays):
        a = 2 * math.pi * (i + .5) / bays
        d, t = V(math.sin(a), -math.cos(a), 0), V(math.cos(a), math.sin(a), 0)
        if mid or i % 2 == 0:
            b.face("window" if i % 3 else "dark", d * (D - 1.02) - t * 1.3 + Z * (z0 + 3.4), t, Z, 2.6, 7)
        a = 2 * math.pi * i / bays
        if mid:
            b.lathe([(.55, z0 + 2.4, "stone"), (.46, z1, None)], 8 if near else 5, V(math.sin(a), -math.cos(a), 0) * (D + .9))
    b.lathe([(D - 1.2, z1, "stone"), (D + 1.9, z1, "stone"), (D + 1.9, z1 + 1.1, "stone"), (D + 2.2, z1 + 1.2, "stone"), (D + 2.2, z1 + 1.6, "stone"), (D - .4, z1 + 1.6, "stone"), (D - .4, z1 + 3.2, "stone"), (D - 1.4, z1 + 3.2, None)], seg)
    steps = (9, 6, 4)[b.level]
    zb, rise = z1 + 3.2, 19.5
    dome = [((D - 1.4) * math.cos(t) , zb + rise * math.sin(t), "copper") for t in [1.36 * k / steps for k in range(steps + 1)]]
    b.lathe(dome, seg, smooth=True)
    if mid:
        for i in range(24 if near else 12):     # ribs
            a = 2 * math.pi * i / (24 if near else 12)
            d = V(math.sin(a), -math.cos(a), 0)
            for (r0, h0, _), (r1, h1, _) in zip(dome, dome[1:]):
                b.beam("copper", d * (r0 + .05) + Z * h0, d * (r1 + .05) + Z * h1, .42, .4, up=d)
    zt = dome[-1][1]
    b.lathe([(4.6, zt - .4, "stone"), (4.6, zt + .8, "stone"), (3.0, zt + .8, "lantern"), (3.0, zt + 6, "stone"), (3.9, zt + 6.2, "stone"), (3.9, zt + 6.8, "copper"), (2.4, zt + 8.6, "copper"), (.5, zt + 10.6, "steel"), (.12, zt + 16, None)], (16, 8, 6)[b.level], panels=8)
    if mid:
        for i in range(8):
            a = 2 * math.pi * i / 8
            b.beam("stone", V(math.sin(a) * 3.5, -math.cos(a) * 3.5, zt + .8), V(math.sin(a) * 3.5, -math.cos(a) * 3.5, zt + 6.2), .5)
        for x in range(-12, 13, 4 if near else 8):
            b.lamp("warm", (x, front - 2.2, 1.0), .2)
    # Washes of light up the drum, hidden behind its parapet.
    b.lathe([(D - 1.12, z0 + 2.45, "warm"), (D - 1.12, z0 + 2.85, None)], seg)
    b.lathe([(D + 1.95, z1 + .35, "warm"), (D + 1.95, z1 + .6, None)], seg)
    b.lamp("red", (0, 0, zt + 16), .3)


def flyover_pylon(b):
    """Two legs outside the road, a beam under the deck, one mast above. The road runs along Y, 8.5 m up."""
    near, mid = b.level == 0, b.level < 2
    knee, top = 52.0, 86.0
    line = [(14.6, 0, 3.6, 5.4), (12.3, 16, 3.2, 4.9), (6.8, 36, 2.8, 4.3), (1.45, knee, 2.7, 3.9)]      # out, up, width, depth
    def leg(s, a, c):
        (x0, z0, w0, d0), (x1, z1, w1, d1) = a, c
        chamfer = .35
        def ring(x, z, w, d):
            w, d = w / 2, d / 2
            k = chamfer if near else 0
            pts = [(-w + k, -d), (w - k, -d), (w, -d + k), (w, d - k), (w - k, d), (-w + k, d), (-w, d - k), (-w, -d + k)] if k else [(-w, -d), (w, -d), (w, d), (-w, d)]
            return [V(s * x + p, q, z) for p, q in pts]
        lo, hi = ring(x0, z0, w0, d0), ring(x1, z1, w1, d1)
        n = len(lo)
        long = (hi[0] - lo[0]).length
        big = {0: V(0, -1, 0), 2: V(1, 0, 0), 4: V(0, 1, 0), 6: V(-1, 0, 0)} if near else {}
        for i in range(n):
            j = (i + 1) % n
            wide = (lo[j] - lo[i]).length
            across = STRIPS["concrete"][3]
            share = min(1, wide / 2.6)
            t = [b.uv("concrete", z0 * 1.1, 0, long, across), b.uv("concrete", z0 * 1.1, across * share, long, across), b.uv("concrete", z0 * 1.1 + long, across * share, long, across), b.uv("concrete", z0 * 1.1 + long, 0, long, across)]
            normals = None
            if near and i % 2:
                normals = [big[i - 1], big[(i + 1) % n], big[(i + 1) % n], big[i - 1]]
            b.add("concrete", [lo[i], lo[j], hi[j], hi[i]], t, normals)
    for s in (-1, 1):
        for a, c in zip(line, line[1:]):
            leg(s, a, c)
        b.block("stone", (s * 14.8, 0, .9), (6.6, 9, 1.8), .25)
    leg(1, (0, knee - 1.5, 5.6, 3.9), (0, top, 3.6, 3.3))
    b.block("concrete", (0, 0, 5.0), (26.4, 3.6, 2.0), .2, skip="")         # clear of the deck, which is 2 m deep
    b.block("concrete", (0, 0, 30.5), (18.0, 3.0, 2.6), .2, skip="")
    b.block("bronze", (0, 0, top + .5), (4.4, 4.1, 1.0), .1, skip="")
    # Steel boxes that hold the cables, up both faces of the mast.
    for i in range(9):
        z = 57 + i * 3.2
        for s in (-1, 1):
            if mid:
                b.block("steel", (0, s * 1.95, z), (3.0, .8, 1.5), .07, skip="")
    if mid:
        for s in (-1, 1):                       # maintenance door, ladder cage and lights
            b.face("door", V(s * 14.6 - .7, -2.72, 1.8), X, Z, 1.4, 2.6)
            b.beam("steel", V(s * 16.2, 0, 2), V(s * 14.0, 0, 16), .12)
            for y in (-1.9, 1.9):
                b.lamp("warm", (s * 11.0, y * 1.4, 21), .3)
        b.block("steel", (0, 0, 32.3), (17, 3.4, .12), 0, skip="")
        for y in (-1.6, 1.6):
            b.beam("steel", V(-8.5, y, 33.4), V(8.5, y, 33.4), .08)
    b.lathe([(.22, top + 1, "steel"), (.1, top + 9, None)], 6 if mid else 3)
    b.lamp("red", (0, 0, top + 9), .45)
    for s in (-1, 1):
        b.lamp("red", (s * 9.3, 0, 32.6), .35)


JOBS = {"MeridianTower": (meridian_tower, 34), "Gasholder": (gasholder, 36), "PowerStation": (power_station, 60), "ClockTower": (clock_tower, 17), "ExchangeDome": (exchange_dome, 38), "FlyoverPylon": (flyover_pylon, 19)}


# ================================================================ output
def material(name, night):
    """The same look Unity's Lit shader will give it, near enough to judge by."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    nodes.clear()
    out, shader = nodes.new("ShaderNodeOutputMaterial"), nodes.new("ShaderNodeBsdfPrincipled")
    links.new(shader.outputs[0], out.inputs[0])

    def picture(file, colour):
        t = nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(os.path.join(TEXTURES, file + ".png"), check_existing=True)
        t.image.colorspace_settings.name = "sRGB" if colour else "Non-Color"
        return t
    base = picture(name, True)
    colour = base.outputs[0]
    if name != "LandmarkTrim":
        big, size, where = picture("LandmarkGrime_M", False), nodes.new("ShaderNodeMapping"), nodes.new("ShaderNodeUVMap")
        size.inputs["Scale"].default_value = (TILE / 48,) * 3
        links.new(where.outputs[0], size.inputs[0])
        links.new(size.outputs[0], big.inputs[0])
        blend = nodes.new("ShaderNodeVectorMath")
        blend.operation = "MULTIPLY"
        twice = nodes.new("ShaderNodeVectorMath")
        twice.operation = "SCALE"
        twice.inputs["Scale"].default_value = 2
        links.new(big.outputs[0], twice.inputs[0])
        links.new(colour, blend.inputs[0])
        links.new(twice.outputs[0], blend.inputs[1])
        colour = blend.outputs[0]
    links.new(colour, shader.inputs["Base Color"])
    mask, split, rough = picture(name + "_M", False), nodes.new("ShaderNodeSeparateColor"), nodes.new("ShaderNodeMath")
    rough.operation = "SUBTRACT"
    rough.inputs[0].default_value = 1
    links.new(mask.outputs[0], split.inputs[0])
    links.new(split.outputs[0], shader.inputs["Metallic"])
    links.new(mask.outputs[1], rough.inputs[1])
    links.new(rough.outputs[0], shader.inputs["Roughness"])
    bump = nodes.new("ShaderNodeNormalMap")
    links.new(picture(name + "_N", False).outputs[0], bump.inputs["Color"])
    links.new(bump.outputs[0], shader.inputs["Normal"])
    if name == "LandmarkTrim":
        links.new(picture(name + "_E", True).outputs[0], shader.inputs["Emission Color"])
        shader.inputs["Emission Strength"].default_value = 2.2 if night else .03
    return m


def check(name, obj, level, clear):
    mesh = obj.data
    mesh.calc_loop_triangles()
    tris = len(mesh.loop_triangles)
    lo = [min(v.co[i] for v in mesh.vertices) for i in range(3)]
    hi = [max(v.co[i] for v in mesh.vertices) for i in range(3)]
    empty = sum(1 for t in mesh.loop_triangles if t.area < 1e-7)
    reach = max(-lo[0], -lo[1], hi[0], hi[1])
    print(f"[Model] {name}_LOD{level}: {tris} tris, x {lo[0]:.1f}..{hi[0]:.1f}, y {lo[1]:.1f}..{hi[1]:.1f}, z {lo[2]:.1f}..{hi[2]:.1f}, empty {empty}"
          + ("  OVER BUDGET" if tris > BUDGET[level] else "") + (f"  WIDER THAN {clear}" if reach > clear else ""), flush=True)


def export(name, objects):
    os.makedirs(MODELS, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(MODELS, name + ".fbx"), use_selection=True, object_types={"MESH"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                             bake_space_transform=True, axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")


# ================================================================ pictures
# Camera places are where the driver first sees each one: metres away, then degrees round from its front.
VIEWS = {"MeridianTower": (520, 0, 110), "Gasholder": (330, 20, 26), "PowerStation": (300, 14, 45), "ClockTower": (260, 0, 40), "ExchangeDome": (260, 18, 30), "FlyoverPylon": (120, 4, 36)}


def scene(night):
    s = bpy.context.scene
    s.render.engine = "BLENDER_EEVEE"
    s.eevee.taa_render_samples = 48
    s.eevee.use_raytracing = True
    s.eevee.use_shadows = True
    s.render.resolution_x, s.render.resolution_y = 1280, 720
    s.view_settings.view_transform = "AgX"
    s.view_settings.look = "AgX - Medium High Contrast"
    s.view_settings.exposure = .1 if not night else .5
    world = bpy.data.worlds.new("Sky")
    s.world = world
    world.use_nodes = True
    back = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    ramp, where, split = world.node_tree.nodes.new("ShaderNodeValToRGB"), world.node_tree.nodes.new("ShaderNodeTexCoord"), world.node_tree.nodes.new("ShaderNodeSeparateXYZ")
    low, high = ((.46, .47, .46, 1), (.13, .21, .34, 1)) if not night else ((.10, .055, .045, 1), (.006, .010, .024, 1))
    ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = low, high
    ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[1].position = 0, .6
    links = world.node_tree.links
    links.new(where.outputs["Generated"], split.inputs[0]); links.new(split.outputs[2], ramp.inputs[0]); links.new(ramp.outputs[0], back.inputs[0])
    back.inputs[1].default_value = 1.0
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy, sun.data.color, sun.data.angle = (3.6, (1, .87, .70), .01) if not night else (.12, (.55, .68, 1), .02)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-42))
    s.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=4000)
    m = bpy.data.materials.new("Ground")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.055, .054, .052, 1)
    bpy.context.object.data.materials.append(m)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    camera.data.clip_end = 5000
    camera.data.sensor_fit = "VERTICAL"
    s.collection.objects.link(camera)
    s.camera = camera
    return camera


def picture(camera, name, view, away, round_, look, fov, eye=3.0, raise_=0.):
    a = math.radians(round_)
    camera.data.angle = math.radians(fov)
    camera.location = (math.sin(a) * away, -math.cos(a) * away, eye + raise_)
    camera.rotation_euler = (Vector((0, 0, look)) - camera.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.render.filepath = os.path.join(PREVIEWS, f"{name}_{view}.png")
    bpy.ops.render.render(write_still=True)


def main():
    words = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    names = [w for w in words if not w.startswith("--")] or list(JOBS)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    made = {}
    for name in names:
        job, clear = JOBS[name]
        objects = []
        for level in range(3):
            b = Build(level)
            job(b)
            objects.append(b.finish(f"{name}_LOD{level}"))
            check(name, objects[-1], level, clear)
        if "--dry" not in words:
            export(name, objects)
        made[name] = objects
    if "--render" not in words:
        return
    os.makedirs(PREVIEWS, exist_ok=True)
    for night in (False, True):
        for slot in SLOTS:
            material(slot, night)
        camera = scene(night)
        tag = "dusk" if night else "day"
        for name, objects in made.items():
            for others in made.values():
                for o in others:
                    o.hide_render = True
            objects[0].hide_render = False
            away, turn, look = VIEWS[name]
            picture(camera, name, tag + "_driver", away, turn, look * (.35 if name != "FlyoverPylon" else 1), 62)
            tall = max(v.co.z for v in objects[0].data.vertices)
            picture(camera, name, tag + "_top", away, turn, tall * .8, 14)
            picture(camera, name, tag + "_near", max(tall * 1.12, 62) + 20, turn + 32, tall * .46, 50)
            if not night:
                for level in (1, 2):
                    objects[0].hide_render = True
                    objects[level].hide_render = False
                    picture(camera, name, f"lod{level}", max(tall * 1.12, 62) + 20, turn + 32, tall * .46, 50)
                    objects[level].hide_render = True


main()
