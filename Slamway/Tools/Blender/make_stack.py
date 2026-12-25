"""The chimney that comes down in Meridian City, and everything round it. For Blender 5.3:

    blender -b --factory-startup -P make_stack.py -- [textures] [models] [previews] [names...]

Run Tools/Textures/stack_textures.py first. 'textures' then prints the signs and renders the rubble. With no words it does all three.
Models face -Y, which becomes +Z in Unity. The stack falls that way. Slots: stack, brick, kit, rubble, arrow, red, amber, dark."""
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Textures"))
from stack_textures import BANDS, BRICK_METRES, KIT_METRES, png, step  # noqa: E402

# ---- settings --------------------------------------------------
MODELS = os.path.join(ROOT, "Assets", "Art", "Models", "Stack")
TEXTURES = os.path.join(ROOT, "Assets", "Art", "Textures", "Surfaces")
PREVIEWS = os.path.join(ROOT, "preview")
TALL, FOOT, PIECES = 96.0, 3.0, 8           # metres, metres of base that stays standing, falling sections
SIDES = 32
WRAP = 28.0                                 # metres of texture round the stack, a whole number of repeats
RUBBLE_METRES = 4.0
LIE = (8.0, 98.0)                           # where the fallen stack lies, metres from its foot
# ----------------------------------------------------------------


def radius(z):
    """Outside of the shaft. It narrows faster near the foot."""
    t = z / TALL
    return 4.6 - 2.3 * t + .4 * t * t


class Mesh:
    """Collects faces with a material and UVs in metres."""

    def __init__(self, name):
        self.name, self.v, self.f, self.uv, self.m, self.slots, self.rng = name, [], [], [], [], [], random.Random(name)

    def slot(self, s):
        if s not in self.slots:
            self.slots.append(s)
        return self.slots.index(s)

    def face(self, points, uvs, slot):
        n = len(self.v)
        self.v += [tuple(p) for p in points]
        self.f.append(tuple(range(n, n + len(points))))
        self.uv.append(uvs)
        self.m.append(self.slot(slot))

    def solid(self, bm, slot, band=None, place=None):
        """Adds a closed bmesh, with UVs laid flat along each face's main direction."""
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        place = place or Matrix.Identity(4)
        shift = self.rng.uniform(0, 8)
        for f in bm.faces:
            n = f.normal
            a = max(range(3), key=lambda i: abs(n[i]))
            pts = [v.co.copy() for v in f.verts]
            flat = [(p.y * (1 if n.x > 0 else -1), p.z) if a == 0 else (p.x * (-1 if n.y > 0 else 1), p.z) if a == 1 else (p.x, p.y) for p in pts]
            if band:
                low, high = BANDS[band]
                vs = [v for _, v in flat]
                span = max(vs) - min(vs)
                room = high - low - .04
                squash = min(1, room / max(span, 1e-6))
                start = low + .02 + (self.rng.uniform(0, room - span) if span < room and span < .5 * room else 0)
                flat = [(u + shift, start + (v - min(vs)) * squash) for u, v in flat]
            else:
                flat = [(u + shift, v + shift * .7) for u, v in flat]
            scale = KIT_METRES if slot == "kit" else RUBBLE_METRES if slot == "rubble" else 1 if slot in ("arrow", "red", "amber", "dark") else 1
            self.face([place @ p for p in pts], [(u / scale, v / scale) if slot in ("kit", "rubble") else (u, v) for u, v in flat], slot)
        bm.free()

    def box(self, centre, size, slot="kit", band="steel", turn=None, chamfer=0.0, place=None):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1)
        for v in bm.verts:
            v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
        if chamfer:
            bmesh.ops.bevel(bm, geom=bm.edges[:], offset=chamfer, segments=1, affect="EDGES", clamp_overlap=True)
        self.solid(bm, slot, band if slot == "kit" else None, (place or Matrix.Identity(4)) @ Matrix.Translation(centre) @ (turn or Matrix.Identity(4)))

    def bar(self, a, b, wide, slot="kit", band="steel", sides=4):
        """A straight member between two points."""
        a, b = Vector(a), Vector(b)
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=sides, radius1=wide / 2 * (1.41 if sides == 4 else 1), radius2=wide / 2 * (1.41 if sides == 4 else 1), depth=(b - a).length)
        if sides == 4:
            bmesh.ops.rotate(bm, verts=bm.verts, matrix=Matrix.Rotation(math.pi / 4, 3, "Z"))
        self.solid(bm, slot, band if slot == "kit" else None, Matrix.Translation((a + b) / 2) @ (b - a).to_track_quat("Z", "Y").to_matrix().to_4x4())

    def build(self, smooth=38):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.v, [], self.f)
        uv = me.uv_layers.new(name="UVMap")
        uv.data.foreach_set("uv", [c for f in self.uv for p in f for c in p])
        for s in self.slots:
            me.materials.append(material(s))
        me.polygons.foreach_set("material_index", self.m)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0005)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
        bm.to_mesh(me)
        bm.free()
        me.shade_smooth()
        me.set_sharp_from_angle(angle=math.radians(smooth))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(ob)
        for kind, opts in (("WEIGHTED_NORMAL", dict(keep_sharp=True)), ("TRIANGULATE", dict(keep_custom_normals=True))):
            mod = ob.modifiers.new(kind, kind)
            for k, v in opts.items():
                setattr(mod, k, v)
        new = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        ob.modifiers.clear()
        ob.data = new
        new.name = self.name
        size = [max(p[i] for p in self.v) - min(p[i] for p in self.v) for i in range(3)]
        print(f"[Stack] {self.name}: {len(new.polygons)} triangles, {', '.join(self.slots)}, {size[0]:.1f} x {size[1]:.1f} x {size[2]:.1f} m")
        return ob


