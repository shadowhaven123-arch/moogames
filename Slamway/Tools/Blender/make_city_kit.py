"""The modular building kit: five styles, one 24 x 24 m texture atlas each, and the pieces that use it.
  blender -b --python make_city_kit.py -- [atlas] [models] [signs] [style names]     (nothing = everything)
Every wall is described once. That description makes a detailed version, photographed straight on for the atlas
(colour, bumps, shine, lit windows), and a light version with real depth, exported for the game.
The flat walls used in the distance show the same atlas, so near and far always match.

Atlas, in metres from the bottom: 0-4.8 four street fronts of 6 m, 4.8-18.4 windows, 8 bays of 3 m by 4 floors of 3.4 m,
18.4-20.4 cornice and parapet, 20.4-22.4 plain wall, 22.4-23.2 trim, 23.2-24 painted metal.
Walls are made facing -Y, with x to the right as you look at them and z up. d is metres out from the wall."""
import math
import os
import random
import struct
import sys
import zlib

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

# ---------------------------------------------------------------- settings
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "Art", "Models", "Kit")
TEXTURES = os.path.join(ROOT, "Assets", "Art", "Textures", "Kit")
SIZE, SAMPLES = 2048, 40
TILE, BAY, FLOOR, STREET, UNIT = 24.0, 3.0, 3.4, 4.8, 6.0
Z_FLOORS, Z_CORNICE, Z_PLAIN, Z_TRIM, Z_METAL = 4.8, 18.4, 20.4, 22.4, 23.2
# How much brighter the finished walls are than their paint: dirt and shade take a lot away.
GAIN = {"Glass": 1.35, "Stone": 1.2, "Brick": 1.7, "Concrete": 1.5, "Works": 1.75, "Signs": 1.3}
STYLES = ["Glass", "Stone", "Brick", "Concrete", "Works"]
WARM, COOL, DIM = (1.0, .66, .34), (.78, .88, 1.0), (1.0, .5, .2)
# ----------------------------------------------------------------


