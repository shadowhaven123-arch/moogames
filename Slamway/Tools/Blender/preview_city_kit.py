"""Puts the kit together the way the game does and takes pictures of it: blender -b --python preview_city_kit.py -- [styles]"""
import math
import os
import random
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_city_kit as kit

OUT = os.environ.get("KIT_PREVIEW", os.path.join(kit.ROOT, "Tools", "Previews"))
BAY, FLOOR, STREET, UNIT, TILE = kit.BAY, kit.FLOOR, kit.STREET, kit.UNIT, kit.TILE


def look(style, night):
    m = bpy.data.materials.new(style)
    m.use_nodes = True
    t = m.node_tree
    b = t.nodes["Principled BSDF"]
    def image(end, colour):
        n = t.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(os.path.join(kit.TEXTURES, style + end + ".png"))
        n.image.colorspace_settings.name = "sRGB" if colour else "Non-Color"
        n.image.alpha_mode = "CHANNEL_PACKED"
        return n
    c, n, k = image("", True), image("_N", False), image("_M", False)
    t.links.new(c.outputs[0], b.inputs["Base Color"])
    nm = t.nodes.new("ShaderNodeNormalMap")
    t.links.new(n.outputs[0], nm.inputs["Color"])
    t.links.new(nm.outputs[0], b.inputs["Normal"])
    s = t.nodes.new("ShaderNodeSeparateColor")
    t.links.new(k.outputs[0], s.inputs[0])
    t.links.new(s.outputs[0], b.inputs["Metallic"])
    inv = t.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1
    t.links.new(k.outputs[1], inv.inputs[1])
    t.links.new(inv.outputs[0], b.inputs["Roughness"])
    if night and style != "Signs":
        e = image("_E", True)
        t.links.new(e.outputs[0], b.inputs["Emission Color"])
        b.inputs["Emission Strength"].default_value = 2.1
    return m


class Heap:
    """Joins placed pieces into one mesh."""
    def __init__(self): self.v, self.uv, self.n, self.count = [], [], [], 0

    def put(self, piece, at, right, out, uv=(0, 0), stretch=None, ends=0, length=0):
        up = np.array((0, 0, 1.0))
        for pts, st, ns in piece:
            p = np.array(pts, float)
            if stretch:   # mitred ends, as for cornices
                p[:, 0] = np.where(p[:, 0] < 1, -p[:, 1], stretch + p[:, 1])
            elif ends:    # ledges and piers at the building's corners run on to meet the next wall
                a, b = p[:, 0] < .002, p[:, 0] > length - .002
                p[:, 0] = np.where(a & bool(ends & 1), -p[:, 1], np.where(b & bool(ends & 2), length + p[:, 1], p[:, 0]))
            self.v += [at + right * q[0] + out * q[1] + up * q[2] for q in p]
            st = [(q[0], s[1] / 1) for q, s in zip(p, st)] if stretch else st
            self.uv += [((a + uv[0]) / TILE, (b + uv[1]) / TILE) for a, b in st]
            self.n += [right * q[0] + out * q[1] + up * q[2] for q in ns]
            self.count += 1

    def make(self, name, mat):
        me = bpy.data.meshes.new(name)
        faces = []
        for i in range(self.count):
            a, b, c = self.v[i * 4:i * 4 + 3]
            if np.allclose(a, b): b = c; c = self.v[i * 4 + 3]
            f = np.dot(np.cross(b - a, c - a), sum(self.n[i * 4:i * 4 + 4])) > 0
            faces.append([i * 4 + j for j in (range(4) if f else range(3, -1, -1))])
        me.from_pydata([tuple(v) for v in self.v], [], faces)
        l = me.uv_layers.new()
        for loop in me.loops: l.data[loop.index].uv = self.uv[loop.vertex_index]
        for p in me.polygons: p.use_smooth = True
        me.normals_split_custom_set([tuple(self.n[x.vertex_index]) for x in me.loops])
        me.materials.append(mat)
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)


