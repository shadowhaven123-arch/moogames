"""Roadside things that cars smash through, and the boards that mark takedown zones. Written for Blender 5.3.
Run from the project root:
    blender --background --python Tools/Blender/make_breakables.py                 build, bake, export, preview
    blender --background --python Tools/Blender/make_breakables.py -- --quick      small bake, for trying shapes
Everything shares one picture. Breakables.fbx holds one mesh per thing plus <name>_p0, _p1... for the pieces it
breaks into. Things face -Y with Z up here, which the export turns into Unity's +Z forward, Y up."""
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

# ---------------------------------------------------------------- settings
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MODEL = os.path.join(ROOT, "Assets", "Art", "Models", "Props", "Breakables.fbx")
SURFACE = os.path.join(ROOT, "Assets", "Art", "Textures", "Surfaces", "Breakables")
PREVIEW = os.path.join(ROOT, "preview" if os.path.basename(ROOT) == "breakables" else os.path.join("Tools", "Previews"))
QUICK = "--quick" in sys.argv
SIZE = 1024 if QUICK else 2048
SAMPLES = 4 if QUICK else 24
SMOOTH_ANGLE = 50
# How sharp each thing is in the shared picture, compared with the rest.
DETAIL = {"ZoneMarker": .62, "ZoneChevron": .7, "Stall": .7, "Hoarding": .75, "Pallets": .6, "Crate": .75, "Cone": 1.5, "CafeChair": 1.2, "CafeTable": 1.2, "Board": 1.2}
# slot: colour, second colour, metallic, smoothness, pattern, how worn the edges are, what shows through, how dirty
LOOKS = {
    "wood":    ("#8C6B47", "#6A4E33", 0, .22, "grain", .55, "#B59A74", .8),
    "ply":     ("#A98658", "#8E6D45", 0, .28, "grain", .5, "#C4A67A", .9),
    "plyblue": ("#24465C", "#1C394C", 0, .34, "plain", .9, "#A98658", .95),
    "orange":  ("#C7430C", "#A8370A", 0, .42, "cone", .25, "#D9764A", .9),
    "rubber":  ("#1B1B1C", "#141415", 0, .25, "plain", .3, "#39393A", .9),
    "binlid":  ("#1D2422", "#171D1B", 0, .42, "plain", .5, "#46504D", .7),
    "bin":     ("#25382C", "#1D2E24", 0, .4, "plain", .5, "#53675A", .9),
    "drum":    ("#1F4560", "#1A3A52", .1, .5, "plain", 1.0, "#7A4526", .9),
    "drumred": ("#7E2316", "#6A1D12", .1, .45, "plain", 1.0, "#5A3420", 1.0),
    "steel":   ("#74787A", "#5F6365", .85, .5, "plain", .5, "#9A9C9C", .7),
    "dark":    ("#26292B", "#1E2022", .3, .45, "plain", .8, "#6B6A66", .7),
    "bag":     ("#101113", "#0B0B0C", 0, .62, "plain", 0, "#101113", .25),
    "card":    ("#A07B52", "#8D6A45", 0, .18, "plain", .4, "#BC9A70", .7),
    "canvas":  ("#8E2A1E", "#C9BDA2", 0, .15, "awning", 0, "#8E2A1E", .7),
    "canvasb": ("#2C5148", "#C9BDA2", 0, .15, "awning", 0, "#8E2A1E", .7),
    "news":    ("#B5871A", "#9E7414", .1, .5, "plain", .9, "#77777A", .8),
    "pale":    ("#B9B5A8", "#A8A498", 0, .3, "plain", .3, "#CFCBC0", .8),
    "fruit":   ("#B5521A", "#7E8F2B", 0, .4, "patches", 0, "#B5521A", .1),
    "hazard":  ("#C48F10", "#131315", 0, .42, "stripes", .8, "#7E7F80", .85),
    "redwhite": ("#A6200F", "#C9C6BC", 0, .5, "stripes", .6, "#7E7F80", .85),
    "amberback": ("#C2850C", "#B0770A", 0, .42, "plain", .6, "#7E7F80", .8),
    "ink":     ("#141416", "#0F0F10", 0, .4, "plain", .5, "#6E6E70", .6),
    "beacon":  ("#C65A06", "#C65A06", 0, .75, "plain", 0, "#C65A06", 0),
}
# ----------------------------------------------------------------


