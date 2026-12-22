"""Slamway rival cars: a muscle car, a wedge and a rally hatch. Run:
blender --background --python Tools/Blender/make_rivals.py
Add "-- Muscle" to the end to make only one."""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import slam_common as sc
import make_traffic
from make_traffic import LEFT, RIGHT, bumper, door, flare, mirrors, pair, shell, upper, wheels

# ---------------------------------------------------------------- settings
# Paint, then stripe. Each pair becomes its own model: RivalMuscle_purple and so on.
PAINTS = {
    "Muscle": [("purple", "white"), ("black", "red")],
    "Wedge": [("teal", "yellow"), ("pink", "white")],
    "Rally": [("lime", "black")],
}
# These match the car physics, so every racing car can share it.
WHEEL_RADIUS, WHEEL_WIDTH, AXLE, TRACK = .36, .31, 1.38, .86
ARCH = .44
TRIS = (3000, 8000)
make_traffic.WHEEL_SEGMENTS = 14
# ----------------------------------------------------------------


def box(name, centre, size, col, bevel_width=0.015, segments=2, *rest, **more):
    """Small parts get one bevel step, which keeps the count down."""
    return sc.box(name, centre, size, col, bevel_width, segments if max(size) > 1.3 else 1, *rest, **more)


def tidy(obj):
    """Removes the slivers that bevels leave on very thin parts."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=.0015)
    bm.to_mesh(obj.data)
    bm.free()


def pipes(z=.30, y=2.10):
    """Exhausts sit where the game puts the boost flames."""
    out = []
    for x in (.36, .49):
        for s in (-1, 1):
            pipe = sc.lathe("Pipe", [(.052, 0, 0), (.052, .18, 0), (.036, .18, 1), (.036, .1, 1)], 10, ["chrome", "black"])
            pipe.data.transform(Matrix.Translation((s * x, y, z)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
            out.append(pipe)
    return out


def arches(x, col):
    return [flare(a, s, x, ARCH, WHEEL_RADIUS, col) for a in (AXLE, -AXLE) for s in (LEFT, RIGHT)]


def doors(x, front, back, z0, z1, paint, body):
    out = []
    for side, letter in ((LEFT, "L"), (RIGHT, "R")):
        panel, gap = door("Door" + letter, side, front, back, z0, z1, x, paint)
        out.append(panel)
        body.append(gap)
    return out


def muscle(paint, stripe):
    x = .965
    body = [shell([(2.16, .84, .27, .76), (2.02, .93, .20, .88), (1.0, .955, .20, .95), (-1.4, x, .20, .99), (-2.08, .94, .26, 1.02), (-2.2, .88, .34, .97)],
                  paint, (AXLE, -AXLE), ARCH, WHEEL_RADIUS)]
    body += upper((.42, -1.62, .82, (.92, .97)), (-.14, -.92, .66, 1.35), paint, [
        ("front", .06, .94, .12, .90), ("back", .10, .90, .14, .86), ("left", .10, .58, .14, .84), ("right", .10, .58, .14, .84)], .035)
    body += arches(x, paint) + pipes() + mirrors(.22, .90, 1.0, paint)
    for s in (-1, 1):
        body.append(box("RoofStripe", (s * .17, .53, 1.352), (.17, .74, .02), stripe, .005, 1))
        body.append(box("DeckStripe", (s * .17, 1.88, 1.012), (.17, .44, .03), stripe, .005, 1, tilt=2))
        body.append(box("SidePipe", (s * 1.0, .02, .25), (.10, 1.66, .10), "chrome", .035, 2))
        body.append(box("Louver", (s * .80, 1.0, 1.14), (.03, .34, .13), "black", .01, 1))
        body += [box("Lamp", (s * dx, -2.17, .66), (.17, .07, .17), "headlight", .045, 2) for dx in (.44, .66)]
        body += [box("Tail", (s * (.36 + .20 * i), 2.19, .80), (.15, .07, .15), "taillight", .02, 1) for i in range(3)]
    body += [box("Grille", (0, -2.13, .66), (1.62, .08, .24), "black", .015, 1), *[box("Slat", (0, -2.18, .60 + .06 * i), (.60, .02, .025), "chrome", .005, 1) for i in range(3)],
             box("TailPanel", (0, 2.15, .80), (1.56, .08, .22), "black", .015, 1), box("Spoiler", (0, 2.08, 1.10), (1.80, .24, .07), stripe, .02, 2, tilt=-8),
             box("SpoilerFoot", (0, 2.08, 1.05), (1.60, .12, .09), "trim", .01, 1), box("Under", (0, 0, .28), (1.4, 3.9, .14), "black", .02, 1)]
    engine = [box("Block", (0, -1.20, 1.04), (.46, .56, .16), "metal", .025, 2), box("Blower", (0, -1.20, 1.17), (.34, .48, .13), "chrome", .03, 2),
              box("Scoop", (0, -1.24, 1.30), (.42, .32, .15), "red", .035, 2, (.86, .8)), box("Mouth", (0, -1.395, 1.30), (.32, .04, .09), "black", .01, 1)]
    hood = sc.join("Hood", [box("Gap", (0, -1.26, .925), (1.60, 1.46, .05), "black", .004, 1, tilt=2.6), box("Panel", (0, -1.26, .945), (1.56, 1.42, .06), paint, .02, 2, (.96, .97), 2.6),
                            *[box("Stripe", (s * .30, -1.26, .975), (.15, 1.38, .02), stripe, .005, 1, tilt=2.6) for s in (-1, 1)], *engine], (0, -.54, .96))
    parts = [hood, *doors(x - .012, .82, -.62, .34, .90, paint, body),
             bumper("BumperF", 2.17, .97, .22, .50, [box("Lip", (0, -2.12, .20), (1.7, .28, .04), stripe, .01, 1), *pair("Fog", .70, -2.24, .37, (.15, .05, .08), "indicator")]),
             bumper("BumperR", -2.17, .97, .36, .62, [box("Plate", (0, 2.24, .50), (.42, .03, .13), "white", .008, 1)])]
    return body, parts


def wedge(paint, stripe):
    x = .975
    body = [shell([(2.26, .78, .17, .38), (2.02, .90, .15, .58), (1.62, .95, .15, .80), (1.0, .955, .16, .80), (-.3, x, .18, .86), (-1.5, .985, .20, .97), (-2.08, .95, .30, .96), (-2.18, .90, .38, .90)],
                  paint, (AXLE, -AXLE), ARCH, WHEEL_RADIUS)]
    body += upper((.98, -1.36, .80, (.79, .94)), (-.02, -.70, .57, 1.19), paint, [
        ("front", .05, .95, .06, .93), ("left", .12, .60, .12, .84), ("right", .12, .60, .12, .84), ("back", .12, .88, .12, .84)], .03)
    body += arches(x, paint) + pipes() + mirrors(.72, .86, .92, stripe, (.18, .14, .09))
    for s in (-1, 1):
        body.append(box("Intake", (s * .965, .74, .66), (.10, .44, .30), "black", .025, 1, tilt=-16))
        body.append(box("Blade", (s * 1.0, .60, .66), (.05, .10, .34), stripe, .012, 1, tilt=-16))
        body.append(box("Skirt", (s * .97, 0, .20), (.10, 1.76, .10), stripe, .02, 1))
        body.append(box("WingPost", (s * .56, 1.86, 1.10), (.05, .26, .32), "trim", .01, 1, (1, .6), -8))
        body.append(box("WingEnd", (s * .97, 1.96, 1.24), (.04, .50, .30), paint, .012, 1))
        lamp = box("Lamp", (s * .60, -2.085, .53), (.40, .14, .06), "headlight", .012, 1, tilt=38)
        body.append(lamp)
        body.append(box("LampRim", (s * .60, -2.07, .52), (.48, .18, .06), "black", .012, 1, tilt=38))
    body += [box("Louver", (0, .92 + .17 * i, 1.10 - .055 * i), (.96, .10, .035), "black", .008, 1, tilt=-12) for i in range(4)]
    body += [box("Wing", (0, 1.96, 1.27), (1.92, .40, .045), stripe, .014, 2, tilt=9), box("WingTop", (0, 2.04, 1.38), (1.92, .20, .035), paint, .012, 2, tilt=16),
             box("Tail", (0, 2.17, .80), (1.66, .06, .07), "taillight", .012, 1), box("TailPod", (0, 2.14, .80), (1.76, .08, .15), "black", .015, 1),
             box("Fin", (0, .55, 1.25), (.05, .70, .18), stripe, .012, 1, (1, .55)), box("Diffuser", (0, 2.05, .24), (1.4, .34, .10), "black", .02, 1),
             *[box("Vane", (dx, 2.12, .24), (.03, .30, .18), "trim", .006, 1) for dx in (-.60, -.20, 0, .20, .60)], box("Under", (0, 0, .24), (1.4, 3.9, .14), "black", .02, 1)]
    hood = sc.join("Hood", [box("Panel", (0, -1.36, .805), (1.10, .78, .05), paint, .018, 2, (.94, .95)), box("Stripe", (0, -1.36, .832), (.30, .76, .02), stripe, .005, 1),
                            *[box("Vent", (s * .36, -1.30, .832), (.20, .40, .02), "black", .006, 1) for s in (-1, 1)]], (0, -.98, .80))
    parts = [hood, *doors(x - .02, .82, -.50, .32, .76, paint, body),
             bumper("BumperF", 2.24, .94, .15, .34, [box("Splitter", (0, -2.17, .135), (1.80, .34, .035), stripe, .01, 1), box("Mouth", (0, -2.30, .25), (1.0, .04, .09), "black", .01, 1)]),
             bumper("BumperR", -2.16, .96, .38, .66, [box("Plate", (0, 2.23, .54), (.42, .03, .13), "white", .008, 1)])]
    return body, parts


def rally(paint, stripe):
    x = .95
    body = [shell([(2.02, .84, .30, .76), (1.90, .92, .26, .90), (1.0, .945, .26, .97), (-1.92, x, .26, 1.0), (-2.04, .91, .34, .96)],
                  paint, (AXLE, -AXLE), ARCH, WHEEL_RADIUS)]
    body += upper((.90, -2.0, .82, (.95, .98)), (.24, -1.66, .68, 1.48), paint, [
        ("front", .07, .93, .12, .88), ("back", .10, .90, .16, .84), ("left", .12, .46, .12, .84), ("left", .51, .88, .12, .84),
        ("right", .12, .46, .12, .84), ("right", .51, .88, .12, .84)], .04)
    body += arches(x + .03, stripe) + pipes(.30, 2.06) + mirrors(.72, .87, 1.03, paint)
    for s in (-1, 1):
        body.append(box("Fender", (s * .97, -1.38, .87), (.14, .80, .08), paint, .025, 2))
        body.append(box("Fender", (s * .97, 1.38, .87), (.14, .80, .08), paint, .025, 2))
        body.append(box("MudFlap", (s * .86, 1.90, .28), (.32, .03, .36), "red", .008, 1))
        body.append(box("MudFlap", (s * .86, -.88, .28), (.32, .03, .30), "red", .008, 1))
        body.append(box("Pod", (s * .62, -1.97, .78), (.40, .14, .19), "black", .015, 1))
        body.append(box("Lamp", (s * .62, -2.03, .78), (.32, .06, .13), "headlight", .02, 1))
        body.append(box("Tail", (s * .80, 2.02, .84), (.16, .07, .26), "taillight", .015, 1))
        body.append(box("SpoilerEnd", (s * .80, 1.92, 1.52), (.04, .46, .20), stripe, .012, 1))
        body.append(box("Flash", (s * (x + .02), 1.00, .72), (.03, .30, .20), stripe, .008, 1, tilt=20))
    body += [box("RoofScoop", (0, -.02, 1.53), (.36, .36, .11), stripe, .03, 2, (.8, .7)), box("ScoopMouth", (0, -.19, 1.525), (.26, .04, .06), "black", .008, 1),
             box("Spoiler", (0, 1.94, 1.55), (1.60, .42, .05), stripe, .016, 2, tilt=-6), box("Grille", (0, -1.98, .78), (.80, .10, .15), "black", .012, 1),
             box("HatchSeam", (0, 2.04, .74), (1.3, .03, .03), "black", .004, 1), box("Under", (0, 0, .32), (1.4, 3.7, .14), "black", .02, 1),
             box("RoofBand", (0, .70, 1.483), (1.18, .30, .02), stripe, .005, 1)]
    lights = [box("PodBar", (0, -1.78, 1.00), (1.20, .10, .06), "trim", .012, 1), *[box("Spot", (dx, -1.80, 1.09), (.24, .12, .20), "black", .05, 2) for dx in (-.45, -.15, .15, .45)],
              *[box("SpotGlass", (dx, -1.87, 1.09), (.18, .03, .15), "headlight", .03, 1) for dx in (-.45, -.15, .15, .45)]]
    hood = sc.join("Hood", [box("Gap", (0, -1.40, .934), (1.48, .86, .05), "black", .004, 1, tilt=4), box("Panel", (0, -1.40, .952), (1.44, .82, .06), paint, .02, 2, (.96, .96), 4),
                            box("Vent", (0, -1.28, .99), (.60, .30, .05), stripe, .015, 1, tilt=4), *lights], (0, -.96, .97))
    parts = [hood, *doors(x - .012, .84, -.36, .38, .93, paint, body),
             bumper("BumperF", 2.02, .96, .28, .60, [box("Mouth", (0, -2.085, .42), (.9, .04, .13), "black", .012, 1), *pair("Fog", .68, -2.08, .44, (.18, .05, .11), "indicator")], stripe),
             bumper("BumperR", -2.02, .96, .38, .64, [box("Plate", (0, 2.085, .52), (.42, .03, .13), "white", .008, 1)], stripe)]
    return body, parts


MAKERS = {"Muscle": muscle, "Wedge": wedge, "Rally": rally}


def main():
    chosen = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(MAKERS)
    for kind in chosen:
        for number, (paint, stripe) in enumerate(PAINTS[kind]):
            sc.reset()
            image = sc.write_palette()
            body, parts = MAKERS[kind](paint, stripe)
            objects = [sc.join("Body", body), *parts, *wheels(AXLE, -AXLE, TRACK, WHEEL_RADIUS, WHEEL_WIDTH, "rim" if kind != "Rally" else "white")]
            for obj in objects:
                tidy(obj)
            spare = sc.copies_for_wreck(objects)
            sc.finish(objects, image)
            name = f"Rival{kind}_{paint}"
            print("[Model] ----", name)
            total = sc.report(objects)
            if not TRIS[0] <= total <= TRIS[1]:
                print(f"[Model] WARNING: {name} has {total} tris, outside {TRIS}")
            sc.export_fbx(objects, name)
            if number == 0:
                for _, copy in spare:
                    copy.hide_render = True
                sc.render_previews("Rival" + kind)
                for _, copy in spare:
                    copy.hide_render = False
            sc.export_wreck(spare, image, name, number == 0)


if __name__ == "__main__":
    main()