# ---------------------------------------------------------------- materials, for the previews
def material(slot):
    if slot in bpy.data.materials:
        return bpy.data.materials[slot]
    m = bpy.data.materials.new(slot)
    m.use_nodes = True
    t = m.node_tree
    shader = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    flat = {"arrow": ((1, .42, .0), 1.2), "red": ((1, .03, .01), 6), "amber": ((1, .32, .01), 6), "dark": ((.012, .012, .014), 0)}
    if slot in flat:
        c, glow = flat[slot]
        shader.inputs["Base Color"].default_value = (*c, 1)
        shader.inputs["Emission Color"].default_value = (*c, 1)
        shader.inputs["Emission Strength"].default_value = glow
        return m
    name, scale = {"stack": ("SootBrick", 1 / BRICK_METRES), "brick": ("SootBrick", 1 / BRICK_METRES), "kit": ("StackKit", 1), "rubble": ("StackRubble", 1)}[slot]
    def picture(file, colour, sx, sy):
        path = os.path.join(TEXTURES, file)
        if not os.path.exists(path):
            return None
        tex, at, uv = t.nodes.new("ShaderNodeTexImage"), t.nodes.new("ShaderNodeMapping"), t.nodes.new("ShaderNodeTexCoord")
        tex.image = bpy.data.images.load(path, check_existing=True)
        tex.image.alpha_mode = "CHANNEL_PACKED"
        if not colour:
            tex.image.colorspace_settings.name = "Non-Color"
        at.inputs["Scale"].default_value = (sx, sy, 1)
        t.links.new(uv.outputs["UV"], at.inputs[0])
        t.links.new(at.outputs[0], tex.inputs[0])
        return tex
    base = picture(name + ".png", True, scale, scale)
    if not base:
        return m
    out = base.outputs[0]
    if slot == "stack":
        grime = picture("StackGrime_M.png", False, 1 / WRAP, 1 / TALL)
        times = t.nodes.new("ShaderNodeVectorMath")
        times.operation = "MULTIPLY"
        twice = t.nodes.new("ShaderNodeVectorMath")
        twice.operation = "SCALE"
        twice.inputs["Scale"].default_value = 2
        t.links.new(base.outputs[0], times.inputs[0]); t.links.new(grime.outputs[0], times.inputs[1]); t.links.new(times.outputs[0], twice.inputs[0])
        out = twice.outputs[0]
    t.links.new(out, shader.inputs["Base Color"])
    rough = t.nodes.new("ShaderNodeMath")
    rough.operation = "SUBTRACT"
    rough.inputs[0].default_value = 1
    t.links.new(base.outputs[1], rough.inputs[1]); t.links.new(rough.outputs[0], shader.inputs["Roughness"])
    bumps = picture(name + "_N.png", False, scale, scale)
    if bumps:
        n = t.nodes.new("ShaderNodeNormalMap")
        t.links.new(bumps.outputs[0], n.inputs["Color"]); t.links.new(n.outputs[0], shader.inputs["Normal"])
    return m


# ---------------------------------------------------------------- the stack
def spot(z, a, r=None):
    r = radius(z) if r is None else r
    return Vector((r * math.sin(a), -r * math.cos(a), z))


def tear(joint, k):
    """How far the broken edge between two sections is from level at one of the sides, in whole courses of brick."""
    a = 2 * math.pi * k / (SIDES * 2)
    n = noise.noise((math.cos(a) * 1.6 + joint * 7.3, math.sin(a) * 1.6, joint * 3.1)) * 2.2 + noise.noise((math.cos(a) * 6 + joint, math.sin(a) * 6, 5.5)) * 1.1
    return round(n / .23) * .23


def shaft(mesh, z0, z1, rings, low=None, high=None, inside=0.0, at=0.0):
    """A length of chimney. low and high say how torn its ends are. inside gives it a wall that thick."""
    n = SIDES * 2 if low or high else SIDES
    def z_at(j, k):
        t = j / rings
        z = z0 + (z1 - z0) * t
        if low and j == 0: z += low(k % n)
        if high and j == rings: z += high(k % n)
        return z
    for j in range(rings):
        for k in range(n):
            a, b = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n
            zs = [z_at(j, k), z_at(j, k + 1), z_at(j + 1, k + 1), z_at(j + 1, k)]
            us = [WRAP * k / n, WRAP * (k + 1) / n, WRAP * (k + 1) / n, WRAP * k / n]
            up = Vector((0, 0, at))
            out = [spot(zs[0], a) - up, spot(zs[1], b) - up, spot(zs[2], b) - up, spot(zs[3], a) - up]
            mesh.face(out, list(zip(us, zs)), "stack")
            if not inside: continue
            inn = [spot(z, ang, radius(z) - inside) - up for z, ang in zip(zs, (a, b, b, a))]
            mesh.face(inn[::-1], [(u, 90 + v % 4) for u, v in zip(us, zs)][::-1], "stack")     # sooty inside
            if j == 0: mesh.face([out[1], out[0], inn[0], inn[1]], [(us[1], 0), (us[0], 0), (us[0], inside), (us[1], inside)], "brick")
            if j == rings - 1: mesh.face([out[3], out[2], inn[2], inn[3]], [(us[0], 0), (us[1], 0), (us[1], inside), (us[0], inside)], "brick")


def ring(mesh, z, wide, thick, at=0.0, slot="kit", band="steel", n=SIDES):
    """An iron strap, or a course of brick that sticks out."""
    r = radius(z)
    v0 = BANDS[band][0] + .3 if slot == "kit" else z
    for k in range(n):
        a, b = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n
        lo, hi, up = z - wide / 2, z + wide / 2, Vector((0, 0, at))
        q = [spot(lo, a, r - .1) - up, spot(lo + thick * .3, a, r + thick) - up, spot(hi - thick * .3, a, r + thick) - up, spot(hi, a, r - .1) - up]
        p = [spot(lo, b, r - .1) - up, spot(lo + thick * .3, b, r + thick) - up, spot(hi - thick * .3, b, r + thick) - up, spot(hi, b, r - .1) - up]
        ys = [0, thick, thick + wide, wide + 2 * thick]
        s = KIT_METRES if slot == "kit" else 1
        for i in range(3):
            uv = [(WRAP * k / n / s, (v0 + ys[i]) / s), (WRAP * (k + 1) / n / s, (v0 + ys[i]) / s), (WRAP * (k + 1) / n / s, (v0 + ys[i + 1]) / s), (WRAP * k / n / s, (v0 + ys[i + 1]) / s)]
            mesh.face([q[i], p[i], p[i + 1], q[i + 1]], uv, slot)


def dressing(mesh, z0, z1, at=0.0):
    """Iron straps, ladder and lamps between two heights."""
    for k in range(19):
        z = 6 + k * 5.0
        if z0 <= z < z1 - .3 and z < TALL - 5: ring(mesh, z, .16, .045, at)
    # The ladder runs up the back, away from the way it falls.
    up = Vector((0, 0, at))
    for x in (-.24, .24):
        lo, hi = max(z0, 4.2), min(z1, TALL - 1)
        if hi > lo:
            for a, b in zip(np.arange(lo, hi, 6), list(np.arange(lo + 6, hi, 6)) + [hi]):
                mesh.bar(Vector((x, radius(a) + .3, a)) - up, Vector((x, radius(b) + .3, b)) - up, .055)
    z = math.ceil(max(z0, 4.5))
    while z < min(z1, TALL - 1):
        mesh.box((0, radius(z) + .3, z - at), (.48, .04, .04))
        if z % 3 == 0:
            for x in (-.24, .24): mesh.box((x, radius(z) + .15, z - at), (.05, .34, .05))
        z += 1
    if z1 >= TALL:
        for z, out in ((TALL - 4.2, .16), (TALL - 3.9, .3), (TALL - 1.1, .22), (TALL - .5, .34)): ring(mesh, z, .5, out, at, "stack")
        for k in range(16):
            a = 2 * math.pi * k / 16
            mesh.box(spot(TALL - 2.6, a, radius(TALL - 2.6) + .1) - up, (.34, .3, 2.0), "brick", turn=Matrix.Rotation(a, 4, "Z"))
        for k in range(4):
            a = 2 * math.pi * (k + .5) / 4
            mesh.bar(spot(TALL - 1, a, radius(TALL) + .1) - up, spot(TALL + 2.6, a, radius(TALL) + .1) - up, .05, sides=5)
    for z in (50.0, 90.5):
        if not z0 <= z < z1: continue
        for k in range(4):
            a = 2 * math.pi * (k + .5) / 4
            mesh.box(spot(z, a, radius(z) + .2) - up, (.3, .3, .1), turn=Matrix.Rotation(a, 4, "Z"))
            mesh.box(spot(z + .22, a, radius(z) + .2) - up, (.24, .24, .34), "red", turn=Matrix.Rotation(a, 4, "Z"), chamfer=.05)


