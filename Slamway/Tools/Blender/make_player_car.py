"""Slamway player car. Run:
blender --background --python Tools/Blender/make_player_car.py"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import slam_common as sc

# ---------------------------------------------------------------- settings
NAME = "PlayerCar"
PAINT, STRIPE, TRIM = "orange", "yellow", "trim"
WHEEL_RADIUS = 0.36     # must match Wheel Radius in the car tuning asset
WHEEL_WIDTH = 0.31
AXLE_FRONT, AXLE_REAR = 1.38, -1.38   # metres ahead of the middle; matches the suspension
TRACK = 0.86            # wheel centre to car centre
ARCH_RADIUS = 0.43
PANEL_GAP = 0.012       # visible gap round doors and hood
BODY_BEVEL = 0.022
WHEEL_SEGMENTS = 20

# Body cross-sections, nose to tail:
# ahead, half width, floor, shoulder height, deck edge height, crown at the centre
SECTIONS = [
    (2.10, 0.80, 0.24, 0.60, 0.635, 0.015),
    (1.92, 0.90, 0.20, 0.725, 0.725, 0.020),
    (1.38, 0.955, 0.20, 0.875, 0.835, 0.020),
    (0.80, 0.925, 0.20, 0.865, 0.880, 0.025),
    (0.66, 0.92, 0.20, 0.865, 0.890, 0.020),
    (-0.60, 0.925, 0.20, 0.875, 0.92, 0.015),
    (-0.86, 0.94, 0.20, 0.895, 0.935, 0.015),
    (-1.38, 0.975, 0.20, 0.935, 0.965, 0.015),
    (-1.90, 0.945, 0.24, 0.935, 0.985, 0.010),
    (-2.10, 0.88, 0.32, 0.90, 0.965, 0.005),
]
HOOD_SPAN, DOOR_SPAN = (1, 3), (4, 5)   # section numbers each panel covers
HOOD_EDGE = 0.66                        # share of the half width
# Cabin: (ahead, half width, height), base then roof
CABIN_BASE = [(0.78, 0.76, 0.86), (-1.30, 0.74, 0.93)]
CABIN_ROOF = [(0.08, 0.585, 1.285), (-0.74, 0.575, 1.265)]
# ----------------------------------------------------------------

BODY, HOOD, DOOR_L, DOOR_R, UNDER = range(5)


def body_shell():
    """One closed skin. Panels are tagged now and cut out after the wheel arches are."""
    bm = bmesh.new()
    rings = []
    for ahead, w, floor, shoulder, deck, crown in SECTIONS:
        half = [(w * .84, floor), (w * .985, floor + .10), (w, floor + (shoulder - floor) * .62),
                (w * .955, shoulder), (w * HOOD_EDGE, deck)]
        points = [(0, floor)] + half + [(0, deck + crown)] + [(-x, z) for x, z in reversed(half)]
        rings.append([bm.verts.new((x, -ahead, z)) for x, z in points])
    n = len(rings[0])
    for s in range(len(rings) - 1):
        for j in range(n):
            k = (j + 1) % n
            face = bm.faces.new((rings[s][j], rings[s][k], rings[s + 1][k], rings[s + 1][j]))
            tag = BODY
            if HOOD_SPAN[0] <= s < HOOD_SPAN[1] and j in (5, 6):
                tag = HOOD
            elif DOOR_SPAN[0] <= s < DOOR_SPAN[1] and j in (2, 3):
                tag = DOOR_L
            elif DOOR_SPAN[0] <= s < DOOR_SPAN[1] and j in (8, 9):
                tag = DOOR_R
            elif j in (0, n - 1):
                tag = UNDER
            face.material_index = tag
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    shell = sc.new_object("Shell", bm, [PAINT, PAINT, PAINT, PAINT, TRIM])
    # Four separate slots that share a colour, so the tags survive the boolean.
    for i in range(4):
        shell.data.materials[i] = bpy.data.materials.new(f"tag{i}")
    for ahead in (AXLE_FRONT, AXLE_REAR):
        for side in (-1, 1):
            cutter_mesh = bmesh.new()
            bmesh.ops.create_cone(cutter_mesh, cap_ends=True, segments=18, radius1=ARCH_RADIUS, radius2=ARCH_RADIUS, depth=0.62,
                                  matrix=Matrix.Translation((side * .93, -ahead, WHEEL_RADIUS)) @ Matrix.Rotation(math.pi / 2, 4, "Y"))
            cutter = sc.new_object("Cutter", cutter_mesh, [])
            cutter.data.materials.append(shell.data.materials[UNDER])
            sc.modify(shell, "BOOLEAN", object=cutter, operation="DIFFERENCE", solver="EXACT")
            bpy.data.objects.remove(cutter)
    return shell


def deck_height(ahead):
    """Height of the body on the centre line."""
    for a, b in zip(SECTIONS, SECTIONS[1:]):
        if a[0] >= ahead >= b[0]:
            t = (a[0] - ahead) / (a[0] - b[0])
            return (a[4] + a[5]) * (1 - t) + (b[4] + b[5]) * t
    raise ValueError(ahead)


def deck_stripe(name, front, back, half_width=.17, lift=.007):
    """A painted stripe that follows the body, so it never floats."""
    stops = [front] + [s[0] for s in SECTIONS if front > s[0] > back] + [back]
    bm = bmesh.new()
    rows = []
    for ahead in stops:
        z = deck_height(ahead) + lift
        row = [(half_width, z - .03), (half_width, z), (-half_width, z), (-half_width, z - .03)]
        rows.append([bm.verts.new((x, -ahead, h)) for x, h in row])
    for a, b in zip(rows, rows[1:]):
        for j in range(3):
            bm.faces.new((a[j], a[j + 1], b[j + 1], b[j]))
    bm.faces.new(rows[0])
    bm.faces.new(rows[-1])
    return sc.new_object(name, bm, [STRIPE])


def split(shell):
    """Pulls each tagged panel into its own object and gives it thickness."""
    names = [m.name if m else "" for m in shell.data.materials]
    parts = {}
    for key, tag in (("Hood", "tag1"), ("DoorL", "tag2"), ("DoorR", "tag3"), ("Body", None)):
        bm = bmesh.new()
        bm.from_mesh(shell.data)
        if tag:
            drop = [f for f in bm.faces if names[f.material_index] != tag]
        else:
            drop = [f for f in bm.faces if names[f.material_index] in ("tag1", "tag2", "tag3")]
        bmesh.ops.delete(bm, geom=drop, context="FACES")
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.002)
        bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=.002)
        for f in bm.faces:
            f.material_index = 1 if names[f.material_index] == "c_" + TRIM else 0
        if tag:
            shrink_edge(bm, PANEL_GAP)
        mesh = bpy.data.meshes.new(key)
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(sc.colour(PAINT))
        mesh.materials.append(sc.colour(TRIM))
        obj = bpy.data.objects.new(key, mesh)
        bpy.context.collection.objects.link(obj)
        if tag:
            sc.modify(obj, "SOLIDIFY", thickness=0.035, offset=-1, material_offset_rim=0, use_even_offset=True)
        sc.bevel(obj, .009 if tag else BODY_BEVEL, 1)
        parts[key] = obj
    bpy.data.objects.remove(shell)
    return parts


def shrink_edge(bm, gap):
    """Moves a panel's border inward so a dark line shows round it."""
    moves = {}   # vertex -> directions to move, skipping repeats along a straight edge
    for e in bm.edges:
        if not e.is_boundary:
            continue
        face = e.link_faces[0]
        inward = face.normal.cross(e.verts[1].co - e.verts[0].co).normalized()
        if inward.dot(face.calc_center_median() - e.verts[0].co) < 0:
            inward = -inward
        for v in e.verts:
            seen = moves.setdefault(v, [])
            if all(inward.dot(other) < .8 for other in seen):
                seen.append(inward)
    for v, directions in moves.items():
        for d in directions:
            v.co += d * gap