def hexed(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return [v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in c] + [1]


def turn(axis, degrees):
    return Matrix.Rotation(math.radians(degrees), 4, axis)


def move(x, y, z):
    return Matrix.Translation((x, y, z))


class Shape:
    """Collects closed pieces. part() starts a new piece that breaks off on its own."""

    def __init__(self, name):
        self.name, self.parts, self.at = name, [], Matrix.Identity(4)
        self.part()

    def part(self):
        self.bm, self.slots = bmesh.new(), []
        self.parts.append(self)
        self.parts[-1] = (self.bm, self.slots)

    def slot(self, name):
        if name not in LOOKS:
            raise ValueError(name)
        if name not in self.slots:
            self.slots.append(name)
        return self.slots.index(name)

    def add(self, bm, slot, bevel=0.0, place=None, recalc=True):
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bevel:
            edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle() > math.radians(30)]
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, profile=.5, affect="EDGES", clamp_overlap=True)
        index = self.slot(slot)
        for f in bm.faces:
            f.material_index = index
        bm.transform(self.at @ (place or Matrix.Identity(4)))
        mesh = bpy.data.meshes.new("piece")
        bm.to_mesh(mesh)
        bm.free()
        self.bm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)

    def box(self, centre, size, slot, bevel=.006, rot=None, taper=(1, 1)):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1)
        for v in bm.verts:
            tx, ty = taper if v.co.z > 0 else (1, 1)
            v.co = Vector((v.co.x * size[0] * tx, v.co.y * size[1] * ty, v.co.z * size[2]))
        self.add(bm, slot, bevel, move(*centre) @ (rot or Matrix.Identity(4)))

    def prism(self, outline, axis, a, b, slot, bevel=.004, place=None):
        put = {"X": lambda u, v, w: (w, u, v), "Y": lambda u, v, w: (u, w, v), "Z": lambda u, v, w: (u, v, w)}[axis]
        bm = bmesh.new()
        low = [bm.verts.new(put(u, v, a)) for u, v in outline]
        high = [bm.verts.new(put(u, v, b)) for u, v in outline]
        bm.faces.new(low)
        bm.faces.new(high)
        for i in range(len(outline)):
            j = (i + 1) % len(outline)
            bm.faces.new((low[i], low[j], high[j], high[i]))
        self.add(bm, slot, bevel, place)

    def lathe(self, profile, segments, slot, place=None, start=0.0):
        bm = bmesh.new()
        rings = []
        for r, z in profile:
            turns = [2 * math.pi * (s + start) / segments for s in range(segments)]
            rings.append([bm.verts.new((r * math.cos(a), r * math.sin(a), z)) for a in turns])
        for a, b in zip(rings, rings[1:]):
            for s in range(segments):
                t = (s + 1) % segments
                bm.faces.new((a[s], a[t], b[t], b[s]))
        bm.faces.new(rings[0])
        bm.faces.new(rings[-1])
        self.add(bm, slot, 0, place)

    def tube(self, points, r, sides, slot):
        points = [Vector(p) for p in points]
        bm = bmesh.new()
        rings, up = [], None
        for i, p in enumerate(points):
            along = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
            up = along.orthogonal().normalized() if up is None else (up - along * up.dot(along)).normalized()
            side = along.cross(up)
            turns = [2 * math.pi * (s + .5) / sides for s in range(sides)]
            rings.append([bm.verts.new(p + (up * math.cos(a) + side * math.sin(a)) * r) for a in turns])
        for a, b in zip(rings, rings[1:]):
            for s in range(sides):
                t = (s + 1) % sides
                bm.faces.new((a[s], a[t], b[t], b[s]))
        bm.faces.new(rings[0])
        bm.faces.new(rings[-1])
        self.add(bm, slot)

    def blob(self, centre, size, slot, seed, lumps=.13):
        """A tied rubbish bag: a squashed ball with creases and a knot."""
        rng = random.Random(seed)
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1)
        from mathutils import noise
        off = Vector((rng.random() * 50, rng.random() * 50, 0))
        for v in bm.verts:
            p = v.co.copy()
            crease = abs(noise.noise(p * 1.9 + off)) * 1.6 + abs(noise.noise(p * 4.1 + off)) * .7
            p *= 1 + lumps * (crease - .5)
            if p.z > .55:      # gathered in at the top
                k = (p.z - .55) / .45
                p.x *= 1 - .72 * min(1, k)
                p.y *= 1 - .72 * min(1, k)
                p.z += .34 * k * k
            p.z = max(p.z, -.62)
            v.co = Vector((p.x * size[0], p.y * size[1], (p.z + .62) * size[2]))
        self.add(bm, slot, 0, move(*centre) @ turn("Z", rng.uniform(0, 360)))


# ================================================================ the things
def cone(p):
    p.box((0, 0, .022), (.4, .4, .044), "rubber", .012)
    p.lathe([(.155, .04), (.15, .07), (.034, .7), (.024, .712)], 14, "orange")


def drum(p, slot):
    ribs = [(.272, 0), (.288, .012), (.288, .03), (.278, .04)]
    for z in (.3, .57):
        ribs += [(.278, z - .03), (.29, z - .01), (.29, z + .01), (.278, z + .03)]
    p.lathe(ribs + [(.278, .84), (.29, .85), (.29, .872), (.276, .88), (.27, .862)], 18, slot)
    p.lathe([(.035, .86), (.035, .878)], 8, "steel", move(.17, 0, 0))
    p.lathe([(.022, .86), (.022, .876)], 8, "steel", move(-.18, .03, 0))


