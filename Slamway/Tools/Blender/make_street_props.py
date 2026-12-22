"""Pavement and rooftop props for the city maps, one FBX and one mesh each. Written for Blender 5.3.
Run from the project root:
    blender --background --python Tools/Blender/make_street_props.py                    build, export, preview all
    blender --background --python Tools/Blender/make_street_props.py -- Bench Bollard    only these
    blender --background --python Tools/Blender/make_street_props.py -- --verify         re-import and check the FBX files
Props face -Y with Z up here, which the export turns into Unity's +Z forward, Y up. Origin is the ground centre.
Self-contained on purpose: the car scripts change often."""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

# ---------------------------------------------------------------- settings
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT = os.path.join(ROOT, "TestOutput", "agent-props")
ALLOWED = {"glass", "lamp", "chrome", "black", "trim", "metal", "plate", "white", "yellow", "red", "rubber", "carbon"}
MAX_SLOTS = 3
TRIS = (150, 1500)
SMOOTH_ANGLE = 62       # keeps 45 degree bevels and six-sided tubes smooth, square corners sharp
TILE = (520, 460)
# Preview only, copied from Surfaces.cs so the pictures match the game: hex, metallic, smoothness, glow
LOOKS = {
    "glass": ("#0C1012", 0, .97, 0), "lamp": ("#D8DCE0", .2, .9, 1.0), "chrome": ("#C9CCD0", 1, .92, 0),
    "black": ("#070708", 0, .45, 0), "trim": ("#17181A", 0, .38, 0), "metal": ("#77797C", 1, .55, 0),
    "plate": ("#C9C7B8", 0, .5, 0), "white": ("#CFCFCA", 0, .55, 0), "yellow": ("#B98A10", 0, .5, 0),
    "red": ("#7E1210", 0, .5, 0), "rubber": ("#121212", 0, .24, 0), "carbon": ("#0D0E10", .2, .82, 0),
}
# ----------------------------------------------------------------


def turn(axis, degrees):
    return Matrix.Rotation(math.radians(degrees), 4, axis)


def move(x, y, z):
    return Matrix.Translation((x, y, z))


# Lathes spin round Z. These lay one on its side, with its far end pointing the way named.
TO_FRONT, TO_LEFT, TO_RIGHT = turn("X", 90), turn("Y", 90), turn("Y", -90)


def fillet(points, radius, steps=3):
    """Rounds the inside corners of a line of points."""
    points = [Vector(p) for p in points]
    out = [points[0]]
    for a, b, c in zip(points, points[1:], points[2:]):
        r = min(radius, (a - b).length * .49, (c - b).length * .49)
        p, q = b + (a - b).normalized() * r, b + (c - b).normalized() * r
        for i in range(steps + 1):
            t = i / steps
            out.append(p.lerp(b, t).lerp(b.lerp(q, t), t))
    return out + [points[-1]]


