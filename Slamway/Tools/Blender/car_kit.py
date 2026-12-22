"""Realistic car bodies for Slamway. A body is a smooth skin worked out from a few curves (plan width, shoulder,
hood line, roof line), then cut for wheels, lights, grilles and panels. Used by make_cars.py. Written for Blender 5.3.
Cars face -Y with Z up. "ahead" is metres in front of the middle."""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import slam_common as sc

# ---------------------------------------------------------------- settings
GAP = .0045             # half the width of a panel gap
PANEL_THICK = .022
LINER = .032            # how far inside the skin the dark lining sits
ARCH_DEPTH = .42
TYRE_SEGMENTS = 40
# ----------------------------------------------------------------

LEFT, RIGHT = 1, -1     # Blender +X is the car's left
BODY, HOOD, DOOR_L, DOOR_R, NOSE, TAIL, UNDER = range(7)
box = sc.box


class Curve:
    """A smooth curve through (ahead, value) points that never overshoots."""
    def __init__(self, points):
        pts = sorted(points)
        self.x = np.array([p[0] for p in pts], float)
        self.y = np.array([p[1] for p in pts], float)
        h, d = np.diff(self.x), np.diff(self.y) / np.diff(self.x)
        m = np.zeros(len(pts))
        for i in range(1, len(pts) - 1):
            if d[i - 1] * d[i] > 0:
                a, b = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
                m[i] = (a + b) / (a / d[i - 1] + b / d[i])
        m[0], m[-1] = d[0], d[-1]
        self.m, self.h = m, h

    def __call__(self, x):
        x = min(max(x, self.x[0]), self.x[-1])
        i = int(min(np.searchsorted(self.x, x, side="right") - 1, len(self.h) - 1))
        t, h = (x - self.x[i]) / self.h[i], self.h[i]
        return float((1 + 2 * t) * (1 - t) ** 2 * self.y[i] + t * (1 - t) ** 2 * h * self.m[i]
                     + t * t * (3 - 2 * t) * self.y[i + 1] + t * t * (t - 1) * h * self.m[i + 1])