def wheelie_bin(p):
    body = [(-.23, .14), (.2, .14), (.27, .98), (-.33, .98)]
    p.prism(body, "X", -.27, .27, "bin", .022)
    p.box((0, -.03, .975), (.6, .66, .05), "bin", .014)
    p.box((0, -.262, .56), (.36, .03, .5), "bin", .012, rot=turn("X", 6.8))
    p.prism([(-.37, .995), (.3, .995), (.33, 1.05), (.1, 1.085), (-.35, 1.045)], "X", -.3, .3, "binlid", .014)
    p.tube([(-.22, .3, 1.0), (-.22, .39, 1.0), (.22, .39, 1.0), (.22, .3, 1.0)], .016, 6, "binlid")
    for s in (-1, 1):
        p.lathe([(.07, -.02), (.1, -.025), (.1, .025), (.07, .02)], 14, "rubber", move(s * .285, .2, .1) @ turn("Y", 90))
        p.box((s * .2, -.18, .075), (.07, .07, .15), "bin", .008)
    p.tube([(-.28, .2, .1), (.28, .2, .1)], .014, 6, "steel")


def crate(p):
    s, high, rng = 1.06, .96, random.Random(4)
    def side(place):
        p.at = place
        for i in range(5):
            p.box((0, -s / 2 + .012, .1 + i * .19), (s - .02, .024, .168), "wood", .005, rot=turn("Y", rng.uniform(-.5, .5)))
        for x in (-s / 2 + .06, s / 2 - .06):
            p.box((x, -s / 2 - .014, high / 2), (.1, .026, high), "wood", .006)
        p.box((0, -s / 2 - .014, high / 2), (.09, .024, 1.08), "wood", .006, rot=turn("Y", 45))
        p.at = Matrix.Identity(4)
    for k in range(4):
        if k:
            p.part()
        side(turn("Z", 90 * k))
    p.part()
    for i in range(5):
        p.box((0, -s / 2 + .106 + i * .212, high + .014), (s + .05, .19, .028), "wood", .006)


def pallets(p):
    rng = random.Random(7)
    for k in range(4):
        if k == 2:
            p.part()
        p.at = move(rng.uniform(-.05, .05), rng.uniform(-.04, .04), k * .15) @ turn("Z", rng.uniform(-4, 4))
        for y in (-.36, 0, .36):
            p.box((0, y, .015), (1.2, .1, .022), "wood", 0)
            for x in (-.53, 0, .53):
                p.box((x, y, .066), (.13, .1, .08), "wood", 0)
        for i in range(6):
            p.box((-.545 + i * .218, 0, .118), (.13, .82, .022), "wood", .003)


def hoarding(p):
    for k, x in enumerate((-.8, 0, .8)):
        if k:
            p.part()
        lean = 0
        p.box((x, 0, 1.06), (.79, .02, 1.96), "plyblue" if k != 1 else "ply", .004)
        p.box((x - .33, .05, 1.0), (.07, .08, 2.0), "wood", .005)
        for z in (.35, 1.75):
            p.box((x, .045, z), (.79, .05, .08), "wood", .004)
        p.prism([(.08, .06), (.62, .06), (.62, .12), (.14, 1.1), (.08, 1.1)], "X", x - .33 - .03, x - .33 + .03, "wood", 0)
        p.box((x - .33, .52, .075), (.3, .2, .15), "pale", .012)      # sandbag


def road_board(p):
    p.box((0, -.02, .86), (1.7, .03, .26), "redwhite", .006)
    p.box((0, -.02, .46), (1.7, .03, .18), "redwhite", .006)
    for x in (-.62, .62):
        for s in (-1, 1):
            p.box((x, s * .16, .5), (.05, .035, 1.06), "steel", .004, rot=turn("X", s * 15))
        p.box((x, 0, .14), (.03, .4, .03), "steel", 0)
        p.box((x, 0, 1.06), (.15, .1, .12), "dark", .01)
        p.lathe([(.075, -.035), (.085, -.02), (.085, .02), (.075, .035)], 12, "beacon", move(x, 0, 1.2) @ turn("X", 90))


def cafe_table(p):
    p.lathe([(.33, .72), (.345, .728), (.345, .748), (.335, .755)], 20, "pale")
    p.lathe([(.352, .722), (.356, .728), (.356, .744), (.352, .75)], 20, "steel")
    p.lathe([(.23, 0), (.23, .014), (.05, .05), (.03, .08), (.03, .72)], 14, "dark")


def cafe_chair(p):
    for s in (-1, 1):
        p.tube([(s * .2, -.2, 0), (s * .19, -.17, .45), (s * .19, .17, .45), (s * .185, .25, .86)], .013, 6, "dark")
        p.tube([(s * .2, .24, 0), (s * .19, .13, .44)], .013, 6, "dark")
    p.tube([(-.185, .25, .86), (.185, .25, .86)], .013, 6, "dark")
    for i in range(5):
        p.box((0, -.16 + i * .082, .465), (.4, .066, .018), "wood", .004)
    for i in range(3):
        p.box((0, .2 + i * .02, .62 + i * .09), (.38, .014, .07), "wood", .004, rot=turn("X", -11))


def news_box(p):
    p.box((0, 0, .02), (.42, .38, .04), "dark", .006)
    p.box((0, .02, .2), (.12, .12, .34), "dark", .006)
    p.prism([(-.2, .36), (.2, .36), (.2, 1.13), (.02, 1.13), (-.2, 1.0)], "X", -.24, .24, "news", .018)
    p.box((0, -.2, .78), (.36, .014, .3), "ink", .004)
    p.box((0, -.21, .78), (.28, .006, .2), "pale", 0)
    p.box((0, -.205, .5), (.38, .012, .12), "ink", .003)
    p.box((.1, .1, 1.19), (.2, .19, .14), "steel", .012)