def cabin():
    bm = bmesh.new()
    (bf, bw, bz), (rf, rw, rz) = CABIN_BASE
    (tf, tw, tz), (uf, uw, uz) = CABIN_ROOF
    v = [bm.verts.new(p) for p in (
        (bw, -bf, bz), (-bw, -bf, bz), (-rw, -rf, rz), (rw, -rf, rz),
        (tw, -tf, tz), (-tw, -tf, tz), (-uw, -uf, uz), (uw, -uf, uz))]
    screen = bm.faces.new((v[0], v[1], v[5], v[4]))
    back = bm.faces.new((v[2], v[3], v[7], v[6]))
    left = bm.faces.new((v[3], v[0], v[4], v[7]))
    right = bm.faces.new((v[1], v[2], v[6], v[5]))
    bm.faces.new((v[4], v[5], v[6], v[7]))
    bm.faces.new((v[3], v[2], v[1], v[0]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for face, border in ((screen, .055), (back, .085), (left, .06), (right, .06)):
        bmesh.ops.inset_region(bm, faces=[face], thickness=border, depth=-.014)
        face.material_index = 1
    obj = sc.new_object("Cabin", bm, [PAINT, "glass"])
    sc.bevel(obj, .022, 2, 25)
    return obj


def arch_flare(ahead, side):
    """A chunky lip over the wheel, wider than the body."""
    bm = bmesh.new()
    steps, rows = 12, []
    for i in range(steps + 1):
        a = math.radians(-6 + 192 * i / steps)
        c, s = math.cos(a), math.sin(a)
        inner, outer = ARCH_RADIUS - .012, ARCH_RADIUS + .075
        x0, x1 = side * .86, side * 1.0
        rows.append([bm.verts.new(p) for p in (
            (x0, -ahead + c * inner, WHEEL_RADIUS + s * inner), (x1, -ahead + c * inner, WHEEL_RADIUS + s * inner),
            (x1 - side * .015, -ahead + c * (outer - .03), WHEEL_RADIUS + s * (outer - .03)), (x0, -ahead + c * outer, WHEEL_RADIUS + s * outer))])
    for a, b in zip(rows, rows[1:]):
        for j in range(4):
            bm.faces.new((a[j], a[(j + 1) % 4], b[(j + 1) % 4], b[j]))
    bm.faces.new(rows[0])
    bm.faces.new(rows[-1])
    obj = sc.new_object("Flare", bm, ["orange_dark"])
    sc.bevel(obj, .012, 1, 50)
    return obj


def wheel(name, ahead, side):
    r, w = WHEEL_RADIUS, WHEEL_WIDTH / 2
    # Ring colours: 0 rubber, 1 rim, 2 dark
    profile = [(r * .60, -w, 0), (r * .92, -w, 0), (r, -w * .72, 0), (r, w * .72, 0), (r * .92, w, 0),
               (r * .70, w, 1), (r * .655, w * .94, 1), (r * .61, w * .35, 2), (r * .12, w * .30, 2)]
    parts = [sc.lathe("Tyre", profile, WHEEL_SEGMENTS, ["rubber", "rim", "black"])]
    for i in range(5):
        spoke = sc.box("Spoke", (w * .62, 0, r * .36), (.05, .085, r * .60), "rim", .012, 1, (1, .72))
        spoke.data.transform(Matrix.Rotation(2 * math.pi * i / 5, 4, "X"))
        parts.append(spoke)
    parts.append(sc.lathe("Hub", [(.062, w * .4, 0), (.062, w * .80, 0), (.045, w * .88, 0)], 10, ["yellow"]))
    obj = sc.join(name, parts)
    if side < 0:
        obj.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
        obj.data.flip_normals()
    obj.location = (side * TRACK, -ahead, r)
    return obj


def main():
    sc.reset()
    image = sc.write_palette()
    parts = split(body_shell())
    box = sc.box

    # ---- fixed body: cabin, flares, lights, wing, exhausts
    fixed = [parts["Body"], cabin()]
    fixed += [arch_flare(a, s) for a in (AXLE_FRONT, AXLE_REAR) for s in (-1, 1)]
    fixed.append(box("Tub", (0, -.02, .56), (1.62, 1.5, .50), "black", 0))       # dark inside, seen if a door goes
    fixed.append(box("Engine", (0, -1.42, .52), (.86, .95, .36), "metal", .03, 1))
    fixed.append(box("Grille", (0, -2.095, .53), (1.0, .05, .11), "black", .01, 1))
    fixed.append(box("RoofStripe", (0, .33, 1.279), (.34, .72, .022), STRIPE, .006, 1, tilt=-1.4))
    fixed.append(box("RoofScoop", (0, .12, 1.305), (.30, .34, .075), TRIM, .02, 1, (.75, .7)))
    fixed.append(deck_stripe("DeckStripe", -1.36, -2.09))
    fixed.append(deck_stripe("NoseStripe", 2.09, 1.935))
    fixed.append(box("HoodBay", (0, -1.30, .66), (1.15, 1.02, .16), "black", 0))
    for s in (-1, 1):
        # Slanted headlights in dark pods give the front an angry brow.
        pod = box("Pod", (0, 0, 0), (.36, .10, .15), "black", .012, 1)
        lamp = box("Lamp", (0, -.045, .005), (.29, .05, .075), "headlight", .012, 1)
        for piece in (pod, lamp):
            piece.data.transform(Matrix.Translation((s * .585, -2.075, .565)) @ Matrix.Rotation(s * math.radians(18), 4, "Z")
                                 @ Matrix.Rotation(-s * math.radians(11), 4, "Y"))
            fixed.append(piece)
        fixed.append(box("TailPod", (s * .52, 2.10, .80), (.66, .07, .15), "black", .012, 1))
        fixed.append(box("Tail", (s * .52, 2.13, .80), (.58, .05, .085), "taillight", .012, 1))
        fixed.append(box("Skirt", (s * .925, 0, .235), (.11, 1.74, .11), TRIM, .02, 1))
        fixed.append(box("Intake", (s * .955, .80, .66), (.06, .22, .20), "black", .015, 1, tilt=-14))
        fixed.append(box("WingPost", (s * .60, 1.90, 1.075), (.05, .20, .24), TRIM, .01, 1, (1, .7)))
        fixed.append(box("WingEnd", (s * .945, 1.95, 1.20), (.04, .42, .20), "orange_dark", .012, 1))
        for k in (0, 1):
            pipe = sc.lathe("Pipe", [(.052, 0, 0), (.052, .20, 0), (.036, .20, 1), (.036, .12, 1)], 10, ["chrome", "black"])
            pipe.data.transform(Matrix.Translation((s * (.36 + .13 * k), 2.06, .30)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
            fixed.append(pipe)
    fixed.append(box("Wing", (0, 1.95, 1.205), (1.86, .36, .045), STRIPE, .014, 2, tilt=7))
    body = sc.join("Body", fixed)

    # ---- hood, hinged at the windscreen
    hood = sc.join("Hood", [parts["Hood"],
        deck_stripe("HoodStripe", 1.905, .815),
        box("Scoop", (0, -1.18, .905), (.42, .54, .13), PAINT, .03, 2, (.78, .72), 4),
        box("ScoopMouth", (0, -1.425, .893), (.29, .05, .062), "black", .008, 1, tilt=4)],
        (0, -SECTIONS[HOOD_SPAN[1]][0], .885))

    # ---- doors, hinged at the front edge
    hinge_y = -SECTIONS[DOOR_SPAN[0]][0]
    doors = []
    for key, s in (("DoorL", 1), ("DoorR", -1)):
        doors.append(sc.join(key, [parts[key],
            box("Handle", (s * .925, .42, .765), (.035, .17, .035), TRIM, .008, 1),
            box("Flash", (s * .932, .06, .50), (.02, 1.02, .07), STRIPE, .006, 1),
            box("MirrorArm", (s * .90, -.50, .90), (.16, .05, .04), TRIM, .008, 1),
            box("Mirror", (s * 1.0, -.49, .945), (.17, .11, .115), PAINT, .025, 2)],
            (s * .92, hinge_y, .5)))

    # ---- bumpers
    front_outline = [(-.985, -1.83), (-.985, -1.98), (-.80, -2.20), (.80, -2.20), (.985, -1.98), (.985, -1.83)]
    front = sc.join("BumperF", [
        sc.prism("Bar", front_outline, .20, .47, TRIM, .035, 2),
        box("Mouth", (0, -2.19, .335), (1.02, .05, .13), "black", .012, 1),
        box("Splitter", (0, -2.12, .185), (1.78, .30, .035), STRIPE, .01, 1),
        *[box("Fog", (s * .67, -2.195, .335), (.15, .05, .085), "indicator", .012, 1) for s in (-1, 1)]],
        (0, -2.0, .335))
    rear_outline = [(.985, 1.84), (.985, 1.98), (.84, 2.18), (-.84, 2.18), (-.985, 1.98), (-.985, 1.84)]
    rear = sc.join("BumperR", [
        sc.prism("Bar", rear_outline, .33, .64, TRIM, .035, 2),
        box("Plate", (0, 2.185, .49), (.42, .03, .14), "white", .008, 1),
        *[box("Fin", (x, 2.10, .27), (.03, .24, .14), "black", .006, 1) for x in (-.18, 0, .18)]],
        (0, 2.0, .47))

    wheels = [wheel(n, a, s) for n, a, s in (
        ("WheelFL", AXLE_FRONT, 1), ("WheelFR", AXLE_FRONT, -1), ("WheelRL", AXLE_REAR, 1), ("WheelRR", AXLE_REAR, -1))]

    objects = [body, hood, *doors, front, rear, *wheels]
    spare = sc.copies_for_wreck(objects)
    sc.finish(objects, image)
    total = sc.report(objects)
    if not 3000 <= total <= 8000:
        print(f"[Model] WARNING: {total} tris is outside 3,000-8,000")
    sc.export_fbx(objects, NAME)
    for _, copy in spare:
        copy.hide_render = True
    sc.render_previews(NAME)
    for _, copy in spare:
        copy.hide_render = False
    sc.export_wreck(spare, image, NAME)


main()