def smooth(a, b, x):
    t = min(1, max(0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def rounded(points, steps):
    """Catmull-Rom through 2D points. steps gives how many pieces each span is cut into."""
    out = []
    n = len(points)
    for i in range(n - 1):
        p0, p1, p2, p3 = (np.array(points[min(max(k, 0), n - 1)], float) for k in (i - 1, i, i + 1, i + 2))
        # Shorter handles where spans differ a lot, so tight corners stay tight.
        span = np.linalg.norm(p2 - p1)
        t1, t2 = (p2 - p0) * .5, (p3 - p1) * .5
        for t in (t1, t2):
            size = np.linalg.norm(t)
            if size > span:
                t *= span / size
        for k in range(steps[i]):
            t = k / steps[i]
            out.append(p1 * (2 * t ** 3 - 3 * t * t + 1) + t1 * (t ** 3 - 2 * t * t + t)
                       + p2 * (-2 * t ** 3 + 3 * t * t) + t2 * (t ** 3 - t * t))
    out.append(np.array(points[-1], float))
    return out


class Style:
    """Everything that sets one body apart. See make_cars.py for examples."""
    width = shoulder = deck = floor = None      # (ahead, metres) lists
    bow_front, bow_rear = .32, .16              # how far the corners sweep back
    lean_front, lean_rear = .10, -.06           # nose and tail tilt, metres of lead at hood height
    axle_front, axle_rear, wheel_r, arch_r, track, wheel_w = 1.38, -1.38, .36, .415, .86, .26
    flare, flare_reach, haunch = .035, .26, .03
    crease, crease_line = .012, None            # depth, then height along the car
    hood = (1.95, .78)
    hood_edge = 5                               # ring span where the hood stops
    doors = (.62, -.62)
    nose_from, tail_from = 1.86, -1.90          # bumpers start here
    bumper_top = .56
    power_bulge = (.0, .30)                     # height, half width
    cabin_top, cabin_width, roof_width, belt = None, None, .56, None
    corner, crown = .11, .035
    screen, back_glass = None, None             # ahead ranges
    side_glass, pillars = None, ()
    screen_bow, back_bow = .16, .08
    detail = 1.0
    rear_lip = "paint"                          # what shows in the gaps round the rear bumper
    neat_tail = False                           # a cleaner top edge for the tail panel

    def __init__(self):
        for key in ("width", "shoulder", "deck", "floor", "crease_line", "cabin_top", "cabin_width", "belt"):
            value = getattr(self, key)
            if value is not None:
                setattr(self, "c_" + key, Curve(value if isinstance(value, list) else [(-9, value), (9, value)]))
        ends = [p[0] for p in self.width]
        self.front, self.rear = max(ends), min(ends)

    # ---- the skin
    SPANS = (3, 2, 5, 5, 3, 4, 6)

    def ring(self, ahead):
        """Right-to-centre profile from the middle of the floor up to the middle of the deck."""
        w, zs, zd, zf = self.c_width(ahead), self.c_shoulder(ahead), self.c_deck(ahead), self.c_floor(ahead)
        mid = zf + (zs - zf) * .52
        pts = [(0, zf), (w * .84, zf), (w * .965, zf + .055), (w, mid), (w * .972, zs - .085), (w * .875, zs), (w * .60, zs * .3 + zd * .7), (0, zd)]
        steps = [max(1, round(s * self.detail)) for s in self.SPANS]
        return rounded(pts, steps), steps

    def shape(self, ahead, x, z, side=1.0):
        """Adds the parts a plain loft can't: arches, haunches, creases, and the sweep of nose and tail."""
        w = self.c_width(ahead)
        edge = abs(x) / w
        for axle in (self.axle_front, self.axle_rear):
            r = math.hypot(ahead - axle, z - self.wheel_r)
            out = 1 - smooth(self.arch_r + .015, self.arch_r + self.flare_reach, r)
            if edge > .8:
                x += math.copysign(self.flare * out, x) * smooth(.8, .95, edge)
            top = math.exp(-((ahead - axle) / .46) ** 2)
            if z > self.c_floor(ahead) + .25:
                z += self.haunch * top * smooth(.45, .80, edge) * (1 - .35 * smooth(.9, 1, edge))
        if self.crease_line and edge > .85:
            below = self.c_crease_line(ahead) - z
            if below > 0:
                fade = smooth(self.rear, self.rear + .5, ahead) * (1 - smooth(self.front - .7, self.front - .3, ahead))
                x -= math.copysign(self.crease * math.exp(-below / .11) * fade, x)
        height, half = self.power_bulge
        if height and z > self.c_shoulder(ahead) - .12:
            along = smooth(self.hood[1] - .15, self.hood[1] + .1, ahead) * (1 - smooth(self.front - .35, self.front - .05, ahead))
            z += height * along * (1 - smooth(half * .82, half, abs(x)))
        up = (z - .35) / .45
        lead = smooth(self.front - .9, self.front, ahead)
        trail = 1 - smooth(self.rear, self.rear + .8, ahead)
        y = ahead - lead * (self.bow_front * edge ** 2.6 + self.lean_front * max(-.6, up) * abs(max(-.6, up)) ** .4)
        y += trail * (self.bow_rear * edge ** 2.8 + self.lean_rear * up)
        return Vector((x, -y, z))

    def stations(self):
        """Even steps, plus exact lines where panels start and end."""
        keep = {self.front, self.rear, *self.hood, *self.doors, self.nose_from, self.tail_from}
        stops = sorted(keep, reverse=True)
        out = []
        for a, b in zip(stops, stops[1:]):
            n = max(1, round((a - b) / (.062 / self.detail)))
            out += [a + (b - a) * i / n for i in range(n)]
        return out + [stops[-1]]

    def skin(self, inset=0.0, tags=True):
        bm = bmesh.new()
        stops = self.stations()
        rows, steps = [], None
        # Rounded lips at both ends: the profile shrinks as it turns in.
        ends = [(0, .00)]
        lip = .05
        plan = [(self.front, lip * (1 - math.cos(t)), lip * math.sin(t)) for t in (math.pi / 2, math.pi / 3, math.pi / 6)]
        plan += [(a, 0, 0) for a in stops]
        plan += [(self.rear, lip * (1 - math.cos(t)), -lip * math.sin(t)) for t in (math.pi / 6, math.pi / 3, math.pi / 2)]
        for ahead, shrink, push in plan:
            ring, steps = self.ring(ahead)
            zmid = (ring[0][1] + ring[-1][1]) / 2
            half = []
            for x, z in ring:
                p = self.shape(ahead, x, z)
                p.z += (zmid - p.z) * shrink * 2.6
                p.x -= shrink * .9 * min(1, p.x / .3)
                p.y -= push * .8
                half.append(p)
            full = half + [Vector((-p.x, p.y, p.z)) for p in reversed(half[1:-1])]
            rows.append([bm.verts.new(p) for p in full])
        n, m = len(rows[0]), len(ring) - 1
        span = []
        for k, s in enumerate(steps):
            span += [k] * s
        for s in range(len(rows) - 1):
            mid = (plan[s][0] + plan[s + 1][0]) / 2
            for j in range(n):
                k = (j + 1) % n
                f = bm.faces.new((rows[s][j], rows[s][k], rows[s + 1][k], rows[s + 1][j]))
                part = span[j] if j < m else span[2 * m - 1 - j]
                f.material_index = self.tag(mid, part, j < m, f.calc_center_median().z) if tags else 0
        # The nose and tail faces are grids, so they can curve.
        for row, tag in ((rows[0], NOSE), (rows[-1], TAIL)):
            first = steps[0]
            across = max(4, round(14 * self.detail))
            grid = []
            last = m
            if tag == TAIL and self.neat_tail:      # no slivers along the top edge, or the panel gap there looks torn
                last = max(j for j in range(first, m) if row[j].co.z < row[m].co.z - .035)
            for j in range(first, last + 1):
                a, b = row[j], row[(n - j) % n]
                if a is b:
                    grid.append([a] * (across + 1))
                    continue
                line = [a]
                for i in range(1, across):
                    t = i / across
                    x = a.co.x + (b.co.x - a.co.x) * t
                    e = abs(x / a.co.x)
                    # Same sweep as the corners, so the face bulges forward in the middle.
                    y = row[m].co.y + (a.co.y - row[m].co.y) * e ** 2.6 if tag == NOSE else row[m].co.y + (a.co.y - row[m].co.y) * e ** 2.8
                    lean = 0
                    line.append(bm.verts.new((x, y + lean, a.co.z)))
                line.append(b)
                grid.append(line)
            for lo, hi in zip(grid, grid[1:]):
                for i in range(across):
                    corners = []
                    for v in (lo[i], lo[i + 1], hi[i + 1], hi[i]):
                        if v not in corners:
                            corners.append(v)
                    if len(corners) >= 3:
                        try:
                            bm.faces.new(corners).material_index = tag if tags else 0
                        except ValueError:
                            pass
            if last < m:
                top = [row[j % n] for j in range(last, n - last + 1)]
                low, i, k = grid[-1], 0, 0
                while i < len(low) - 1 or k < len(top) - 1:
                    # Both run from one side to the other. Step along whichever is behind.
                    step_low = k == len(top) - 1 or (i < len(low) - 1 and low[i + 1].co.x >= top[k + 1].co.x)
                    corners = [low[i], low[i + 1], top[k]] if step_low else [low[i], top[k + 1], top[k]]
                    i, k = (i + 1, k) if step_low else (i, k + 1)
                    if len(set(corners)) == 3:
                        bm.faces.new(corners).material_index = tag if tags else 0
            try:    # floor edge
                bm.faces.new([row[j] for j in range(first + 1)] + [row[(n - j) % n] for j in range(first, 0, -1)]).material_index = UNDER if tags else 0
            except ValueError:
                pass
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0004)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if inset:
            bm.normal_update()
            moves = [(v, v.normal.copy()) for v in bm.verts]
            for v, normal in moves:
                v.co -= normal * inset
        return bm

    def tag(self, ahead, part, left, z):
        if part == 0:
            return UNDER
        if ahead > self.nose_from and (part < self.hood_edge or ahead > self.hood[0]):
            return NOSE
        if ahead < self.tail_from and z < self.bumper_top + .12:
            return TAIL
        if self.hood[1] < ahead < self.hood[0] and part >= self.hood_edge:
            return HOOD
        if self.doors[1] < ahead < self.doors[0] and 2 <= part <= 4:
            return DOOR_L if left else DOOR_R
        return BODY

    def front_y(self, x, z):
        """Where the nose skin is, straight ahead of a point. Only works after body()."""
        hit = self.tree.ray_cast(Vector((x, -5, z)), Vector((0, 1, 0)))[0]
        return hit.y if hit else -self.front

    def rear_y(self, x, z):
        hit = self.tree.ray_cast(Vector((x, 5, z)), Vector((0, -1, 0)))[0]
        return hit.y if hit else -self.rear

    def top_z(self, x, ahead):
        hit = self.tree.ray_cast(Vector((x, -ahead, 5)), Vector((0, 0, -1)))[0]
        return hit.z if hit else self.c_deck(ahead)

    def side_x(self, ahead, z):
        hit = self.tree.ray_cast(Vector((5, -ahead, z)), Vector((-1, 0, 0)))[0]
        return hit.x if hit else self.c_width(ahead)

    # ---- cabin
    def cabin(self):
        """Roof, pillars and windows in one skin. Returns painted and glass objects."""
        front, rear = max(p[0] for p in self.cabin_top), min(p[0] for p in self.cabin_top)
        marks = {front, rear, *self.screen, *self.back_glass, *self.side_glass}
        for a, b in self.pillars:
            marks |= {a, b}
        stops, out = sorted(marks, reverse=True), []
        for a, b in zip(stops, stops[1:]):
            n = max(1, round((a - b) / (.07 / self.detail)))
            out += [a + (b - a) * i / n for i in range(n)]
        out.append(stops[-1])
        side_n, corner_n, top_n = max(2, round(6 * self.detail)), max(2, round(4 * self.detail)), max(2, round(7 * self.detail))
        high = max(p[1] for p in self.cabin_top)
        bm = bmesh.new()
        rows = []
        mid = (self.screen[1] + self.back_glass[0]) / 2
        for ahead in out:
            top, base, half = self.c_cabin_top(ahead), self.c_belt(ahead) - .02, self.c_cabin_width(ahead)
            tall = max(.004, top - base)
            r = min(self.corner, tall * .55)
            def wide(z):
                return half - (half - self.roof_width) * max(0, (z - base) / (high - base)) ** 1.25
            crown = self.crown * min(1, tall / .3)
            ring = [(wide(base + (tall - r - crown) * i / side_n), base + (tall - r - crown) * i / side_n) for i in range(side_n + 1)]
            x0, z0 = ring[-1]
            inner = max(.05, wide(top) - r)
            for i in range(1, corner_n + 1):
                t = math.pi / 2 * i / corner_n
                ring.append((inner + (x0 - inner) * math.cos(t), z0 + r * math.sin(t)))
            xe, ze = ring[-1]
            for i in range(1, top_n + 1):
                t = i / top_n
                ring.append((xe * (1 - t), ze + crown * (1 - (1 - t) ** 2)))
            pts = []
            for x, z in ring:
                e = abs(x) / half
                bend = self.screen_bow * smooth(mid, self.screen[0], ahead) - self.back_bow * smooth(mid, self.back_glass[1], ahead)
                pts.append(Vector((x, -(ahead - bend * e * e), z)))
            rows.append([bm.verts.new(p) for p in pts + [Vector((-p.x, p.y, p.z)) for p in reversed(pts[:-1])]])
        n, m = len(rows[0]), side_n + corner_n + top_n
        for s in range(len(rows) - 1):
            a = (out[s] + out[s + 1]) / 2
            for j in range(n - 1):
                f = bm.faces.new((rows[s][j], rows[s][j + 1], rows[s + 1][j + 1], rows[s + 1][j]))
                k = j if j < m else 2 * m - 1 - j
                kind = 0
                if k >= side_n + corner_n - 1 and self.screen[1] < a < self.screen[0]:
                    kind = 1
                elif k >= side_n + corner_n and self.back_glass[1] < a < self.back_glass[0]:
                    kind = 2
                elif 1 <= k < side_n and self.side_glass[1] < a < self.side_glass[0]:
                    kind = 3
                    for hi, lo in self.pillars:
                        if lo < a < hi:
                            kind = 4
                f.material_index = kind
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        up = sum((f.normal.z for f in bm.faces))
        if up < 0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
        whole = sc.new_object("Cabin", bm, [])
        for i in range(5):
            whole.data.materials.append(bpy.data.materials.new(f"cab{i}"))
        if sum(p.normal.z * p.area for p in whole.data.polygons) < 0:
            whole.data.flip_normals()
        parts = []
        for kind in range(5):
            bm = bmesh.new()
            bm.from_mesh(whole.data)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index != kind], context="FACES")
            if not bm.faces:
                bm.free()
                continue
            for f in bm.faces:
                f.material_index = 0
            if kind in (1, 2, 3):
                # Each window: a black rubber edge, then glass sitting just below the paint.
                for island in islands(bm):
                    bmesh.ops.inset_region(bm, faces=island, thickness=.011, depth=-.006, use_even_offset=False)
                inner = {f for f in bm.faces}
                border = [f for f in bm.faces if any(e.is_boundary for e in f.edges) or f.calc_area() < 1e-7]
                for f in border:
                    f.material_index = 1
                if kind != 3:   # the dark printed band round the screens
                    again = [f for f in bm.faces if f.material_index == 0]
                    if again:
                        done = bmesh.ops.inset_region(bm, faces=again, thickness=.028, depth=0, use_even_offset=False)
                        for f in done["faces"]:
                            f.material_index = 1
            mesh = bpy.data.meshes.new("CabinPart")
            bm.to_mesh(mesh)
            bm.free()
            for c in (("paint",) if kind == 0 else ("black",) if kind == 4 else ("glass", "black")):
                mesh.materials.append(sc.colour(c))
            obj = bpy.data.objects.new("CabinPart", mesh)
            bpy.context.collection.objects.link(obj)
            parts.append(obj)
        bpy.data.objects.remove(whole)
        return parts