def bags(p):
    for k, (x, y, s) in enumerate(((-.3, .06, .3), (.27, .1, .33), (0, -.22, .27))):
        if k:
            p.part()
        p.blob((x, y, 0), (s, s * .92, s * 1.02), "bag", 11 + k)


def carton(p, seed=2):
    p.box((0, 0, .19), (.52, .4, .38), "card", .006)
    p.box((0, 0, .381), (.52, .06, .004), "pale", 0)
    for s in (-1, 1):
        p.box((0, s * .27, .36), (.5, .2, .008), "card", 0, rot=turn("X", s * -34))


def stall(p, cloth):
    w, d = 2.3, 1.1
    # Counter with trays of fruit, then the frame, then the awning.
    p.box((0, -.1, .72), (w, d * .8, .04), "wood", .006)
    p.box((0, -.5, .42), (w - .06, .025, .56), "plyblue" if cloth == "canvas" else "wood", .004)
    for x in (-w / 2 + .1, w / 2 - .1):
        for y in (-.45, .25):
            p.box((x, y, .35), (.07, .07, .7), "wood", .004)
    rng = random.Random(3 if cloth == "canvas" else 8)
    for i in range(4):
        x = -.84 + i * .56
        p.at = move(x, -.2, .8) @ turn("X", 14)
        for s in (-1, 1):
            p.box((s * .235, 0, .05), (.02, .54, .11), "wood", 0)
            p.box((0, s * .26, .05), (.47, .02, .11), "wood", 0)
        bm = bmesh.new()
        bmesh.ops.create_grid(bm, x_segments=7, y_segments=8, size=.5)
        for v in bm.verts:
            v.co = Vector((v.co.x * .45, v.co.y * .5, .07 + rng.uniform(0, .055)))
        p.add(bm, "fruit")
        p.at = Matrix.Identity(4)
    p.part()
    for x in (-w / 2 + .03, w / 2 - .03):
        p.tube([(x, -.5, 0), (x, -.5, 1.96)], .022, 6, "steel")
        p.tube([(x, .48, 0), (x, .48, 2.3)], .022, 6, "steel")
        p.tube([(x, -.5, 1.93), (x, .48, 2.27)], .018, 6, "steel")
    p.part()
    bm = bmesh.new()
    rows = [(-.72, 1.7), (-.7, 1.93), (-.4, 2.05), (0, 2.17), (.5, 2.4), (.52, 2.2)]
    cols = 13
    top = [[bm.verts.new((-w / 2 - .08 + (w + .16) * c / (cols - 1), y, z - (.05 if r == 0 and c % 2 else 0) - .02 * math.sin(math.pi * c / (cols - 1)) * (1 if 1 < r < 4 else 0))) for c in range(cols)] for r, (y, z) in enumerate(rows)]
    faces = [bm.faces.new((top[r][c], top[r][c + 1], top[r + 1][c + 1], top[r + 1][c])) for r in range(len(rows) - 1) for c in range(cols - 1)]
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if sum(f.normal.z for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=.012)
    p.add(bm, cloth)


BURST = [(1.0 if i % 2 == 0 else .52, i) for i in range(18)]


def burst(cx, cz, size):
    rng = random.Random(5)
    out = []
    for r, i in BURST:
        r *= size * (1 + (rng.uniform(-.16, .16) if i % 2 == 0 else 0))
        a = 2 * math.pi * i / len(BURST) + .17
        out.append((cx + r * math.cos(a) * 1.12, cz + r * math.sin(a)))
    return out


def zone_marker(p):
    """A mast behind the railings with an arm over the pavement. The board hangs well above any roof."""
    p.box((0, 0, .1), (.6, .6, .2), "pale", .03)
    for s in (-1, 1):
        for t in (-1, 1):
            p.box((s * .13, t * .13, 2.95), (.055, .055, 5.5), "dark", .006)
    for i in range(9):      # lattice
        z = .5 + i * .6
        for t in (-1, 1):
            p.box((0, t * .13, z), (.022, .022, .64), "dark", 0, rot=turn("Y", 25 if i % 2 else -25))
            p.box((t * .13, 0, z), (.022, .022, .64), "dark", 0, rot=turn("X", 25 if i % 2 else -25))
    p.box((0, -.16, 1.35), (.34, .02, 1.5), "hazard", .005)
    for z in (5.62, 3.5):
        p.box((1.15, 0, z), (2.5, .1, .1), "dark", .01)
    x, z, w, h = 1.42, 4.56, 2.1, 1.86
    p.box((x, -.09, z), (w, .05, h), "amberback", .01)
    for s in (-1, 1):
        p.box((x, -.125, z + s * (h / 2 - .11)), (w, .025, .22), "hazard", .005)
        p.box((x + s * (w / 2 - .02), -.125, z), (.05, .03, h), "ink", .004)
    p.prism(burst(x, z, .43), "Y", -.15, -.11, "ink", 0)
    # A chevron from each side, driving into it.
    for s in (-1, 1):
        p.prism([(x + s * (.92 - k), z + h) for k, h in ((0, .3), (.16, .3), (.34, 0), (.16, -.3), (0, -.3), (.18, 0))], "Y", -.14, -.11, "ink", 0)
    for dx in (-.85, .85):
        p.box((x + dx, -.02, 5.72), (.26, .22, .1), "dark", .012)
        p.lathe([(.115, 0), (.12, .04), (.105, .17), (.05, .21)], 12, "beacon", move(x + dx, -.02, 5.77))


