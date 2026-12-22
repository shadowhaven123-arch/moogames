"""Shared helpers for Slamway's model scripts. Written for Blender 5.3.
Cars are built facing -Y with Z up. The FBX export turns that into Unity's +Z forward, Y up."""
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector, noise

# ---------------------------------------------------------------- settings
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
MODEL_DIR = os.path.join(ROOT, "Assets", "Art", "Models")
PALETTE_PNG = os.path.join(ROOT, "Assets", "Art", "Textures", "Palette.png")
PREVIEW_DIR = os.path.join(ROOT, "Tools", "Previews")
GRID = 8            # the palette is GRID x GRID swatches
SWATCH = 16         # pixels per swatch

# Swatch order is fixed: only add to the end, or existing models change colour.
COLOURS = {
    "orange": "#FF4A1C", "orange_dark": "#D9330D", "yellow": "#FFD21F", "white": "#F5F2EA",
    "black": "#17181D", "trim": "#2B2D35", "rubber": "#1E1E22", "rim": "#D8DEE6",
    "metal": "#8A93A3", "glass": "#1B3246", "headlight": "#FFF6D0", "taillight": "#FF1530",
    "red": "#E8323C", "blue": "#1E6BFF", "teal": "#2EC4B6", "pink": "#FF4F93",
    "purple": "#7A3CFF", "green": "#2FA84F", "lime": "#A6E22E", "sand": "#E3C27A",
    "concrete": "#B9BBC0", "asphalt": "#4A4E5A", "brown": "#8A5A3A", "sky": "#5CC8FF",
    "indicator": "#FF9A1F", "chrome": "#EEF2F7",
}
# Wrecked versions of the racing cars
CRUSH_FROM = 0.95       # metres from the middle where the nose starts to fold
CRUSH_FRONT, CRUSH_REAR = 0.42, 0.22   # share of the length lost past that point
DENT = 0.085            # metres of random denting
WRECK_TRIS = 7800
# ----------------------------------------------------------------


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"


def _linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def rgb(name):
    h = COLOURS[name].lstrip("#")
    return [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]


def write_palette():
    os.makedirs(os.path.dirname(PALETTE_PNG), exist_ok=True)
    size = GRID * SWATCH
    pixels = [1.0] * (size * size * 4)
    for index, name in enumerate(COLOURS):
        col, row = index % GRID, index // GRID
        r, g, b = rgb(name)
        for y in range(row * SWATCH, (row + 1) * SWATCH):
            for x in range(col * SWATCH, (col + 1) * SWATCH):
                k = (y * size + x) * 4
                pixels[k:k + 3] = [r, g, b]
    image = bpy.data.images.new("Palette", size, size)
    image.pixels = pixels
    image.filepath_raw = PALETTE_PNG
    image.file_format = "PNG"
    image.save()
    return image