def base(mesh, top):
    """The octagonal brick foot with a stone cap and an iron door."""
    r = radius(0) + .75
    def corner(k, rr, z): a = math.pi / 4 * (k + .5); return Vector((rr * math.sin(a), -rr * math.cos(a), z))
    side = 2 * r * math.sin(math.pi / 8)
    for k in range(8):
        for lo, hi, rr, slot in ((-1.0, .5, r + .18, "kit"), (.5, top - .45, r, "brick"), (top - .45, top, r + .2, "kit")):
            q = [corner(k, rr, lo), corner(k + 1, rr, lo), corner(k + 1, rr, hi), corner(k, rr, hi)]
            c0 = BANDS["concrete"][0] / KIT_METRES
            mesh.face(q, [(k * side, lo), ((k + 1) * side, lo), ((k + 1) * side, hi), (k * side, hi)] if slot == "brick" else
                      [(k * side / 8, c0 + .01), ((k + 1) * side / 8, c0 + .01), ((k + 1) * side / 8, c0 + .01 + min(hi - lo, 1.3) / 8), (k * side / 8, c0 + .01 + min(hi - lo, 1.3) / 8)], slot)
            inner = r - 1.2 if slot == "kit" and hi == top else rr - .3
            mesh.face([corner(k, rr, hi), corner(k + 1, rr, hi), corner(k + 1, inner, hi), corner(k, inner, hi)], [(0, c0 + .05), (side / 8, c0 + .05), (side / 8, c0 + .1), (0, c0 + .1)], "kit")
            if hi == top: mesh.face([corner(k + 1, rr, lo), corner(k, rr, lo), corner(k, r - .1, lo), corner(k + 1, r - .1, lo)], [(0, c0 + .05), (side / 8, c0 + .05), (side / 8, c0 + .08), (0, c0 + .08)], "kit")


def standing():
    m = Mesh("StackStanding")
    base(m, 4.0)
    shaft(m, 3.9, TALL, 16)
    n = SIDES
    for k in range(n):      # the mouth
        a, b = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n
        r = radius(TALL)
        m.face([spot(TALL, a), spot(TALL, b), spot(TALL, b, r - .5), spot(TALL, a, r - .5)], [(k, 95), (k + 1, 95), (k + 1, 94.5), (k, 94.5)], "stack")
        m.face([spot(TALL, a, r - .5), spot(TALL, b, r - .5), spot(TALL - 4, b, r - .5), spot(TALL - 4, a, r - .5)], [(k, 95), (k + 1, 95), (k + 1, 91), (k, 91)], "dark")
    dressing(m, 0, TALL)
    return m


def section(i):
    m = Mesh(f"StackSection{i}")
    step_ = (TALL - FOOT) / PIECES
    z0, z1 = FOOT + i * step_, FOOT + (i + 1) * step_
    shaft(m, z0, z1, 4, lambda k: tear(i, k), None if i == PIECES - 1 else lambda k: tear(i + 1, k), .55, z0)
    dressing(m, z0 + .6, z1 if i == PIECES - 1 else z1 - .6, z0)
    return m


# ---------------------------------------------------------------- what is left
def lump(rng, size, flat=.6):
    """A broken block of brickwork."""
    bm = bmesh.new()
    pts = [Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) for _ in range(11)]
    for p in pts:
        p.x = max(-.72, min(.72, p.x)); p.y = max(-.72, min(.72, p.y)); p.z = max(-.6, min(.6, p.z))      # keeps some flat faces from the wall it was
        bm.verts.new((p.x * size, p.y * size * rng.uniform(.75, 1), p.z * size * flat))
    out = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bmesh.ops.delete(bm, geom=list({g for g in out["geom_interior"] + out["geom_unused"] if isinstance(g, bmesh.types.BMVert)}), context="VERTS")
    bmesh.ops.dissolve_limit(bm, angle_limit=.12, verts=bm.verts, edges=bm.edges)
    return bm


def shell(mesh, rng, r, arc, long, place, thick=.55):
    """A curved piece of the chimney's wall with torn edges."""
    na, nl = max(4, int(arc / .16)), max(3, int(long / .8))
    seed = rng.uniform(0, 90)
    def edge(i, j):
        a, l = i / na, j / nl
        da = noise.noise((l * long * .9 + seed, 0, 3)) * .22 if i in (0, na) else 0
        dl = round(noise.noise((a * arc * 2.4 + seed, 9, 1)) * 1.5 / .23) * .23 if j in (0, nl) else 0
        return (a - .5) * arc + da, (l - .5) * long + dl
    def p(i, j, rr):
        a, l = edge(i, j)
        return place @ Vector((rr * math.sin(a), l, rr * math.cos(a) - r))
    u0 = rng.uniform(0, 28)
    v0 = rng.uniform(5, 60)
    for i in range(na):
        for j in range(nl):
            o = [p(i, j, r), p(i + 1, j, r), p(i + 1, j + 1, r), p(i, j + 1, r)]
            n = [p(i, j, r - thick), p(i + 1, j, r - thick), p(i + 1, j + 1, r - thick), p(i, j + 1, r - thick)]
            uv = [(u0 + edge(*c)[0] * r, v0 + edge(*c)[1]) for c in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))]
            mesh.face(o, uv, "stack")
            mesh.face(n[::-1], [(u, 90 + v % 4) for u, v in uv][::-1], "stack")
            def side(a, b, c, d): mesh.face([a, b, c, d], [(0, 0), ((a - b).length, 0), ((a - b).length, thick), (0, thick)], "brick")
            if i == 0: side(o[3], o[0], n[0], n[3])
            if i == na - 1: side(o[1], o[2], n[2], n[1])
            if j == 0: side(o[0], o[1], n[1], n[0])
            if j == nl - 1: side(o[2], o[3], n[3], n[2])