class Prop:
    """Collects closed pieces into one mesh. `at` is applied to every piece added while it is set."""

    def __init__(self, name):
        self.name, self.bm, self.slots, self.at = name, bmesh.new(), [], Matrix.Identity(4)

    def slot(self, name):
        if name not in ALLOWED:
            raise ValueError(f"{self.name}: slot {name} is not on the importer's list")
        if name not in self.slots:
            self.slots.append(name)
        return self.slots.index(name)

    def add(self, bm, place=None, recalc=True):
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.transform(self.at @ (place or Matrix.Identity(4)))
        mesh = bpy.data.meshes.new("piece")
        bm.to_mesh(mesh)
        bm.free()
        self.bm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)

    def _finish(self, bm, slot, bevel, segments, cuts, place):
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bevel:
            edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle() > math.radians(30)]
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segments, profile=.5, affect="EDGES", clamp_overlap=True)
        if cuts:
            bm = carve(bm, cuts)
        index = self.slot(slot)
        for f in bm.faces:
            f.material_index = index
        self.add(bm, place)

    def box(self, centre, size, slot, bevel=.008, segments=1, rot=None, taper=(1, 1), cuts=()):
        """taper narrows the top. cuts are (centre, size) blocks taken out, measured from the box's own middle."""
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1)
        for v in bm.verts:
            tx, ty = taper if v.co.z > 0 else (1, 1)
            v.co = Vector((v.co.x * size[0] * tx, v.co.y * size[1] * ty, v.co.z * size[2]))
        self._finish(bm, slot, bevel, segments, cuts, move(*centre) @ (rot or Matrix.Identity(4)))

    def prism(self, outline, axis, a, b, slot, bevel=.008, segments=1, cuts=(), place=None):
        """A flat outline pulled along an axis. Outline is (y,z) for X, (x,z) for Y, (x,y) for Z."""
        put = {"X": lambda u, v, w: (w, u, v), "Y": lambda u, v, w: (u, w, v), "Z": lambda u, v, w: (u, v, w)}[axis]
        bm = bmesh.new()
        low = [bm.verts.new(put(u, v, a)) for u, v in outline]
        high = [bm.verts.new(put(u, v, b)) for u, v in outline]
        bm.faces.new(low)
        bm.faces.new(high)
        for i in range(len(outline)):
            j = (i + 1) % len(outline)
            bm.faces.new((low[i], low[j], high[j], high[i]))
        self._finish(bm, slot, bevel, segments, cuts, place)

    def lathe(self, profile, segments, slot, place=None, slots=None, loop=False, start=0.0):
        """Spins (radius, height) points round Z. slots names each band. loop joins last to first, for rings."""
        bm = bmesh.new()
        rings = []
        for r, z in profile:
            if r < 1e-6:
                rings.append([bm.verts.new((0, 0, z))])
            else:
                turns = [2 * math.pi * (s + start) / segments for s in range(segments)]
                rings.append([bm.verts.new((r * math.cos(a), r * math.sin(a), z)) for a in turns])
        pairs = list(zip(rings, rings[1:])) + ([(rings[-1], rings[0])] if loop else [])
        for k, (a, b) in enumerate(pairs):
            index = self.slot(slots[k] if slots else slot)
            for s in range(segments):
                t = (s + 1) % segments
                corners = [a[s % len(a)], a[t % len(a)], b[t % len(b)], b[s % len(b)]]
                bm.faces.new(list(dict.fromkeys(corners))).material_index = index
        if not loop:
            for ring, name in ((rings[0], slots[0] if slots else slot), (rings[-1], slots[-1] if slots else slot)):
                if len(ring) > 1:
                    bm.faces.new(ring).material_index = self.slot(name)
        self.add(bm, place)

    def cyl(self, r, a, b, segments, slot, place=None, bevel=0.0, r2=None):
        r2 = r if r2 is None else r2
        if bevel:
            profile = [(r - bevel, a), (r, a + bevel), (r2, b - bevel), (r2 - bevel, b)]
        else:
            profile = [(r, a), (r2, b)]
        self.lathe(profile, segments, slot, place)

    def bolts(self, count, ring, z, slot, r=.012, high=.012, place=None, start=0.0):
        for i in range(count):
            a = 2 * math.pi * (i + start) / count
            self.cyl(r, z, z + high, 6, slot, (place or Matrix.Identity(4)) @ move(ring * math.cos(a), ring * math.sin(a), 0))

    def tube(self, points, r, sides, slot, closed=False, caps=True):
        """caps=False leaves the ends open, for tubes that finish inside another part."""
        points = [Vector(p) for p in points]
        n = len(points)
        index = self.slot(slot)
        bm = bmesh.new()
        rings, up = [], None
        for i, p in enumerate(points):
            ahead = points[(i + 1) % n] if closed or i < n - 1 else p
            behind = points[i - 1] if closed or i > 0 else p
            along = (ahead - behind).normalized()
            if up is None:
                up = along.orthogonal().normalized()
            up = (up - along * up.dot(along)).normalized()
            side = along.cross(up)
            turns = [2 * math.pi * (s + .5) / sides for s in range(sides)]
            rings.append([bm.verts.new(p + (up * math.cos(a) + side * math.sin(a)) * r) for a in turns])
        for a, b in list(zip(rings, rings[1:])) + ([(rings[-1], rings[0])] if closed else []):
            for s in range(sides):
                t = (s + 1) % sides
                bm.faces.new((a[s], a[t], b[t], b[s])).material_index = index
        if caps and not closed:
            bm.faces.new(rings[0]).material_index = index
            bm.faces.new(rings[-1]).material_index = index
        self.add(bm)

    def louvre(self, x0, x1, z, high, inner, outer, slot, place=None):
        """One slat of a -Y facing grille: a sloped top and an underside. The back is never seen, so it is left out."""
        bm = bmesh.new()
        rows = [[bm.verts.new((x, y, h)) for x in (x0, x1)] for y, h in ((inner, z - high * .2), (outer, z - high / 2), (inner, z + high / 2))]
        for a, b in ((rows[0], rows[1]), (rows[1], rows[2])):
            bm.faces.new((a[0], a[1], b[1], b[0])).material_index = self.slot(slot)
        self.add(bm, place, recalc=False)

    def build(self):
        mesh = bpy.data.meshes.new(self.name)
        bmesh.ops.dissolve_degenerate(self.bm, dist=1e-5, edges=self.bm.edges)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for s in self.slots:
            mesh.materials.append(bpy.data.materials.get(s) or show_material(s))
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        uv = mesh.uv_layers.new(name="UVMap")
        for p in mesh.polygons:     # box mapping in metres, the same as the cars
            axis = max(range(3), key=lambda k: abs(p.normal[k]))
            a, b = ((1, 2), (0, 2), (0, 1))[axis]
            for loop in p.loop_indices:
                v = mesh.vertices[mesh.loops[loop].vertex_index].co
                uv.data[loop].uv = (v[a], v[b])
        mesh.shade_smooth()
        mesh.set_sharp_from_angle(angle=math.radians(SMOOTH_ANGLE))
        modify(obj, "WEIGHTED_NORMAL", keep_sharp=True, weight=80)
        modify(obj, "TRIANGULATE", keep_custom_normals=True)
        obj.data.name = self.name
        return obj


def modify(obj, kind, **settings):
    mod = obj.modifiers.new(kind, kind)
    for key, value in settings.items():
        setattr(mod, key, value)
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    old = obj.data
    obj.modifiers.clear()
    obj.data = mesh
    bpy.data.meshes.remove(old)


def carve(bm, cuts):
    """Takes blocks out of a piece, for windows, trays and slots."""
    def link(b, name):
        mesh = bpy.data.meshes.new(name)
        b.to_mesh(mesh)
        b.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj
    target = link(bm, "target")
    for centre, size in cuts:
        block = bmesh.new()
        bmesh.ops.create_cube(block, size=1)
        block.transform(move(*centre) @ Matrix.Diagonal((*size, 1)))
        cutter = link(block, "cutter")
        modify(target, "BOOLEAN", object=cutter, operation="DIFFERENCE", solver="EXACT")
        bpy.data.objects.remove(cutter)
    out = bmesh.new()
    out.from_mesh(target.data)
    bpy.data.objects.remove(target)
    return out


# ================================================================ the props
def fire_hydrant(p):
    p.lathe([(.15, 0), (.155, .012), (.155, .03), (.112, .04), (.1, .06), (.095, .36), (.1, .4), (.135, .41), (.135, .455),
             (.118, .465), (.114, .52), (.095, .575), (.06, .612), (.035, .622)], 16, "red")
    p.cyl(.026, .618, .665, 5, "metal", bevel=.004)
    p.bolts(6, .134, .03, "metal")
    p.bolts(6, .121, .455, "metal", start=.5)
    # Pumper outlet at the front, a hose outlet on each side.
    for place, r, reach in ((TO_FRONT, .062, .175), (TO_LEFT, .043, .16), (TO_RIGHT, .043, .16)):
        there = move(0, 0, .33) @ place
        p.lathe([(r * .92, .05), (r * .92, reach - .05), (r * 1.2, reach - .045), (r * 1.2, reach - .025)], 12, "red", there)
        p.lathe([(r * 1.08, reach - .026), (r * 1.08, reach), (r * .8, reach + .014)], 12, "metal", there)
        p.cyl(.017, reach + .01, reach + .04, 5, "metal", there)


def litter_bin(p):
    p.cyl(.2, 0, .05, 16, "black")
    p.lathe([(.225, .05), (.245, .82)], 16, "black")
    n = 20
    for i in range(n):      # steel slats round a dark liner
        p.at = turn("Z", 360 * i / n)
        p.prism([(.243, .06), (.257, .06), (.279, .8), (.279, .85), (.266, .85), (.262, .8)], "Y", -.027, .027, "trim", 0)
    p.at = Matrix.Identity(4)
    for z, r in ((.1, .247), (.835, .272)):
        p.lathe([(r, z - .018), (r + .018, z - .018), (r + .018, z + .018), (r, z + .018)], 20, "metal", loop=True)
    for i in range(4):
        a = math.radians(45 + 90 * i)
        p.box((.235 * math.cos(a), .235 * math.sin(a), .93), (.03, .012, .2), "trim", 0, rot=turn("Z", 45 + 90 * i))
    p.lathe([(.27, 1.0), (.285, 1.005), (.285, 1.03), (.25, 1.065), (.15, 1.1), (0, 1.115)], 20, "trim")