def islands(bm):
    left, out = set(bm.faces), []
    while left:
        stack, group = [left.pop()], []
        while stack:
            f = stack.pop()
            group.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g in left:
                        left.remove(g)
                        stack.append(g)
        out.append(group)
    return out


# ---------------------------------------------------------------- cutting
def outline_cutter(points, y0, y1, mirror=False, slant=0.0):
    """A block from an outline of (x, z) seen from the front, running from y0 to y1."""
    bm = bmesh.new()
    if mirror:
        points = [(-x, z) for x, z in points]
    near = [bm.verts.new((x, y0 + slant * abs(x), z)) for x, z in points]
    far = [bm.verts.new((x, y1 + slant * abs(x), z)) for x, z in points]
    bm.faces.new(near)
    bm.faces.new(far)
    n = len(points)
    for i in range(n):
        bm.faces.new((near[i], near[(i + 1) % n], far[(i + 1) % n], far[i]))
    return sc.new_object("Cutter", bm, ["black"])


def side_cutter(points, x0, x1, side):
    """The same, seen from the side: an outline of (ahead, z), running from x0 to x1."""
    bm = bmesh.new()
    near = [bm.verts.new((side * x0, -a, z)) for a, z in points]
    far = [bm.verts.new((side * x1, -a, z)) for a, z in points]
    bm.faces.new(near)
    bm.faces.new(far)
    n = len(points)
    for i in range(n):
        bm.faces.new((near[i], near[(i + 1) % n], far[(i + 1) % n], far[i]))
    return sc.new_object("Cutter", bm, ["black"])


def soften(points, radius=.02, steps=3):
    """Rounds the corners of an outline."""
    out, n = [], len(points)
    for i in range(n):
        p, a, b = (Vector(points[k]) for k in (i, i - 1, (i + 1) % n))
        u, v = (a - p), (b - p)
        r = min(radius, u.length * .45, v.length * .45)
        s, e = p + u.normalized() * r, p + v.normalized() * r
        for k in range(steps + 1):
            t = k / steps
            q = s.lerp(p, t).lerp(p.lerp(e, t), t)
            out.append((q.x, q.y))
    return out


def boolean(obj, cutter, operation="DIFFERENCE"):
    slot = obj.data.materials.find("c_black")
    if slot < 0:
        obj.data.materials.append(sc.colour("black"))
    sc.modify(obj, "BOOLEAN", object=cutter, operation=operation, solver="EXACT", material_mode="TRANSFER")


def arch_cutters(style, extra=0.0):
    out = []
    for ahead in (style.axle_front, style.axle_rear):
        for side in (LEFT, RIGHT):
            bm = bmesh.new()
            r = style.arch_r + extra
            bmesh.ops.create_cone(bm, cap_ends=True, segments=48, radius1=r, radius2=r, depth=ARCH_DEPTH * 2,
                                  matrix=Matrix.Translation((side * (style.c_width(ahead) + .06), -ahead, style.wheel_r + .012)) @ Matrix.Rotation(math.pi / 2, 4, "Y"))
            out.append(sc.new_object("Cutter", bm, ["black"]))
    return out