def swatch_uv(name):
    index = list(COLOURS).index(name)
    return ((index % GRID + 0.5) / GRID, (index // GRID + 0.5) / GRID)


def colour(name):
    """Working material for one swatch. finish() swaps these for the shared palette material."""
    return bpy.data.materials.get("c_" + name) or bpy.data.materials.new("c_" + name)


def new_object(name, bm, colours, origin=(0, 0, 0)):
    mesh = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    for c in colours:
        mesh.materials.append(colour(c))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    set_origin(obj, origin)
    return obj


def set_origin(obj, origin):
    offset = Vector(origin) - obj.location
    obj.data.transform(Matrix.Translation(-offset))
    obj.location = origin


def modify(obj, kind, **settings):
    mod = obj.modifiers.new(kind, kind)
    for key, value in settings.items():
        setattr(mod, key, value)
    apply_modifiers(obj)


def apply_modifiers(obj):
    graph = bpy.context.evaluated_depsgraph_get()
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(graph))
    old = obj.data
    obj.modifiers.clear()
    obj.data = mesh
    bpy.data.meshes.remove(old)


def bevel(obj, width, segments=2, angle=30):
    modify(obj, "BEVEL", width=width, segments=segments, limit_method="ANGLE",
           angle_limit=math.radians(angle), use_clamp_overlap=True)


def box(name, centre, size, col, bevel_width=0.015, segments=2, taper=(1, 1), tilt=0.0, origin=None):
    """A bevelled block. taper narrows the top in X and Y; tilt leans it about X, in degrees."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        if v.co.z > 0:
            v.co.x *= taper[0]
            v.co.y *= taper[1]
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    bm.transform(Matrix.Translation(centre) @ Matrix.Rotation(math.radians(tilt), 4, "X"))
    obj = new_object(name, bm, [col], origin or (0, 0, 0))
    if bevel_width:
        bevel(obj, bevel_width, segments)
    return obj


def prism(name, outline, z0, z1, col, bevel_width=0.02, segments=2, top_inset=1.0):
    """A flat outline of (x, y) points pulled up from z0 to z1."""
    bm = bmesh.new()
    low = [bm.verts.new((x, y, z0)) for x, y in outline]
    high = [bm.verts.new((x * top_inset, y, z1)) for x, y in outline]
    n = len(outline)
    bm.faces.new(low)
    bm.faces.new(high)
    for i in range(n):
        bm.faces.new((low[i], low[(i + 1) % n], high[(i + 1) % n], high[i]))
    obj = new_object(name, bm, [col])
    bevel(obj, bevel_width, segments)
    return obj


def lathe(name, profile, segments, colours, axis="X"):
    """Spins (radius, offset, colour index) rings around an axis. The colour is for the band after it."""
    bm = bmesh.new()
    rings = []
    for radius, offset, _ in profile:
        ring = []
        for s in range(segments):
            a = 2 * math.pi * s / segments
            ring.append(bm.verts.new((offset, radius * math.cos(a), radius * math.sin(a))))
        rings.append(ring)
    for k in range(len(profile) - 1):
        for s in range(segments):
            t = (s + 1) % segments
            face = bm.faces.new((rings[k][s], rings[k][t], rings[k + 1][t], rings[k + 1][s]))
            face.material_index = profile[k][2]
    for ring, index in ((rings[0], profile[0][2]), (rings[-1], profile[-1][2])):
        face = bm.faces.new(ring)
        face.material_index = index
    return new_object(name, bm, colours)


def join(name, objects, origin=(0, 0, 0)):
    objects = [o for o in objects if o]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
        o.data.transform(o.matrix_world)
        o.matrix_world = Matrix.Identity(4)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = obj.data.name = name
    set_origin(obj, origin)
    return obj


def mirror_copy(obj, name):
    """A copy flipped left to right, with its origin flipped too."""
    copy = obj.copy()
    copy.data = obj.data.copy()
    copy.name = copy.data.name = name
    bpy.context.collection.objects.link(copy)
    copy.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
    copy.data.flip_normals()
    copy.location.x = -obj.location.x
    return copy


def palette_material(image):
    mat = bpy.data.materials.new("Palette")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = 0.35
    texture = nodes.new("ShaderNodeTexImage")
    texture.image = image
    texture.interpolation = "Closest"
    mat.node_tree.links.new(texture.outputs["Color"], shader.inputs["Base Color"])
    return mat


def finish(objects, image, smooth_angle=40):
    """Turns working colours into palette UVs, one shared material, and clean normals."""
    mat = palette_material(image)
    for obj in objects:
        mesh = obj.data
        names = [m.name[2:] for m in mesh.materials]
        for layer in list(mesh.uv_layers):
            mesh.uv_layers.remove(layer)
        uv = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            point = swatch_uv(names[poly.material_index])
            for loop in poly.loop_indices:
                uv.data[loop].uv = point
        mesh.materials.clear()
        mesh.materials.append(mat)
        for poly in mesh.polygons:
            poly.material_index = 0
        mesh.shade_smooth()
        mesh.set_sharp_from_angle(angle=math.radians(smooth_angle))
        modify(obj, "WEIGHTED_NORMAL", keep_sharp=True, weight=80)
        modify(obj, "TRIANGULATE", keep_custom_normals=True)


def copies_for_wreck(objects):
    """Take these before finish(), while parts still have their working colours."""
    out = []
    for obj in objects:
        copy = obj.copy()
        copy.data = obj.data.copy()
        bpy.context.collection.objects.link(copy)
        out.append((obj.name, copy))
    return out


def crumple_point(p):
    """Where a point on the clean car ends up on the wreck. Works on the whole car, so panels still line up."""
    q = p.copy()
    ahead = -p.y - CRUSH_FROM
    if ahead > 0:   # the nose folds back, up and to one side
        q.y = -(CRUSH_FROM + ahead * (1 - CRUSH_FRONT))
        q.z += .20 * ahead * math.sin(ahead * 5.0 + p.x * 1.5) + .06 * ahead
        q.x += .10 * ahead
    behind = p.y - CRUSH_FROM - .3
    if behind > 0:
        q.y = CRUSH_FROM + .3 + behind * (1 - CRUSH_REAR)
        q.z += .10 * behind * math.sin(behind * 6.0 - p.x * 2)
    if p.z > .95:   # one side of the roof caves in
        q.z -= (p.z - .95) * (.34 + .26 * max(-1, min(1, p.x / .6)))
        q.x += (p.z - .95) * .16
    shove = noise.noise_vector(p * 2.3) * DENT + noise.noise_vector(p * 5.5) * DENT * .45
    return q + shove


def export_wreck(copies, image, name, preview=True, finisher=None):
    """Crumples the copies, breaks the glass and lights, and exports them as <name>_Wreck."""
    keep = {copy for _, copy in copies}
    for obj in [o for o in bpy.data.objects if o not in keep]:
        bpy.data.objects.remove(obj)
    rng = random.Random(3)
    objects = []
    for part, obj in copies:
        obj.name = part
        obj.data.name = part + "Wreck"
        objects.append(obj)
        mesh = obj.data
        for broken in ("glass", "headlight", "taillight", "indicator", "lens", "taillens", "lamp", "tail"):
            for slot, material in enumerate(mesh.materials):
                if material.name == "c_" + broken:
                    mesh.materials[slot] = colour("black")
        wheel = part.startswith("Wheel")
        if not wheel:
            # Big flat panels need points in the middle before they can bend.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            for _ in range(2):
                long = [e for e in bm.edges if e.calc_length() > .42]
                if long:
                    bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=True)
            bmesh.ops.triangulate(bm, faces=bm.faces)
            bm.to_mesh(mesh)
            bm.free()
            here = obj.matrix_world.copy()
            back = here.inverted()
            for v in mesh.vertices:
                v.co = back @ crumple_point(here @ v.co)
            # Scorched and bare patches, mostly round the engine.
            mesh.materials.append(colour("trim"))
            mesh.materials.append(colour("metal"))
            bare = len(mesh.materials) - 1
            for poly in mesh.polygons:
                p = here @ poly.center
                burn = noise.noise(p * 3.1) + max(0, -p.y - 1.0) * .35
                if burn > .42:
                    poly.material_index = bare - 1
                elif burn > .36:
                    poly.material_index = bare
        elif rng.random() < .5:
            mesh.transform(Matrix.Rotation(math.radians(rng.uniform(-9, 9)), 4, "Z"))
    # Sharing the cuts evenly keeps the whole wreck inside the budget.
    count = sum(len(p.vertices) - 2 for o in objects for p in o.data.polygons)
    if count > WRECK_TRIS:
        solid = [o for o in objects if not o.name.startswith("Wheel")]
        fixed = sum(len(p.vertices) - 2 for o in objects if o not in solid for p in o.data.polygons)
        ratio = (WRECK_TRIS - fixed) / (count - fixed)
        for obj in solid:
            modify(obj, "DECIMATE", ratio=ratio)
    if finisher:
        finisher(objects, 24)
    else:
        finish(objects, image, 24)
    total = report(objects)
    if not 3000 <= total <= WRECK_TRIS * 1.1:
        print(f"[Model] WARNING: {name}_Wreck has {total} tris")
    export_fbx(objects, name + "_Wreck")
    if preview:
        render_previews(name.split("_")[0] + "_Wreck")


def report(objects):
    total, bad = 0, []
    lo, hi = Vector((9, 9, 9)), Vector((-9, -9, -9))
    for obj in objects:
        tris = len(obj.data.polygons)
        total += tris
        for corner in obj.bound_box:
            p = obj.matrix_world @ Vector(corner)
            lo = Vector(map(min, lo, p))
            hi = Vector(map(max, hi, p))
        if any(abs(s - 1) > 1e-5 for s in obj.scale) or any(abs(r) > 1e-5 for r in obj.rotation_euler):
            bad.append(obj.name)
        flat = sum(1 for p in obj.data.polygons if p.area < 1e-8)
        print(f"[Model] {obj.name:12s} {tris:5d} tris  origin {tuple(round(v, 3) for v in obj.location)}  zero-area {flat}")
    size = hi - lo
    print(f"[Model] TOTAL {total} tris, size {size.x:.2f} wide x {size.y:.2f} long x {size.z:.2f} high, "
          f"lowest point {lo.z:.3f}, unapplied transforms: {bad or 'none'}")
    return total


def export_fbx(objects, name):
    os.makedirs(MODEL_DIR, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    path = os.path.join(MODEL_DIR, name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY"}, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
        mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    print("[Model] exported", path)


def render_previews(name, centre=(0, 0, 0.6), distance=8.6):
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 32
    scene.render.resolution_x, scene.render.resolution_y = 1000, 640
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("Sky")
    scene.world = world
    world.use_nodes = True
    background = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    background.inputs[0].default_value = (0.75, 0.85, 1.0, 1)
    background.inputs[1].default_value = 0.55
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.2
    sun.data.angle = 0.05
    sun.rotation_euler = (math.radians(42), math.radians(18), math.radians(-35))
    bpy.context.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=60)
    floor = bpy.context.object
    fmat = bpy.data.materials.new("Floor")
    fmat.use_nodes = True
    next(n for n in fmat.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.2, 0.22, 0.26, 1)
    floor.data.materials.append(fmat)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    camera.data.lens = 55
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    target = Vector(centre)
    views = {"front": (0, -1, .12), "side": (1, 0, .1), "three_quarter": (.72, -.85, .42), "rear": (-.65, .9, .45)}
    for view, direction in views.items():
        camera.location = target + Vector(direction).normalized() * distance
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW_DIR, f"{name}_{view}.png")
        bpy.ops.render.render(write_still=True)