def bench(p):
    # Seat slats, then back slats leaning 14 degrees.
    for i in range(4):
        p.box((0, -.215 + i * .125, .445 - (.008 * i)), (1.8, .1, .032), "metal", .007)
    for i in range(3):
        p.box((0, .235 + i * .034, .56 + i * .125), (1.8, .028, .098), "metal", .007, rot=turn("X", -15))
    frame = [(-.27, 0), (-.2, 0), (-.19, .05), (-.165, .36), (.13, .34), (.2, .05), (.21, 0), (.29, 0), (.29, .02), (.235, .3),
             (.225, .42), (.345, .86), (.305, .87), (.175, .425), (-.27, .427), (-.265, .39), (-.23, .36), (-.265, .04)]
    for x in (-.8, .8):
        p.prism(frame, "X", x - .025, x + .025, "trim", .005)
        for y in (-.235, .25):
            p.box((x, y, .006), (.11, .1, .012), "trim", 0)
    for x in (-.8, 0, .8):  # armrests
        path = fillet([(x, -.235, .43), (x, -.25, .65), (x, .27, .67)], .07, 3)
        p.tube(path, .017, 6, "trim")


def bus_shelter(p):
    w, back, front, high = 3.9, .62, -.62, 2.38
    posts = [(-w / 2 + .05, back), (-.62, back), (.62, back), (w / 2 - .05, back), (-w / 2 + .05, front + .2), (w / 2 - .05, front + .1)]
    for x, y in posts:
        p.box((x, y, high / 2), (.08, .08, high), "trim", .008)
        p.box((x, y, .008), (.16, .16, .016), "trim", 0)
    # Roof: a thin tray with a deep front edge, tipped back so rain runs off, and two light strips.
    p.prism([(back + .12, high - .02), (back + .12, high + .06), (front - .3, high + .16), (front - .33, high + .13), (front - .33, high - .01),
             (front - .28, high - .01), (front - .25, high + .04)], "X", -w / 2 - .12, w / 2 + .12, "trim", .01)
    for x in (-.95, .95):
        p.box((x, -.1, high - .0), (1.3, .1, .05), "lamp", .006)
    # Back wall: three panes in rails.
    for x0, x1 in ((-w / 2 + .09, -.66), (-.58, .58), (.66, w / 2 - .09)):
        mid, wide = (x0 + x1) / 2, x1 - x0
        p.box((mid, back, 1.21), (wide, .012, 1.94), "glass", 0)
        for z in (.22, 2.2):
            p.box((mid, back, z), (wide, .045, .05), "trim", 0)
    p.box((0, back + .03, 2.29), (w - .1, .04, .1), "trim", 0)
    # The open end has a half-width pane, the other end is the lightbox.
    x = -w / 2 + .05
    p.box((x, .1, 1.21), (.012, .96, 1.94), "glass", 0)
    for z in (.22, 2.2):
        p.box((x, .1, z), (.045, .96, .05), "trim", 0)
    x = w / 2 - .05
    p.box((x, .05, 1.27), (.15, 1.22, 1.98), "trim", .015, cuts=[((s * .075, 0, .02), (.03, 1.04, 1.74)) for s in (-1, 1)])
    for s in (-1, 1):       # each side has an invented poster: a sun over a skyline and two lines of "text"
        face = x + s * .063
        p.box((x + s * .0605, .05, 1.29), (.004, 1.04, 1.74), "lamp", 0)
        there = move(face, .05, 1.29) @ (TO_LEFT if s > 0 else TO_RIGHT)
        p.cyl(.2, 0, .004, 18, "trim", there @ move(-.35 * s, .12, 0))
        for i, (y, hi, wide) in enumerate(((-.42, .5, .17), (-.23, .78, .17), (-.05, .36, .15), (.12, .62, .15), (.28, .28, .13), (.42, .46, .13))):
            p.box((face, .05 + y, .56 + hi / 2), (.006, wide, hi), "trim", 0)
        for z, wide in ((1.98, .8), (1.88, .5)):
            p.box((face, .05 - (.8 - wide) / 2, z), (.006, wide, .055), "trim", 0)
    # Perch seat along the back.
    for y in (.21, .33, .45):
        p.box((-.3, y, .47), (2.5, .1, .03), "trim", .007)
    for sx in (-1.3, -.3, .7):
        p.tube(fillet([(sx, .33, 0), (sx, .33, .4), (sx, .2, .45)], .03, 1), .025, 6, "trim")
        p.box((sx, .33, .445), (.05, .34, .025), "trim", 0)


def newspaper_box(p):
    p.box((0, 0, .015), (.4, .36, .03), "metal", .005)
    for x in (-.13, .13):
        p.box((x, 0, .2), (.05, .22, .36), "metal", .006)
    side = [(-.2, .36), (.2, .36), (.2, 1.13), (.02, 1.13), (-.2, 1.0)]
    p.prism(side, "X", -.24, .24, "yellow", .018, 2, cuts=[((0, -.21, .765), (.37, .07, .33))])
    p.box((0, -.187, .765), (.37, .008, .33), "glass", 0)
    p.box((0, -.176, .74), (.3, .004, .22), "metal", 0)     # a stack edge just seen behind the pane
    for z in (.592, .938):
        p.box((0, -.203, z), (.42, .012, .025), "metal", .003)
    for x in (-.1975, .1975):
        p.box((x, -.203, .765), (.025, .012, .321), "metal", .003)
    p.tube(fillet([(-.12, -.2, .55), (-.12, -.245, .55), (.12, -.245, .55), (.12, -.2, .55)], .02, 2), .009, 6, "metal")
    p.box((0, -.2, .45), (.36, .01, .09), "metal", .003)
    # Coin unit on top.
    p.box((.1, .1, 1.19), (.2, .19, .14), "metal", .012, 2)
    p.box((.1, .0, 1.215), (.012, .012, .045), "yellow", 0)
    p.cyl(.018, 0, .015, 8, "yellow", move(.155, .006, 1.2) @ TO_FRONT)
    p.box((-.12, .1, 1.17), (.2, .02, .1), "yellow", .004)
    for s in (-1, 1):       # raised side panels
        p.box((s * .241, .01, .7), (.008, .3, .5), "yellow", .003)
        for z in (.52, .6, .68):
            p.box((s * .246, .01, z), (.006, .22, .03), "metal", 0)


