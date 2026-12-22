"""Slamway traffic: sedan, van, pickup, box truck and bus, in the same chunky style as the player car. Run:
blender --background --python Tools/Blender/make_traffic.py
Add "-- Sedan Bus" to the end to make only some of them."""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import car_kit as ck
import slam_common as sc

# ---------------------------------------------------------------- settings
# Each paint colour becomes its own model: TrafficSedan_blue and so on. Orange is left for the player.
# Sedans, vans and pickups now come from make_cars.py.
PAINTS = {
    "Truck": ["purple", "lime"],
    "Bus": ["pink"],
}
WHEEL_SEGMENTS = 28
BEVEL = 0.03
TRIS = (3000, 8000)
# Sizes are in metres, "ahead" counts forward from the middle of the vehicle.
# ----------------------------------------------------------------

box = sc.box
LEFT, RIGHT = 1, -1     # Blender +X is the vehicle's left


def shell(sections, paint, axles=(), arch=0.45, wheel_r=0.38, name="Shell"):
    """Lofted lower body. Sections, nose to tail: ahead, half width, floor, top."""
    bm = bmesh.new()
    rings = []
    for ahead, w, floor, top in sections:
        half = [(w * .92, floor), (w, floor + .10), (w, top - .10), (w * .94, top)]
        ring = half + [(-x, z) for x, z in reversed(half)]
        rings.append([bm.verts.new((x, -ahead, z)) for x, z in ring])
    n = len(rings[0])
    for a, b in zip(rings, rings[1:]):
        for j in range(n):
            k = (j + 1) % n
            bm.faces.new((a[j], a[k], b[k], b[j]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    obj = sc.new_object(name, bm, [paint, "black"])
    width = max(s[1] for s in sections)
    for ahead in axles:
        for side in (-1, 1):
            cut = bmesh.new()
            bmesh.ops.create_cone(cut, cap_ends=True, segments=18, radius1=arch, radius2=arch, depth=.8,
                                  matrix=Matrix.Translation((side * width, -ahead, wheel_r)) @ Matrix.Rotation(math.pi / 2, 4, "Y"))
            cut_with(obj, sc.new_object("Cutter", cut, ["black"]))
    sc.bevel(obj, BEVEL, 2)
    return obj


def cut_with(obj, cutter):
    sc.modify(obj, "BOOLEAN", object=cutter, operation="DIFFERENCE", solver="EXACT")
    bpy.data.objects.remove(cutter)


def upper(base, roof, paint, panes, bevel=.04):
    """A block on top of the body, with glass laid on its faces.
    base and roof: (front, back, half width, height). panes: (face, u0, u1, v0, v1) as shares of the face."""
    (bf, bb, bw, bz), (tf, tb, tw, tz) = base, roof
    if not isinstance(bz, tuple):
        bz = (bz, bz)
    low = [Vector((bw, -bf, bz[0])), Vector((-bw, -bf, bz[0])), Vector((-bw, -bb, bz[1])), Vector((bw, -bb, bz[1]))]
    high = [Vector((tw, -tf, tz)), Vector((-tw, -tf, tz)), Vector((-tw, -tb, tz)), Vector((tw, -tb, tz))]
    bm = bmesh.new()
    lo, hi = [bm.verts.new(p) for p in low], [bm.verts.new(p) for p in high]
    bm.faces.new(lo)
    bm.faces.new(hi)
    for i in range(4):
        bm.faces.new((lo[i], lo[(i + 1) % 4], hi[(i + 1) % 4], hi[i]))
    block = sc.new_object("Upper", bm, [paint])
    sc.bevel(block, bevel, 3)
    parts = [block]
    # u runs front to back on the sides, and across on the front and back.
    corners = {"front": (0, 1), "back": (2, 3), "left": (0, 3), "right": (1, 2)}
    middle = sum(low + high, Vector()) / 8
    for face, u0, u1, v0, v1 in panes:
        a, b = corners[face]
        quad = [low[a].lerp(low[b], u).lerp(high[a].lerp(high[b], u), v) for u, v in ((u0, v0), (u1, v0), (u1, v1), (u0, v1))]
        parts.append(slab(quad, middle, "glass"))
    return parts


def slab(quad, away_from, col, lift=.012, sink=.03, bevel=.008):
    """A thin plate on four corners, standing slightly proud of the surface."""
    normal = (quad[1] - quad[0]).cross(quad[3] - quad[0]).normalized()
    if normal.dot(quad[0] - away_from) < 0:
        normal = -normal
    bm = bmesh.new()
    top, bottom = [bm.verts.new(p + normal * lift) for p in quad], [bm.verts.new(p - normal * sink) for p in quad]
    bm.faces.new(top)
    bm.faces.new(bottom)
    for i in range(4):
        bm.faces.new((top[i], top[(i + 1) % 4], bottom[(i + 1) % 4], bottom[i]))
    obj = sc.new_object("Slab", bm, [col])
    sc.bevel(obj, bevel, 1)
    return obj


def door(name, side, front, back, z0, z1, x, paint, glass=None, handle=True):
    """A flat door hinged at its front edge. Returns the door and the dark gap behind it."""
    mid, long, tall = -(front + back) / 2, front - back, z1 - z0
    gap = box("Gap", (side * x, mid, (z0 + z1) / 2), (.03, long + .035, tall + .035), "black", .004, 1)
    parts = [box("Panel", (side * (x + .012), mid, (z0 + z1) / 2), (.05, long, tall), paint, .014, 2)]
    if handle:
        parts.append(box("Handle", (side * (x + .045), -back - .16, z1 - .13), (.03, .17, .035), "trim", .008, 1))
    if glass:
        parts.append(box("Glass", (side * (x + .034), mid, (glass[0] + glass[1]) / 2), (.03, long - .16, glass[1] - glass[0]), "glass", .01, 1))
    return sc.join(name, parts, (side * x, -front, (z0 + z1) / 2)), gap


def flare(ahead, side, x, r, wheel_r, col="trim"):
    bm = bmesh.new()
    rows = []
    for i in range(13):
        a = math.radians(-4 + 188 * i / 12)
        c, s = math.cos(a), math.sin(a)
        rows.append([bm.verts.new((side * (x + dx), -ahead + c * (r + dr), wheel_r + s * (r + dr)))
                     for dx, dr in ((-.06, -.01), (.035, -.01), (.025, .055), (-.06, .07))])
    for a, b in zip(rows, rows[1:]):
        for j in range(4):
            bm.faces.new((a[j], a[(j + 1) % 4], b[(j + 1) % 4], b[j]))
    bm.faces.new(rows[0])
    bm.faces.new(rows[-1])
    obj = sc.new_object("Flare", bm, [col])
    sc.bevel(obj, .01, 1, 50)
    return obj


def wheel(name, ahead, side, track, r, width, hub="rim"):
    w = width / 2
    profile = [(r * .6, -w, 0), (r * .92, -w, 0), (r, -w * .7, 0), (r, w * .7, 0), (r * .92, w, 0),
               (r * .66, w, 1), (r * .60, w * .85, 1), (r * .54, w * .5, 2), (r * .15, w * .5, 2)]
    parts = [sc.lathe("Tyre", profile, WHEEL_SEGMENTS, ["rubber", hub, "trim"]),
             sc.lathe("Hub", [(r * .22, w * .4, 0), (r * .22, w * .8, 0), (r * .15, w * .9, 0)], 10, [hub])]
    for i in range(6):
        spoke = box("Spoke", (w * .62, 0, r * .38), (.04, r * .17, r * .42), hub, .008, 1)
        spoke.data.transform(Matrix.Rotation(math.pi * i / 3, 4, "X"))
        parts.append(spoke)
    obj = sc.join(name, parts)
    if side < 0:
        obj.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
        obj.data.flip_normals()
    obj.location = (side * track, -ahead, r)
    return obj


def wheels(front, rear, track, r, width, hub="rim", rear_width=None):
    out = []
    for name, ahead, w in (("F", front, width), ("R", rear, rear_width or width)):
        for letter, side in (("L", LEFT), ("R", RIGHT)):
            out.append(wheel("Wheel" + name + letter, ahead, side, track + width / 2 - w / 2, r, w, hub))
    return out


def bumper(name, ahead, half_width, z0, z1, extras=(), col="trim", depth=.2):
    s = 1 if ahead > 0 else -1
    a = abs(ahead)
    outline = [(-half_width, -s * (a - depth)), (-half_width, -s * (a - .06)), (-half_width + .13, -s * (a + .06)),
               (half_width - .13, -s * (a + .06)), (half_width, -s * (a - .06)), (half_width, -s * (a - depth))]
    return sc.join(name, [sc.prism("Bar", outline, z0, z1, col, .03, 2), *extras], (0, -s * (a - .1), (z0 + z1) / 2))


def pair(name, x, y, z, size, col, bevel=.012):
    return [box(name, (s * x, y, z), size, col, bevel, 1) for s in (-1, 1)]


def mirrors(ahead, x, z, col, size=(.16, .11, .13)):
    return pair("Arm", x + .04, -ahead, z - .03, (.14, .05, .04), "trim", .006) + pair("Mirror", x + .15, -ahead, z, size, col, .025)


def sedan(paint):
    r, x = .35, .92
    body = [shell([(2.18, .80, .32, .66), (2.0, .89, .26, .80), (1.0, x, .24, .90), (-1.3, x, .24, .95), (-2.05, .905, .28, .96), (-2.24, .84, .36, .88)],
                  paint, (1.40, -1.38), .43, r)]
    body += upper((.98, -1.62, .82, (.88, .93)), (.18, -1.0, .66, 1.43), paint, [
        ("front", .07, .93, .10, .90), ("back", .08, .92, .14, .88), ("left", .10, .47, .10, .86), ("left", .53, .88, .10, .86),
        ("right", .10, .47, .10, .86), ("right", .53, .88, .10, .86)])
    parts = []
    for side, letter in ((LEFT, "L"), (RIGHT, "R")):
        for name, a, b in (("Door" + letter, .90, -.04), ("DoorR" + letter, -.08, -.90)):
            panel, gap = door(name, side, a, b, .36, .85, x - .012, paint)
            parts.append(panel)
            body.append(gap)
        body += [flare(a, side, x, .43, r, paint) for a in (1.40, -1.38)]
    body += pair("Pod", .60, -2.13, .66, (.42, .14, .15), "black") + pair("Lamp", .60, -2.19, .665, (.34, .06, .09), "headlight")
    body += pair("TailPod", .60, 2.19, .79, (.44, .10, .17), "black") + pair("Tail", .60, 2.235, .79, (.37, .05, .11), "taillight")
    body += pair("Skirt", x, 0, .27, (.08, 1.8, .09), "trim") + mirrors(.80, .86, .95, paint)
    body.append(box("Grille", (0, -2.15, .62), (.70, .08, .13), "black", .012, 1))
    body.append(box("Under", (0, 0, .30), (1.4, 3.9, .14), "black", .02, 1))
    hood = sc.join("Hood", [box("Gap", (0, -1.50, .846), (1.46, .98, .05), "black", .004, 1, tilt=5.7),
                            box("Panel", (0, -1.50, .858), (1.42, .94, .06), paint, .02, 2, (.96, .96), 5.7)], (0, -1.02, .88))
    parts += [hood,
              bumper("BumperF", 2.2, .90, .26, .50, [box("Mouth", (0, -2.26, .37), (.9, .04, .09), "black", .01, 1), *pair("Fog", .66, -2.245, .38, (.13, .05, .07), "indicator")]),
              bumper("BumperR", -2.26, .90, .32, .58, [box("Plate", (0, 2.325, .46), (.42, .03, .13), "white", .008, 1)])]
    return body, parts + wheels(1.40, -1.38, .79, r, .26)


def van(paint):
    r, x = .38, .98
    body = [shell([(2.42, .86, .36, .78), (2.24, .95, .28, .98), (1.72, x, .26, 1.14), (-2.38, x, .28, 1.16), (-2.46, .95, .34, 1.12)],
                  paint, (1.62, -1.58), .47, r)]
    body += upper((1.74, -2.46, .955, 1.08), (.92, -2.40, .84, 2.22), paint, [
        ("front", .06, .94, .12, .90), ("left", .09, .27, .14, .80), ("right", .09, .27, .14, .80),
        ("back", .07, .47, .40, .86), ("back", .53, .93, .40, .86)], .07)
    parts = []
    for side, letter in ((LEFT, "L"), (RIGHT, "R")):
        panel, gap = door("Door" + letter, side, 1.10, .22, .36, 1.05, x - .012, paint)
        parts.append(panel)
        body.append(gap)
        body += [flare(a, side, x, .47, r) for a in (1.62, -1.58)]
        body.append(box("Band", (side * (x + .006), .48, .74), (.03, 1.1, .13), "white", .008, 1))
        body.append(box("Rail", (side * .62, .75, 2.27), (.06, 2.6, .05), "trim", .012, 1))
    for y in (-.2, .75, 1.7):
        body.append(box("Bar", (0, y, 2.30), (1.36, .07, .04), "trim", .01, 1))
    body.append(box("Ladder", (.28, .8, 2.345), (.05, 2.5, .05), "metal", .01, 1))
    body.append(box("Ladder", (-.10, .8, 2.345), (.05, 2.5, .05), "metal", .01, 1))
    body += [box("Rung", (.09, -.35 + .33 * i, 2.345), (.38, .04, .035), "metal", .006, 1) for i in range(8)]
    body += pair("Pod", .64, -2.36, .78, (.38, .16, .22), "black") + pair("Lamp", .64, -2.43, .79, (.30, .06, .15), "headlight")
    body += pair("Tail", .89, 2.47, .92, (.13, .06, .42), "taillight") + mirrors(1.12, .92, 1.28, "trim", (.14, .12, .24))
    body += [box("Grille", (0, -2.40, .74), (.78, .10, .16), "black", .012, 1), box("Seam", (0, 2.46, 1.0), (.03, .03, 1.2), "black", .004, 1),
             box("Under", (0, 0, .34), (1.5, 4.2, .16), "black", .02, 1)]
    hood = sc.join("Hood", [box("Panel", (0, -2.02, 1.075), (1.56, .50, .06), paint, .02, 2, (.95, .95), 17)], (0, -1.76, 1.14))
    parts += [hood, bumper("BumperF", 2.46, .97, .28, .56, [box("Mouth", (0, -2.52, .42), (1.0, .04, .10), "black", .01, 1), *pair("Fog", .70, -2.505, .42, (.13, .05, .08), "indicator")]),
              bumper("BumperR", -2.48, .97, .34, .58, [box("Plate", (0, 2.545, .47), (.42, .03, .13), "white", .008, 1)])]
    return body, parts + wheels(1.62, -1.58, .84, r, .27)


def pickup(paint):
    r, x = .43, 1.0
    base = shell([(2.60, .90, .48, .92), (2.44, .97, .40, 1.06), (1.0, x, .38, 1.12), (-2.55, x, .40, 1.12), (-2.62, .96, .46, 1.08)],
                 paint, (1.72, -1.66), .53, r)
    bed = bmesh.new()
    bmesh.ops.create_cube(bed, size=1, matrix=Matrix.Translation((0, 1.72, 1.12)) @ Matrix.Diagonal((1.62, 1.62, .72, 1)))
    cut_with(base, sc.new_object("Cutter", bed, ["trim"]))
    body = [base]
    body += upper((1.08, -.84, .90, 1.06), (.36, -.62, .74, 1.80), paint, [
        ("front", .07, .93, .12, .90), ("back", .12, .88, .22, .86), ("left", .12, .54, .12, .86), ("left", .60, .91, .12, .86),
        ("right", .12, .54, .12, .86), ("right", .60, .91, .12, .86)], .05)
    parts = []
    for side, letter in ((LEFT, "L"), (RIGHT, "R")):
        panel, gap = door("Door" + letter, side, 1.02, -.12, .50, 1.04, x - .012, paint)
        parts.append(panel)
        body.append(gap)
        body += [flare(a, side, x, .53, r) for a in (1.72, -1.66)]
        body.append(box("Step", (side * 1.0, 0, .38), (.16, 1.9, .07), "metal", .015, 1))
        body.append(box("RollPost", (side * .74, 1.02, 1.42), (.08, .08, .72), "trim", .015, 1))
        body.append(box("RollBrace", (side * .74, 1.36, 1.38), (.07, .08, .78), "trim", .015, 1, tilt=52))
    body.append(box("RollTop", (0, 1.02, 1.79), (1.56, .08, .08), "trim", .015, 1))
    body += [box("RoofLamp", (x0, .95, 1.88), (.20, .10, .12), "headlight", .02, 1) for x0 in (-.45, -.15, .15, .45)]
    body += [box("Crate", (-.38, 1.75, 1.08), (.62, .62, .62), "brown", .02, 1), box("CrateBand", (-.38, 1.75, 1.08), (.64, .64, .09), "sand", .008, 1),
             box("Crate", (.34, 2.0, .98), (.55, .7, .42), "sand", .02, 1)]
    body += pair("Pod", .68, -2.53, .90, (.40, .18, .20), "black") + pair("Lamp", .68, -2.61, .905, (.31, .06, .13), "headlight")
    body += pair("Tail", .90, 2.62, .90, (.15, .06, .28), "taillight") + mirrors(.98, .93, 1.20, paint, (.17, .12, .18))
    body += [box("Grille", (0, -2.57, .84), (.90, .12, .26), "black", .015, 1), *[box("Slat", (0, -2.64, .76 + .08 * i), (.84, .03, .03), "chrome", .006, 1) for i in range(3)],
             box("Under", (0, 0, .46), (1.5, 4.6, .16), "black", .02, 1)]
    hood = sc.join("Hood", [box("Gap", (0, -1.72, 1.082), (1.66, 1.26, .05), "black", .004, 1, tilt=2.4), box("Panel", (0, -1.72, 1.10), (1.62, 1.22, .07), paint, .022, 2, (.95, .95), 2.4),
                            box("Bulge", (0, -1.68, 1.155), (.80, .92, .07), paint, .025, 2, (.86, .86), 2.4)], (0, -1.10, 1.12))
    parts += [hood, bumper("BumperF", 2.66, 1.0, .38, .66, [box("Winch", (0, -2.735, .52), (.7, .04, .11), "black", .01, 1), *pair("Fog", .72, -2.71, .52, (.14, .05, .09), "indicator")], "metal"),
              bumper("BumperR", -2.66, .99, .44, .66, [box("Plate", (0, 2.725, .56), (.42, .03, .13), "white", .008, 1)], "metal")]
    return body, parts + wheels(1.72, -1.66, .88, r, .32)


def truck(paint):
    r, x = .50, 1.12
    body = [shell([(3.95, 1.03, .50, 1.40), (3.84, 1.10, .46, 1.48), (2.05, x, .46, 1.50), (1.96, 1.10, .50, 1.48)], paint, (3.05,), .60, r)]
    body += upper((3.90, 1.98, 1.07, 1.42), (3.56, 2.02, .98, 2.62), paint, [
        ("front", .06, .94, .10, .84), ("left", .10, .66, .10, .80), ("right", .10, .66, .10, .80)], .06)
    body.append(box("Deflector", (0, -2.62, 2.82), (1.70, 1.0, .46), paint, .06, 2, (.92, .55)))
    body.append(box("Cargo", (0, 1.08, 2.08), (2.40, 5.80, 2.28), "white", .05, 2))
    for side in (-1, 1):
        body += [box("Rib", (side * 1.205, -1.55 + .75 * i, 2.08), (.045, .07, 2.12), "concrete", .012, 1) for i in range(8)]
        body.append(box("Stripe", (side * 1.222, 1.08, 1.62), (.03, 5.6, .30), paint, .008, 1))
        body.append(box("Slash", (side * 1.226, 1.08, 2.45), (.03, 3.2, .16), "yellow", .008, 1))
        body.append(box("SideGuard", (side * 1.08, .15, .66), (.05, 2.4, .26), "metal", .012, 1))
        body.append(box("MudFlap", (side * .95, 3.35, .52), (.46, .04, .60), "black", .008, 1))
        body.append(sc.lathe("Tank", [(.24, 0, 0), (.27, .05, 0), (.27, .85, 0), (.24, .90, 0)], 14, ["chrome"]))
        body[-1].data.transform(Matrix.Translation((side * .82, -1.7, .72)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
    body += [box("Chassis", (0, .4, .80), (.90, 7.0, .26), "black", .02, 1), box("Fender", (0, 2.45, .93), (2.2, 1.5, .06), "trim", .015, 1),
             box("Grille", (0, -3.93, 1.05), (1.30, .10, .52), "black", .015, 1), *[box("Slat", (0, -3.99, .88 + .11 * i), (1.22, .03, .045), "chrome", .008, 1) for i in range(4)],
             box("DoorSeam", (0, 3.985, 2.08), (.04, .03, 2.1), "black", .004, 1)]
    body += pair("Bolt", .16, 4.0, 1.9, (.05, .05, 1.5), "metal") + pair("RearLamp", 1.02, 3.96, .84, (.26, .08, .16), "taillight")
    body += [box("Marker", (x0, -2.93, 2.97), (.14, .08, .07), "indicator", .015, 1) for x0 in (-.55, -.2, .2, .55)]
    body += mirrors(3.55, 1.05, 1.95, "trim", (.13, .14, .46))
    parts = []
    for side, letter in ((LEFT, "L"), (RIGHT, "R")):
        panel, gap = door("Door" + letter, side, 2.44, 2.04, .62, 1.40, x - .012, paint)
        parts.append(panel)
        body.append(gap)
        body.append(flare(3.05, side, x, .60, r))
    hood = sc.join("Hood", [box("Panel", (0, -3.955, 1.385), (1.9, .06, .14), paint, .02, 2)], (0, -3.93, 1.45))
    lamps = pair("Lamp", .84, -4.055, .62, (.34, .06, .16), "headlight") + pair("Fog", .48, -4.055, .62, (.16, .05, .10), "indicator")
    parts += [hood, bumper("BumperF", 3.98, 1.13, .42, .82, lamps, "trim", .3),
              bumper("BumperR", -3.98, 1.10, .50, .70, [box("Plate", (0, 4.045, .60), (.44, .03, .13), "white", .008, 1)], "metal")]
    return body, parts + wheels(3.05, -2.45, .94, r, .32, "metal", .52)


def bus(paint):
    r, x = .50, 1.24
    axles = (3.75, -2.95)
    body = [shell([(5.46, 1.14, .42, 1.30), (5.36, 1.22, .36, 1.42), (-5.34, x, .36, 1.42), (-5.46, 1.18, .42, 1.36)], paint, axles, .60, r)]
    glass = [("front", .05, .95, .04, .76), ("back", .12, .88, .28, .76)]
    glass += [(side, .02 + .122 * i, .125 + .122 * i, .12, .70) for side in ("left", "right") for i in range(8)]
    body += upper((5.42, -5.42, 1.225, 1.36), (5.20, -5.30, 1.12, 3.0), "white", glass, .09)
    for side in (-1, 1):
        body.append(box("Band", (side * (x + .002), 0, 1.28), (.03, 10.4, .10), "yellow", .008, 1))
        body += [flare(a, side, x, .60, r) for a in axles]
        body += [box("Vent", (side * (x + .002), 4.2 + .28 * i, .80), (.03, .18, .34), "black", .008, 1) for i in range(3)]
        body.append(box("Skirt", (side * x, .4, .40), (.05, 5.2, .08), "trim", .012, 1))
    body += [box("Sign", (0, -5.30, 2.72), (1.80, .10, .28), "black", .02, 1), *[box("SignText", (-.62 + .31 * i, -5.36, 2.72), (.20, .03, .13), "indicator", .008, 1) for i in range(5)],
             box("Pack", (0, 2.8, 3.06), (1.60, 2.2, .24), "concrete", .05, 2, (.92, .94)), box("Pack", (0, -2.0, 3.04), (1.4, 1.5, .18), "concrete", .05, 2, (.92, .92)),
             box("Under", (0, 0, .46), (2.0, 10.2, .20), "black", .02, 1), box("Grille", (0, -5.46, .90), (1.1, .08, .30), "black", .015, 1), box("RearGrille", (0, 5.46, .95), (1.3, .06, .44), "black", .015, 1)]
    body += pair("LampPod", .84, -5.43, .92, (.48, .12, .30), "black") + pair("Lamp", .84, -5.49, .92, (.38, .06, .20), "headlight")
    body += pair("Tail", 1.04, 5.46, 1.0, (.18, .07, .46), "taillight") + mirrors(5.30, 1.14, 2.2, "trim", (.14, .14, .42))
    parts = []
    # Passengers get off on the right, at the kerb.
    for name, front, back in (("DoorFront", 5.02, 4.44), ("DoorMid", .55, -.65)):
        panel, gap = door(name, RIGHT, front, back, .46, 2.30, x - .012, paint, (.72, 2.16), False)
        parts.append(panel)
        body.append(gap)
    parts.append(bumper("BumperF", 5.48, 1.23, .34, .66, [*pair("Fog", .90, -5.555, .50, (.18, .05, .10), "indicator"), box("Plate", (0, -5.555, .50), (.44, .03, .13), "white", .008, 1)]))
    parts.append(bumper("BumperR", -5.48, 1.23, .36, .66, [box("Plate", (0, 5.545, .52), (.44, .03, .13), "white", .008, 1)]))
    return body, parts + wheels(axles[0], axles[1], 1.06, r, .32, "metal")


MAKERS = {"Truck": truck, "Bus": bus}


def main():
    chosen = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(MAKERS)
    for kind in chosen:
        for number, paint in enumerate(PAINTS[kind]):
            sc.reset()
            image = sc.write_palette()
            body, parts = MAKERS[kind](paint)
            objects = [sc.join("Body", body), *parts]
            ck.finish(objects, paint=paint)
            name = f"Traffic{kind}_{paint}"
            print("[Model] ----", name)
            total = sc.report(objects)
            if not TRIS[0] <= total <= TRIS[1]:
                print(f"[Model] WARNING: {name} has {total} tris, outside {TRIS}")
            sc.export_fbx(objects, name)
            if number == 0:
                length = max(o.dimensions.y for o in objects)
                sc.render_previews("Traffic" + kind, (0, 0, .75 if length < 6 else 1.4), 2.1 * length + .3)


if __name__ == "__main__":
    main()