def pieces(style):
    got = {}
    def take(name, fn):
        w = kit.Wall(); w.photo = False; fn(w); got[name] = w.lo
    take("Bay", lambda w: kit.bay(w, style, random.Random(1)))
    for n in range(4): take("Street%d" % n, lambda w: kit.unit(w, style, n, random.Random(1)))
    take("Cornice", lambda w: kit.cornice(w, style, False))
    keep = kit.Wall.mesh
    for n in kit.ROOF:
        kit.Wall.mesh = lambda self, name: self.lo
        got[n] = kit.roof_piece(n)
    kit.Wall.mesh = keep
    return got


def building(heap, signs, k, style, corner, bays, deep, floors, rng, far=False):
    """corner is the front left, facing -Y."""
    wide = bays * BAY
    faces = [(np.array((0, 0.0)), (1, 0), (0, -1), bays), (np.array((wide, 0.0)), (0, 1), (1, 0), deep), (np.array((wide, deep * BAY)), (-1, 0), (0, 1), bays), (np.array((0, deep * BAY)), (0, -1), (-1, 0), deep)]
    for f, (o, r, u, n) in enumerate(faces):
        at = np.array((corner[0] + o[0], corner[1] + o[1], 0.0)); r = np.array((*r, 0.0)); u = np.array((*u, 0.0))
        last = -1
        for i in range(n // 2):
            pick = rng.choice([x for x in ((0, 1, 2, 3) if f == 0 else (3, 3, 1, 3)) if x != last or f]); last = pick
            heap.put(k["Street%d" % pick], at + r * (i * UNIT), r, u, (pick * UNIT, 0), None, (i == 0) + 2 * (i == n // 2 - 1), UNIT)
            if style in ("Stone", "Brick", "Concrete") and pick < 2 and rng.random() < .7:
                s = rng.randrange(32); x, z = s % 2 * 5.2, s // 2 * .65
                p = [(.4, .215, 3.56), (5.6, .215, 3.56), (5.6, .215, 4.21), (.4, .215, 4.21)]
                e = .02
                signs.put([(p, [(x + e, z + e), (x + 5.2 - e, z + e), (x + 5.2 - e, z + .65 - e), (x + e, z + .65 - e)], [(0, 1, 0)] * 4)], at + r * (i * UNIT), r, u)
                if style != "Concrete" and rng.random() < .35: heap.put(k["Awning"], at + r * (i * UNIT + 3) , r, u)
        a, b = rng.randrange(8), rng.randrange(4)
        for i in range(n):
            for l in range(floors):
                heap.put(k["Bay"], at + r * (i * BAY) + np.array((0, 0, STREET + l * FLOOR)), r, u, ((i + a) % 8 * BAY, kit.Z_FLOORS + (l + b) % 4 * FLOOR), None, (i == 0) + 2 * (i == n - 1), BAY)
        heap.put(k["Cornice"], at + np.array((0, 0, STREET + floors * FLOOR)), r, u, (0, kit.Z_CORNICE), n * BAY)
        if f == 0 and style in ("Brick", "Works") and rng.random() < .8:
            x = rng.randrange(1, max(2, n - 1)) * BAY + 1.5
            for l in range(floors): heap.put(k["FireEscape"], at + r * x + np.array((0, 0, STREET + l * FLOOR + .3)), r, u)
    top = STREET + floors * FLOOR
    c = np.array((corner[0] + wide / 2, corner[1] + deep * BAY / 2, top))
    X, Y = np.array((1.0, 0, 0)), np.array((0, -1.0, 0))
    heap.put([([(-wide / 2, -deep * 1.5, .35), (wide / 2, -deep * 1.5, .35), (wide / 2, deep * 1.5, .35), (-wide / 2, deep * 1.5, .35)], [(0, 22.5), (9, 22.5), (9, 23.1), (0, 23.1)], [(0, 0, 1)] * 4)], c, X, Y)
    for n, x, y in (("Hut", .1, -.1), ("Tank" if floors < 12 else "Cooler", -.3, .2), ("Vents", .33, .25), ("Duct", -.1, .3)):
        heap.put(k[n], c + X * x * wide + Y * y * deep * 3 + np.array((0, 0, .35)), X, Y)


def scene(style, night, view):
    kit.reset(); kit.gpu()
    s = bpy.context.scene
    rng = random.Random(4)
    used = []
    k, heap, signs = pieces(style), Heap(), Heap()
    x = 0
    size = {"Glass": 14, "Stone": 9, "Brick": 5, "Concrete": 7, "Works": 3}[style]
    for bays, more in ((6, 0), (8, 2), (4, -1), (6, 1)):
        building(heap, signs, k, style, (x, 0), bays, 4, size + more, rng); x += bays * BAY + .05
    building(heap, signs, k, style, (0 - 7 - 18, 0), 6, 4, size + 1, rng)
    heap.make("City", look(style, night))
    if signs.count: signs_scale(signs).make("Signs", look("Signs", night))
    g = bpy.data.materials.new("Ground"); g.use_nodes = True
    g.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.045, .045, .045, 1)
    g.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = .35 if night else .8
    bpy.ops.mesh.primitive_plane_add(size=600); bpy.context.object.data.materials.append(g)
    p = bpy.data.materials.new("Walk"); p.use_nodes = True
    p.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.17, .165, .155, 1)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(40, -3.2, .05)); bpy.context.object.scale = (200, 6.4, .1); bpy.context.object.data.materials.append(p)
    w = bpy.data.worlds.new("Sky"); s.world = w; w.use_nodes = True
    n = w.node_tree
    if night:
        n.nodes["Background"].inputs[0].default_value = (.010, .014, .03, 1)
        for i in range(-1, 6):
            l = bpy.data.lights.new("l", "POINT"); l.energy = 900; l.color = (1, .72, .42); l.shadow_soft_size = .3
            o = bpy.data.objects.new("l", l); o.location = (i * 24 - 6, -7.5, 8); s.collection.objects.link(o)
    else:
        sky = n.nodes.new("ShaderNodeTexSky"); n.links.new(sky.outputs[0], n.nodes["Background"].inputs[0]); n.nodes["Background"].inputs[1].default_value = .12
        try: sky.sun_disc = False
        except Exception: pass
        l = bpy.data.lights.new("sun", "SUN"); l.energy = 4.5; l.angle = .01; l.color = (1, .91, .78)
        o = bpy.data.objects.new("sun", l); o.rotation_euler = (math.radians(50), 0, math.radians(-40)); s.collection.objects.link(o)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); s.collection.objects.link(cam); s.camera = cam
    from mathutils import Vector
    at, to, lens = {"street": ((-24, -14, 2.2), (34, -1, 9), 20), "close": ((9, -13, 1.9), (17, 0, 5.2), 26)}[view]
    cam.location = at; cam.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler(); cam.data.lens = lens; cam.data.clip_end = 2000
    s.cycles.samples, s.cycles.use_denoising, s.cycles.max_bounces = 48, True, 4
    s.render.resolution_x, s.render.resolution_y = 1280, 720
    s.view_settings.view_transform = "AgX"; s.view_settings.exposure = .6 if night else .15
    s.render.image_settings.file_format = "PNG"
    os.makedirs(OUT, exist_ok=True)
    s.render.filepath = os.path.join(OUT, "Kit%s_%s_%s.png" % (style, view, "night" if night else "day"))
    bpy.ops.render.render(write_still=True)
    print("[Kit] preview", s.render.filepath, "quads", heap.count)


def signs_scale(h):
    h.uv = [(a * TILE / 10.4, b * TILE / 10.4) for a, b in h.uv]
    return h


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for style in [a for a in args if a in kit.STYLES] or kit.STYLES:
        for night, view in ((False, "street"), (False, "close"), (True, "street")): scene(style, night, view)