def zone_chevron(p):
    """A low board on two legs, for the last stretch before the zone."""
    for s in (-1, 1):
        p.box((s * .5, .05, .8), (.08, .08, 1.6), "dark", .008)
        p.box((s * .5, .12, .06), (.3, .5, .12), "pale", .016)
    p.box((0, -.02, 1.42), (1.6, .05, .78), "hazard", .01)
    p.box((0, -.02, 1.86), (1.66, .08, .07), "dark", .01)
    p.box((0, -.02, .98), (1.66, .08, .07), "dark", .01)
    p.box((0, 0, 1.94), (.2, .16, .1), "dark", .01)
    p.lathe([(.09, 0), (.095, .03), (.08, .13), (.04, .16)], 12, "beacon", move(0, 0, 1.99))


THINGS = {
    "Cone": cone, "DrumBlue": lambda p: drum(p, "drum"), "DrumRed": lambda p: drum(p, "drumred"), "WheelieBin": wheelie_bin,
    "Crate": crate, "Pallets": pallets, "Hoarding": hoarding, "Board": road_board, "CafeTable": cafe_table, "CafeChair": cafe_chair,
    "NewsBox": news_box, "Bags": bags, "Carton": carton, "StallRed": lambda p: stall(p, "canvas"), "StallGreen": lambda p: stall(p, "canvasb"),
    "ZoneMarker": zone_marker, "ZoneChevron": zone_chevron,
}