# ================================================================ materials for the photographs
class Nodes:
    """Short names for building a shader."""
    def __init__(self, material):
        self.t = material.node_tree
        self.t.nodes.clear()

    def add(self, kind, inputs=None, **settings):
        n = self.t.nodes.new(kind)
        for k, v in settings.items():
            setattr(n, k, v)
        for k, v in (inputs or {}).items():
            self.put(n.inputs[k], v)
        return n

    def put(self, socket, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.t.links.new(v, socket)
        elif socket.type == "RGBA" and len(v) == 3:
            socket.default_value = (*v, 1)
        else:
            socket.default_value = v

    def math(self, op, a, b=0.0, clamp=False):
        n = self.add("ShaderNodeMath", {0: a, 1: b}, operation=op)
        n.use_clamp = clamp
        return n.outputs[0]

    def mul(self, a, b): return self.math("MULTIPLY", a, b)
    def plus(self, a, b): return self.math("ADD", a, b)

    def ramp(self, v, lo, hi, a=0.0, b=1.0):
        n = self.add("ShaderNodeMapRange", {0: v, 1: lo, 2: hi, 3: a, 4: b}, interpolation_type="SMOOTHSTEP")
        return n.outputs[0]

    def mix(self, f, a, b, blend="MIX"):
        n = self.add("ShaderNodeMix", data_type="RGBA", blend_type=blend)
        self.put(n.inputs[0], f)
        self.put(n.inputs[6], a)
        self.put(n.inputs[7], b)
        return n.outputs[2]

    def noise(self, scale, detail=4.0, tall=1.0, seed=0.0):
        """Noise that meets itself every 24 m across and every four floors up."""
        x, z, y = self.xyz
        a, b = self.mul(x, 2 * math.pi / TILE), self.mul(z, 2 * math.pi / (4 * FLOOR))
        r1, r2 = TILE / (2 * math.pi), 4 * FLOOR / (2 * math.pi) * tall
        vec = self.add("ShaderNodeCombineXYZ", {
            0: self.mul(self.plus(self.math("COSINE", a), 0), r1), 1: self.mul(self.math("SINE", a), r1),
            2: self.plus(self.mul(self.math("COSINE", b), r2), self.plus(y, seed))}).outputs[0]
        n = self.add("ShaderNodeTexNoise", {"Vector": vec, "W": self.mul(self.math("SINE", b), r2), "Scale": scale, "Detail": detail, "Roughness": .6}, noise_dimensions="4D")
        return n.outputs[0]


def linear(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return tuple(v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in c)


ALL = []


def material(name, colour, rough=.8, metal=0.0, vary=.35, dirt=1.0, wear=None, pattern=None, bump=.4, grain=30.0, glow=False, soot="#1b1815", ribs=None, flat=False):
    """pattern: (width, height, joint, second colour, joint colour, depth). wear: colour showing on worn edges."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    k = Nodes(m)
    pos = k.add("ShaderNodeNewGeometry")
    sep = k.add("ShaderNodeSeparateXYZ", {0: pos.outputs["Position"]})
    k.xyz = (sep.outputs[0], sep.outputs[2], sep.outputs[1])
    x, z, y = k.xyz
    big, mid, fine = k.noise(.32, 5), k.noise(2.6, 4, seed=7), k.noise(grain, 3, seed=3)
    streak = k.noise(3.2, 4, tall=.05, seed=11)
    base, height = colour if isinstance(colour, bpy.types.NodeSocket) else linear(colour), k.mul(fine, .25)
    if pattern:
        w, h, joint, second, mortar, deep = pattern
        flatpos = k.add("ShaderNodeCombineXYZ", {0: k.plus(x, y), 1: k.math("SUBTRACT", z, Z_FLOORS), 2: 0.0}).outputs[0]
        br = k.add("ShaderNodeTexBrick", {"Vector": flatpos, "Color1": base, "Color2": linear(second), "Mortar": linear(mortar),
                                         "Scale": 1.0, "Mortar Size": joint, "Mortar Smooth": .25, "Bias": 0.0, "Brick Width": w, "Row Height": h})
        base = br.outputs[0]
        height = k.plus(height, k.mul(k.math("SUBTRACT", 1.0, br.outputs[1]), deep))
    if ribs:
        axis, step, deep = ribs
        wave = k.math("SINE", k.mul(x if axis == "x" else z, 2 * math.pi / step))
        height = k.plus(height, k.mul(wave, deep))
        base = k.mix(k.ramp(wave, -1, -.3, .45, 0), base, (0, 0, 0))
    base = k.mix(1.0, base, k.add("ShaderNodeCombineColor", {i: k.ramp(k.plus(k.mul(big, .55), k.mul(mid, .45)), .3, .7, 1 - vary, 1 + vary * .55) for i in range(3)}).outputs[0], "MULTIPLY")
    soft = k.add("ShaderNodeBevel", {"Radius": .014}, samples=4)
    ao = k.add("ShaderNodeAmbientOcclusion", {"Distance": .8}, samples=6).outputs["AO"]
    above = k.add("ShaderNodeAmbientOcclusion", {"Distance": 1.7, "Normal": (0, -.45, .89)}, samples=6).outputs["AO"]
    grime = 0.0
    if dirt:
        crease = k.ramp(ao, .35, .95, .75, 0)
        run = k.mul(k.ramp(above, .25, .85, 1, 0), k.ramp(streak, .42, .66))
        foot = k.mul(k.ramp(z, 0, 1.5, 1, 0), k.ramp(mid, .25, .6, .35, .9))
        patch = k.mul(k.ramp(big, .52, .75), k.ramp(mid, .4, .65, .1, .4))
        grime = k.math("MINIMUM", k.mul(k.plus(k.plus(crease, k.mul(run, .75)), k.plus(foot, patch)), dirt), .85)
        base = k.mix(grime, base, linear(soot))
    shine = 1 - rough
    metalness = metal
    if wear:
        edge = k.add("ShaderNodeVectorMath", {0: k.add("ShaderNodeBevel", {"Radius": .035}, samples=4).outputs[0], 1: pos.outputs["True Normal"]}, operation="DOT_PRODUCT").outputs["Value"]
        chip = k.mul(k.ramp(edge, .8, .985, 1, 0), k.ramp(k.plus(k.mul(mid, .6), k.mul(fine, .4)), .42, .58))
        base = k.mix(chip, base, linear(wear))
    shine = k.mul(k.ramp(mid, .3, .7, shine * .85, shine * 1.1), k.math("SUBTRACT", 1.0, k.mul(grime, .6)))
    if flat:
        normal = soft.outputs[0]
    else:
        normal = k.add("ShaderNodeBump", {"Height": height, "Strength": min(1, bump), "Distance": .012, "Normal": soft.outputs[0]}).outputs[0]
    v = k.add("ShaderNodeSeparateXYZ", {0: normal})
    half = lambda s, sign=1: k.plus(k.mul(s, .5 * sign), .5)
    # The colour keeps some of the shade in its creases, so flat distant walls still look deep.
    shade = k.ramp(ao, .1, .9, .5, 1)
    colour_out = k.mix(1.0, base, k.add("ShaderNodeCombineColor", {i: shade for i in range(3)}).outputs[0], "MULTIPLY")
    lit = k.add("ShaderNodeAttribute", attribute_name="lit").outputs[0]
    outs = {
        "C": colour_out,
        "N": k.add("ShaderNodeCombineColor", {0: half(v.outputs[0]), 1: half(v.outputs[2]), 2: half(v.outputs[1], -1)}).outputs[0],
        "M": k.add("ShaderNodeCombineColor", {0: metalness, 1: k.ramp(ao, .05, .95, .15, 1), 2: shine}).outputs[0],
        "D": k.add("ShaderNodeCombineColor", {i: k.plus(k.mul(y, -.25), .5) for i in range(3)}).outputs[0],
        "E": k.mix(1.0, lit, k.add("ShaderNodeCombineColor", {i: k.ramp(mid, .3, .7, .82, 1.0) for i in range(3)}).outputs[0], "MULTIPLY") if glow else (0, 0, 0),
    }
    emit = k.add("ShaderNodeEmission")
    out = k.add("ShaderNodeOutputMaterial")
    k.t.links.new(emit.outputs[0], out.inputs[0])

    def show(which):
        for link in list(emit.inputs[0].links):
            k.t.links.remove(link)
        k.put(emit.inputs[0], outs[which])
    ALL.append(show)
    return m


# ================================================================ geometry, detailed and light at once
class Wall:
    """Boxes and holed panels. Each goes to the photograph, the game model, or both."""
    def __init__(self):
        self.hi = {}       # material -> list of (corners, lit colours per corner)
        self.lo = []       # quads: positions, uvs, normals
        self.ox = self.oz = 0.0
        self.photo = self.model = True

    # ---- basic faces
    def _hi(self, mat, pts, lit=None):
        self.hi.setdefault(mat, []).append(([(p[0] + self.ox, -p[1], p[2] + self.oz) for p in pts], lit or [(0, 0, 0)] * 4))

    def _lo(self, pts, uvs, normals):
        self.lo.append((pts, uvs, normals))

    def quad(self, mat, pts, lit=None, hi=True, lo=True, uvs=None, n=None):
        """Corners anticlockwise as seen from the front, as (x, d, z)."""
        if hi and self.photo:
            self._hi(mat, pts, lit)
        if lo and self.model:
            a, b, c = [np.array(p, float) for p in pts[:3]]
            m = np.cross(b - a, c - a) * (1, -1, 1) if False else np.cross((b - a)[[0, 2, 1]] * (1, 1, 1), (c - a)[[0, 2, 1]])
            # x right, z up, d towards the viewer is right-handed in the order x, z, d
            m = m / (np.linalg.norm(m) + 1e-9)
            normal = (m[0], m[2], m[1])
            self._lo(pts, uvs or [(p[0], p[2]) for p in pts], n or [normal] * 4)

    def box(self, mat, x0, x1, z0, z1, d0, d1, lo=True, hi=True, bev=0.0, skip="", lit=None):
        """d0 is the back, d1 the front. Sides of the light version borrow the strip of picture next to them.
        skip leaves out faces of the light version: t b l r f."""
        if hi and self.photo:
            f = [(x0, d1, z0), (x1, d1, z0), (x1, d1, z1), (x0, d1, z1)]
            k = [(x0, d0, z0), (x1, d0, z0), (x1, d0, z1), (x0, d0, z1)]
            self._hi(mat, f, lit)
            for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)):
                self._hi(mat, [k[a], k[b], f[b], f[a]])
        if not (lo and self.model):
            return
        deep = d1 - d0
        b = min(bev, (x1 - x0) / 3, (z1 - z0) / 3, deep / 2)
        fx0, fx1 = x0 + ("l" not in skip) * b, x1 - ("r" not in skip) * b
        fz0, fz1 = z0 + ("b" not in skip) * b, z1 - ("t" not in skip) * b
        F, L, R, T, B = (0, 1, 0), (-1, 0, 0), (1, 0, 0), (0, 0, 1), (0, 0, -1)
        if "f" not in skip:
            self._lo([(fx0, d1, fz0), (fx1, d1, fz0), (fx1, d1, fz1), (fx0, d1, fz1)], [(fx0, fz0), (fx1, fz0), (fx1, fz1), (fx0, fz1)], [F] * 4)
        s = d1 - b
        wide, high = min(deep, x1 - x0), min(deep, z1 - z0)
        if "l" not in skip:
            self._lo([(x0, d0, z0), (x0, s, z0), (x0, s, z1), (x0, d0, z1)], [(x0 + wide, z0), (x0, z0), (x0, z1), (x0 + wide, z1)], [L] * 4)
            if b: self._lo([(x0, s, z0), (fx0, d1, fz0), (fx0, d1, fz1), (x0, s, z1)], [(x0, z0), (fx0, fz0), (fx0, fz1), (x0, z1)], [L, F, F, L])
        if "r" not in skip:
            self._lo([(x1, s, z0), (x1, d0, z0), (x1, d0, z1), (x1, s, z1)], [(x1, z0), (x1 - wide, z0), (x1 - wide, z1), (x1, z1)], [R] * 4)
            if b: self._lo([(fx1, d1, fz0), (x1, s, z0), (x1, s, z1), (fx1, d1, fz1)], [(fx1, fz0), (x1, z0), (x1, z1), (fx1, fz1)], [F, R, R, F])
        if "t" not in skip:
            self._lo([(x0, s, z1), (x1, s, z1), (x1, d0, z1), (x0, d0, z1)], [(x0, z1), (x1, z1), (x1, z1 - high), (x0, z1 - high)], [T] * 4)
            if b: self._lo([(fx0, d1, fz1), (fx1, d1, fz1), (x1, s, z1), (x0, s, z1)], [(fx0, fz1), (fx1, fz1), (x1, z1), (x0, z1)], [F, F, T, T])
        if "b" not in skip:
            self._lo([(x0, d0, z0), (x1, d0, z0), (x1, s, z0), (x0, s, z0)], [(x0, z0 + high), (x1, z0 + high), (x1, z0), (x0, z0)], [B] * 4)
            if b: self._lo([(x0, s, z0), (x1, s, z0), (fx1, d1, fz0), (fx0, d1, fz0)], [(x0, z0), (x1, z0), (fx1, fz0), (fx0, fz0)], [B, B, F, F])

    def holed(self, mat, x0, x1, z0, z1, hole, d=0.0, reveal=.25, lip=.03, splay=0.0, side=None):
        """A panel with a hole, and the sides of the hole going back by reveal, narrowing by splay."""
        a, b, e, f = hole
        side = side or mat
        def face(p, q, r, s, l):
            if q - p > 1e-4 and s - r > 1e-4:
                self.quad(mat, [(p, d, r), (q, d, r), (q, d, s), (p, d, s)], hi=not l, lo=l)
        for lo_, c in ((False, 0.0), (True, lip)):
            face(x0, a - c, z0, z1, lo_); face(b + c, x1, z0, z1, lo_)
            face(a - c, b + c, z0, e - c if e > z0 else e, lo_); face(a - c, b + c, f + c, z1, lo_)
        h = d - reveal
        F = (0, 1, 0)
        i0, i1, j0, j1 = a + splay, b - splay, e + (splay if e > z0 else 0), f - splay
        # Each side: outer lip, inner edge, and the normal it faces.
        for (p, q, P, Q, n, away) in (
                ((a, f), (a, e), (i0, j1), (i0, j0), (1, 0, 0), (-1, 0)), ((b, e), (b, f), (i1, j0), (i1, j1), (-1, 0, 0), (1, 0)),
                ((b, f), (a, f), (i1, j1), (i0, j1), (0, 0, -1), (0, 1)), ((a, e), (b, e), (i0, j0), (i1, j0), (0, 0, 1), (0, -1))):
            if away == (0, -1) and e <= z0:
                continue
            if self.photo:
                self._hi(side, [(p[0], d, p[1]), (q[0], d, q[1]), (Q[0], h, Q[1]), (P[0], h, P[1])])
            if not self.model:
                continue
            n2 = np.array(n, float) + np.array(F) * (splay / max(reveal, .01)); n2 = tuple(n2 / np.linalg.norm(n2))
            back = d - lip
            stretch = 0 if splay else min(reveal, .45)
            u = lambda c, k: (c[0] + away[0] * k, c[1] + away[1] * k)
            inner = lambda c, C: C if splay else u(c, stretch)
            self._lo([(p[0], back, p[1]), (q[0], back, q[1]), (Q[0], h, Q[1]), (P[0], h, P[1])], [p, q, inner(q, Q), inner(p, P)], [n2] * 4)
            if lip:
                grow = lambda c: (c[0] + (lip if c[0] == b else -lip), c[1] + (lip if c[1] == f else -lip if e > z0 else 0))
                g, k = grow(p), grow(q)
                self._lo([(g[0], d, g[1]), (k[0], d, k[1]), (q[0], back, q[1]), (p[0], back, p[1])], [g, k, q, p], [F, F, n2, n2])

    def pane(self, mat, x0, x1, z0, z1, d, top=(0, 0, 0), low=(0, 0, 0), lo=False):
        self.quad(mat, [(x0, d, z0), (x1, d, z0), (x1, d, z1), (x0, d, z1)], [low, low, top, top], lo=lo)

    def back(self, x0, x1, z0, z1, d):
        """The light version of whatever is behind a hole: one flat picture."""
        self.quad(None, [(x0, d, z0), (x1, d, z0), (x1, d, z1), (x0, d, z1)], hi=False)

    # ---- finishing
    def photo_objects(self, mats, collection):
        for name, faces in self.hi.items():
            mesh = bpy.data.meshes.new(name)
            mesh.from_pydata([p for f, _ in faces for p in f], [], [tuple(range(i * 4, i * 4 + 4)) for i in range(len(faces))])
            attr = mesh.color_attributes.new("lit", "FLOAT_COLOR", "POINT")
            attr.data.foreach_set("color", [v for _, l in faces for c in l for v in (*c, 1)])
            mesh.materials.append(mats[name])
            ob = bpy.data.objects.new(name, mesh)
            collection.objects.link(ob)

    def mesh(self, name, u0=0.0, v0=0.0):
        """The game model. UVs become shares of the atlas, offset by where the piece was photographed."""
        mesh = bpy.data.meshes.new(name)
        verts, uvs, normals, faces = [], [], [], []
        for pts, uv, n in self.lo:
            i = len(verts)
            verts += [(p[0], -p[1], p[2]) for p in pts]
            uvs += [((a + u0) / TILE, (b + v0) / TILE) for a, b in uv]
            normals += [(q[0], -q[1], q[2]) for q in n]
            a, b, c = [np.array(verts[i + j]) for j in range(3)]
            facing = np.dot(np.cross(b - a, c - a), np.array(normals[i]) + normals[i + 1] + normals[i + 2] + normals[i + 3])
            faces.append(tuple(range(i, i + 4)) if facing > 0 else tuple(range(i + 3, i - 1, -1)))
        mesh.from_pydata(verts, [], faces)
        layer = mesh.uv_layers.new(name="UVMap")
        for loop in mesh.loops:
            layer.data[loop.index].uv = uvs[loop.vertex_index]
        for p in mesh.polygons:
            p.use_smooth = True
        mesh.normals_split_custom_set([normals[l.vertex_index] for l in mesh.loops])
        ob = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(ob)
        return ob


# ================================================================ windows
def window(w, rng, x0, x1, z0, z1, d, cols=1, rows=2, chance=.34, office=False, frame=.055, blinds=.6, bars=.035):
    """Frame, glass, and somebody's blinds or curtains behind it. Photograph only."""
    on = rng.random() < chance
    colour = COOL if office and rng.random() < .55 else WARM if rng.random() < .8 else DIM
    power = rng.uniform(.28, .8) if on else 0
    top, low = tuple(c * power for c in colour), tuple(c * power * .42 for c in colour)
    w.pane("glass", x0, x1, z0, z1, d, top, low)
    for a, b, e, f in ((x0, x0 + frame, z0, z1), (x1 - frame, x1, z0, z1), (x0, x1, z0, z0 + frame * 1.3), (x0, x1, z1 - frame, z1)):
        w.box("frame", a, b, e, f, d - .02, d + .06, lo=False)
    for c in range(1, cols):
        x = x0 + (x1 - x0) * c / cols
        w.box("frame", x - bars / 2, x + bars / 2, z0, z1, d - .02, d + .04, lo=False)
    for r in range(1, rows):
        z = z0 + (z1 - z0) * r / rows
        w.box("frame", x0, x1, z - bars / 2, z + bars / 2, d - .02, d + .05, lo=False)
    kind = rng.random()
    if kind < blinds:
        drop = rng.choice([.18, .3, .5, .5, .75, 1.0]) * (z1 - z0 - frame * 2)
        glowing = tuple(c * power * .5 for c in colour)
        w.pane("blind", x0 + frame, x1 - frame, z1 - frame - drop, z1 - frame, d + .004, glowing, glowing)
    elif kind < blinds + .22 and not office:
        part = (x1 - x0) * rng.uniform(.16, .3)
        glowing = tuple(c * power * .4 for c in (1, .5, .3))
        for a in (x0 + frame, x1 - frame - part):
            w.pane("curtain", a, a + part, z0 + frame, z1 - frame, d + .004, glowing, glowing)
    if on:
        # A ceiling light, and shapes of furniture in front of the far wall.
        a = rng.uniform(x0 + .1, max(x0 + .11, x1 - .8))
        w.pane("glass", a, min(x1 - .08, a + .7), z1 - .3, z1 - .2, d + .001, *[tuple(min(1, c * 1.6 * power) for c in colour)] * 2)
        for _ in range(rng.randint(1, 3)):
            a = rng.uniform(x0 + .1, x1 - .35)
            w.pane("dark", a, a + rng.uniform(.12, .5), z0 + frame, z0 + frame + (z1 - z0) * rng.uniform(.1, .34), d + .002)


def shopglass(w, rng, x0, x1, z0, z1, d, cols=3, lit=True, transom=None):
    power = rng.uniform(.3, .5) if lit else 0
    w.pane("glass", x0, x1, z0, z1, d, tuple(c * power for c in WARM), tuple(c * power * .3 for c in WARM))
    for _ in range(3):      # back walls and shelving, dimmer than the lights
        a, f = rng.uniform(x0, x1 - 1.2), rng.uniform(.25, .6)
        w.pane("dark", a, a + rng.uniform(.5, 1.2), z0 + .05, z0 + rng.uniform(1.3, 2.3), d + .001, tuple(c * power * f for c in WARM), tuple(c * power * f * .5 for c in WARM))
    for c in range(cols + 1):
        x = x0 + (x1 - x0) * c / cols
        w.box("frame", max(x0, x - .04), min(x1, x + .04), z0, z1, d - .02, d + .07, lo=False)
    for z in [z0 + .04, z1 - .04] + ([transom] if transom else []):
        w.box("frame", x0, x1, z - .04, z + .04, d - .02, d + .07, lo=False)
    # Shapes of shelves and goods against the light.
    for _ in range(int((x1 - x0) * 2.2)):
        a, wide = rng.uniform(x0 + .05, x1 - .6), rng.uniform(.15, .55)
        w.pane("dark", a, a + wide, z0 + .08, z0 + .08 + rng.uniform(.2, 1.1), d + .003, tuple(c * power * .10 for c in WARM), tuple(c * power * .05 for c in WARM))
    if rng.random() < .8:
        a = rng.uniform(x0 + .1, x1 - .9)
        w.pane("paper", a, a + .55, z0 + .9, z0 + 1.65, d + .008)


def door(w, x0, x1, z0, z1, d, mat="door", panels=2, glazed=False, light=0.0):
    w.box("frame", x0 - .07, x0, z0, z1 + .07, d - .02, d + .08, lo=False)
    w.box("frame", x1, x1 + .07, z0, z1 + .07, d - .02, d + .08, lo=False)
    w.box("frame", x0, x1, z1, z1 + .07, d - .02, d + .08, lo=False)
    w.box(mat, x0, x1, z0, z1, d - .05, d, lo=False)
    n = 2 if x1 - x0 > 1.3 else 1
    for i in range(n):
        a, b = x0 + (x1 - x0) * i / n + .1, x0 + (x1 - x0) * (i + 1) / n - .1
        for p in range(panels):
            e, f = z0 + .15 + (z1 - z0 - .2) * p / panels, z0 + (z1 - z0 - .1) * (p + 1) / panels
            if glazed and p:
                w.pane("glass", a, b, e, f, d + .012, tuple(c * light for c in WARM), tuple(c * light * .6 for c in WARM))
            else:
                w.box(mat, a, b, e, f, d, d + .025, lo=False)
        w.box("steel", b - .02, b + .03, z0 + .95, z0 + 1.2, d, d + .07, lo=False)


def shutter(w, x0, x1, z0, z1, d):
    w.box("shutter", x0, x1, z0, z1, d - .05, d, lo=False)
    for x in (x0, x1 - .08):
        w.box("steel", x, x + .08, z0, z1, d, d + .06, lo=False)
    w.box("steel", x0, x1, z0, z0 + .1, d, d + .05, lo=False)


def louvre(w, x0, x1, z0, z1, d):
    w.box("dark", x0, x1, z0, z1, d - .05, d, lo=False)
    n = int((z1 - z0) / .11)
    for i in range(n):
        z = z0 + (z1 - z0) * (i + .3) / n
        w.box("steel", x0, x1, z, z + .035, d, d + .07, lo=False)
    for a, b, e, f in ((x0 - .05, x0, z0, z1), (x1, x1 + .05, z0, z1), (x0 - .05, x1 + .05, z1, z1 + .05), (x0 - .05, x1 + .05, z0 - .05, z0)):
        w.box("steel", a, b, e, f, d, d + .09, lo=False)


# ================================================================ the five styles
def mats_for(style):
    ALL.clear()
    m = {}
    def put(slot, *a, **k): m[slot] = material(slot, *a, **k)
    frame = {"Glass": "#1b1e20", "Stone": "#2a2723", "Brick": "#8d887b", "Concrete": "#33322f", "Works": "#2d3a35"}[style]
    put("frame", frame, rough=.5, wear="#6d6a63", dirt=.7, vary=.2, bump=.1)
    put("glass", {"Glass": "#141c20"}.get(style, "#101416"), rough=.07, dirt=.2, vary=.25, bump=.012, glow=True, soot="#3a362e")
    put("blind", "#8f8a7c", rough=.6, dirt=.5, ribs=("z", .055, .35), glow=True, vary=.15)
    put("curtain", "#6b5a4c", rough=.9, dirt=.5, ribs=("x", .13, .5), glow=True)
    put("dark", "#0b0c0d", rough=.12, dirt=.1, bump=.01, glow=True)
    put("steel", "#55585a", rough=.55, metal=.6, wear="#7a5234", dirt=.9)
    put("metal", "#4a4f51", rough=.6, metal=.35, wear="#80573a", dirt=1.0, vary=.45, soot="#2a1c12")
    put("shutter", {"Works": "#5d6a66", "Stone": "#6c6a64", "Glass": "#4c5052"}.get(style, "#7b776e"), rough=.6, metal=.2, ribs=("z", .11, 1.0), dirt=1.1, vary=.35, wear="#7b4f2f", bump=.8)
    put("door", {"Glass": "#25292b", "Stone": "#2b2019", "Brick": "#30463e", "Concrete": "#4c5559", "Works": "#5b2a1f"}[style], rough=.55, dirt=.9, wear="#8d8475")
    put("paper", "#a49c88", rough=.9, dirt=.8, vary=.5)
    put("fascia", {"Glass": "#23282b", "Stone": "#1f2b29", "Brick": "#4a2019", "Concrete": "#3a3f40", "Works": "#39423f"}[style], rough=.6, dirt=1.0, wear="#8a8474", vary=.35)
    if style == "Glass":
        put("wall", "#3c4347", rough=.38, metal=.55, dirt=.8, vary=.2, bump=.12, pattern=(3.0, 3.4, .012, "#434a4d", "#0d0e0f", .8))
        put("trim", "#8d8981", rough=.42, dirt=.9, vary=.25, pattern=(1.5, .8, .008, "#7e7a72", "#26231f", 1.0), wear="#b0aca2", bump=.35)
    if style == "Stone":
        put("wall", "#a79c86", rough=.85, dirt=1.15, vary=.28, pattern=(1.0, 3.4 / 6, .009, "#978c77", "#4b443a", 1.4), bump=.6)
        put("trim", "#a99f8a", rough=.8, dirt=1.2, vary=.25, wear="#cbc2ae", bump=.35)
    if style == "Brick":
        put("wall", "#66352a", rough=.9, dirt=1.25, vary=.5, pattern=(.25, .085, .011, "#482820", "#5f574d", 1.6), bump=.9, grain=60)
        put("trim", "#877e6d", rough=.85, dirt=1.4, vary=.3, wear="#b8b09d", bump=.4)
    if style == "Concrete":
        put("wall", "#857f75", rough=.9, dirt=1.35, vary=.3, pattern=(3.0, 1.7, .012, "#7d776d", "#3d3933", 1.4), bump=.8, grain=18)
        put("trim", "#8f897e", rough=.88, dirt=1.4, vary=.3, wear="#a59f93", bump=.7, grain=18)
    if style == "Works":
        put("wall", "#5e3a2c", rough=.92, dirt=1.3, vary=.5, pattern=(.25, .085, .012, "#472b22", "#5a5248", 1.7), bump=1.0, grain=60)
        put("trim", "#77705f", rough=.88, dirt=1.4, vary=.35, wear="#94907f", bump=.6)
    return m


def bay(w, style, rng):
    """One bay by one floor, 3 x 3.4 m. The light version is the same for every bay: only the picture changes."""
    if style == "Glass":
        window(w, rng, .06, 1.5, .85, 3.3, -.05, 1, 1, .27, True, .03, .5)
        window(w, rng, 1.5, 2.94, .85, 3.3, -.05, 1, 1, .27, True, .03, .5)
        w.quad("wall", [(0, 0, 0), (3, 0, 0), (3, 0, .85), (0, 0, .85)])
        w.back(0, 3, .85, 3.4, -.05)
        w.box("frame", 0, 3, 3.3, 3.4, -.05, .02, lo=False)
        w.box("frame", 0, 3, .8, .9, -.05, .07, bev=.0, skip="lrb")
        for x in (0, 1.5):
            w.box("frame", x - .05 if x else 0, x + .05, 0, 3.4, -.05, .16 if x == 0 else .1, skip="tb")
        w.box("frame", 2.95, 3.0, 0, 3.4, -.05, .16, lo=False)
    if style == "Stone":
        hole = (.85, 2.15, .75, 2.95)
        w.holed("wall", 0, 3, 0, 3.4, hole, 0, .3)
        window(w, rng, *hole, -.3, 2, 2, .32, rng.random() < .5)
        w.back(*hole, -.3)
        w.box("trim", .62, 2.38, .57, .75, 0, .16, bev=.03)
        w.box("trim", .66, .85, .75, 2.95, 0, .07, skip="tb"); w.box("trim", 2.15, 2.34, .75, 2.95, 0, .07, skip="tb")
        w.box("trim", .6, 2.4, 2.95, 3.2, 0, .13, bev=.03)
        w.box("trim", 1.38, 1.62, 2.9, 3.3, 0, .17, lo=False)
        w.box("wall", 0, .32, 0, 3.4, 0, .12, skip="ltb"); w.box("wall", 2.68, 3.0, 0, 3.4, 0, .12, skip="rtb")
        w.box("trim", .8, 2.2, .12, .45, 0, .035, lo=False)
    if style == "Brick":
        hole = (.95, 2.05, .8, 2.75)
        w.holed("wall", 0, 3, 0, 3.4, hole, 0, .2)
        window(w, rng, *hole, -.2, 1 if rng.random() < .6 else 2, 2, .36)
        w.back(*hole, -.2)
        w.box("trim", .8, 2.2, .66, .8, 0, .13, bev=.025)
        w.box("trim", .78, 2.22, 2.75, 3.02, 0, .06, bev=.02)
        w.box("wall", 0, 3, 3.18, 3.265, 0, .035, lo=False)
        r = rng.random()
        if r < .16:   # an air conditioner propped in the window
            w.box("steel", 1.2, 1.8, .84, 1.24, -.2, .2, lo=False)
            louvre(w, 1.25, 1.75, .9, 1.18, .2)
        if .16 < r < .24:
            w.box("shutter", .98, 2.02, .82, 2.73, -.18, -.14, lo=False)
    if style == "Concrete":
        hole = (.3, 2.7, .95, 3.0)
        w.holed("wall", 0, 3, 0, 3.4, hole, .0, .5, .03, .22)
        window(w, rng, .52, 2.48, 1.17, 2.78, -.5, 2, 1, .34, True, .05, .65)
        w.back(.52, 2.48, 1.17, 2.78, -.5)
        w.box("trim", 0, 3, 0, .22, 0, .14, bev=.03, skip="lr")
        for x in (.5, 1.5, 2.5):
            w.box("dark", x - .02, x + .02, .55, .59, -.02, .002, lo=False)
    if style == "Works":
        hole = (.42, 2.58, .7, 2.95)
        w.holed("wall", 0, 3, 0, 3.4, hole, 0, .28)
        r = rng.random()
        if r < .14:      # bricked up long ago
            w.box("wall", *hole, -.3, -.12, lo=False)
        else:
            window(w, rng, *hole, -.28, 6, 5, .2, False, .05, 0, .03)
            for _ in range(rng.randint(0, 5)):  # broken and painted-over panes
                c, l = rng.randrange(6), rng.randrange(5)
                a, e = .42 + 2.16 * c / 6, .7 + 2.25 * l / 5
                w.pane("dark" if rng.random() < .6 else "paper", a + .03, a + .33, e + .03, e + .42, -.274)
        w.back(*hole, -.28)
        w.box("trim", .3, 2.7, .55, .7, 0, .12, bev=.025)
        for i in range(9):   # a flat arch of bricks on end
            w.box("wall", .3 + i * .267, .3 + (i + .93) * .267, 2.95, 3.22, 0, .03, lo=False)
        w.box("wall", 0, .24, 0, 3.4, 0, .16, skip="ltb"); w.box("wall", 2.76, 3.0, 0, 3.4, 0, .16, skip="rtb")


def unit(w, style, n, rng):
    """One 6 m street front, 4.8 m tall. 0 shop or lobby, 1 shuttered or second shop, 2 entrance, 3 plain wall with a way in."""
    wall = "trim" if style in ("Glass", "Stone") else "wall"
    pier = {"Glass": .4, "Stone": .6, "Brick": .45, "Concrete": .5, "Works": .55}[style]
    a, b, top = pier, 6 - pier, 3.55
    out = {"Glass": .1, "Stone": .18, "Brick": .1, "Concrete": .22, "Works": .16}[style]
    shopping = n < 2 and style in ("Stone", "Brick", "Concrete")
    if n == 3 and style != "Glass":
        hole = (3.6, 4.9, 0, 2.5)
        w.holed(wall, 0, 6, 0, 4.4, hole, 0, .3)
        w.pane("frame", 3.6, 4.9, 0, 2.5, -.34)
        door(w, 3.67, 4.83, 0, 2.4, -.28, panels=2)
        w.back(*hole, -.28)
        if style == "Works":
            for x in (.7, 2.1):
                w.box("trim", x - .1, x + 1.2, 1.25, 1.4, 0, .1, bev=.02)
                w.pane("glass", x, x + 1.1, 1.4, 2.9, .01, (.12, .06, .02), (.03, .015, .005))
                for i in range(8):
                    w.box("steel", x + i * .15, x + .03 + i * .15, 1.4, 2.9, .03, .07, lo=False)
        else:
            louvre(w, .8, 2.6, 2.1, 3.3, .02)
            w.pane("paper", 1.1, 1.65, 1.0, 1.75, .012); w.pane("paper", 1.7, 2.25, .95, 1.7, .012)
        w.box("steel", 5.35, 5.47, 0, 4.4, 0, .12, skip="tb")
        w.box("steel", 2.9, 3.25, 1.2, 1.75, 0, .14, bev=.02)
        w.box("steel", 4.0, 4.5, 2.75, 2.87, 0, .22, bev=.0)
    else:
        hole = (a, b, 0, top) if n != 2 else (1.7, 4.3, 0, 3.4)
        if style == "Works" and n == 1: hole = (.9, 5.1, 0, 3.5)
        deep = .35 if n != 2 else .75
        w.holed(wall, 0, 6, 0, 4.4, hole, 0, deep, .03)
        x0, x1, _, z1 = hole
        d = -deep
        w.pane("frame" if style != "Works" else "door", x0, x1, 0, z1, d - .06 if not (style == "Concrete" and n == 1) else -3.1)
        if n == 2:
            door(w, 2.0, 4.0, .16, 2.6, d, glazed=True, light=.35)
            w.box("trim", x0, x1, 0, .16, d, .12, bev=.03)
            w.box("frame", x0, x1, 2.68, 2.76, d, d + .1, lo=False)
            w.pane("glass", x0 + .05, x1 - .05, 2.76, z1, d, tuple(c * .6 for c in WARM), tuple(c * .5 for c in WARM))
            w.box("trim", x0 - .3, x0, 0, 3.4, 0, .16, bev=.03, skip="b"); w.box("trim", x1, x1 + .3, 0, 3.4, 0, .16, bev=.03, skip="b")
            w.box("trim", x0 - .45, x1 + .45, 3.4, 3.85, 0, .34, bev=.04)
            for x in (.75, 5.25):
                if style in ("Works", "Concrete"):
                    w.box("steel", x - .15, x + .15, 2.2, 2.5, 0, .16, bev=.02)
                else:
                    w.holed("trim", x - .45, x + .45, .9, 3.0, (x - .3, x + .3, 1.1, 2.8), .05, .2)
                    window(w, rng, x - .3, x + .3, 1.1, 2.8, -.1, 1, 2, .8)
                    w.back(x - .3, x + .3, 1.1, 2.8, -.14)
            w.back(x0, x1, .16, z1, d)
        elif style == "Works":
            if n == 0:
                shutter(w, x0, x1, .0, z1, d)
                w.box("steel", x0 - .12, x0, 0, 1.1, -.1, .12, bev=.03, skip="b"); w.box("steel", x1, x1 + .12, 0, 1.1, -.1, .12, bev=.03, skip="b")
            else:
                for i in range(2):
                    p, q = x0 + 2.1 * i, x0 + 2.1 * (i + 1)
                    w.box("door", p + .02, q - .02, 0, z1, d - .05, d, lo=False)
                    for j in range(8):
                        w.box("door", p + .05 + j * .255, p + .28 + j * .255, .1, z1 - .1, d, d + .02, lo=False)
                    for z in (.3, 1.7, 3.1):
                        w.box("steel", p + .04, q - .04, z, z + .14, d, d + .05, lo=False)
            w.back(x0, x1, 0, z1, d)
            w.box("trim", x0 - .2, x1 + .2, z1, z1 + .3, 0, .1, bev=.03)
        elif style == "Concrete" and n == 1:      # car park
            w.pane("dark", x0, x1, 0, z1, -3.0, (.20, .19, .15), (.05, .045, .035))
            for x in (1.7, 3.4, 4.7): w.box("wall", x, x + .35, 0, z1, -2.4, -2.0, lo=False)
            for z in (.35, .75): w.box("steel", 3.1, x1, z, z + .16, d, d + .06, lo=False)
            w.box("trim", 2.9, 3.1, 0, 1.0, d, d + .2, lo=False)
            w.box("fascia", x0, x1, z1 - .35, z1, d, d + .06, lo=False)
            w.back(x0, x1, 0, z1, d)
        elif n == 1 and style != "Glass":
            shutter(w, x0 + (1.5 if style == "Brick" else 0), x1, 0, 3.1, d)
            if style == "Brick": door(w, x0 + .2, x0 + 1.2, 0, 2.5, d, glazed=True)
            w.box("steel", x0, x1, 3.1, z1, d, d + .25, lo=False)
            w.back(x0, x1, 0, z1, d)
        else:
            low = .12 if style == "Glass" else .55
            w.box("trim" if style == "Glass" else "fascia", x0, x1, 0, low, d - .02, d + .08, lo=False)
            way = x0 + (.2 if n == 0 else 1.9)
            shopglass(w, rng, x0 if n else way + 1.2, x1, low, z1, d, 4 if style == "Glass" else 3, not (style == "Glass" and n == 3), 2.75)
            if style != "Glass" or n == 0:
                w.box("frame", x0, way + 1.2, 0, z1, d - .05, d - .01, lo=False)
                door(w, way, way + 1.0, 0, 2.5, d + .01, glazed=True, light=.6)
                w.pane("glass", way, way + 1.0, 2.6, z1 - .05, d + .01, tuple(c * .7 for c in WARM), tuple(c * .6 for c in WARM))
            w.back(x0, x1, 0, z1, d)
        if style == "Stone":
            for x in (0, b): w.box("trim", x, x + pier, 0, top + .1, 0, out, bev=.03, skip="b" + ("l" if x == 0 else "r"))
        elif style in ("Glass", "Concrete") and n != 2:
            for x in (0, b): w.box("trim", x, x + pier, 0, 4.4, 0, out, bev=.03, skip="bt" + ("l" if x == 0 else "r"))
        if shopping:
            w.box("fascia", a - .1, b + .1, 3.5, 4.28, 0, .2, bev=.02)
            w.box("trim", a - .1, b + .1, 4.28, 4.36, 0, .28, lo=False)
    if style == "Glass" and n == 3:
        pass
    w.box("trim", 0, 6, 4.4, 4.8, 0, out + .14, bev=.05, skip="lr")
    w.box("trim", 0, 6, 0, .3, 0, .06, lo=False) if n == 3 else None


# Outline of the top of the wall as (metres out, metres up), from the wall to the back of the parapet.
CORNICE = {
    "Glass": [(0, 0), (.1, .05), (.1, 1.1), (.22, 1.15), (.22, 1.3), (-.25, 1.3), (-.25, 0)],
    "Stone": [(0, 0), (.12, .06), (.12, .32), (.3, .5), (.62, .72), (.72, .8), (.72, 1.02), (.1, 1.14), (.1, 1.9), (.16, 1.92), (.16, 2.0), (-.3, 2.0), (-.3, 0)],
    "Brick": [(0, 0), (.1, .04), (.1, .2), (.22, .42), (.48, .66), (.55, .74), (.55, .92), (.06, 1.0), (.06, 1.52), (.13, 1.55), (.13, 1.68), (-.3, 1.68), (-.3, 0)],
    "Concrete": [(0, 0), (.32, .12), (.32, 1.42), (.24, 1.5), (-.3, 1.5), (-.3, 0)],
    "Works": [(0, 0), (.1, .05), (.1, .32), (.2, .42), (.2, .6), (0, .7), (0, 1.3), (.09, 1.33), (.09, 1.45), (-.3, 1.45), (-.3, 0)],
}


def cornice(w, style, photo):
    """photo: a 24 m run with its brackets and joints. Otherwise one 3 m piece, which the game stretches along each wall."""
    line = CORNICE[style]
    x1 = TILE + 2 if photo else BAY
    x0 = -2 if photo else 0.0
    mat = "trim"
    for (d0, z0), (d1, z1) in zip(line, line[1:]):
        m = "wall" if style in ("Brick", "Works") and z0 > .85 and d0 == d1 and d0 > -.1 and z1 - z0 > .3 else mat
        if d1 < -.1 and photo: continue
        n = None
        flat = abs(z1 - z0) < .13 and abs(d1 - d0) > .2
        if d1 == d0 < -.1: uv = [(x1, 2.3), (x0, 2.3), (x0, 3.7), (x1, 3.7)]     # the back of the parapet is plain wall
        elif flat: uv = [(x0, z0 - .02), (x1, z0 - .02), (x1, z0 + .06), (x0, z0 + .06)]
        else: uv = [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]
        pts = [(x0, d0, z0), (x1, d0, z0), (x1, d1, z1), (x0, d1, z1)]
        w.quad(m, pts, uvs=uv if not photo else None, lo=not photo, hi=photo)
    if not photo: return
    if style == "Glass": louvre(w, 0, 24, .15, 1.0, .1)
    for i in range(-2, 50):
        x = i * .5
        if style == "Stone":
            w.box("trim", x + .14, x + .36, .34, .62, .1, .5, lo=False)
            if i % 6 == 0: w.box("trim", x, x + .5, 1.14, 1.9, .1, .17, lo=False)
        if style == "Brick":
            w.box("trim", x + .17, x + .33, .06, .6, .08, .42, lo=False)
        if style == "Works":
            w.box("wall", x + .1, x + .3, .14, .4, .08, .2, lo=False)
        if style == "Concrete" and i % 6 == 0:
            w.box("dark", x - .01, x + .01, .12, 1.45, .3, .321, lo=False)


def strips(w, style):
    """Plain wall, trim and painted metal, for the sides of things and everything on the roofs."""
    # Fill the rest of the cornice band so nothing dark bleeds in from above it.
    top = max(z for _, z in CORNICE[style])
    if top < 2: w.quad("wall", [(-2, -.02, Z_CORNICE + top - .05), (26, -.02, Z_CORNICE + top - .05), (26, -.02, Z_PLAIN), (-2, -.02, Z_PLAIN)])
    w.quad("wall", [(-2, 0, Z_PLAIN), (26, 0, Z_PLAIN), (26, 0, Z_TRIM), (-2, 0, Z_TRIM)])
    w.quad("trim", [(-2, 0, Z_TRIM), (26, 0, Z_TRIM), (26, 0, Z_METAL), (-2, 0, Z_METAL)])
    w.quad("metal", [(-2, 0, Z_METAL), (26, 0, Z_METAL), (26, 0, 24.5), (-2, 0, 24.5)])
    for i in range(-1, 27):
        w.box("metal", i - .03, i + .03, Z_METAL + .02, 24, 0, .03, lo=False)


# ================================================================ photographs
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def gpu():
    s = bpy.context.scene
    s.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.get_devices()
    for d in prefs.devices: d.use = d.type == "OPTIX"
    s.cycles.device = "GPU"


def write_png(path, a):
    """a is rows from the top, 8-bit RGB or RGBA."""
    h, w, c = a.shape
    raw = b"".join(b"\0" + a[i].tobytes() for i in range(h))
    chunk = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6 if c == 4 else 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def smooth(a, n, axis):
    """A soft blur that wraps round."""
    for _ in range(2):
        pad = np.concatenate([a.take(range(-n - 1, 0), axis), a, a.take(range(n), axis)], axis).cumsum(axis, dtype=np.float64)
        size = a.shape[axis]
        a = ((pad.take(range(2 * n + 1, 2 * n + 1 + size), axis) - pad.take(range(size), axis)) / (2 * n + 1)).astype(np.float32)
    return a


def runs(depth, seed, metre):
    """Dirt washed down the wall from under everything that sticks out."""
    h, w = depth.shape
    rng = np.random.default_rng(seed)
    wet = smooth(smooth(rng.random((h, w), np.float32), 2, 1), 60, 0)
    wet = (wet - wet.min()) / (np.ptp(wet) + 1e-6)
    wide = smooth(smooth(rng.random((h, w), np.float32), 24, 1), 60, 0)
    wide = (wide - wide.min()) / (np.ptp(wide) + 1e-6)
    wet = np.clip((wet * .6 + wide * .6 - .42) * 2.6, 0, 1)
    out, now = np.zeros_like(depth), np.zeros(w, np.float32)
    fade = math.exp(-1 / (1.15 * metre))
    for y in range(1, h):
        step = np.clip((depth[y - 1] - depth[y]) * 9, 0, 1) * (np.abs(depth[y - 1] - depth[y]) > .02)
        now = np.maximum(now * fade, step)
        out[y] = now * wet[y]
    return out


def photograph(name, wide, high, px, passes="CNMED"):
    s = bpy.context.scene
    gpu()
    s.cycles.samples, s.cycles.use_denoising, s.cycles.use_adaptive_sampling = SAMPLES, False, False
    s.cycles.max_bounces = 0
    s.cycles.filter_width = 1.1
    s.render.resolution_x, s.render.resolution_y = px, round(px * high / wide)
    s.view_settings.view_transform = "Raw"
    s.render.image_settings.file_format = "OPEN_EXR"
    s.render.image_settings.color_depth = "32"
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    s.collection.objects.link(cam)
    s.camera = cam
    cam.data.type, cam.data.ortho_scale = "ORTHO", max(wide, high)
    cam.location, cam.rotation_euler = (wide / 2, -20, high / 2), (math.pi / 2, 0, 0)
    got = {}
    for p in passes:
        for show in ALL: show(p)
        s.render.filepath = os.path.join(bpy.app.tempdir, name + p + ".exr")
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(s.render.filepath)
        im.colorspace_settings.name = "Non-Color"
        a = np.empty(im.size[0] * im.size[1] * 4, np.float32)
        im.pixels.foreach_get(a)
        got[p] = a.reshape(im.size[1], im.size[0], 4)[::-1, :, :3].clip(0, 1)
        bpy.data.images.remove(im)
    metre = px / wide
    got["C"] = np.clip(got["C"] * np.where(got["M"][..., 2:] > .72, 1, GAIN.get(name, 1)), 0, .8)
    if "D" in got:
        depth = (got["D"][..., 0] - .5) * 4
        run = runs(depth, len(name), metre) * (1 - np.clip(got["M"][..., 2] * 1.4 - .3, 0, .75))
        got["C"] = got["C"] * (1 - run[..., None] * np.array([.66, .70, .74], np.float32))
        got["M"][..., 2] *= 1 - run * .4
        # The cornice is modelled near and far, so its slopes must not be in the bumps as well.
        a, b = round((high - Z_PLAIN) * metre), round((high - Z_CORNICE) * metre)
        tilt = np.median(got["N"][a:b, :, 1] * 2 - 1, axis=1)[:, None]
        band = got["N"][a:b]
        fix = np.abs(tilt) > .12
        band[..., 1] = np.where(fix, np.clip(band[..., 1] - tilt / 2, .3, .7), band[..., 1])
        band[..., 2] = np.where(fix, .95, band[..., 2])
    srgb = lambda v: np.where(v <= .0031308, v * 12.92, 1.055 * np.maximum(v, 1e-6) ** (1 / 2.4) - .055)
    b8 = lambda v: (v * 255 + .5).astype(np.uint8)
    os.makedirs(TEXTURES, exist_ok=True)
    f = lambda t: os.path.join(TEXTURES, name + t + ".png")
    write_png(f(""), b8(srgb(got["C"])))
    n = got["N"] * 2 - 1
    n /= np.linalg.norm(n, axis=2, keepdims=True) + 1e-6
    write_png(f("_N"), b8(n * .5 + .5))
    m = got["M"]
    write_png(f("_M"), b8(np.dstack([m[..., 0], m[..., 1], np.zeros_like(m[..., 0]), m[..., 2]])))
    if "E" in got: write_png(f("_E"), b8(srgb(got["E"])))
    print("[Kit] photographed", name, "mean colour", got["C"].mean(axis=(0, 1)).round(3))


def atlas(style):
    reset()
    mats = mats_for(style)
    w = Wall()
    w.model = False
    rng = random.Random(STYLES.index(style) + 11)
    cells = {(c, r): rng.random() for c in range(8) for r in range(4)}
    for c in range(-1, 9):
        for r in range(4):
            w.ox, w.oz = c * BAY, Z_FLOORS + r * FLOOR
            bay(w, style, random.Random(cells[c % 8, r]))
    for n in range(-1, 5):
        w.ox, w.oz = n * UNIT, 0
        unit(w, style, n % 4, random.Random(n % 4 + 5))
    w.ox, w.oz = 0, Z_CORNICE
    cornice(w, style, True)
    w.oz = 0
    strips(w, style)
    w.photo_objects(mats, bpy.context.scene.collection)
    photograph(style, TILE, TILE, SIZE)


# ================================================================ models
def strip_box(w, x0, x1, y0, y1, z0, z1, v, tall=.8, skip="b"):
    """A free-standing box for roofs, painted from one of the strips. y is depth, 0 in the middle."""
    F = {"f": ([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], (0, 1, 0), x1 - x0, z1 - z0),
         "k": ([(x1, y0, z0), (x0, y0, z0), (x0, y0, z1), (x1, y0, z1)], (0, -1, 0), x1 - x0, z1 - z0),
         "l": ([(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)], (-1, 0, 0), y1 - y0, z1 - z0),
         "r": ([(x1, y1, z0), (x1, y0, z0), (x1, y0, z1), (x1, y1, z1)], (1, 0, 0), y1 - y0, z1 - z0),
         "t": ([(x0, y1, z1), (x1, y1, z1), (x1, y0, z1), (x0, y0, z1)], (0, 0, 1), x1 - x0, y1 - y0),
         "b": ([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], (0, 0, -1), x1 - x0, y1 - y0)}
    for k, (pts, n, wide, high) in F.items():
        if k in skip: continue
        e, u = min(high, tall - .1), (x0 * 1.7 + z0) % 5
        w._lo(pts, [(u, v + .05), (u + wide, v + .05), (u + wide, v + .05 + e), (u, v + .05 + e)], [n] * 4)


def ring(w, cx, cy, r, z0, z1, v, sides=12, top=None, tall=.7):
    for i in range(sides):
        a, b = 2 * math.pi * i / sides, 2 * math.pi * (i + 1) / sides
        A, B = (math.cos(a), math.sin(a)), (math.cos(b), math.sin(b))
        q = r if top is None else top
        l = 2 * math.pi * r / sides
        # x right with d towards the viewer turns the other way round.
        pts = [(cx + B[0] * r, cy + B[1] * r, z0), (cx + A[0] * r, cy + A[1] * r, z0), (cx + A[0] * q, cy + A[1] * q, z1), (cx + B[0] * q, cy + B[1] * q, z1)]
        w._lo(pts, [(l * (i + 1), v + .05), (l * i, v + .05), (l * i, v + .05 + tall), (l * (i + 1), v + .05 + tall)], [(B[0], B[1], 0), (A[0], A[1], 0), (A[0], A[1], .0), (B[0], B[1], .0)])
        if top is None:
            w._lo([(cx, cy, z1), (cx, cy, z1), (cx + A[0] * r, cy + A[1] * r, z1), (cx + B[0] * r, cy + B[1] * r, z1)], [(0, v + .3), (0, v + .3), (A[0] * .3 + .4, v + .4 + A[1] * .3), (B[0] * .3 + .4, v + .4 + B[1] * .3)], [(0, 0, 1)] * 4)


def roof_piece(name):
    w = Wall()
    if name == "Hut":
        strip_box(w, -2.1, 2.1, -1.6, 1.6, 0, 1.45, Z_PLAIN, 2.0); strip_box(w, -2.1, 2.1, -1.6, 1.6, 1.45, 2.9, Z_PLAIN, 2.0, "bt")
        strip_box(w, -2.3, 2.3, -1.8, 1.8, 2.9, 3.1, Z_TRIM, skip="")
        strip_box(w, -1.5, -.5, 1.6, 1.66, 0, 2.1, Z_METAL)
    if name == "Cooler":
        for x in (-1.2, 1.2):
            strip_box(w, x - 1.05, x + 1.05, -1, 1, .35, 1.75, Z_METAL)
            ring(w, x, 0, .75, 1.75, 2.05, Z_METAL, 12)
        for x in (-2, 0, 2): strip_box(w, x - .06, x + .06, -1, 1, 0, .35, Z_METAL)
    if name == "Duct":
        strip_box(w, -3.2, 3.2, -.35, .35, .5, 1.15, Z_METAL, skip="")
        strip_box(w, 2.6, 3.2, -.35, .35, 0, .5, Z_METAL); strip_box(w, -3.2, -2.5, .35, 1.6, .5, 1.15, Z_METAL, skip="")
        for x in (-2.4, 0): strip_box(w, x, x + .1, -.45, .45, 0, .5, Z_METAL)
    if name == "Tank":
        for x in (-1.1, 1.1):
            for y in (-1.1, 1.1): strip_box(w, x - .08, x + .08, y - .08, y + .08, 0, 3.0, Z_METAL)
        strip_box(w, -1.4, 1.4, -1.4, 1.4, 3.0, 3.15, Z_METAL, skip="")
        ring(w, 0, 0, 1.55, 3.15, 6.3, Z_METAL, 14); ring(w, 0, 0, 1.65, 6.3, 7.3, Z_METAL, 14, top=.08)
        for z in (3.8, 5.4): ring(w, 0, 0, 1.6, z, z + .08, Z_TRIM, 14, tall=.1)
    if name == "Vents":
        for x, y, r, h in ((-1.4, 0, .22, 1.4), (-.7, .5, .16, 1.0), (.5, -.2, .3, 1.1)):
            ring(w, x, y, r, 0, h, Z_METAL, 8); ring(w, x, y, r * 1.6, h, h + .22, Z_METAL, 8)
        strip_box(w, 1.1, 1.9, -.5, .5, 0, .8, Z_METAL)
    if name == "Chimney":
        strip_box(w, -.9, .9, -.4, .4, 0, 1.8, Z_PLAIN, 2.0); strip_box(w, -1.0, 1.0, -.5, .5, 1.8, 2.05, Z_TRIM, skip="")
        for x in (-.55, 0, .55): ring(w, x, 0, .14, 2.05, 2.55, Z_TRIM, 7)
    if name == "Aerial":
        strip_box(w, -.05, .05, -.05, .05, 0, 5.5, Z_METAL)
        for z, l in ((3.6, .8), (4.3, .6), (5.0, .45)): strip_box(w, -l, l, -.02, .02, z, z + .05, Z_METAL, skip="")
    if name == "FireEscape":   # one floor, 4.4 m wide, standing out from the wall
        strip_box(w, -2.2, 2.2, .1, 1.2, 0, .07, Z_METAL, skip="k")
        for z in (.55, 1.0): strip_box(w, -2.2, 2.2, 1.15, 1.2, z, z + .05, Z_METAL, skip="lr")
        for x in (-2.2, 2.15):
            for z in (.55, 1.0): strip_box(w, x, x + .05, .1, 1.2, z, z + .05, Z_METAL, skip="fk")
        for i in range(10): strip_box(w, -2.2 + i * .484, -2.16 + i * .484, 1.15, 1.2, .07, 1.0, Z_METAL, skip="tbk")
        for y in (.3, .85):     # the stair up to the next one
            p = [(-1.5, 0), (-1.25, 0), (1.5, 3.4), (1.25, 3.4)]
            for s, f in ((y, -1), (y + .05, 1)):
                pts = [(a, s, z) for a, z in p]
                w._lo(pts if f > 0 else pts[::-1], [(0, Z_METAL + .1), (0, Z_METAL + .3), (4, Z_METAL + .3), (4, Z_METAL + .1)], [(0, f, 0)] * 4)
        for i in range(8): strip_box(w, -1.3 + i * .35, -1.0 + i * .35, .32, .88, .35 + i * .42, .38 + i * .42, Z_METAL, skip="lrk")
    if name == "Awning":       # over a 5 m shop front
        a, b = (0, 3.45), (1.25, 2.85)
        for x0 in np.arange(-2.4, 2.4, .8):
            x1 = x0 + .8
            n = (0, .43, .9)
            w._lo([(x0, b[0], b[1]), (x1, b[0], b[1]), (x1, a[0], a[1]), (x0, a[0], a[1])], [(x0, Z_METAL + .06), (x1, Z_METAL + .06), (x1, Z_METAL + .74), (x0, Z_METAL + .74)], [n] * 4)
        w._lo([(-2.4, b[0], b[1] - .22), (2.4, b[0], b[1] - .22), (2.4, b[0], b[1]), (-2.4, b[0], b[1])], [(0, Z_METAL + .06), (4.8, Z_METAL + .06), (4.8, Z_METAL + .28), (0, Z_METAL + .28)], [(0, 1, 0)] * 4)
        w._lo([(-2.4, a[0], a[1] - .02), (2.4, a[0], a[1] - .02), (2.4, b[0], b[1] - .02), (-2.4, b[0], b[1] - .02)][::-1], [(0, Z_METAL + .06), (4.8, Z_METAL + .06), (4.8, Z_METAL + .7), (0, Z_METAL + .7)], [(0, -.43, -.9)] * 4)
    if name == "Canopy":       # flat steel over an entrance
        strip_box(w, -1.9, 1.9, 0, 1.5, 3.5, 3.72, Z_METAL, skip="k")
        for x in (-1.6, 1.55):
            pts = [(x, 1.35, 3.72), (x + .05, 1.35, 3.72), (x + .05, .02, 4.6), (x, .02, 4.6)]
            w._lo(pts, [(0, Z_METAL + .1), (.05, Z_METAL + .1), (.05, Z_METAL + .7), (0, Z_METAL + .7)], [(0, .55, .83)] * 4)
    return w.mesh(name)


ROOF = ["Hut", "Cooler", "Duct", "Tank", "Vents", "Chimney", "Aerial", "FireEscape", "Awning", "Canopy"]


def style_pieces(style):
    made = []
    w = Wall(); w.photo = False
    bay(w, style, random.Random(1))
    made.append(w.mesh("Bay", 0, Z_FLOORS))
    for n in range(4):
        w = Wall(); w.photo = False
        unit(w, style, n, random.Random(n + 5))
        made.append(w.mesh("Street%d" % n, n * UNIT, 0))
    w = Wall(); w.photo = False
    cornice(w, style, False)
    made.append(w.mesh("Cornice", 0, Z_CORNICE))
    return made


def export(objects, name):
    os.makedirs(MODELS, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects: o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(MODELS, name + ".fbx"), use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
                             mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    print("[Kit]", name, {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objects})


def models():
    for style in STYLES:
        reset()
        export(style_pieces(style), "Kit" + style)
    reset()
    export([roof_piece(n) for n in ROOF], "KitRoof")


# ================================================================ painted shop names
NAMES = ["Halloran Hardware", "Mercer & Vale", "Tide Street Laundry", "Okonkwo Tailors", "Brass Lamp Books", "Lindqvist Clocks", "The Copper Pot", "Dray & Sons Locks",
         "Pell's Pawn", "Northside Boxing", "Sabine Florist", "Ostler Tyres", "Marrow Butchers", "Quill Printing", "Varga Shoe Repair", "Anchor Savings",
         "Fenwick Optical", "Red Hook Tools", "Bellamy Pianos", "Corvo Coffee", "Tanner Row Leather", "Ives Radio Parts", "Dumont Bakery", "Harbour Fish Co.",
         "Kestrel Travel", "Moss Lane Records", "Grady's Bar", "Union Paint", "Salter Drugs", "Adeyemi Fabrics", "Wick & Tallow", "Eastgate Cycles"]


def signs():
    """32 painted boards, 5.2 x .65 m each, two across and sixteen up."""
    reset()
    ALL.clear()
    grounds = ["#22302c", "#4a1f19", "#2a2f38", "#7d745f", "#1d1c1a", "#5a4a2c", "#38423a", "#6b665c"]
    boards = [material("b%d" % i, g, rough=.7, dirt=1.0, wear="#857c6a", vary=.4) for i, g in enumerate(grounds)]
    pale, dark = material("pale", "#b7ad95", rough=.75, dirt=.6, vary=.6), material("darkink", "#1c1915", rough=.75, dirt=.4, vary=.5)
    fonts = [bpy.data.fonts.load(p) for p in (r"C:\Windows\Fonts\georgiab.ttf", r"C:\Windows\Fonts\arialbd.ttf", r"C:\Windows\Fonts\timesbd.ttf") if os.path.exists(p)]
    for i, name in enumerate(NAMES):
        x, z, g = i % 2 * 5.2, i // 2 * .65, (i * 5 + i // 7) % 8
        mesh = bpy.data.meshes.new("b")
        mesh.from_pydata([(x, 0, z), (x + 5.2, 0, z), (x + 5.2, 0, z + .65), (x, 0, z + .65)], [], [(0, 1, 2, 3)])
        mesh.materials.append(boards[g])
        bpy.context.scene.collection.objects.link(bpy.data.objects.new("b", mesh))
        t = bpy.data.curves.new("t", "FONT")
        t.body, t.size, t.align_x, t.align_y, t.space_character = name.upper() if i % 3 else name, .42, "CENTER", "CENTER", 1.12
        t.font = fonts[i % len(fonts)]
        t.extrude = .008
        t.materials.append(dark if g in (3, 7) else pale)
        o = bpy.data.objects.new("t", t)
        o.location, o.rotation_euler = (x + 2.6, -.012, z + .325), (math.pi / 2, 0, 0)
        bpy.context.scene.collection.objects.link(o)
        bpy.context.view_layer.update()
        if o.dimensions.x > 4.7: o.scale.x = 4.7 / o.dimensions.x
    photograph("Signs", 10.4, 10.4, 1024, "CNM")


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = [s for s in STYLES if s in args] or STYLES
    jobs = [a for a in args if a in ("atlas", "models", "signs")] or ["atlas", "models", "signs"]
    if "atlas" in jobs:
        for s in only: atlas(s)
    if "models" in jobs: models()
    if "signs" in jobs: signs()