def hoop(mesh, rng, r, centre, turn):
    """A sprung iron strap."""
    pts, n, arc = [], 22, rng.uniform(3.2, 5.2)
    for k in range(n + 1):
        a = arc * k / n
        rr = r * (1 + .25 * math.sin(a * 1.7 + r) + .12 * k / n)
        pts.append(Vector(centre) + turn @ Vector((rr * math.cos(a), rr * math.sin(a), .5 * math.sin(a * 2.3))))
    s0 = (BANDS["steel"][0] + .3) / KIT_METRES
    for k in range(n):
        d = turn @ Vector((0, 0, .08))
        for sign in (1, -1):
            q = [pts[k] - d, pts[k + 1] - d, pts[k + 1] + d, pts[k] + d][::sign]
            mesh.face(q, [(k * .06, s0), (k * .06 + .06, s0), (k * .06 + .06, s0 + .02), (k * .06, s0 + .02)][::sign], "kit")


def heap_height(along, across, seed=0.0):
    """The rubble's top, metres above the road. along runs from the stack's foot to its tip."""
    half = 5.6 - .022 * (along - 20) + 1.7 * noise.noise((along * .11, 3 + seed, 0)) + .8 * noise.noise((along * .45, 8 + seed, across * .1))
    t = abs(across) / max(half, 1)
    body = (1 - min(t, 1) ** 1.8) * (3.5 - .014 * (along - 20))
    body *= .82 + .55 * noise.noise((along * .16, across * .2, 1.3 + seed)) + .3 * noise.noise((along * .5, across * .5, 6))
    spill = max(0, 1 - max(0, t - .8) / .75) * .20
    ends = min(1, (along - LIE[0]) / 4, (LIE[1] - along) / 5)
    return (max(body, 0) + spill + .10 * noise.noise((along * 1.4, across * 1.4, 2))) * max(0, ends) - .12


def rubble(part):
    """The fallen stack in three lengths: beside the foot, across the road, and where the top came down."""
    a0, a1 = ((8, 26), (26, 70), (70, 98))[part]
    m = Mesh("StackRubble" + "ABC"[part])
    rng = random.Random(90 + part)
    d = .8
    na, nc = round((a1 - a0) / d), round(20 / d)
    def p(i, j):
        al, ac = a0 + i * (a1 - a0) / na, -10 + j * 20 / nc
        return Vector((ac, -al, heap_height(al, ac) if 0 < j < nc else -.3))
    for i in range(na):
        for j in range(nc):
            q = [p(i, j), p(i, j + 1), p(i + 1, j + 1), p(i + 1, j)]
            if max(v.z for v in q) < -.02: continue
            m.face(q[::-1], [(v.x / RUBBLE_METRES, v.y / RUBBLE_METRES) for v in q][::-1], "rubble")
    road = part == 1
    def any_turn(tip=.5): return Matrix.Rotation(rng.uniform(0, 6.28), 4, "Z") @ Matrix.Rotation(rng.gauss(0, tip), 4, "X") @ Matrix.Rotation(rng.gauss(0, tip), 4, "Y")
    # Big curved slabs of wall, some still standing up on edge.
    count = (5, 15, 9)[part]
    for k in range(count):
        al = a0 + 2.5 + (a1 - a0 - 5) * (k + rng.uniform(.2, .8)) / count
        ac = rng.uniform(-2.6, 2.6)
        r = radius(al)
        up = rng.random() < .45
        arc = rng.uniform(.7, 1.5) if up else rng.uniform(1.1, 2.3)
        lean = rng.choice((-1, 1)) * rng.uniform(.7, 1.25) if up else rng.gauss(0, .3)
        place = Matrix.Translation((ac, -al, heap_height(al, ac) + (rng.uniform(.5, 1.5) if up else rng.uniform(.25, 1.0)))) @ Matrix.Rotation(rng.gauss(0, .5), 4, "Z") @ Matrix.Rotation(rng.gauss(0, .16), 4, "X") @ Matrix.Rotation(lean, 4, "Y")
        shell(m, rng, r, arc, rng.uniform(2.6, 7), place)
    if part == 2:       # the mouth of the stack, still in one piece
        place = Matrix.Translation((.5, -88, 3.3)) @ Matrix.Rotation(.1, 4, "Z") @ Matrix.Rotation(-.05, 4, "X")
        shell(m, rng, 2.75, 4.9, 9, place)
    # Blocks, big ones near the middle.
    for k in range(int((a1 - a0) * (3.4 if road else 1.9))):
        al, ac = rng.uniform(a0 + 1, a1 - 1), rng.gauss(0, 3.5)
        size = min(1.25, .28 + rng.expovariate(3.6)) * (1 if abs(ac) < 5 else .6)
        z = heap_height(al, ac)
        if abs(ac) > 8.8: continue
        m.solid(lump(rng, size), "brick", place=Matrix.Translation((ac, -al, max(z, 0) + size * .22)) @ any_turn())
    # Loose bricks, thickest where the heap meets the road.
    for k in range(int((a1 - a0) * (11 if road else 3))):
        al, side = rng.uniform(a0 + 1, a1 - 1), rng.choice((-1, 1))
        ac = side * (rng.uniform(3.5, 7.5) if rng.random() < .7 else 7 + rng.expovariate(.7))
        if abs(ac) > 11.5: continue
        m.box((ac, -al, max(heap_height(al, ac), 0) + .045), (.225, .105, .075), "brick", turn=any_turn(.25))
    for k in range((2, 6, 4)[part]):
        al, ac = rng.uniform(a0 + 2, a1 - 2), rng.uniform(-3, 3)
        hoop(m, rng, radius(al) * .8, (ac, -al, heap_height(al, ac) + .5), any_turn(.6).to_3x3())
    for k in range((1, 5, 3)[part]):      # ladder rails and twisted angle iron
        al, ac = rng.uniform(a0 + 2, a1 - 2), rng.uniform(-3, 3)
        q = Vector((ac, -al, heap_height(al, ac) + .2))
        m.bar(q, q + any_turn(.5).to_3x3() @ Vector((rng.uniform(1.5, 3.5), 0, rng.uniform(.3, 1.6))), .08)
    return m


def stump():
    m = Mesh("StackStump")
    base(m, 1.7)
    shaft(m, .2, 2.5, 2, None, lambda k: 1.5 * tear(11, k) - 1.0 * math.cos(2 * math.pi * k / SIDES / 2), .8)
    rng = random.Random(5)
    for k in range(70):
        a, d = rng.uniform(0, 6.28), rng.uniform(3, 8.5)
        s = min(1.1, .25 + rng.expovariate(4))
        m.solid(lump(rng, s), "brick", place=Matrix.Translation((d * math.sin(a), -d * math.cos(a), (1.2 if d < 4 else 0) + s * .25)) @ Matrix.Rotation(rng.uniform(0, 6), 4, "Z") @ Matrix.Rotation(rng.gauss(0, .5), 4, "X"))
    return m