def body(style, pockets=(), lenses=()):
    """Builds the skin, cuts it, and returns {name: object} for the body and every panel.
    pockets are cutters that leave dark holes. lenses are (cutter, colour): a hole with a cover over it."""
    names = ("Body", "Hood", "DoorL", "DoorR", "BumperF", "BumperR")
    shell = sc.new_object("Shell", style.skin(), [])
    for i in range(7):
        shell.data.materials.append(bpy.data.materials.new(f"tag{i}"))
    clean = shell.copy()
    clean.data = shell.data.copy()
    clean.name = "Clean"
    bpy.context.collection.objects.link(clean)
    clean.data.shade_smooth()
    liner = sc.new_object("Liner", style.skin(LINER, False), ["black"])

    style.tree = BVHTree.FromObject(clean, bpy.context.evaluated_depsgraph_get())
    covers = []
    for cutter, colour in lenses:
        cover = clean.copy()
        cover.data = clean.data.copy()
        bpy.context.collection.objects.link(cover)
        boolean(cover, cutter, "INTERSECT")
        strip(cover, lambda name: name.startswith("tag"), colour, .003)
        covers.append(cover)
    arches = arch_cutters(style)
    cutters = arches + list(pockets) + [c for c, _ in lenses]
    for c in cutters:
        boolean(shell, c)
    for c in cutters:
        boolean(liner, c)

    parts = {}
    slots = [m.name if m else "" for m in shell.data.materials]
    for index, name in enumerate(names):
        wanted = {f"tag{index}"} | ({"tag6"} if index == 0 else set())
        obj = piece(shell, slots, wanted, name)
        if index:
            shrink(obj, GAP, style.neat_tail and name == "BumperR")
        else:
            shrink(obj, GAP * .6)
        transfer_normals(obj, clean)
        if index:
            lip(obj, style.rear_lip if name == "BumperR" else "paint")
        parts[name] = obj
    dark = piece(shell, slots, {"c_black"}, "Pockets")
    if dark:
        for i in range(len(dark.data.materials)):
            dark.data.materials[i] = sc.colour("black")
        trim_outside(dark, style.tree)
        parts["Pockets"] = dark
    trim_outside(liner, style.tree)
    parts["Liner"] = liner
    parts["Covers"] = covers
    for o in (shell, clean, *cutters):
        bpy.data.objects.remove(o)
    return parts


def piece(source, slots, wanted, name):
    bm = bmesh.new()
    bm.from_mesh(source.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if slots[f.material_index] not in wanted], context="FACES")
    if not bm.faces:
        bm.free()
        return None
    under = slots.index("tag6") if "tag6" in slots else -1
    for f in bm.faces:
        f.material_index = 1 if f.material_index == under else 0
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=.0006)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(sc.colour("paint"))
    mesh.materials.append(sc.colour("trim"))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def trim_outside(obj, tree):
    """Drops any bits of cutter left sticking out of the car."""
    def outside(p):
        near, _, _, distance = tree.find_nearest(p)
        if distance < .006:
            return False
        votes = 0
        for way in (Vector((1, .013, .021)), Vector((.017, 1, .011)), Vector((.019, .023, 1))):
            hits, start = 0, p.copy()
            while hits < 40:
                hit = tree.ray_cast(start, way)[0]
                if hit is None:
                    break
                hits += 1
                start = hit + way * 1e-4
            votes += hits % 2 == 0
        return votes >= 2
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bad = {v for v in bm.verts if outside(v.co)}
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if any(v in bad for v in f.verts)], context="FACES")
    bm.to_mesh(obj.data)
    bm.free()


def strip(obj, keep, colour, sink):
    """Keeps only the outer skin of an intersect, as a thin cover."""
    names = [m.name if m else "" for m in obj.data.materials]
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not keep(names[f.material_index])], context="FACES")
    bm.normal_update()
    for v, n in [(v, v.normal.copy()) for v in bm.verts]:
        v.co -= n * sink
    for f in bm.faces:
        f.material_index = 0
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.materials.clear()
    obj.data.materials.append(sc.colour(colour))


def shrink(obj, gap, tidy=False):
    """Pulls a panel's edge in so a dark line shows round it. tidy drops slivers that end up inside out."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    moves = {}
    for e in bm.edges:
        if not e.is_boundary or e.calc_length() < 1e-6:
            continue
        f = e.link_faces[0]
        inward = f.normal.cross(e.verts[1].co - e.verts[0].co)
        if inward.length < 1e-9:
            continue
        inward.normalize()
        if inward.dot(f.calc_center_median() - e.verts[0].co) < 0:
            inward = -inward
        for v in e.verts:
            seen = moves.setdefault(v, [])
            if all(inward.dot(o) < .8 for o in seen):
                seen.append(inward)
    before = {f: f.normal.copy() for f in bm.faces} if tidy else {}
    for v, ways in moves.items():
        for w in ways[:2]:
            v.co += w * gap
    if tidy:
        bm.normal_update()
        bmesh.ops.delete(bm, geom=[f for f, n in before.items() if f.normal.dot(n) < .5 or f.calc_area() < 1e-7], context="FACES")
    bm.to_mesh(obj.data)
    bm.free()


def transfer_normals(obj, clean):
    """Cuts leave uneven triangles. Shading from the uncut skin keeps reflections smooth."""
    obj.data.shade_smooth()
    sc.modify(obj, "DATA_TRANSFER", object=clean, use_loop_data=True, data_types_loops={"CUSTOM_NORMAL"}, loop_mapping="POLYINTERP_NEAREST")


def lip(obj, colour="paint"):
    """Folds a panel's edge inward, which gives it thickness without a second skin."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.normal_update()
    out = bmesh.new()
    for e in bm.edges:
        if not e.is_boundary or e.calc_length() < 1e-5:
            continue
        f = e.link_faces[0]
        a, b = e.verts
        low_a, low_b = a.co - a.normal * PANEL_THICK, b.co - b.normal * PANEL_THICK
        quad = [out.verts.new(p) for p in (a.co, b.co, low_b, low_a)]
        face = out.faces.new(quad)
        face.normal_update()
        if face.normal.dot(f.calc_center_median() - a.co) > 0:
            face.normal_flip()
    mesh = bpy.data.meshes.new("Lip")
    out.to_mesh(mesh)
    out.free()
    bm.free()
    mesh.materials.append(sc.colour(colour))
    rim = bpy.data.objects.new("Lip", mesh)
    bpy.context.collection.objects.link(rim)
    obj["lip"] = rim.name


def with_lip(obj):
    """The panel plus its folded edge."""
    name = obj.get("lip")
    if not name:
        return [obj]
    del obj["lip"]
    return [obj, bpy.data.objects[name]]


def join(name, objects, origin=(0, 0, 0), angle=38):
    """Shades each piece before joining, so the body's borrowed normals survive."""
    objects = [o for o in objects if o]
    for o in objects:
        if not o.data.has_custom_normals:
            o.data.shade_smooth()
            o.data.set_sharp_from_angle(angle=math.radians(angle))
    return sc.join(name, objects, origin)