def utility_cabinet(p):
    w, d = 1.2, .44
    p.box((0, 0, .06), (w + .06, d + .06, .12), "trim", .012)
    p.box((0, 0, .7), (w, d, 1.17), "plate", .014, 2)
    p.prism([(-d / 2 - .035, 1.285), (d / 2 + .035, 1.285), (d / 2 + .035, 1.32), (0, 1.36), (-d / 2 - .035, 1.32)], "X", -w / 2 - .035, w / 2 + .035, "plate", .008)
    for s in (-1, 1):
        x = s * .292
        p.box((x, -d / 2 - .008, .7), (.565, .024, 1.09), "plate", .008)
        for i in range(6):  # louvres
            p.box((x, -d / 2 - .022, 1.09 + i * .024), (.34, .014, .01), "trim", 0, rot=turn("X", 25))
        for z in (.3, 1.05):
            p.cyl(.012, z - .045, z + .045, 6, "metal", move(s * .583, -d / 2 - .018, 0))
        for i in range(5):  # side vents
            p.box((s * (w / 2 + .002), 0, .98 + i * .035), (.012, .26, .014), "trim", 0)
    p.box((.055, -d / 2 - .025, .74), (.045, .016, .17), "metal", .005)
    p.box((.055, -d / 2 - .043, .76), (.02, .028, .1), "metal", .005)
    p.box((-.3, -d / 2 - .022, .93), (.12, .006, .08), "trim", 0)
    p.box((.3, -d / 2 - .022, .93), (.2, .006, .07), "metal", 0)
    p.tube(fillet([(.45, d / 2 + .03, 0), (.45, d / 2 + .03, .5), (.45, d / 2 - .02, .5)], .04, 2), .024, 8, "metal")


def dumpster(p):
    w = 1.84
    side = [(-.5, .17), (.5, .17), (.54, 1.3), (-.56, .98), (-.56, .8)]
    p.prism(side, "X", -w / 2, w / 2, "red", .012)
    # Lip round the top, following the slope, and pressed ribs.
    slope = math.degrees(math.atan2(.32, 1.1))
    p.box((0, -.57, .955), (w + .07, .06, .07), "red", .01)
    p.box((0, .555, 1.275), (w + .07, .06, .07), "red", .01)
    for s in (-1, 1):
        p.box((s * (w / 2 + .012), 0, 1.115), (.045, 1.1, .07), "red", .01, rot=turn("X", slope))
        p.box((s * (w / 2 + .015), 0, .3), (.04, 1.0, .07), "red", .01)
        for y in (-.27, .27):
            p.box((s * (w / 2 + .012), y, .66), (.035, .08, .7), "red", 0)
        # Pockets the lorry's forks slide into.
        p.box((s * (w / 2 + .07), 0, .68), (.13, .72, .17), "red", .01, cuts=[((0, 0, 0), (.1, .9, .13))])
    for i in range(5):
        p.box((-.72 + i * .36, -.538, .56), (.08, .035, .72), "red", .01, rot=turn("X", 3))
    p.box((0, -.512, .22), (w - .06, .05, .07), "red", .01)
    for s in (-1, 1):       # two lids with stiffening ridges
        there = move(s * .465, 0, 1.185) @ turn("X", slope)
        p.at = there
        p.box((0, -.02, 0), (.91, 1.2, .035), "black", .01)
        for i in range(4):
            p.box((-.315 + i * .21, -.02, .022), (.1, 1.05, .024), "black", 0, taper=(.75, .97))
        p.box((0, -.625, -.01), (.2, .03, .03), "black", .005)
        p.at = Matrix.Identity(4)
    p.tube([(-w / 2 - .02, .6, 1.355), (w / 2 + .02, .6, 1.355)], .016, 6, "metal")
    for x in (-.78, 0, .78):
        p.box((x, .585, 1.32), (.04, .04, .09), "metal", 0)
    for x in (-.74, .74):
        for y in (-.36, .36):
            p.box((x, y, .16), (.13, .13, .02), "metal", 0)
            for s in (-1, 1):
                p.box((x + s * .036, y + .015, .115), (.008, .07, .09), "metal", 0)
            p.cyl(.075, -.026, .026, 12, "black", move(x, y + .02, .075) @ TO_LEFT)


def parking_meter(p):
    p.lathe([(.085, 0), (.085, .012), (.045, .022), (.034, .05), (.032, 1.04), (.05, 1.05), (.05, 1.085), (.036, 1.1)], 12, "metal")
    p.bolts(4, .066, .012, "metal", r=.009, high=.01, start=.5)
    head = [(-.07, 1.09), (.07, 1.09), (.098, 1.15), (.1, 1.33)]
    head += [(.1 * math.cos(a), 1.33 + .1 * math.sin(a)) for a in (math.pi * i / 8 for i in range(1, 8))] + [(-.1, 1.33), (-.098, 1.15)]
    p.prism(head, "Y", -.062, .062, "trim", .014, 2)
    for face in (-1, 1):    # display window front and back, solar strip below the crown
        window = [(-.062, 1.31), (.062, 1.31), (.062, 1.345), (.045, 1.385), (.02, 1.402), (-.02, 1.402), (-.045, 1.385), (-.062, 1.345)]
        p.prism(window, "Y", face * .058, face * .067, "glass", 0)
        p.box((0, face * .064, 1.297), (.14, .008, .012), "metal", 0)
    p.box((0, -.064, 1.2), (.125, .012, .13), "metal", .005)
    p.box((-.03, -.072, 1.235), (.01, .008, .036), "trim", 0)
    p.box((.03, -.071, 1.235), (.045, .006, .026), "trim", 0)
    for x in (-.035, 0, .035):
        p.cyl(.01, 0, .008, 6, "trim", move(x, -.069, 1.185) @ TO_FRONT)
    p.cyl(.02, 0, .012, 8, "metal", move(0, .06, 1.2) @ turn("X", -90))