# ---------------------------------------------------------------- the works round it
def sheet(m, x0, x1, z0, z1, bend=None, waves=.2, y=0.0):
    """Corrugated sheeting. bend moves points, for the smashed one."""
    n = int((x1 - x0) / (waves / 4))
    rows = 6 if bend else 1
    shift = m.rng.uniform(0, 8)
    def p(i, j, back=0.0):
        x, z = x0 + (x1 - x0) * i / n, z0 + (z1 - z0) * j / rows
        v = Vector((x, y - .025 * (0, 1, 0, -1)[i % 4] + back, z))
        return bend(v) if bend else v
    for i in range(n):
        for j in range(rows):
            q = [p(i, j), p(i + 1, j), p(i + 1, j + 1), p(i, j + 1)]
            uv = [((x0 + (x1 - x0) * a / n + shift) / KIT_METRES, (.02 + 2.34 * b / rows) / KIT_METRES) for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))]
            m.face(q, uv, "kit")
            b = [p(i, j, .012), p(i + 1, j, .012), p(i + 1, j + 1, .012), p(i, j + 1, .012)]
            m.face(b[::-1], uv[::-1], "kit")


def print_sign(m, centre, wide, tall, which, turn=None):
    """A board with one of the printed signs on the -Y side."""
    u0, u1 = ((0, 2.8), (2.8, 5.6), (5.6, 8.0))[which]
    v0, v1 = BANDS["signs"]
    place = Matrix.Translation(centre) @ (turn or Matrix.Identity(4))
    m.box((0, .03, 0), (wide, .04, tall), place=place)
    q = [Vector((x * wide / 2, 0, z * tall / 2)) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    m.face([place @ v for v in q], [((u0 + .02) / 8, (v0 + .02) / 8), ((u1 - .02) / 8, (v0 + .02) / 8), ((u1 - .02) / 8, (v1 - .02) / 8), ((u0 + .02) / 8, (v1 - .02) / 8)], "kit")


def gate():
    """Four metres of works hoarding on concrete feet. The road is on the -Y side."""
    m = Mesh("StackGate")
    m.box((0, .12, .4), (3.98, .5, .8), band="concrete", chamfer=.05)
    m.box((0, -.135, .55), (3.98, .02, .4), band="hazard")
    sheet(m, -2, 2, .8, 3.1)
    for z in (1.0, 1.95, 2.95): m.box((0, .07, z), (4, .07, .07))
    for x in (-1.9, 0): m.box((x, .1, 1.75), (.1, .1, 2.9))
    for x in (-1.9, 0): m.bar((x, .1, 2.4), (x, 1.3, .1), .07)
    return m


def broken_gate():
    """The same length, burst outwards and flattened."""
    m = Mesh("StackGateBroken")
    def bend(v):
        k = (v.z - .8) / 2.3
        a = 1.25 + .35 * noise.noise((v.x * .7, k, 2))
        return Vector((v.x * 1.02 + .3 * k * noise.noise((v.x, 4, k)), v.y + 1.3 + k * 2.3 * math.sin(a), .12 + k * 2.3 * math.cos(a) * .55 + .16 * abs(noise.noise((v.x * 1.3, k * 2, 7)))))
    sheet(m, -2, 2, .8, 3.1, bend)
    rng = random.Random(3)
    for k in range(3):
        x = -1.4 + k * 1.35
        m.box((x, 1.4 + rng.uniform(0, 1.2), .24), (1.1, .5, .6), band="concrete", chamfer=.06, turn=Matrix.Rotation(rng.uniform(-1.1, 1.1), 4, "Z") @ Matrix.Rotation(rng.uniform(-.35, .35), 4, "X"))
    for k in range(3):
        q = Vector((rng.uniform(-1.8, 1.2), rng.uniform(1.4, 2.8), .15))
        m.bar(q, q + Vector((rng.uniform(.6, 1.8), rng.uniform(-.8, .8), rng.uniform(.05, .6))), .08)
    return m


def blocker():
    """Four metres of hydraulic road block, raised. The open road is on the -Y side and runs towards -X."""
    m = Mesh("StackBlocker")
    bm = bmesh.new()
    outline = [(-.16, 0), (-.05, 1.05), (.12, 1.12), (.95, .12), (.95, 0)]
    rows = [[bm.verts.new((x, y, z)) for y, z in outline] for x in (-1.98, 1.98)]
    bm.faces.new(rows[0]); bm.faces.new(rows[1])
    for i in range(5): bm.faces.new((rows[0][i], rows[0][(i + 1) % 5], rows[1][(i + 1) % 5], rows[1][i]))
    m.solid(bm, "kit", "steel")
    lean = Matrix.Rotation(-.105, 4, "X")
    m.box((0, -.135, .3), (3.9, .03, .42), band="hazard", turn=lean)
    for x in (-1.3, 0, 1.3):
        m.box((x, -.09, .8), (1.16, .03, .46), "dark", turn=lean)
        for z in (-1, 1):       # a chevron pointing along the road
            m.box((x + .02, -.125, .8 + z * .095), (.34, .03, .11), "arrow", turn=lean @ Matrix.Rotation(-z * .78, 4, "Y"))
    for x in (-1.6, -.5, .5, 1.6): m.box((x, .45, .55), (.07, .8, .1), turn=Matrix.Rotation(.87, 4, "X"))
    return m


def mast():
    """Siren, two beacons and a board, on a post."""
    m = Mesh("StackMast")
    m.box((0, 0, .25), (1.0, 1.0, .9), band="concrete", chamfer=.06)
    m.bar((0, 0, .6), (0, 0, 7.6), .2, sides=10)
    m.box((0, -.2, 6.9), (2.2, .1, .1))
    for x in (-1, 1):
        m.bar((x, -.2, 6.95), (x, -.2, 7.1), .3, sides=10)
        m.bar((x, -.2, 7.1), (x, -.2, 7.42), .26, "amber", sides=10)
    for turn in (0, math.pi):       # two horns
        r = Matrix.Rotation(turn, 3, "Z")
        for a, b, w in ((.1, .5, .2), (.5, .75, .34), (.75, .95, .55)): m.bar(r @ Vector((a, 0, 7.75)), r @ Vector((b, 0, 7.75)), w, sides=10)
        m.bar(r @ Vector((.952, 0, 7.75)), r @ Vector((.956, 0, 7.75)), .47, "dark", sides=10)
    print_sign(m, (0, -.24, 5.1), 2.9, 2.6, 0)
    for z in (4.2, 6.0): m.box((0, -.12, z), (.4, .2, .12))
    print_sign(m, (0, -.2, 2.9), 2.4, 1.3, 2)
    return m


def hall_frame():
    """A steel portal of the old turbine hall, across the detour. The way through is 23 m wide."""
    m = Mesh("StackHallFrame")
    half, eaves, peak = 12.0, 8.6, 12.4
    for s in (-1, 1):
        x = s * half
        m.box((x, 0, eaves / 2 - .3), (.16, .5, eaves + .6))
        for dx in (-.28, .28): m.box((x + dx, 0, eaves / 2 - .3), (.05, .62, eaves + .6))
        for k in range(8):
            z = .7 + k * 1.05
            for y in (-.32, .32): m.box((x, y, z), (.5, .02, .34))
        m.box((x, 0, .1), (1.0, 1.0, .5), band="concrete", chamfer=.05)
        m.bar((x - s * .2, 0, eaves - 2.2), (x - s * 2.4, 0, eaves), .16)
        # Crane rail on brackets.
        m.box((x - s * .75, 0, 6.3), (1.0, .3, .3))
    m.bar((-half, 0, eaves), (half, 0, eaves), .24)
    n = 8
    for s in (-1, 1):
        m.bar((s * (half + .3), 0, eaves), (0, 0, peak), .26)
        for k in range(1, n // 2 + 1):
            x = s * half * (1 - k / (n / 2 + .6))
            z = eaves + (peak - eaves) * (1 - abs(x) / half)
            m.bar((x, 0, eaves), (x, 0, z), .12)
            m.bar((x, 0, eaves), (s * half * (1 - (k - .55) / (n / 2 + .6)), 0, eaves + (peak - eaves) * (k - .55) / (n / 2 + .6)), .1)
    return m


def hall_bay():
    """Ten metres of the hall's side wall, one tall window, and its share of the bare roof. The way through is on the -Y side."""
    m = Mesh("StackHallBay")
    L, H, W0, W1, sill, spring = 10.0, 9.0, -2.6, 2.6, 2.2, 5.6
    t = .5
    def wall(x0, x1, z0, z1): m.box(((x0 + x1) / 2, t / 2, (z0 + z1) / 2), (x1 - x0, t, z1 - z0), "brick")
    wall(-L / 2, W0, -.6, H); wall(W1, L / 2, -.6, H); wall(W0, W1, -.6, sill)
    n, r = 10, (W1 - W0) / 2
    for k in range(n):
        a, b = math.pi * k / n, math.pi * (k + 1) / n
        x0, x1, z0, z1 = -r * math.cos(a), -r * math.cos(b), spring + .55 * r * math.sin(a), spring + .55 * r * math.sin(b)
        for y, order in ((0, 1), (t, -1)):
            m.face([Vector((x0, y, z0)), Vector((x1, y, z1)), Vector((x1, y, H)), Vector((x0, y, H))][::order], [(x0, z0), (x1, z1), (x1, H), (x0, H)][::order], "brick")
        m.face([Vector((x0, 0, z0)), Vector((x0, t, z0)), Vector((x1, t, z1)), Vector((x1, 0, z1))], [(0, 0), (t, 0), (t, .5), (0, .5)], "brick")
        mid = Matrix.Translation(((x0 + x1) / 2, -.03, (z0 + z1) / 2 + .16)) @ Matrix.Rotation(-math.atan2(z1 - z0, x1 - x0), 4, "Y")
        m.box((0, 0, 0), (.62, .1, .3), band="concrete", place=mid)
    m.box((0, -.06, sill), (5.6, .3, .2), band="concrete", chamfer=.03)
    m.box((0, .1, H + .12), (L, .9, .28), band="concrete", chamfer=.05)
    for x in (-L / 2 + .55, L / 2 - .55): m.box((x, -.12, H / 2 - .3), (1.1, .26, H + .4), "brick")
    # Iron window bars with a few panes left in.
    for x in (-1.75, -.9, 0, .9, 1.75): m.box((x, .25, (sill + 6.6) / 2), (.06, .06, 6.5 - sill + (.4 if abs(x) < 1 else 0)))
    for z in np.arange(sill + .7, 6.3, .7): m.box((0, .25, z), (5.2, .06, .05))
    rng = random.Random(8)
    for i in range(6):
        for j in range(5):
            if rng.random() < .42: m.box((-2.17 + i * .87, .27, sill + .35 + j * .7), (.8, .015, .62), "dark")
    # Purlins overhead.
    for k in range(3):
        y, z = -(k * 3.0 + 1.0), 8.75 + (k * 3 + 1) * 3.8 / 12 + .16
        m.box((0, y, z), (L, .1, .18))
    m.box((0, -1.25, 6.52), (L, .16, .18))
    return m


MODELS_BY_NAME = {"StackStanding": standing, **{f"StackSection{i}": (lambda i=i: section(i)) for i in range(PIECES)}, "StackStump": stump,
                  **{"StackRubble" + "ABC"[i]: (lambda i=i: rubble(i)) for i in range(3)}, "StackGate": gate, "StackGateBroken": broken_gate,
                  "StackBlocker": blocker, "StackMast": mast, "StackHallFrame": hall_frame, "StackHallBay": hall_bay}


def export(ob):
    os.makedirs(MODELS, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(MODELS, ob.name + ".fbx"), use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True, axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF",
                             use_tspace=False, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")


# ---------------------------------------------------------------- pictures
def cycles(samples, wide, high, view="AgX"):
    s = bpy.context.scene
    s.render.engine = "CYCLES"
    s.cycles.samples, s.cycles.use_denoising = samples, samples > 20
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            for d in prefs.devices: d.use = d.type == kind
            s.cycles.device = "GPU"
            break
        except TypeError:
            continue
    s.render.resolution_x, s.render.resolution_y, s.render.resolution_percentage = wide, high, 100
    s.view_settings.view_transform = view
    return s


def pixels(path):
    im = bpy.data.images.load(path)
    im.colorspace_settings.name = "Non-Color"
    a = np.empty(im.size[0] * im.size[1] * 4, np.float32)
    im.pixels.foreach_get(a)
    a = a.reshape(im.size[1], im.size[0], 4)
    bpy.data.images.remove(im)
    return a


def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    world = bpy.data.worlds.new("World")
    bpy.context.scene.world = world
    world.use_nodes = True
    return world


def flat(colour):
    m = bpy.data.materials.new("flat")
    m.use_nodes = True
    t = m.node_tree
    e = t.nodes.new("ShaderNodeEmission")
    e.inputs[0].default_value = (*colour, 1)
    t.links.new(e.outputs[0], next(n for n in t.nodes if n.type == "OUTPUT_MATERIAL").inputs[0])
    return m


def ortho(wide):
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.type, cam.data.ortho_scale = "ORTHO", wide
    cam.location = (0, 0, 10)
    bpy.context.collection.objects.link(cam)
    bpy.context.scene.camera = cam


def signs():
    """Prints the boards onto the trim sheet."""
    fresh()
    s = cycles(16, 2048, 666, "Raw")
    s.render.film_transparent = True
    ortho(8.0)
    tall = 2.6
    def rect(x0, y0, x1, y1, c, z=0.0, slant=0.0):
        me = bpy.data.meshes.new("r")
        me.from_pydata([(x0 - 4 + slant, y0 - tall / 2, z), (x1 - 4 + slant, y0 - tall / 2, z), (x1 - 4, y1 - tall / 2, z), (x0 - 4, y1 - tall / 2, z)], [], [(0, 1, 2, 3)])
        me.materials.append(flat(c))
        bpy.context.collection.objects.link(bpy.data.objects.new("r", me))
    font = bpy.data.fonts.load("C:/Windows/Fonts/arialbd.ttf")
    def words(text, x, y, size, c, wide=2.5):
        cu = bpy.data.curves.new("t", "FONT")
        cu.body, cu.font, cu.size, cu.align_x, cu.align_y = text, font, size, "CENTER", "CENTER"
        cu.materials.append(flat(c))
        o = bpy.data.objects.new("t", cu)
        o.location = (x - 4, y - tall / 2, .1)
        bpy.context.collection.objects.link(o)
        bpy.context.view_layer.update()
        if o.dimensions.x > wide: o.scale.x = wide / o.dimensions.x
    red, ink, white, amber = (.55, .03, .02), (.02, .02, .02), (.8, .78, .7), (.85, .48, .02)
    rect(.1, 1.7, 2.7, 2.5, red); words("DANGER", 1.4, 2.08, .72, white)
    words("DEMOLITION", 1.4, 1.3, .46, ink); words("KEEP OUT", 1.4, .55, .62, ink)
    rect(2.8, 0, 5.6, 2.6, amber, -.1); words("UNSAFE", 4.2, 2.0, .7, ink); words("STRUCTURE", 4.2, 1.3, .5, ink); words("STACK 3", 4.2, .55, .62, ink)
    rect(5.6, 0, 8, 2.6, ink, -.1)
    for k in range(-1, 3):      # chevrons pointing left
        x = 5.75 + k * .95
        for y0, y1, a, b in ((1.3, 2.6, 0, 1), (0, 1.3, 1, 0)):
            me = bpy.data.meshes.new("c")
            pts = [(x + .75 * a, y0), (x + .75 * a + .48, y0), (x + .75 * b + .48, y1), (x + .75 * b, y1)]
            me.from_pydata([(min(8, max(5.6, px)) - 4, py - 1.3, 0) for px, py in pts], [], [(0, 1, 2, 3)])
            me.materials.append(flat(amber))
            bpy.context.collection.objects.link(bpy.data.objects.new("c", me))
    path = os.path.join(ROOT, "tmp", "signs.png")
    s.render.filepath = path
    bpy.ops.render.render(write_still=True)
    ink_, sheet_ = pixels(path), pixels(os.path.join(TEXTURES, "StackKit.png"))
    lo = round(BANDS["signs"][0] / KIT_METRES * 2048)
    part = sheet_[lo:]
    ink_ = ink_[:part.shape[0]]
    a = ink_[..., 3:4]
    colour = np.where(ink_[..., :3] <= .0031308, ink_[..., :3] * 12.92, 1.055 * np.maximum(ink_[..., :3], 1e-6) ** (1 / 2.4) - .055)
    dirt = part[..., :3] / np.array([.79, .77, .70])        # keep the board's own dirt
    part[..., :3] = part[..., :3] * (1 - a) + colour * np.clip(dirt, .2, 1.2) * a
    png(os.path.join(TEXTURES, "StackKit.png"), sheet_)


def rubble_texture():
    """A square of brick rubble that repeats, seen from straight above: colour with its shading, and bumps."""
    world = fresh()
    rng = random.Random(12)
    size, T = 1024, RUBBLE_METRES
    s = cycles(24, size, size, "Raw")
    s.cycles.use_denoising = False
    ortho(T)
    mat = bpy.data.materials.new("bits")
    mat.use_nodes = True
    t = mat.node_tree
    out = next(n for n in t.nodes if n.type == "OUTPUT_MATERIAL")
    N = t.nodes.new
    info, ramp, clouds, blend, ao, times, glow, geo, half = N("ShaderNodeObjectInfo"), N("ShaderNodeValToRGB"), N("ShaderNodeTexNoise"), N("ShaderNodeMix"), N("ShaderNodeAmbientOcclusion"), N("ShaderNodeVectorMath"), N("ShaderNodeEmission"), N("ShaderNodeNewGeometry"), N("ShaderNodeVectorMath")
    e = ramp.color_ramp.elements
    e[0].color, e[1].color = (.045, .022, .016, 1), (.22, .19, .165, 1)
    for at, c in ((.22, (.13, .05, .032, 1)), (.5, (.20, .085, .055, 1)), (.76, (.085, .04, .03, 1)), (.9, (.16, .125, .105, 1))): e.new(at).color = c
    blend.data_type = "RGBA"
    dust = next(i for i in blend.inputs if i.name == "B" and i.type == "RGBA")
    under = next(i for i in blend.inputs if i.name == "A" and i.type == "RGBA")
    dust.default_value = (.23, .20, .175, 1)
    clouds.inputs["Scale"].default_value = 9
    clamp = N("ShaderNodeMath"); clamp.operation = "MULTIPLY"; clamp.inputs[1].default_value = .55
    t.links.new(info.outputs["Random"], ramp.inputs[0]); t.links.new(ramp.outputs[0], under)
    t.links.new(clouds.outputs[0], clamp.inputs[0]); t.links.new(clamp.outputs[0], blend.inputs[0])
    ao.inputs["Distance"].default_value = .3; ao.samples = 8
    power = N("ShaderNodeMath"); power.operation = "POWER"; power.inputs[1].default_value = 1.3
    t.links.new(ao.outputs["AO"], power.inputs[0])
    times.operation = "SCALE"
    t.links.new(next(o for o in blend.outputs if o.type == "RGBA"), times.inputs[0]); t.links.new(power.outputs[0], times.inputs["Scale"])
    t.links.new(glow.outputs[0], out.inputs[0])
    half.operation = "MULTIPLY_ADD"; half.inputs[1].default_value = half.inputs[2].default_value = (.5, .5, .5)
    t.links.new(geo.outputs["Normal"], half.inputs[0])
    shapes = []
    for k in range(14):
        if k < 7:
            bm = bmesh.new()
            bmesh.ops.create_cube(bm, size=1)
            long = rng.choice((.225, .225, .15, .11))
            for v in bm.verts: v.co = Vector((v.co.x * long + rng.uniform(-.008, .008), v.co.y * .105 + rng.uniform(-.006, .006), v.co.z * .075 + rng.uniform(-.005, .005)))
            bmesh.ops.bevel(bm, geom=bm.edges[:], offset=.006, segments=1, affect="EDGES")
        else:
            bm = lump(rng, rng.choice((.04, .07, .1, .16, .22)), .7)
        me = bpy.data.meshes.new("bit"); bm.to_mesh(me); bm.free(); me.materials.append(mat); shapes.append(me)
    def put(me, x, y, z, turn, scale):
        for ox in (-T, 0, T):
            for oy in (-T, 0, T):
                if abs(x + ox) > T / 2 + .4 or abs(y + oy) > T / 2 + .4: continue
                o = bpy.data.objects.new("o", me); o.location = (x + ox, y + oy, z); o.rotation_euler = turn; o.scale = (scale,) * 3
                bpy.context.collection.objects.link(o)
    # Copies over the edge would get another random colour, so colour comes from a few fixed objects' index instead.
    t.links.remove(next(l for l in t.links if l.to_node == ramp))
    attr = N("ShaderNodeObjectInfo")
    t.links.new(attr.outputs["Alpha"], ramp.inputs[0])
    for k in range(3400):
        before = set(bpy.data.objects)
        me = shapes[min(13, int(rng.random() ** 1.1 * 14))]
        put(me, rng.uniform(-T / 2, T / 2), rng.uniform(-T / 2, T / 2), rng.uniform(-.08, .13), (rng.gauss(0, .45), rng.gauss(0, .45), rng.uniform(0, 6.28)), rng.uniform(.75, 1.15))
        shade = rng.random()
        for o in set(bpy.data.objects) - before: o.color = (1, 1, 1, shade)
    me = bpy.data.meshes.new("dust"); me.from_pydata([(-4, -4, -.03), (4, -4, -.03), (4, 4, -.03), (-4, 4, -.03)], [], [(0, 1, 2, 3)]); me.materials.append(mat)
    floor = bpy.data.objects.new("dust", me); floor.color = (1, 1, 1, .95); bpy.context.collection.objects.link(floor)
    shots = {}
    for name, link in (("colour", times.outputs[0]), ("bumps", half.outputs[0])):
        t.links.new(link, glow.inputs[0])
        s.render.filepath = os.path.join(ROOT, "tmp", "rubble_" + name + ".png")
        bpy.ops.render.render(write_still=True)
        shots[name] = pixels(s.render.filepath)[..., :3]
    c = shots["colour"]
    c = np.where(c <= .0031308, c * 12.92, 1.055 * np.maximum(c, 1e-6) ** (1 / 2.4) - .055)
    png(os.path.join(TEXTURES, "StackRubble.png"), np.dstack([c, np.full(c.shape[:2], .1)]))
    png(os.path.join(TEXTURES, "StackRubble_N.png"), shots["bumps"])


def look(objects, name, eye, at, lens=35, wide=1400, high=800, ground=True, sun=(38, 215)):
    """objects are (name, place matrix)."""
    for o in [o for o in bpy.context.scene.collection.objects]:
        bpy.context.scene.collection.objects.unlink(o)
    for mesh, place in objects:
        o = bpy.data.objects.new("show", bpy.data.meshes[mesh]); o.matrix_world = place; bpy.context.scene.collection.objects.link(o)
    s = cycles(56, wide, high)
    world = s.world
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value, bg.inputs[1].default_value = (.55, .62, .70, 1), .55
    lamp = bpy.data.objects.get("Sun") or bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    lamp.data.energy, lamp.data.angle, lamp.data.color = 3.6, .02, (1, .92, .82)
    lamp.rotation_euler = (math.radians(90 - sun[0]), 0, math.radians(sun[1]))
    s.collection.objects.link(lamp)
    if ground:
        g = bpy.data.objects.get("Ground")
        if not g:
            me = bpy.data.meshes.new("Ground"); me.from_pydata([(-400, -400, 0), (400, -400, 0), (400, 400, 0), (-400, 400, 0)], [], [(0, 1, 2, 3)])
            m = bpy.data.materials.new("tar"); m.use_nodes = True
            next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (.05, .05, .052, 1)
            me.materials.append(m); g = bpy.data.objects.new("Ground", me)
        s.collection.objects.link(g)
    cam = bpy.data.objects.get("Look") or bpy.data.objects.new("Look", bpy.data.cameras.new("Look"))
    cam.data.lens, cam.data.clip_end = lens, 2000
    cam.location = eye
    cam.rotation_euler = (Vector(at) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
    s.collection.objects.link(cam)
    s.camera = cam
    os.makedirs(PREVIEWS, exist_ok=True)
    s.render.filepath = os.path.join(PREVIEWS, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[Stack] preview", name)


def previews():
    I, T, R = Matrix.Identity(4), Matrix.Translation, Matrix.Rotation
    look([("StackStanding", I)], "stack", (38, -75, 3), (0, 0, 45), 24, 800, 1200)
    look([("StackStanding", I)], "stack_top", (14, -16, 86), (0, 0, 91), 40)
    heap = [("StackRubble" + c, I) for c in "ABC"] + [("StackStump", I)]
    # From a car coming along the road, which crosses the fall at 36 degrees.
    way = Vector((math.sin(math.radians(144)), math.cos(math.radians(144)), 0))
    mid = Vector((0, -46, 0))
    look(heap, "rubble_driver", mid - way * 42 + Vector((0, 0, 1.9)), mid + Vector((0, 0, 1.5)), 32)
    look(heap, "rubble_side", (34, -40, 9), (0, -48, 1), 30)
    look(heap, "rubble_close", (11, -40, 1.6), (0, -46, 1.4), 30)
    # Half way down, broken in two.
    fall, z = [], Vector((0, 0, FOOT))
    for i in range(PIECES):
        a = math.radians(50 - 9 * max(0, i - 2) ** .5 * (i > 2) - 5 * (i > 5))
        turn = R(a, 4, "X")
        fall.append((f"StackSection{i}", T(z) @ turn))
        z = z + turn.to_3x3() @ Vector((0, 0, (TALL - FOOT) / PIECES))
    look(fall + [("StackStump", I)], "falling", (60, -30, 5), (0, -30, 28), 26)
    line = [("StackGate", T((k * 4 - 8, 0, 0))) for k in range(3)] + [("StackGateBroken", T((k * 4 + 5, 0, 0))) for k in range(2)]
    look(line + [("StackMast", T((-12, 0, 0)))], "gates", (1, -13, 2.2), (-1, 0, 2.6), 26)
    look([("StackBlocker", T((k * 4 - 8, 0, 0))) for k in range(6)], "blockers", (9, -6, 1.6), (-1, 0, .7), 30)
    hall = [("StackHallFrame", T((0, k * 10, 0))) for k in range(5)]
    for k in range(4):
        hall += [("StackHallBay", T((12.1, k * 10 + 5, 0)) @ R(-math.pi / 2, 4, "Z")), ("StackHallBay", T((-12.1, k * 10 + 5, 0)) @ R(math.pi / 2, 4, "Z"))]
    look(hall, "hall", (-3, -14, 2.2), (1, 20, 4.5), 22)


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    jobs = [a for a in args if a in ("textures", "models", "previews")] or ["textures", "models", "previews"]
    names = [a for a in args if a in MODELS_BY_NAME] or list(MODELS_BY_NAME)
    os.makedirs(os.path.join(ROOT, "tmp"), exist_ok=True)
    if "textures" in jobs:
        signs(); rubble_texture()
    if "models" in jobs or "previews" in jobs:
        fresh()
        for name in names:
            ob = MODELS_BY_NAME[name]().build()
            if "models" in jobs: export(ob)
            ob.data.use_fake_user = True
        if "previews" in jobs: previews()


main()