# ---------------------------------------------------------------- parts
def loft_bar(points, radius, colour="trim", segments=8):
    """A round bar bent through 3D points."""
    bm = bmesh.new()
    rows = []
    for i, p in enumerate(points):
        p = Vector(p)
        ahead = (Vector(points[min(i + 1, len(points) - 1)]) - Vector(points[max(i - 1, 0)])).normalized()
        side = ahead.cross(Vector((0, 0, 1)))
        side = side.normalized() if side.length > .01 else Vector((1, 0, 0))
        up = side.cross(ahead)
        rows.append([bm.verts.new(p + (side * math.cos(2 * math.pi * k / segments) + up * math.sin(2 * math.pi * k / segments)) * radius) for k in range(segments)])
    for a, b in zip(rows, rows[1:]):
        for k in range(segments):
            bm.faces.new((a[k], a[(k + 1) % segments], b[(k + 1) % segments], b[k]))
    bm.faces.new(rows[0])
    bm.faces.new(rows[-1])
    return sc.new_object("Bar", bm, [colour])


def pod(name, centre, size, colour, levels=2, euler=(0, 0, 0), pinch=1.0):
    """A soft pebble shape, for mirrors and the like."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        if v.co.y < 0:
            v.co.x *= pinch
            v.co.z *= pinch
        v.co = Vector((v.co.x * size[0] * 1.18, v.co.y * size[1] * 1.18, v.co.z * size[2] * 1.18))
    obj = sc.new_object(name, bm, [colour])
    sc.modify(obj, "SUBSURF", levels=levels, render_levels=levels)
    obj.data.transform(Matrix.Translation(centre) @ Matrix.Rotation(euler[2], 4, "Z") @ Matrix.Rotation(euler[0], 4, "X") @ Matrix.Rotation(euler[1], 4, "Y"))
    return obj


def mirrors(ahead, x, z, colour="paint"):
    out = []
    for s in (LEFT, RIGHT):
        out.append(loft_bar([(s * (x - .10), -ahead, z - .045), (s * (x - .02), -ahead + .005, z - .035), (s * (x + .06), -ahead + .01, z - .01)], .014, "black", 6))
        out.append(pod("Mirror", (s * (x + .115), -ahead, z + .015), (.19, .10, .105), colour, 2, (0, 0, -s * .12), .8))
        glass = box("MirrorGlass", (0, 0, 0), (.15, .012, .082), "chrome", .012, 2)
        glass.data.transform(Matrix.Translation((s * (x + .118), -ahead + .053, z + .015)) @ Matrix.Rotation(-s * .12, 4, "Z"))
        out.append(glass)
    return out


def lamp_unit(x, y, z, r, colour="lamp", depth=.05, segments=16):
    """A projector: a chrome bowl with a bright lens in it."""
    bowl = sc.lathe("Bowl", [(r, 0, 0), (r * .93, -.006, 0), (r * .62, -depth, 0), (r * .60, -depth, 1), (r * .52, -depth + .014, 1), (r * .28, -depth + .024, 1)], segments, ["chrome", colour])
    bowl.data.transform(Matrix.Translation((x, y, z)) @ Matrix.Rotation(-math.pi / 2, 4, "Z"))
    return bowl


def bars(x0, x1, z0, z1, y, across, up, thick=.007, colour="trim", style=None):
    """Grille bars. y is a fixed place, or with a style, how far behind the nose skin they sit."""
    bm = bmesh.new()
    middle = (z0 + z1) / 2
    def place(x):
        return style.front_y(x, middle) + y if style else y
    def add(centre, size, turn=0.0):
        bmesh.ops.create_cube(bm, size=1, matrix=Matrix.Translation(centre) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Diagonal((*size, 1)))
    for i in range(across + 1):
        x = x0 + (x1 - x0) * i / across
        add((x, place(x), middle), (thick, .012, z1 - z0))
    pieces = 8 if style else 1
    for i in range(up + 1):
        z = z0 + (z1 - z0) * i / up
        for k in range(pieces):
            xa, xb = x0 + (x1 - x0) * k / pieces, x0 + (x1 - x0) * (k + 1) / pieces
            ya, yb = place(xa), place(xb)
            add(((xa + xb) / 2, (ya + yb) / 2, z), (math.hypot(xb - xa, yb - ya) + .002, .014, thick), math.atan2(yb - ya, xb - xa))
    return sc.new_object("Bars", bm, [colour])


def wing(ahead, z, half, chord, thick, colour, tilt=8, posts=.55, post_drop=.2, plates=True, post_colour="black", plate_colour="black"):
    """A proper aerofoil section, swept across the car."""
    n = 10
    upper = [(1 - math.cos(math.pi * i / n)) / 2 for i in range(n + 1)]
    def foil(t):
        return .6 * thick / .2 * (.2969 * math.sqrt(t) - .126 * t - .3516 * t * t + .2843 * t ** 3 - .1015 * t ** 4) * 5 * .2
    section = [(t, foil(t) * 1.1) for t in upper] + [(t, -foil(t) * .55) for t in reversed(upper[1:-1])]
    bm = bmesh.new()
    rows = []
    for i in range(9):
        x = -half + 2 * half * i / 8
        e = abs(x / half)
        rows.append([bm.verts.new((x, (t - .5) * chord + .03 * e * e, h - .018 * e * e)) for t, h in section])
    for a, b in zip(rows, rows[1:]):
        for k in range(len(section)):
            bm.faces.new((a[k], a[(k + 1) % len(section)], b[(k + 1) % len(section)], b[k]))
    bm.faces.new(rows[0])
    bm.faces.new(rows[-1])
    blade = sc.new_object("Wing", bm, [colour])
    blade.data.transform(Matrix.Translation((0, -ahead, z)) @ Matrix.Rotation(math.radians(tilt), 4, "X"))
    out = [blade]
    for s in (LEFT, RIGHT):
        if posts:
            out.append(box("WingPost", (s * posts, -ahead + .0, z - post_drop / 2), (.018, chord * .55, post_drop), post_colour, .006, 1, (1, .75)))
        if plates:
            out.append(box("WingPlate", (s * (half + .004), -ahead + .02, z - .02), (.012, chord * 1.12, .16), plate_colour, .005, 1))
    return out


def wheel(name, ahead, side, style, spokes=5, kind="split", rim="rim", caliper="caliper", r=None, w=None, track=None):
    """Tyre with grooves and a rounded shoulder, dished alloy, brake disc and caliper."""
    r, w, track = r or style.wheel_r, (w or style.wheel_w) / 2, track or style.track
    rr = r * .735 if kind != "steel" else r * .66    # rim radius
    seg = TYRE_SEGMENTS if style.detail > .8 else 28
    groove = .008
    tyre = [(rr, -w * .80, 0), (rr + .012, -w * .93, 0), (r * .90, -w, 0), (r * .965, -w * .93, 0), (r * .992, -w * .80, 0)]
    for c in (-.46, 0, .46):
        tyre += [(r, w * (c - .07), 0), (r - groove, w * (c - .055), 0), (r - groove, w * (c + .055), 0), (r, w * (c + .07), 0)]
    tyre += [(r * .992, w * .80, 0), (r * .965, w * .93, 0), (r * .90, w, 0), (r * .84, w * 1.0, 0), (rr + .012, w * .93, 0), (rr, w * .86, 0)]
    parts = [open_lathe("Tyre", tyre, seg, ["rubber"], True)]
    lip_profile = [(rr + .003, w * .90, 0), (rr - .006, w * .935, 0), (rr - .016, w * .90, 0), (rr - .024, w * .72, 0), (rr - .034, -w * .2, 1), (rr - .03, -w * .85, 1)]
    parts.append(open_lathe("Barrel", lip_profile, seg, [rim, "black"]))
    face = w * .70
    dish = w * .34
    if kind == "steel":
        parts.append(open_lathe("Disc", [(rr - .02, w * .55, 0), (rr * .82, w * .70, 0), (rr * .55, w * .50, 0), (rr * .30, w * .74, 0), (.001, w * .76, 0)], 24, [rim]))
    else:
        turn = 2 * math.pi / spokes
        for i in range(spokes):
            if kind == "split":     # each spoke forks towards the rim
                for f in (-1, 1):
                    parts.append(spoke(rr, turn * i + f * turn * .02, turn * i + f * turn * .20, face, dish, .042, .024, rim))
            elif kind == "mesh":
                parts.append(spoke(rr, turn * i, turn * (i + .62), face, dish, .024, .016, rim))
                parts.append(spoke(rr, turn * i, turn * (i - .62), face, dish, .024, .016, rim))
            else:                   # plain, wide blades
                parts.append(spoke(rr, turn * i, turn * i, face, dish, .085, .062, rim))
        hub = [(.072, dish * .5, 0), (.072, dish + .012, 0), (.060, dish + .022, 0), (.036, dish + .022, 0), (.034, dish + .030, 1), (.012, dish + .032, 1)]
        parts.append(sc.lathe("Hub", hub, 20, [rim, "black"]))
        for i in range(5):
            nut = sc.lathe("Nut", [(.009, dish + .01, 0), (.009, dish + .034, 0)], 6, ["chrome"])
            a = 2 * math.pi * (i + .5) / 5
            nut.data.transform(Matrix.Translation((0, .052 * math.cos(a), .052 * math.sin(a))))
            parts.append(nut)
        parts.append(sc.lathe("Brake", [(rr * .84, -.012, 0), (rr * .84, .012, 0), (rr * .46, .014, 0), (rr * .44, .03, 1), (rr * .2, .03, 1)], 28, ["disc", "black"]))
    obj = join(name, parts)
    if side < 0:
        obj.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
        obj.data.flip_normals()
    obj.location = (side * track, -ahead, r)
    return obj


def open_lathe(name, profile, segments, colours, outward=False):
    """A lathe with open ends. Faces look inward, like a rim, or outward, like a tyre."""
    bm = bmesh.new()
    rings = [[bm.verts.new((o, r * math.cos(2 * math.pi * s / segments), r * math.sin(2 * math.pi * s / segments))) for s in range(segments)] for r, o, _ in profile]
    for k in range(len(rings) - 1):
        for s in range(segments):
            t = (s + 1) % segments
            bm.faces.new((rings[k][s], rings[k][t], rings[k + 1][t], rings[k + 1][s])).material_index = profile[k][2]
    mesh = bpy.data.meshes.new(name)
    # Faces must look towards the wheel's outside and axle.
    bm.normal_update()
    score = sum((f.normal.x * .6 - (f.normal.y * f.calc_center_median().y + f.normal.z * f.calc_center_median().z) * 3) * f.calc_area() for f in bm.faces)
    if outward:
        score = sum((f.normal.y * f.calc_center_median().y + f.normal.z * f.calc_center_median().z) * f.calc_area() for f in bm.faces)
    if score < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    for c in colours:
        mesh.materials.append(sc.colour(c))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def spoke(rr, a0, a1, face, dish, wide, narrow, colour):
    """Runs from the hub at angle a0 to the rim at angle a1, dipping towards the hub."""
    bm = bmesh.new()
    rows = []
    for i in range(6):
        t = i / 5
        rad = .055 + (rr - .018 - .055) * t
        a = a0 + (a1 - a0) * t
        x = dish + (face - dish) * smooth(0, 1, t) ** .8
        half = (wide + (narrow - wide) * smooth(0, .7, t)) / 2 * (1 + .5 * smooth(.8, 1, t))
        c, s = math.cos(a), math.sin(a)
        def at(off, depth):
            return (x + depth, c * rad - s * off, s * rad + c * off)
        rows.append([bm.verts.new(at(*p)) for p in ((-half, -.030), (-half, -.006), (-half * .72, 0), (half * .72, 0), (half, -.006), (half, -.030))])
    for a, b in zip(rows, rows[1:]):
        for k in range(6):
            bm.faces.new((a[k], a[(k + 1) % 6], b[(k + 1) % 6], b[k]))
    return sc.new_object("Spoke", bm, [colour])


def calipers(style, front=.10, rear=-.10, colour="caliper", inset=.08):
    """Fixed to the body, so they don't spin with the wheel."""
    out = []
    for ahead, shift in ((style.axle_front, -.13), (style.axle_rear, .13)):
        for s in (LEFT, RIGHT):
            out.append(box("Caliper", (s * (style.track + .012 - inset), -(ahead + shift), style.wheel_r + .05), (.075, .07, .15), colour, .018, 2))
    return out