def bollard(p):
    p.lathe([(.105, 0), (.105, .05), (.092, .075), (.092, .11), (.07, .135), (.064, .6), (.064, .7), (.066, .702), (.066, .79), (.064, .792),
             (.062, .84), (.078, .855), (.078, .885), (.06, .9), (.055, .925), (.066, .955), (.055, .99), (.025, 1.005), (0, 1.008)], 16, "trim",
            slots=["trim"] * 7 + ["white"] + ["trim"] * 10)


def bike_rack(p):
    for x in (-.75, 0, .75):    # Sheffield stands on bolted feet
        p.tube(fillet([(x, -.37, 0), (x, -.37, .8), (x, .37, .8), (x, .37, 0)], .13, 2), .024, 7, "metal", caps=False)
        for y in (-.37, .37):
            p.cyl(.07, 0, .01, 7, "metal", move(x, y, 0))
    # The bike leans on the middle stand.
    p.at = move(.105, .04, 0) @ turn("Y", -4)
    r = .335
    hubs = {"front": Vector((0, -.53, r + .012)), "rear": Vector((0, .5, r + .012))}
    for hub in hubs.values():
        # Tyre and rim in one: rubber outside, metal inside.
        p.lathe([(r - .03, .011), (r - .006, .017), (r + .012, 0), (r - .006, -.017), (r - .03, -.011)], 20, "rubber", Matrix.Translation(hub) @ TO_LEFT,
                slots=["metal", "rubber", "rubber", "metal", "metal"], loop=True)
        p.cyl(.02, -.055, .055, 6, "metal", Matrix.Translation(hub) @ TO_LEFT)
        for i in range(6):      # each is a pair of spokes, straight through the hub
            a = math.pi * i / 6
            arm = Vector((0, (r - .028) * math.cos(a), (r - .028) * math.sin(a)))
            p.tube([hub - arm, hub + arm], .0026, 3, "metal", caps=False)
    crank, seat, head_top, head_low = Vector((0, .07, .29)), Vector((0, .235, .79)), Vector((0, -.315, .86)), Vector((0, -.352, .72))
    for a, b, thick in ((crank, seat, .015), (head_top.lerp(head_low, .25), seat.lerp(crank, .08), .015), (head_low.lerp(head_top, .15), crank, .019), (head_top, head_low, .019)):
        p.tube([a, b], thick, 6, "red", caps=thick > .018)
    for s in (-1, 1):
        out = Vector((s * .045, 0, 0))
        p.tube([crank + out * .5, hubs["rear"] + out], .009, 5, "red", caps=False)
        p.tube([seat.lerp(crank, .1) + out * .3, hubs["rear"] + out], .008, 5, "red", caps=False)
        p.tube([head_low + out * .6, head_low + out + Vector((0, -.03, -.09)), hubs["front"] + out], .011, 5, "red", caps=False)
    p.box(head_low + Vector((0, -.006, -.02)), (.085, .04, .03), "red", 0)
    p.tube([seat, seat + (seat - crank).normalized() * .15], .012, 6, "metal")
    p.prism([(-.022, -.15), (.022, -.15), (.03, -.02), (.075, .07), (.07, .115), (-.07, .115), (-.075, .07), (-.03, -.02)], "Z", -.022, .022, "rubber", .012,
            place=move(0, .285, .955))
    p.tube([head_top, head_top + Vector((0, .015, .07)), head_top + Vector((0, -.06, .1))], .013, 6, "metal")
    bar = head_top + Vector((0, -.06, .1))
    p.tube([bar + Vector((x, y, z)) for x, y, z in ((-.3, .06, .03), (-.12, .01, .02), (0, 0, 0), (.12, .01, .02), (.3, .06, .03))], .011, 6, "metal")
    for s in (-1, 1):
        p.tube([bar + Vector((s * .19, .029, .025)), bar + Vector((s * .305, .062, .031))], .017, 6, "rubber")
        p.tube([bar + Vector((s * .17, .0, .015)), bar + Vector((s * .26, -.02, .005))], .006, 4, "metal")
        lever = crank + Vector((s * .06, .02 * s, 0))
        tip = lever + Vector((s * .01, -.12 * s, -.11 * s))
        p.tube([lever, tip], .009, 4, "metal")
        p.box(tip + Vector((s * .05, 0, 0)), (.085, .07, .02), "rubber", 0)
    p.cyl(.09, .034, .04, 12, "metal", Matrix.Translation(crank) @ TO_LEFT)
    p.cyl(.035, .034, .044, 7, "metal", Matrix.Translation(hubs["rear"]) @ TO_LEFT)
    for z in (.089, -.089):     # chain runs
        far = hubs["rear"] + Vector((.038, 0, .034 if z > 0 else -.034))
        p.tube([crank + Vector((.038, 0, z)), far], .005, 3, "rubber", caps=False)
    p.at = Matrix.Identity(4)


def cafe_set(p):
    p.lathe([(.26, 0), (.26, .025), (.2, .05), (.05, .065), (.028, .1), (.028, .7), (.09, .722)], 14, "trim")
    p.lathe([(.36, .722), (.375, .73), (.375, .744), (.367, .752)], 22, "white")
    # Parasol: pole, then a thick eight-sided canopy with alternating panels and a hanging edge.
    p.cyl(.02, .75, 2.52, 8, "trim")
    p.lathe([(.0, 2.56), (.028, 2.535), (.02, 2.49)], 8, "trim")
    top = [(.03, 2.5), (.62, 2.33), (1.2, 2.1), (1.215, 1.95)]
    under = [(1.2, 1.95), (1.185, 2.09), (.61, 2.31), (.03, 2.47)]
    profile, sides = top + under, 8
    bm = bmesh.new()
    rings = [[bm.verts.new((r * math.cos(2 * math.pi * s / sides), r * math.sin(2 * math.pi * s / sides), z)) for s in range(sides)] for r, z in profile]
    red, white = p.slot("red"), p.slot("white")
    for a, b in zip(rings, rings[1:] + rings[:1]):
        for s in range(sides):
            t = (s + 1) % sides
            bm.faces.new((a[s], a[t], b[t], b[s])).material_index = red if s % 2 else white
    p.add(bm)
    for i in range(8):
        a = 2 * math.pi * i / 8
        c, s = math.cos(a), math.sin(a)
        p.tube([(.03 * c, .03 * s, 2.46), (.61 * c, .61 * s, 2.3), (1.17 * c, 1.17 * s, 2.08)], .008, 3, "trim", caps=False)
        p.tube([(.02 * c, .02 * s, 2.02), (.61 * c, .61 * s, 2.295)], .006, 3, "trim", caps=False)
    p.cyl(.034, 1.99, 2.05, 8, "trim")
    for side, twist in ((-1, 8), (1, -14)):     # chairs, slightly out of line as if just used
        p.at = move(side * .66, side * .03, 0) @ turn("Z", 90 * side + twist)
        # Chair faces -Y in its own space, so the table is in front of the sitter.
        p.lathe([(.19, .435), (.205, .44), (.205, .455), (.19, .465)], 14, "trim")
        p.lathe([(.17, .33), (.18, .33), (.18, .342), (.17, .342)], 10, "trim", loop=True)
        for x in (-1, 1):
            p.tube([(x * .125, -.12, .44), (x * .18, -.19, .003)], .012, 6, "trim")
        hoop = [(-.18, .2, .003), (-.155, .155, .44), (-.17, .21, .78), (-.1, .235, .88), (0, .24, .905), (.1, .235, .88), (.17, .21, .78), (.155, .155, .44), (.18, .2, .003)]
        p.tube(hoop, .012, 6, "trim")
        for x in (-.075, 0, .075):
            p.tube([(x, .175, .45), (x * 1.1, .225, .7), (x, .238, .89)], .008, 4, "trim", caps=False)
    p.at = Matrix.Identity(4)