# ================================================================ materials, baked into one picture
def working_material(name):
    """Colour with grain or stripes, bare edges, dirt in the corners and splashes near the ground."""
    first, second, metal, smooth, pattern, wear, bare, dirt = LOOKS[name]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    nodes.clear()

    def node(kind, **inputs):
        n = nodes.new("ShaderNode" + kind)
        for key, value in inputs.items():
            n.inputs[int(key[1:]) if key[0] == "i" and key[1:].isdigit() else key].default_value = value
        return n

    def maths(kind, a, b=0.0, clamp=False):
        n = nodes.new("ShaderNodeMath")
        n.operation, n.use_clamp = kind, clamp
        for i, v in enumerate((a, b)):
            if isinstance(v, (int, float)):
                n.inputs[i].default_value = v
            else:
                links.new(v, n.inputs[i])
        return n.outputs[0]

    def ramp(value, low, high):
        n = nodes.new("ShaderNodeMapRange")
        links.new(value, n.inputs[0])
        n.inputs[1].default_value, n.inputs[2].default_value = low, high
        return n.outputs[0]

    def mix(factor, a, b):
        n = nodes.new("ShaderNodeMix")
        n.data_type = "RGBA"
        if isinstance(factor, (int, float)):
            n.inputs[0].default_value = factor
        else:
            links.new(factor, n.inputs[0])
        for i, v in ((6, a), (7, b)):
            if isinstance(v, (list, tuple)):
                n.inputs[i].default_value = v
            else:
                links.new(v, n.inputs[i])
        return n.outputs[2]

    where = nodes.new("ShaderNodeTexCoord").outputs["Object"]
    split = nodes.new("ShaderNodeSeparateXYZ")
    links.new(where, split.inputs[0])
    x, y, z = split.outputs

    def noise(scale, detail=3.0, stretch=None):
        n = nodes.new("ShaderNodeTexNoise")
        n.inputs["Scale"].default_value, n.inputs["Detail"].default_value = scale, detail
        if stretch:
            m = nodes.new("ShaderNodeMapping")
            links.new(where, m.inputs[0])
            m.inputs["Scale"].default_value = stretch
            links.new(m.outputs[0], n.inputs["Vector"])
        else:
            links.new(where, n.inputs["Vector"])
        return n.outputs[0]

    a, b = hexed(first), hexed(second)
    blotch = ramp(noise(5), .35, .65)
    if pattern == "grain":
        streak = ramp(noise(9, 5, (.35, 5, 5)), .32, .68)
        colour = mix(streak, a, b)
        island = nodes.new("ShaderNodeNewGeometry").outputs["Random Per Island"]
        colour = mix(maths("MULTIPLY", island, .45), colour, hexed("#4B3C2C"))
    elif pattern == "stripes":
        wave = maths("FRACT", maths("MULTIPLY", maths("ADD", x, z), 2.6 if name == "redwhite" else 2.3))
        colour = mix(maths("GREATER_THAN", wave, .5), a, b)
    elif pattern == "awning":
        wave = maths("FRACT", maths("ADD", maths("MULTIPLY", x, 2.6), .25))
        colour = mix(maths("GREATER_THAN", wave, .5), a, b)
        colour = mix(maths("MULTIPLY", blotch, .22), colour, hexed("#5E5444"))
    elif pattern == "cone":
        bands = maths("ADD", maths("MULTIPLY", maths("GREATER_THAN", z, .29), maths("LESS_THAN", z, .4)),
                      maths("MULTIPLY", maths("GREATER_THAN", z, .47), maths("LESS_THAN", z, .56)))
        colour = mix(bands, mix(blotch, a, b), hexed("#C4C2BA"))
    elif pattern == "patches":
        cells = nodes.new("ShaderNodeTexVoronoi")
        links.new(where, cells.inputs["Vector"])
        cells.inputs["Scale"].default_value = 15
        tray = maths("GREATER_THAN", maths("FRACT", maths("ADD", maths("MULTIPLY", x, .893), .25)), .5)
        colour = mix(tray, a, b)
        colour = mix(ramp(cells.outputs["Distance"], .25, .75), colour, hexed("#1A1208"))
    else:
        colour = mix(blotch, a, b)

    # Edges: where a rounded normal differs from the flat one.
    bevel = nodes.new("ShaderNodeBevel")
    bevel.samples = 6
    bevel.inputs[0].default_value = .018
    flat = nodes.new("ShaderNodeNewGeometry")
    dot = nodes.new("ShaderNodeVectorMath")
    dot.operation = "DOT_PRODUCT"
    links.new(bevel.outputs[0], dot.inputs[0])
    links.new(flat.outputs["Normal"], dot.inputs[1])
    edge = ramp(dot.outputs["Value"], .995, .9)
    chips = maths("MULTIPLY", edge, ramp(noise(22, 4), .42, .6))
    if name in ("drum", "drumred", "hazard", "news", "amberback", "redwhite", "dark"):
        chips = maths("ADD", chips, ramp(noise(7, 8), .6, .64), True)     # scabs away from the edges too
    chips = maths("MULTIPLY", chips, wear, True)
    colour = mix(chips, colour, hexed(bare))
    # Dirt: corners that see little sky, streaks, and road splash low down.
    ao = nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.inputs["Distance"].default_value = .3
    shade = ao.outputs["AO"]
    corner = maths("MULTIPLY", ramp(shade, .85, .25), .75)
    runs = maths("MULTIPLY", ramp(noise(4, 5, (4, 4, .5)), .45, .68), .8)
    low = maths("MULTIPLY", ramp(maths("ADD", z, maths("MULTIPLY", noise(6), .35)), .85, .2), .85)
    grime = maths("MULTIPLY", maths("MAXIMUM", maths("MAXIMUM", corner, runs), low), dirt, True)
    colour = mix(grime, colour, hexed("#3A3228"))
    dark = maths("ADD", maths("MULTIPLY", shade, .6), .4)
    colour = mix(maths("SUBTRACT", 1.0, dark), colour, (0, 0, 0, 1))
    gloss = maths("MULTIPLY", maths("SUBTRACT", smooth, maths("MULTIPLY", grime, smooth * .6)), maths("ADD", maths("MULTIPLY", blotch, .2), .85))
    shine = maths("MULTIPLY", maths("MAXIMUM", metal, maths("MULTIPLY", chips, .5 if metal or name in ("hazard", "redwhite", "news") else 0.0)), maths("SUBTRACT", 1.0, grime))

    show = nodes.new("ShaderNodeEmission")
    joined = nodes.new("ShaderNodeCombineColor")
    links.new(shine, joined.inputs[0])
    links.new(shade, joined.inputs[1])
    links.new(gloss, joined.inputs[2])
    diffuse = nodes.new("ShaderNodeBsdfDiffuse")
    links.new(bevel.outputs[0], diffuse.inputs["Normal"])
    grit = nodes.new("ShaderNodeBump")
    grit.inputs["Strength"].default_value = .35 if pattern == "grain" else .12
    grit.inputs["Distance"].default_value = .004
    links.new(noise(9, 5, (.35, 5, 5)) if pattern == "grain" else noise(60, 4), grit.inputs["Height"])
    links.new(bevel.outputs[0], grit.inputs["Normal"])
    links.new(grit.outputs[0], diffuse.inputs["Normal"])
    out = nodes.new("ShaderNodeOutputMaterial")
    picture = nodes.new("ShaderNodeTexImage")
    nodes.active = picture
    return mat, dict(colour=colour, mask=joined.outputs[0], show=show, out=out, diffuse=diffuse, picture=picture, links=links)


def build():
    looks, parts = {}, {}
    for name, make in THINGS.items():
        shape = Shape(name)
        make(shape)
        for k, (bm, slots) in enumerate(shape.parts):
            mesh = bpy.data.meshes.new(f"{name}_p{k}")
            bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges)
            bm.to_mesh(mesh)
            bm.free()
            for s in slots:
                if s not in looks:
                    looks[s] = working_material(s)
                mesh.materials.append(looks[s][0])
            obj = bpy.data.objects.new(mesh.name, mesh)
            bpy.context.collection.objects.link(obj)
            mesh.shade_smooth()
            mesh.set_sharp_from_angle(angle=math.radians(SMOOTH_ANGLE))
            parts.setdefault(name, []).append(obj)
    return looks, parts