def exhausts(places, y, z, r=.047):
    out = []
    for x in places:
        pipe = open_lathe("Pipe", [(r * .84, -.10, 1), (r * .84, 0, 0), (r * .94, .008, 0), (r, 0, 0), (r, -.14, 0)], 18, ["chrome", "black"])
        pipe.data.transform(Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
        out.append(pipe)
        cap = sc.lathe("PipeEnd", [(r * .84, -.09, 0), (r * .84, -.085, 0)], 18, ["black"])
        cap.data.transform(Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
        out.append(cap)
    return out


def plate(y, z, rear=True, width=.44):
    return [box("PlateFrame", (0, y, z), (width + .03, .014, .13), "black", .006, 1), box("Plate", (0, y + (.008 if rear else -.008), z), (width, .008, .105), "plate", .003, 1)]


# ---------------------------------------------------------------- rear end details
# The player sees the back all race. These follow the tail's curve, using (x, z) seen from behind and "lift" out from it.
def sketch(style):
    """Lets a maker ask where the skin is before body() has been called."""
    bm = style.skin(0, False)
    style.tree = BVHTree.FromBMesh(bm)
    bm.free()


def raw(name, bm, colours):
    """A mesh from an open sheet, turned to face backwards."""
    bm.normal_update()
    if sum(f.normal.y * f.calc_area() for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for c in colours:
        mesh.materials.append(sc.colour(c))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def on_tail(style, x, z):
    return style.tree.ray_cast(Vector((x, 5, z)), Vector((0, -1, 0)), 4.2)[0] is not None


def tail_point(style, x, z, lift=0.0, low=0.0):
    return Vector((x, style.rear_y(x, max(z, low)) + lift, z))


def tail_strip(style, rows, half, colour, across=24, low=0.0, fade=0.0, centre=0.0):
    """A sheet across the tail. rows are (z, lift) from top to bottom, and either may be a function of -1..1 across.
    fade is the share at each end where the lift dies away, so a ledge melts into the body."""
    bm = bmesh.new()
    grid = []
    for z, lift in rows:
        line = []
        for i in range(across + 1):
            e = -1 + 2 * i / across
            up = z(e) if callable(z) else z
            out = lift(e) if callable(lift) else lift
            if fade:
                k = 1 - smooth(1 - fade, 1, abs(e))
                out = out * k - .004 * (1 - k)
            line.append(bm.verts.new(tail_point(style, centre + e * half, up, out, low)))
        grid.append(line)
    for a, b in zip(grid, grid[1:]):
        for i in range(across):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    return raw("TailStrip", bm, [colour])


def tail_ring(style, points, width, colour, lift=.005, depth=.03):
    """A raised frame round an opening. It turns inward too, so the opening looks deep."""
    pts, n = [], len(points)
    for i in range(n):
        a, b = Vector(points[i]), Vector(points[(i + 1) % n])
        pieces = max(1, math.ceil((b - a).length / .14))
        pts += [a.lerp(b, k / pieces) for k in range(pieces)]
    n = len(pts)
    turn = sum(pts[i].x * pts[(i + 1) % n].y - pts[(i + 1) % n].x * pts[i].y for i in range(n))
    bm, rows = bmesh.new(), []
    for i in range(n):
        way = (pts[(i + 1) % n] - pts[i - 1]).normalized()
        out = Vector((way.y, -way.x)) * (1 if turn > 0 else -1)
        p, q = pts[i], pts[i] + out * width
        rows.append([bm.verts.new(v) for v in (tail_point(style, p.x, p.y, -depth), tail_point(style, p.x, p.y, lift), tail_point(style, q.x, q.y, lift), tail_point(style, q.x, q.y, -.004))])
    for i in range(n):
        a, b = rows[i], rows[(i + 1) % n]
        # Past the corner of the car there is no tail to follow, so the frame stops there.
        if any(not on_tail(style, v.co.x, v.co.z) or v.co.y < -style.rear - .22 for v in (*a[1:3], *b[1:3])):
            continue
        if any(abs(v.co.y - w.co.y) > .16 for v, w in zip(a[1:3], b[1:3])) or any(abs(r[1].co.y - r[2].co.y) > .05 for r in (a, b)):
            continue
        for k in range(3):
            bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    return raw("TailRing", bm, [colour])


def shut_line(style, path, wide=.007, lift=.0015, colour="black"):
    """A dark panel gap drawn along (x, z) points."""
    pts = []
    for a, b in zip(path, path[1:]):
        a, b = Vector(a), Vector(b)
        pieces = max(1, math.ceil((b - a).length / .06))
        pts += [a.lerp(b, k / pieces) for k in range(pieces)]
    pts.append(Vector(path[-1]))
    bm, rows = bmesh.new(), []
    for i, p in enumerate(pts):
        way = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        side = Vector((-way.y, way.x)) * wide / 2
        rows.append([bm.verts.new(tail_point(style, *(p + side * s), lift)) for s in (-1, 1)])
    for a, b in zip(rows, rows[1:]):
        bm.faces.new((a[0], a[1], b[1], b[0]))
    return raw("ShutLine", bm, [colour])


def tail_mesh(style, x0, x1, z0, z1, sink=.022, pitch=.036, thick=.005, colour="trim", low=0.0):
    """A diamond mesh set back in an opening."""
    bm = bmesh.new()
    tall = z1 - z0
    count = math.ceil((x1 - x0 + tall) / pitch)
    for way in (1, -1):
        for i in range(count + 1):
            a = x0 - tall + i * pitch     # where this wire crosses the bottom, before trimming to the opening
            ends = [(a, 0.0), (a + tall, tall)]
            (xa, za), (xb, zb) = ends
            if xa < x0:
                za, xa = x0 - xa, x0
            if xb > x1:
                zb, xb = tall - (xb - x1), x1
            if xb - xa < .004:
                continue
            if way < 0:
                za, zb = tall - za, tall - zb
            p, q = (tail_point(style, x, z0 + z, -sink, low) for x, z in ((xa, za), (xb, zb)))
            side = Vector((-(q.z - p.z), 0, q.x - p.x)).normalized() * thick / 2
            back = Vector((0, -.012, 0))
            front = [bm.verts.new(v) for v in (p - side, p + side, q + side, q - side)]
            rear = [bm.verts.new(v.co + back) for v in front]
            bm.faces.new(front)
            bm.faces.new((front[0], front[3], rear[3], rear[0]))
            bm.faces.new((front[1], rear[1], rear[2], front[2]))
    # Each wire is its own piece, so each is turned the right way on its own.
    bm.normal_update()
    for group in islands(bm):
        face = max(group, key=lambda f: abs(f.normal.y))
        if face.normal.y < 0:
            bmesh.ops.reverse_faces(bm, faces=group)
    return raw("TailMesh", bm, [colour])


def lettering(text, x, z, high, colour, place, deep=0.0, wide=1.0, space=1.0, bold=.0):
    """Letters read from behind the car. place(x, z) gives how far back the surface is."""
    curve = bpy.data.curves.new("Letters", "FONT")
    curve.body = text
    curve.align_x, curve.align_y = "CENTER", "CENTER"
    curve.resolution_u = 3
    curve.space_character = space
    curve.offset = bold
    curve.extrude = deep / 2 / high * .72 if deep else 0
    obj = bpy.data.objects.new("Letters", curve)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(obj)
    size = high / .72       # capitals are about .72 of the font size
    middle = (min(v.co.y for v in mesh.vertices) + max(v.co.y for v in mesh.vertices)) / 2
    for v in mesh.vertices:
        u, w = v.co.x * size * wide, (v.co.y - middle) * size
        v.co = Vector((x - u, place(x - u, z + w) + v.co.z * size, z + w))
    if deep:                # nobody sees the backs of the letters
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bm.normal_update()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.y < -.9], context="FACES")
        bm.to_mesh(mesh)
        bm.free()
    mesh.materials.clear()
    mesh.materials.append(sc.colour(colour))
    mesh.polygons.foreach_set("material_index", [0] * len(mesh.polygons))
    out = bpy.data.objects.new("Letters", mesh)
    bpy.context.collection.objects.link(out)
    return out


def number_plate(style, z, text, width=.44, high=.115, sink=.012):
    """A plate with a dark holder, pressed characters and two screws."""
    y = min(style.rear_y(0, z - high / 2), style.rear_y(0, z + high / 2), style.rear_y(width / 2, z)) - sink
    face = y + .006
    out = [box("PlateFrame", (0, y - .004, z), (width + .028, .016, high + .028), "black", .005, 1), box("Plate", (0, y + .002, z), (width, .008, high), "plate", .003, 1)]
    out.append(lettering(text, 0, z - .004, high * .60, "black", lambda x, up: face + .0012, 0, .92, 1.08, .012))
    for x in (-1, 1):
        for up in (-1, 1):
            screw = sc.lathe("Screw", [(.0055, 0, 0), (.004, .003, 0)], 6, ["metal"])
            screw.data.transform(Matrix.Translation((x * width * .46, face, z + up * high * .36)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
            out.append(screw)
    return out


def tail_fin(x, y, low, high, back=.36, thick=.010, colour="carbon"):
    """An upright blade under the tail, deepest just ahead of its trailing edge."""
    side = [(y - back, high - .07), (y - back * .75, low + .02), (y - .05, low), (y - .008, low + .018), (y, low + .05), (y - .03, high)]
    bm = bmesh.new()
    left, right = ([bm.verts.new((x + s * thick / 2, a, z)) for a, z in side] for s in (1, -1))
    bm.faces.new(left)
    bm.faces.new(right)
    for i in range(len(side)):
        k = (i + 1) % len(side)
        bm.faces.new((left[i], left[k], right[k], right[i]))
    return sc.new_object("Fin", bm, [colour])


def reflector(style, x, z, wide, high, colour="red"):
    """A red reflector in a dark frame, laid along the bumper."""
    a, b = x - wide / 2, x + wide / 2
    out = [tail_ring(style, [(a, z - high / 2), (b, z - high / 2), (b, z + high / 2), (a, z + high / 2)], .005, "black", .006, 0)]
    out.append(tail_strip(style, [(z + high / 2, .002), (z, .005), (z - high / 2, .002)], wide / 2, colour, 4, centre=x))
    return out


def tips(places, y, z, r=.047, half=0.0, segments=20, colour="chrome"):
    """Exhaust tips: a rolled lip, a dark bore and a smaller pipe inside. half makes them wide ovals.
    y may be a function of x. The bore stops short of the panel behind, and black hides that."""
    out, where = [], y
    for x in places:
        y = where(x) if callable(where) else where
        def ring(size, back):
            line = []
            for i in range(segments):
                a = 2 * math.pi * (i + .5) / segments
                line.append((x + math.cos(a) * size + math.copysign(half, math.cos(a)), y + back, z + math.sin(a) * size))
            return line
        def tube(profile, name, colours, cap):
            bm = bmesh.new()
            rows = [[bm.verts.new(p) for p in ring(size, back)] for size, back, _ in profile]
            for a, b, (_, _, slot) in zip(rows, rows[1:], profile):
                for k in range(segments):
                    bm.faces.new((a[k], a[(k + 1) % segments], b[(k + 1) % segments], b[k])).material_index = slot
            if cap:
                end = bm.faces.new(rows[-1])
                end.material_index = profile[-1][2]
            # From the outside of the pipe, round the lip, then into the bore: the first band must face outwards.
            bm.normal_update()
            bm.faces.ensure_lookup_table()
            first = bm.faces[0]
            spot = first.calc_center_median()
            if first.normal.z * (spot.z - z) + first.normal.x * (spot.x - x) < 0:
                bmesh.ops.reverse_faces(bm, faces=bm.faces)
            if cap:
                end.normal_update()
                if end.normal.y < 0:
                    end.normal_flip()
            mesh = bpy.data.meshes.new(name)
            bm.to_mesh(mesh)
            bm.free()
            for c in colours:
                mesh.materials.append(sc.colour(c))
            obj = bpy.data.objects.new(name, mesh)
            bpy.context.collection.objects.link(obj)
            return obj
        out.append(tube([(r * .97, -.16, 0), (r, -.012, 0), (r * .985, -.002, 0), (r * .93, 0, 0), (r * .87, -.006, 0), (r * .84, -.014, 1), (r * .80, -.036, 1)], "Tip", [colour, "black"], True))
        inner = r * .56
        out.append(tube([(inner, -.036, 0), (inner, -.022, 0), (inner * .84, -.022, 1), (inner * .8, -.034, 1)], "Inner", ["metal", "black"], True))
    return out


ALIAS = {"headlight": "lamp", "taillight": "tail", "concrete": "white", "orange": "paint"}


def finish(objects, angle=38, paint=None):
    """Clean shading and triangles. Colours stay as separate material slots for Unity."""
    for obj in objects:
        mesh = obj.data
        names = [m.name.replace("c_", "").split(".")[0] if m else "black" for m in mesh.materials]
        names = ["paint" if n == paint else ALIAS.get(n, n) for n in names]
        # One slot per colour, however many pieces were joined.
        order = list(dict.fromkeys(names))
        lookup = [order.index(n) for n in names]
        slots = [lookup[p.material_index] if p.material_index < len(lookup) else 0 for p in mesh.polygons]
        mesh.materials.clear()      # this also resets every face, so they are set again after
        for n in order:
            mesh.materials.append(bpy.data.materials.get(n) or show_material(n))
        mesh.polygons.foreach_set("material_index", slots)
        for layer in list(mesh.uv_layers):
            mesh.uv_layers.remove(layer)
        uv = mesh.uv_layers.new(name="UVMap")
        co = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
        mesh.vertices.foreach_get("co", co)
        co = co.reshape(-1, 3) + np.array(obj.location, dtype=np.float32)
        for p in mesh.polygons:     # box mapping in metres, for flake and tread textures
            n = p.normal
            axis = max(range(3), key=lambda k: abs(n[k]))
            a, b = ((1, 2), (0, 2), (0, 1))[axis]
            for loop in p.loop_indices:
                v = co[mesh.loops[loop].vertex_index]
                uv.data[loop].uv = (v[a], v[b])
        if not mesh.has_custom_normals:
            mesh.shade_smooth()
            mesh.set_sharp_from_angle(angle=math.radians(angle))
        sc.modify(obj, "TRIANGULATE", keep_custom_normals=True)


LOOKS = {  # only for the preview pictures: colour, metallic, roughness, glow
    "paint": ((.55, .06, .01), .3, .18, 0), "glass": ((.01, .013, .016), 0, .03, 0), "lens": ((.75, .8, .85), 0, .05, 0),
    "taillens": ((.35, .005, .008), 0, .08, 0), "tail": ((1, .02, .02), 0, .2, 3), "lamp": ((1, .96, .85), 0, .1, 4),
    "indicator": ((1, .35, .02), 0, .2, .6), "chrome": ((.85, .86, .88), 1, .08, 0), "rim": ((.42, .43, .45), 1, .24, 0),
    "disc": ((.5, .5, .5), 1, .35, 0), "caliper": ((.6, .02, .02), 0, .3, 0), "rubber": ((.018, .018, .02), 0, .85, 0),
    "black": ((.008, .008, .009), 0, .6, 0), "trim": ((.022, .022, .025), 0, .45, 0), "plate": ((.8, .8, .76), 0, .4, 0),
    "metal": ((.35, .36, .38), 1, .4, 0), "carbon": ((.02, .02, .022), .2, .22, 0), "stripe": ((.8, .8, .8), .1, .2, 0),
    "white": ((.78, .78, .76), 0, .3, 0), "yellow": ((.9, .6, .02), 0, .3, 0), "red": ((.6, .02, .02), 0, .35, 0),
}


def show_material(name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    shader = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    colour, metal, rough, glow = LOOKS.get(name, ((.5, .5, .5), 0, .5, 0))
    shader.inputs["Base Color"].default_value = (*colour, 1)
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = rough
    if name == "paint":
        shader.inputs["Coat Weight"].default_value = 1
        shader.inputs["Coat Roughness"].default_value = .03
    if name == "lens":
        shader.inputs["Alpha"].default_value = .18
        mat.surface_render_method = "BLENDED"
    if name == "taillens":
        shader.inputs["Alpha"].default_value = .6
        mat.surface_render_method = "BLENDED"
    if glow:
        shader.inputs["Emission Color"].default_value = (*colour, 1)
        shader.inputs["Emission Strength"].default_value = glow
    return mat