def rooftop_ac(p):
    w, d, low, high = 2.1, 1.15, .14, 1.08
    for y in (-.42, .42):
        p.box((0, y, .07), (w + .1, .09, .14), "metal", 0)
    for x in (-.46, .46):       # two bays with a post between, each open for its coil
        p.box((x, 0, (low + high) / 2), (.98, d, high - low), "plate", .012, cuts=[((0, s * d / 2, .02), (.8, .08, .68)) for s in (-1, 1)])
        for s in (-1, 1):
            p.box((x, s * (d / 2 - .036), .63), (.8, .006, .68), "trim", 0)
            for i in range(9):
                p.louvre(-.4, .4, .33 + i * .075, .034, -d / 2 + .034, -d / 2 + .003, "plate", move(x, 0, 0) @ turn("Z", 0 if s < 0 else 180))
    p.box((-.985, 0, .61), (.13, d - .04, .9), "plate", .012)
    p.box((.985, 0, .61), (.13, d - .04, .9), "plate", .012)
    p.box((0, 0, high + .012), (w + .03, d + .03, .035), "plate", .01)
    for x in (-.48, .48):       # fans in raised shrouds with a wire guard
        there = move(x, 0, high + .03)
        p.lathe([(.43, 0), (.42, .13), (.395, .13), (.39, .008)], 16, "plate", there, loop=True)
        p.cyl(.4, .0, .012, 10, "trim", there)
        p.cyl(.075, .01, .09, 7, "metal", there)
        for i in range(5):
            blade = there @ turn("Z", 72 * i + x * 20) @ move(.22, 0, .06) @ turn("X", 24)
            p.prism([(-.16, -.05), (.155, -.1), (.165, .09), (-.16, .05)], "Z", -.004, .004, "metal", 0, place=blade)
        for r in (.15, .28):
            ring = [2 * math.pi * k / 12 for k in range(12)]
            p.tube([there @ Vector((r * math.cos(a), r * math.sin(a), .132)) for a in ring], .004, 3, "metal", closed=True)
        for a in (0, 60, 120):
            t = Vector((.41 * math.cos(math.radians(a)), .41 * math.sin(math.radians(a)), .134))
            p.tube([there @ t, there @ Vector((-t.x, -t.y, .134))], .005, 3, "metal", caps=False)
    # Service end: isolator box, two lagged pipes, a flue hood.
    p.box((1.085, -.28, .68), (.08, .24, .34), "metal", 0)
    p.box((1.13, -.28, .7), (.02, .04, .1), "trim", 0)
    for y, r in ((.12, .035), (.26, .022)):
        p.tube(fillet([(1.03, y, .42), (1.2, y, .42), (1.2, y, 0)], .08, 3), r, 6, "trim")


def traffic_cone(p):
    p.box((0, 0, .02), (.4, .4, .04), "black", .012, 2)
    rings = [(.158, .04), (.15, .055), (.142, .07)]
    def r(z):
        return .142 + (.027 - .142) * (z - .07) / (.74 - .07)
    rings += [(r(.3), .3), (r(.3) + .003, .302), (r(.44) + .003, .438), (r(.44), .44), (r(.52), .52), (r(.52) + .003, .522), (r(.6) + .003, .598), (r(.6), .6),
              (r(.735), .735), (.022, .745), (.016, .74), (.012, .69)]
    names = ["red"] * 4 + ["white"] + ["red"] * 3 + ["white"] + ["red"] * 5
    p.lathe(rings, 18, "red", slots=names)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box((sx * .17, sy * .17, .003), (.05, .05, .006), "black", 0)