def lay_out(parts):
    objects = [o for group in parts.values() for o in group]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.data.uv_layers.new(name="UVMap")
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0, area_weight=0, correct_aspect=False, scale_to_bounds=False)
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in objects:
        k = DETAIL.get(o.name.rsplit("_p", 1)[0], DETAIL.get("Stall") if o.name.startswith("Stall") else 1)
        uv = o.data.uv_layers.active.data
        for loop in uv:
            loop.uv = loop.uv * k
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(udim_source="CLOSEST_UDIM", rotate=True, scale=True, margin_method="FRACTION", margin=7 / SIZE, shape_method="AABB")
    bpy.ops.object.mode_set(mode="OBJECT")
    # Things sharing the scene must not shade each other while baking.
    for i, group in enumerate(parts.values()):
        for o in group:
            o.location.x = i * 12
    return objects


def use_gpu():
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            for d in prefs.devices:
                d.use = d.type == kind
            if any(d.use for d in prefs.devices):
                scene.cycles.device = "GPU"
                return
        except TypeError:
            pass


def bake(looks, objects):
    scene = bpy.context.scene
    scene.cycles.samples = SAMPLES
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 3
    scene.render.bake.use_clear = True
    os.makedirs(os.path.dirname(SURFACE), exist_ok=True)
    made = {}
    for kind, suffix in (("colour", ""), ("mask", "_raw"), ("normal", "_N")):
        image = bpy.data.images.new("Breakables" + suffix, SIZE, SIZE, alpha=False, float_buffer=False)
        image.colorspace_settings.name = "sRGB" if kind == "colour" else "Non-Color"
        for mat, n in looks.values():
            n["picture"].image = image
            if kind == "normal":
                n["links"].new(n["diffuse"].outputs[0], n["out"].inputs[0])
            else:
                n["links"].new(n[kind], n["show"].inputs[0])
                n["links"].new(n["show"].outputs[0], n["out"].inputs[0])
        bpy.ops.object.select_all(action="DESELECT")
        for o in objects:
            o.select_set(True)
        bpy.context.view_layer.objects.active = objects[0]
        bpy.ops.object.bake(type="NORMAL" if kind == "normal" else "EMIT")
        made[kind] = image
    import numpy as np
    raw = np.empty(SIZE * SIZE * 4, dtype=np.float32)
    made["mask"].pixels.foreach_get(raw)
    raw = raw.reshape(-1, 4)
    # Unity wants metal in red, shade in green and smoothness in alpha.
    mask = np.stack([raw[:, 0], raw[:, 1], np.zeros(len(raw), np.float32), raw[:, 2]], axis=1)
    image = bpy.data.images.new("Breakables_M", SIZE, SIZE, alpha=True)
    image.colorspace_settings.name = "Non-Color"
    image.alpha_mode = "CHANNEL_PACKED"
    image.pixels.foreach_set(mask.ravel())
    made["mask"] = image
    for kind, suffix in (("colour", ""), ("mask", "_M"), ("normal", "_N")):
        made[kind].filepath_raw, made[kind].file_format = SURFACE + suffix + ".png", "PNG"
        made[kind].save()
        print("[Break] saved", SURFACE + suffix + ".png")
    return made


def final_material(name, made):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    pictures = {}
    for kind in made:
        pictures[kind] = nodes.new("ShaderNodeTexImage")
        pictures[kind].image = made[kind]
    links.new(pictures["colour"].outputs[0], shader.inputs["Base Color"])
    split = nodes.new("ShaderNodeSeparateColor")
    links.new(pictures["mask"].outputs[0], split.inputs[0])
    links.new(split.outputs[0], shader.inputs["Metallic"])
    rough = nodes.new("ShaderNodeMath")
    rough.operation = "SUBTRACT"
    rough.inputs[0].default_value = 1
    links.new(pictures["mask"].outputs[1], rough.inputs[1])
    links.new(rough.outputs[0], shader.inputs["Roughness"])
    bump = nodes.new("ShaderNodeNormalMap")
    links.new(pictures["normal"].outputs[0], bump.inputs["Color"])
    links.new(bump.outputs[0], shader.inputs["Normal"])
    if name == "beacon":
        shader.inputs["Emission Color"].default_value = (1, .38, .02, 1)
        shader.inputs["Emission Strength"].default_value = 3
    return mat


def modify(obj, kind, **settings):
    mod = obj.modifiers.new(kind, kind)
    for key, value in settings.items():
        setattr(mod, key, value)
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    old = obj.data
    obj.modifiers.clear()
    obj.data = mesh
    bpy.data.meshes.remove(old)


def finish(parts, made):
    """Swaps the working materials for the shared one, and joins the pieces into the unbroken thing."""
    body, beacon = final_material("breakable", made), final_material("beacon", made)
    whole = []
    for name, group in parts.items():
        for o in group:
            o.location.x = 0
            glowing = [m.name == "beacon" for m in o.data.materials]
            flags = [glowing[p.material_index] for p in o.data.polygons]
            o.data.materials.clear()
            o.data.materials.append(body)
            if any(flags):
                o.data.materials.append(beacon)
            for p, f in zip(o.data.polygons, flags):
                p.material_index = int(f)
            modify(o, "WEIGHTED_NORMAL", keep_sharp=True, weight=80)
            modify(o, "TRIANGULATE", keep_custom_normals=True)
            o.data.name = o.name
        copies = []
        for o in group:
            c = o.copy()
            c.data = o.data.copy()
            bpy.context.collection.objects.link(c)
            copies.append(c)
        bpy.ops.object.select_all(action="DESELECT")
        for c in copies:
            c.select_set(True)
        bpy.context.view_layer.objects.active = copies[0]
        if len(copies) > 1:
            bpy.ops.object.join()
        one = bpy.context.view_layer.objects.active
        one.name = one.data.name = name
        whole.append(one)
        size = one.dimensions
        print(f"[Break] {name}: {len(one.data.polygons)} triangles, {len(group)} pieces, {size.x:.2f} x {size.y:.2f} x {size.z:.2f} m")
        if len(group) == 1:     # breaks off in one piece, so the whole thing is the piece
            bpy.data.objects.remove(group.pop())
    # The marker for the other side of the road.
    first = next(o for o in whole if o.name == "ZoneMarker")
    other = first.copy()
    other.data = first.data.copy()
    other.name = other.data.name = "ZoneMarkerOther"
    bpy.context.collection.objects.link(other)
    other.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
    other.data.flip_normals()
    whole.append(other)
    return whole


def export(objects):
    os.makedirs(os.path.dirname(MODEL), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=MODEL, use_selection=True, object_types={"MESH"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True, axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False,
        bake_anim=False, path_mode="STRIP")
    print("[Break] exported", MODEL)


# ================================================================ pictures
def studio():
    scene = bpy.context.scene
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    world = bpy.data.worlds.new("Sky")
    scene.world = world
    world.use_nodes = True
    sky = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    sky.inputs[0].default_value, sky.inputs[1].default_value = (.55, .65, .8, 1), .7
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy, sun.data.angle = 3.4, .03
    sun.data.color = (1, .92, .8)
    sun.rotation_euler = (math.radians(48), math.radians(10), math.radians(-42))
    bpy.context.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=120)
    floor = bpy.data.materials.new("Floor")
    floor.use_nodes = True
    shader = next(n for n in floor.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    shader.inputs["Base Color"].default_value, shader.inputs["Roughness"].default_value = (.1, .098, .092, 1), .85
    bpy.context.object.data.materials.append(floor)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    return camera


def previews(whole):
    os.makedirs(PREVIEW, exist_ok=True)
    camera, by = studio(), {o.name: o for o in whole}
    scene = bpy.context.scene
    for o in bpy.data.objects:
        if o.type == "MESH" and o.name in by or "_p" in o.name:
            o.hide_render = True
    sheets = {
        "roadworks": (["Cone", "Board", "Hoarding", "ZoneChevron"], [(-2.0, -1.3), (-1.7, .4), (.5, 1.1), (2.3, .5)], (.1, -5.6, 1.9), 34, (.1, 0, .8)),
        "yard": (["DrumBlue", "DrumRed", "Crate", "Pallets"], [(-1.6, 0), (-.95, .3), (.1, .2), (1.45, .1)], (.4, -4.4, 1.9), 40, (0, 0, .45)),
        "street": (["WheelieBin", "Bags", "Carton", "NewsBox", "CafeTable", "CafeChair"], [(-1.75, .2), (-.85, 0), (0, -.1), (.6, .2), (1.25, 0), (1.85, -.1)], (.2, -4.6, 1.8), 38, (.1, 0, .5)),
        "stalls": (["StallRed", "StallGreen"], [(-1.5, 0), (1.5, .3)], (-1.2, -5.8, 2.1), 34, (0, 0, 1.1)),
        "marker": (["ZoneMarker", "ZoneMarkerOther"], [(-3.4, 0), (3.4, 0)], (0, -14, 1.5), 36, (0, 0, 3.0)),
        "markerclose": (["ZoneMarker"], [(0, 0)], (-.6, -6.5, 2.2), 36, (1.1, 0, 4.4)),
    }
    scene.render.resolution_x, scene.render.resolution_y = (640, 400) if QUICK else (1280, 760)
    for title, (names, spots, eye, lens, look) in sheets.items():
        for n, (x, y) in zip(names, spots):
            by[n].location = (x, y, 0)
            by[n].rotation_euler.z = 0 if n.startswith("Zone") else math.radians(-14)
            by[n].hide_render = False
        camera.location, camera.data.lens = eye, lens
        camera.rotation_euler = (Vector(look) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW, title + ".png")
        bpy.ops.render.render(write_still=True)
        for n in names:
            by[n].hide_render = True


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.ops.preferences.addon_enable(module="cycles")
    use_gpu()
    looks, parts = build()
    objects = lay_out(parts)
    made = bake(looks, objects)
    whole = finish(parts, made)
    export([o for group in parts.values() for o in group] + whole)
    previews(whole)


main()