def striped_board(p, centre, size, step=.2):
    """Diagonal bands cut right round a plank, so no texture is needed."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    bmesh.ops.transform(bm, matrix=Matrix.Diagonal((*size, 1)), verts=bm.verts)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=.006, segments=1, affect="EDGES", profile=.5)
    across = Vector((1, 0, -1)).normalized()
    pitch = step * across.x
    reach = int((size[0] / 2 + size[2]) / step) + 1
    for k in range(-reach, reach + 1):
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=across * pitch * k, plane_no=across)
    red, white = p.slot("red"), p.slot("white")
    for f in bm.faces:
        f.material_index = red if math.floor(f.calc_center_median().dot(across) / pitch) % 2 else white
    p.add(bm, move(*centre))


def construction_barrier(p):
    # Folding A-frame: striped planks on both faces, tilted with the legs, and a warning light.
    lean = math.degrees(math.atan2(.24, 1.0))
    for face in (-1, 1):
        p.at = move(0, face * .28, .0065) @ turn("X", lean * face)
        for x in (-.52, .52):
            p.box((x, 0, .515), (.05, .03, 1.03), "metal", .005)
            p.box((x, 0, .015), (.07, .055, .03), "metal", 0)
        for z, high in ((.86, .24), (.48, .2)):
            striped_board(p, (0, face * .027, z), (1.25, .024, high))
        p.box((0, 0, .2), (1.0, .022, .04), "metal", .004)
        for x in (-.52, .52):
            for z in (.86, .48):
                p.cyl(.014, 0, .008, 6, "metal", move(x, face * .038, z) @ turn("X", -90 * face))
    p.at = Matrix.Identity(4)
    p.tube([(-.56, 0, 1.0), (.56, 0, 1.0)], .014, 6, "metal")
    for x in (-.52, .52):
        p.box((x, 0, .34), (.02, .4, .02), "metal", 0)
    p.box((.38, 0, 1.055), (.12, .07, .1), "metal", .01)
    p.cyl(.085, -.032, .032, 14, "red", move(.38, 0, 1.175) @ TO_FRONT, bevel=.012)
    p.lathe([(.092, -.012), (.1, -.012), (.1, .012), (.092, .012)], 14, "metal", move(.38, 0, 1.175) @ TO_FRONT, loop=True)


def vending_machine(p):
    w, d, h = 1.0, .78, 1.83
    front = -d / 2
    middle = .09 + h / 2 - .045
    p.box((0, .02, .045), (w - .08, d - .1, .09), "black", 0)
    p.box((0, 0, middle), (w, d, h - .09), "red", .022, 2,
          cuts=[((-.1, front, 1.24 - middle), (.7, .24, .98)), ((-.1, front, .36 - middle), (.6, .2, .2)), ((.375, front, 1.05 - middle), (.17, .03, .62))])
    # Lit display: glowing back, shelves, and rows of cans and bottles.
    p.box((-.1, front + .117, 1.24), (.7, .006, .98), "lamp", 0)
    for row, z in enumerate((.78, 1.09, 1.4)):
        p.box((-.1, front + .065, z - .01), (.7, .1, .02), "black", 0)
        p.box((-.1, front + .012, z - .012), (.7, .01, .035), "lamp", 0)
        for i in range(7):
            there = move(-.385 + i * .095, front + .065, z)
            slot = ("red", "black")[(i // 2 + row) % 2]
            if row == 1:
                p.lathe([(.027, 0), (.027, .135), (.02, .15)], 6, slot, there)
            else:
                p.lathe([(.028, 0), (.028, .13), (.011, .18), (.011, .215)], 5, slot, there)
    for x in (-.462, .262):     # frame round the window
        p.box((x, front - .006, 1.24), (.025, .02, 1.03), "black", 0)
    for z in (.738, 1.742):
        p.box((-.1, front - .006, z), (.7, .02, .025), "black", 0)
    # Collection flap, then the payment column.
    p.box((-.1, front + .05, .36), (.6, .012, .2), "black", 0, rot=turn("X", -14))
    p.box((-.1, front - .004, .475), (.64, .02, .03), "black", 0)
    p.box((.375, front + .011, 1.05), (.17, .01, .62), "black", 0)
    p.box((.375, front + .003, 1.28), (.12, .012, .07), "lamp", 0)
    for r in range(4):
        for c in range(3):
            p.box((.338 + c * .037, front + .003, 1.2 - r * .037), (.025, .012, .025), "lamp", 0)
    p.box((.375, front + .002, .98), (.11, .02, .05), "red", 0)
    p.box((.375, front - .002, .98), (.08, .02, .008), "black", 0)
    p.box((.375, front + .002, .88), (.11, .02, .09), "red", 0)
    p.box((.375, front - .004, .8), (.07, .02, .03), "red", 0)
    for i in range(6):          # cooling vents, front foot and back
        p.box((0, d / 2 + .002, .3 + i * .05), (.7, .012, .018), "black", 0)
    for i in range(3):
        p.box((-.1, front - .001, .15 + i * .03), (.6, .01, .012), "black", 0)


PROPS = {
    "FireHydrant": fire_hydrant, "LitterBin": litter_bin, "Bench": bench, "BusShelter": bus_shelter, "NewspaperBox": newspaper_box,
    "UtilityCabinet": utility_cabinet, "Dumpster": dumpster, "ParkingMeter": parking_meter, "Bollard": bollard, "BikeRack": bike_rack,
    "CafeSet": cafe_set, "RooftopAC": rooftop_ac, "TrafficCone": traffic_cone, "ConstructionBarrier": construction_barrier,
    "VendingMachine": vending_machine,
}


# ================================================================ export and checks
def bounds(obj):
    co = np.empty(len(obj.data.vertices) * 3, dtype=np.float32)
    obj.data.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    return co.min(0), co.max(0)


def report(obj):
    lo, hi = bounds(obj)
    size, tris = hi - lo, len(obj.data.polygons)
    slots = [m.name for m in obj.data.materials]
    flat = sum(1 for p in obj.data.polygons if p.area < 1e-8)
    print(f"[Prop] {obj.name:20s} {size[0]:.2f} wide x {size[2]:.2f} high x {size[1]:.2f} deep  {tris:5d} tris  slots {', '.join(slots)}"
          f"  low {lo[2]:.3f}  centre ({(lo[0] + hi[0]) / 2:.3f}, {(lo[1] + hi[1]) / 2:.3f})  zero-area {flat}")
    if not TRIS[0] <= tris <= TRIS[1] or len(slots) > MAX_SLOTS or abs(lo[2]) > .006 or flat:
        print(f"[Prop] WARNING: {obj.name} is outside the limits")


def export_fbx(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT, obj.name + ".fbx"), use_selection=True, object_types={"MESH", "EMPTY"}, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
        mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")


def verify():
    """Reads the raw FBX numbers, which is what Unity sees, then re-imports each file into Blender."""
    from io_scene_fbx import parse_fbx
    for name in PROPS:
        path = os.path.join(OUT, name + ".fbx")
        root, _ = parse_fbx.parse(path)
        find = lambda e, key: [c for c in e.elems if c.id == key]
        settings = {c.props[0].decode(): c.props[4:] for c in find(find(root, b"GlobalSettings")[0], b"Properties70")[0].elems}
        objects = find(root, b"Objects")[0]
        raw = np.array(find(find(objects, b"Geometry")[0], b"Vertices")[0].props[0]).reshape(-1, 3)
        model = find(objects, b"Model")[0]
        local = {c.props[0].decode(): [round(v, 4) for v in c.props[4:]] for c in find(model, b"Properties70")[0].elems if c.props[0].startswith(b"Lcl")}
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=path)
        obj = bpy.context.scene.objects[0]
        slots = [m.name for m in obj.data.materials]
        ok = len(bpy.context.scene.objects) == 1 and set(slots) <= ALLOWED
        print(f"[Verify] {name:20s} {'ok ' if ok else 'BAD'} unit {settings['UnitScaleFactor'][0]} up-axis {settings['UpAxis'][0]} "
              f"raw min {raw.min(0).round(3)} max {raw.max(0).round(3)} local {local} slots {slots} "
              f"blender size {tuple(round(v, 3) for v in obj.dimensions)} scale {tuple(round(v, 4) for v in obj.scale)}")


# ================================================================ previews
def linear(h):
    values = [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return [c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in values]


def show_material(name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.use_backface_culling = True     # as in Unity, so missing faces show up here
    shader = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    colour, metal, smooth, glow = LOOKS[name]
    shader.inputs["Base Color"].default_value = (*linear(colour), 1)
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = 1 - smooth
    if name == "glass":
        shader.inputs["Alpha"].default_value = .8
        mat.surface_render_method = "BLENDED"
    if glow:
        shader.inputs["Emission Color"].default_value = (1, 1, 1, 1)
        shader.inputs["Emission Strength"].default_value = glow
    return mat


def studio():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 24
    scene.render.resolution_x, scene.render.resolution_y = TILE
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("Sky")
    scene.world = world
    world.use_nodes = True
    nodes, links = world.node_tree.nodes, world.node_tree.links
    background = next(n for n in nodes if n.type == "BACKGROUND")
    where, split, ramp = nodes.new("ShaderNodeTexCoord"), nodes.new("ShaderNodeSeparateXYZ"), nodes.new("ShaderNodeValToRGB")
    links.new(where.outputs["Generated"], split.inputs[0])
    links.new(split.outputs["Z"], ramp.inputs[0])
    links.new(ramp.outputs[0], background.inputs[0])
    ramp.color_ramp.elements[0].color = (.16, .16, .165, 1)
    ramp.color_ramp.elements[1].color = (.3, .47, .8, 1)
    ramp.color_ramp.elements.new(.06).color = (.75, .8, .86, 1)
    background.inputs[1].default_value = .8
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.0
    sun.data.angle = .03
    sun.rotation_euler = (math.radians(44), math.radians(16), math.radians(-38))
    bpy.context.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=80)
    floor = bpy.context.object
    mat = bpy.data.materials.new("Floor")
    mat.use_nodes = True
    shader = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    tiles = mat.node_tree.nodes.new("ShaderNodeTexBrick")   # paving slabs, 0.5 m, to judge scale
    tiles.offset = 0
    tiles.inputs["Color1"].default_value, tiles.inputs["Color2"].default_value = (.27, .265, .25, 1), (.31, .305, .29, 1)
    tiles.inputs["Mortar"].default_value = (.12, .12, .115, 1)
    tiles.inputs["Scale"].default_value = 1
    tiles.inputs["Mortar Size"].default_value = .008
    tiles.inputs["Brick Width"].default_value = tiles.inputs["Row Height"].default_value = .5
    place = mat.node_tree.nodes.new("ShaderNodeTexCoord")
    mat.node_tree.links.new(place.outputs["Object"], tiles.inputs["Vector"])
    mat.node_tree.links.new(tiles.outputs["Color"], shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value = .8
    floor.data.materials.append(mat)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    camera.data.lens = 60
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    return camera


def shoot(camera, target, direction, distance, path):
    camera.location = target + Vector(direction).normalized() * distance
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def sheet(paths, columns, out):
    rows = math.ceil(len(paths) / columns)
    page = np.ones((rows * TILE[1], columns * TILE[0], 4), dtype=np.float32)
    for i, path in enumerate(paths):
        image = bpy.data.images.load(path)
        px = np.empty(TILE[0] * TILE[1] * 4, dtype=np.float32)
        image.pixels.foreach_get(px)
        r, c = rows - 1 - i // columns, i % columns
        page[r * TILE[1]:(r + 1) * TILE[1], c * TILE[0]:(c + 1) * TILE[0]] = px.reshape(TILE[1], TILE[0], 4)
        bpy.data.images.remove(image)
        os.remove(path)
    image = bpy.data.images.new("Sheet", page.shape[1], page.shape[0])
    image.pixels.foreach_set(page.ravel())
    image.filepath_raw, image.file_format = out, "PNG"
    image.save()
    print("[Prop] preview", out)


def previews(objects, suffix):
    camera = studio()
    views = {"front": (.55, -1, .42), "rear": (-.7, .9, .5)}
    for view, direction in views.items():
        paths = []
        for obj in objects:
            for other in objects:
                other.hide_render = other is not obj
            lo, hi = (Vector(v) for v in bounds(obj))
            path = os.path.join(OUT, f"_{obj.name}_{view}.png")
            shoot(camera, (lo + hi) / 2, direction, (hi - lo).length * 1.95 + .1, path)
            paths.append(path)
        half = math.ceil(len(paths) / 2) if len(paths) > 6 else len(paths)
        for k in range(0, len(paths), half):
            sheet(paths[k:k + half], min(3, len(paths)), os.path.join(OUT, f"sheet_{view}{suffix}{k // half + 1}.png"))
    if len(objects) == len(PROPS):      # everything side by side, to compare sizes
        spots, x = [], 0
        for i, obj in enumerate(objects):
            obj.hide_render = False
        rows = (["BusShelter", "CafeSet", "RooftopAC", "Dumpster"], ["VendingMachine", "UtilityCabinet", "BikeRack", "Bench", "ConstructionBarrier"],
                ["NewspaperBox", "ParkingMeter", "LitterBin", "FireHydrant", "Bollard", "TrafficCone"])
        for r, names in enumerate(rows):
            chosen = [bpy.data.objects[n] for n in names]
            gap = (.6, .6, .9)[r]
            total = sum(o.dimensions.x for o in chosen) + gap * (len(chosen) - 1)
            x = -total / 2
            for o in chosen:
                o.location = (x + o.dimensions.x / 2, (3.4, .9, -1.0)[r], 0)
                x += o.dimensions.x + gap
        bpy.context.scene.render.resolution_x, bpy.context.scene.render.resolution_y = 1600, 800
        camera.data.lens = 33
        shoot(camera, Vector((0, 1.2, .8)), (.12, -1, .33), 12.5, os.path.join(OUT, "lineup.png"))


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    os.makedirs(OUT, exist_ok=True)
    if "--verify" in args:
        return verify()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    objects = []
    for name in args or PROPS:
        prop = Prop(name)
        PROPS[name](prop)
        obj = prop.build()
        report(obj)
        export_fbx(obj)
        objects.append(obj)
    previews(objects, "_part" if args else "_")


main()
