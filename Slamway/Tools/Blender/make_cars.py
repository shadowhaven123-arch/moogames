"""Slamway's realistic cars: the player's coupe, three rivals, and everyday traffic. Run:
blender --background --python Tools/Blender/make_cars.py
Add "-- Player Muscle" to the end to make only some of them. Add "nowreck" to skip crumpled versions while trying things."""
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import car_kit as ck
import slam_common as sc
from car_kit import LEFT, RIGHT, Style, box, bars, exhausts, lamp_unit, mirrors, plate, pod, wheel, wing

# ---------------------------------------------------------------- settings
# Paint colours are set in Unity (CarPaints.cs). Each name here becomes its own model file.
MODELS = {
    "Player": ["PlayerCar"],
    "Muscle": ["RivalMuscle_purple", "RivalMuscle_black"],
    "Wedge": ["RivalWedge_teal", "RivalWedge_pink"],
    "Rally": ["RivalRally_lime"],
    "Sedan": ["TrafficSedan_blue", "TrafficSedan_teal", "TrafficSedan_white"],
    "Van": ["TrafficVan_yellow", "TrafficVan_sky"],
    "Pickup": ["TrafficPickup_red", "TrafficPickup_green"],
}
RACER_TRIS, TRAFFIC_TRIS = 60000, 36000     # most a model may use
sc.WRECK_TRIS = 22000
# ----------------------------------------------------------------


def quad(*points, r=.02):
    return ck.soften(list(points), r)


def both(points, y0, y1, slant=0.0):
    return [ck.outline_cutter(points, y0, y1, m, slant) for m in (False, True)]


class Coupe(Style):
    """The player's car: long hood, wide hips, fastback."""
    width = [(2.16, .80), (1.9, .905), (1.38, .968), (.55, .925), (-.45, .925), (-1.38, .985), (-1.85, .95), (-2.14, .87)]
    shoulder = [(2.16, .60), (1.9, .69), (1.38, .80), (.7, .83), (-.5, .88), (-1.38, .945), (-1.95, .945), (-2.14, .91)]
    deck = [(2.16, .655), (1.9, .755), (1.38, .85), (.78, .935), (-.6, .97), (-1.4, .985), (-1.95, 1.0), (-2.14, .975)]
    floor = [(2.16, .19), (1.75, .145), (0, .145), (-1.65, .16), (-2.14, .32)]
    crease_line = [(2.2, .66), (.6, .67), (-.6, .70), (-2.2, .78)]
    cabin_top = [(.95, .915), (.42, 1.10), (-.05, 1.235), (-.40, 1.262), (-.85, 1.225), (-1.35, 1.115), (-1.80, .975)]
    cabin_width = [(.95, .74), (-.3, .775), (-1.1, .73), (-1.80, .60)]
    belt = [(.95, .88), (-.3, .885), (-1.1, .93), (-1.80, .96)]
    screen, back_glass = (.88, .04), (-.80, -1.62)
    side_glass, pillars = (.60, -1.18), ((-.60, -.68),)
    power_bulge = (.022, .36)
    haunch = .035
    crease = .016
    doors = (.66, -.60)


def coupe():
    s = Coupe()
    rear_ready(s)
    head = quad((.44, .60), (.80, .655), (.86, .735), (.70, .725), (.46, .665), r=.014)
    lenses = [(c, "lens") for c in both(head, -2.7, -1.72)]
    tail = quad((.30, .80), (.92, .80), (.92, .885), (.30, .865), r=.02)
    lenses += [(c, "taillens") for c in both(tail, 2.02, 2.7)]
    pockets = [ck.outline_cutter(quad((-.50, .27), (.50, .27), (.57, .43), (.50, .50), (-.50, .50), (-.57, .43), r=.03), -2.7, -2.02)]
    pockets += both(quad((.64, .26), (.84, .28), (.86, .46), (.70, .42), r=.02), -2.7, -1.93)
    pockets += [ck.outline_cutter(quad((-.66, .10), (.66, .10), (.68, .478), (-.68, .478), r=.03), 1.96, 2.7)]
    band, tag = slab(.262, .812, .868), slab(.262, .528, .672, .016)
    pockets += [tail_pocket(s, band, .035), tail_pocket(s, tag, .045)]
    pockets += both(quad((.74, .46), (.90, .48), (.90, .66), (.76, .62), r=.02), 2.04, 2.7)
    for side in (LEFT, RIGHT):
        pockets.append(ck.side_cutter(quad((-.66, .50), (-.86, .56), (-.90, .74), (-.70, .70), r=.03), .80, 1.2, side))
        pockets.append(ck.side_cutter(quad((.94, .52), (.84, .50), (.76, .66), (.90, .66), r=.02), .83, 1.2, side))
    parts = ck.body(s, pockets, lenses)
    fixed = common(s, parts)
    for x in (LEFT, RIGHT):
        for dx, dz in ((.57, .665), (.70, .693)):
            fixed.append(lamp_unit(x * dx, s.front_y(dx, dz) + .035, dz, .040))
        fixed.append(strip_light([(x * a, s.front_y(a, b) + .02, b) for a, b in ((.47, .625), (.60, .643), (.72, .663), (.80, .69))], .0065, "lamp"))
        for z in (.822, .850):
            fixed.append(strip_light([(x * a, s.rear_y(a, z) - .03, z) for a in (.33, .45, .57, .69, .79, .86)], .008, "tail"))
        fixed.append(box("Reverse", (x * .80, s.rear_y(.80, .56) - .07, .56), (.07, .02, .05), "indicator", .008, 1))
        fixed.append(box("Skirt", (x * .925, -.02, .150), (.06, 1.78, .035), "carbon", .012, 2))
    fixed += [bars(-.52, .52, .29, .48, .055, 26, 8, .005, "trim", s)]
    fixed += tail_floor(s, .60) + ck.tips((-.49, -.36, .36, .49), lambda x: s.rear_y(x, .42) + .010, .30, .050)
    fixed += [ck.tail_fin(x, s.rear_y(0, .42) - .004, .165, .33) for x in (-.24, -.12, 0, .12, .24)] + [ck.tail_fin(x, s.rear_y(.61, .42) - .004, .175, .33) for x in (-.61, .61)]
    for x in (LEFT, RIGHT):
        fixed += lamp_housing(s, [(x * .30, .80), (x * .915, .80), (x * .915, .884), (x * .30, .864)], [x * a for a in (.36, .42, .48, .54, .60, .66, .72, .78)], .806, .866)
    s.rear_parts += [
        ck.tail_strip(s, [(.870, -.014), (.810, -.014)], .264, "trim", 8), ck.tail_ring(s, band, .006, "black", .003, .02),
        ck.lettering("SLAMWAY", 0, .840, .030, "chrome", lambda x, z: s.rear_y(x, z) - .012, .008, 1.2, 1.35, .028),
        ck.tail_ring(s, tag, .010, "trim", .006, .04), *ck.number_plate(s, .600, "SLM 071"),
        ck.shut_line(s, [(-.60, .795), (-.545, .715), (-.50, .700), (.50, .700), (.545, .715), (.60, .795)]),
        # The bumper steps out here, with its underside in shadow.
        ck.tail_strip(s, [(.522, -.003), (.512, .014), (.502, .019), (.488, .018), (.476, .006), (.474, -.03)], .735, "paint", 28, fade=.16),
        ck.tail_mesh(s, -.53, .53, .390, .476, .020, .040, .006, "metal"),
        *valance(s, .75, .398, .235)]
    for x in (LEFT, RIGHT):
        s.rear_parts += [ck.tail_strip(s, [(.480, -.004), (.396, -.004)], .078, "trim", 4, centre=x * .605)] + ck.reflector(s, x * .60, .440, .12, .022)
        s.rear_parts += side_slats(s, x, .752, .893, (.505, .550, .595))
    fixed += wing(-1.93, 1.215, .86, .27, .034, "carbon", 7, .52, .235)
    fixed += [splitter(s, .86)]
    fixed.append(badge(s))
    hood = [vent(s, x, 1.42, .16, .26) for x in (-.24, .24)]
    return s, parts, fixed, hood, dict(spokes=5, kind="split")


class Muscle(Style):
    """Big, square-shouldered and low-roofed."""
    width = [(2.20, .86), (1.95, .935), (1.38, .968), (.4, .94), (-.5, .95), (-1.38, .98), (-1.9, .955), (-2.18, .90)]
    shoulder = [(2.20, .74), (1.95, .79), (1.38, .86), (.7, .885), (-.4, .90), (-1.1, .965), (-1.6, .985), (-2.18, .95)]
    deck = [(2.20, .775), (1.95, .83), (1.38, .905), (.62, .965), (-.6, .985), (-1.6, 1.005), (-2.18, .985)]
    floor = [(2.20, .22), (1.75, .17), (0, .165), (-1.65, .19), (-2.18, .33)]
    crease_line = [(2.2, .74), (0, .72), (-1.0, .76), (-2.2, .80)]
    cabin_top = [(.74, .945), (.30, 1.13), (-.10, 1.275), (-.50, 1.305), (-.95, 1.275), (-1.40, 1.13), (-1.78, .985)]
    cabin_width = [(.74, .77), (-.4, .79), (-1.2, .75), (-1.78, .66)]
    belt = [(.74, .90), (-.4, .905), (-1.2, .95), (-1.78, .97)]
    screen, back_glass = (.68, -.02), (-.95, -1.62)
    side_glass, pillars = (.42, -1.16), ((-.68, -.80),)
    bow_front, bow_rear, lean_front, lean_rear = .20, .10, -.04, -.03
    power_bulge = (.045, .30)
    haunch = .02
    crease = .018
    flare = .045
    hood = (2.0, .66)
    doors = (.54, -.74)
    bumper_top = .58
    roof_width = .59


def muscle():
    s = Muscle()
    rear_ready(s)
    mouth = quad((-.84, .58), (.84, .58), (.84, .755), (-.84, .755), r=.03)
    pockets = [ck.outline_cutter(mouth, -2.7, -2.06)]
    pockets += [ck.outline_cutter(quad((-.56, .27), (.56, .27), (.62, .44), (-.62, .44), r=.03), -2.7, -2.08)]
    pockets += both(quad((.68, .30), (.84, .30), (.84, .42), (.72, .42), r=.02), -2.7, -2.0)
    pockets += [ck.outline_cutter(quad((-.62, .10), (.62, .10), (.62, .40), (-.62, .40), r=.03), 2.0, 2.7)]
    tag = slab(.262, .496, .640, .016)
    pockets += [tail_pocket(s, tag, .045)]
    vents = both(slab(.135, .455, .560, .02, .60), s.rear_y(.60, .5) - .10, 2.7)
    pockets += vents
    lenses = [(ck.outline_cutter(quad((-.86, .77), (.86, .77), (.86, .895), (-.86, .895), r=.02), 2.06, 2.7), "taillens")]
    for side in (LEFT, RIGHT):
        pockets.append(ck.side_cutter(quad((-.84, .72), (-1.0, .78), (-1.0, .86), (-.86, .84), r=.02), .85, 1.2, side))
    parts = ck.body(s, pockets, lenses)
    fixed = common(s, parts)
    for x in (LEFT, RIGHT):
        for dx in (.53, .71):
            fixed.append(lamp_unit(x * dx, s.front_y(dx, .56) + .045, .668, .074, "lamp", .05, 20))
            fixed.append(ck.sc.lathe("Ring", [(.074, 0, 0), (.080, .006, 0), (.084, 0, 0)], 24, ["chrome"]))
            fixed[-1].data.transform(Matrix.Translation((x * dx, s.front_y(dx, .56) + .045, .668)) @ Matrix.Rotation(-math.pi / 2, 4, "Z"))
        for k in range(3):
            a = .30 + .19 * k
            fixed.append(box("TailLamp", (x * a, s.rear_y(a, .83) - .035, .832), (.15, .012, .07), "tail", .01, 1))
        fixed.append(box("Skirt", (x * .945, -.02, .175), (.06, 1.76, .04), "trim", .012, 2))
        fixed.append(lamp_unit(x * .77, -2.085, .36, .042, "indicator", .03))
    fixed += [bars(-.45, .45, .60, .74, .055, 22, 6, .005, "trim", s), bars(-.56, .56, .29, .43, .055, 24, 5, .005, "trim", s)]
    fixed += tail_floor(s, .58) + ck.tips((-.425, .425), lambda x: s.rear_y(x, .42) + .010, .30, .048, .078, 24)
    fixed += [ck.tail_fin(x, s.rear_y(0, .42) - .010, .180, .33, .30, .012, "trim") for x in (-.21, -.07, .07, .21)]
    fixed += lamp_housing(s, [(-.86, .77), (.86, .77), (.86, .895), (-.86, .895)], (), 0, 0)
    for x in (LEFT, RIGHT):
        for k in range(3):      # a chrome frame and a dark divider for each lamp
            a, w, h = .30 + .19 * k, .082, .043
            fixed.append(ck.tail_ring(s, [(x * a - w, .832 - h), (x * a + w, .832 - h), (x * a + w, .832 + h), (x * a - w, .832 + h)], .007, "chrome", -.014, .05))
    s.rear_parts += [
        ck.lettering("MUSCLE", 0, .832, .040, "chrome", lambda x, z: s.rear_y(x, z) + .001, .008, .92, 1.15, .014),
        ck.shut_line(s, [(-.80, .742), (.80, .742)]),
        # A full-width bumper bar with a chrome strip, like the old days.
        ck.tail_strip(s, [(.705, -.003), (.694, .018), (.680, .024), (.668, .022), (.660, .006)], .84, "paint", 28, fade=.10),
        ck.tail_strip(s, [(.664, .002), (.661, .010), (.653, .010), (.650, .002)], .80, "chrome", 24),
        ck.tail_ring(s, tag, .012, "black", .007, .04), *ck.number_plate(s, .568, "B1G 808"),
        ck.tail_strip(s, [(.436, -.003), (.428, .012), (.412, .014), (.396, .010), (.392, -.03)], .74, "paint", 24, fade=.14),
        *valance(s, .74, .400, .245, "trim")]
    for x in (LEFT, RIGHT):
        hole = slab(.135, .455, .560, .02, x * .60)
        s.rear_parts += [ck.tail_ring(s, hole, .009, "black", .006, .05), ck.tail_mesh(s, x * .60 - .135, x * .60 + .135, .455, .560, .020, .034, .006, "metal")]
        s.rear_parts += ck.reflector(s, x * .60, .604, .20, .026)
    fixed += [ducktail(s, .84, .045), splitter(s, .88)]
    # The supercharger pokes through the hood.
    z = s.top_z(0, 1.22)
    hood = [box("Scoop", (0, -1.20, z + .055), (.42, .56, .12), "trim", .035, 3, (.86, .82)), box("ScoopMouth", (0, -1.475, z + .062), (.32, .02, .066), "black", .008, 1)]
    hood += [stripe(s, x, .13, 2.0, .70) for x in (-.13, .13)]
    fixed += [stripe(s, x, .13, -1.80, -2.12) for x in (-.13, .13)]
    return s, parts, fixed, hood, dict(spokes=5, kind="blade")


class Wedge(Style):
    """Mid-engined and very low."""
    width = [(2.20, .80), (1.92, .92), (1.38, .970), (.5, .93), (-.4, .945), (-1.38, .985), (-1.85, .955), (-2.12, .90)]
    shoulder = [(2.20, .47), (1.92, .615), (1.38, .795), (.75, .79), (-.4, .82), (-1.38, .93), (-1.9, .925), (-2.12, .88)]
    deck = [(2.20, .50), (1.92, .62), (1.38, .755), (.95, .82), (-.4, .90), (-1.38, .965), (-1.9, .945), (-2.12, .91)]
    floor = [(2.20, .15), (1.75, .115), (0, .12), (-1.6, .14), (-2.12, .34)]
    crease_line = [(2.2, .55), (.6, .60), (-.6, .68), (-2.2, .76)]
    cabin_top = [(1.28, .75), (.70, .955), (.15, 1.13), (-.20, 1.165), (-.60, 1.14), (-1.20, 1.035), (-1.70, .945)]
    cabin_width = [(1.28, .66), (.2, .745), (-.6, .71), (-1.70, .50)]
    belt = [(1.28, .72), (.2, .78), (-.6, .87), (-1.70, .93)]
    screen, back_glass = (1.20, .22), (-.66, -1.30)
    side_glass, pillars = (.80, -.62), ()
    roof_width = .50
    bow_front, lean_front, lean_rear = .38, .14, -.10
    haunch = .055
    crease = .022
    hood = (1.98, 1.32)
    doors = (.74, -.50)
    nose_from = 1.88
    bumper_top = .52
    screen_bow = .22


def wedge_car():
    s = Wedge()
    rear_ready(s)
    head = quad((.46, .475), (.72, .50), (.86, .60), (.80, .645), (.62, .565), r=.012)
    lenses = [(c, "lens") for c in both(head, -2.7, -1.62)]
    lenses += [(c, "taillens") for c in both(quad((.36, .765), (.90, .80), (.90, .86), (.36, .825), r=.012), 1.98, 2.7)]
    pockets = both(quad((.36, .20), (.82, .22), (.86, .40), (.60, .36), r=.02), -2.7, -1.94)
    pockets += [ck.outline_cutter(quad((-.28, .20), (.28, .20), (.24, .31), (-.24, .31), r=.02), -2.7, -2.12)]
    pockets += [ck.outline_cutter(quad((-.76, .12), (.76, .12), (.735, .425), (-.735, .425), r=.015), 1.90, 2.7)]
    grille = quad((-.60, .56), (.60, .56), (.66, .72), (-.66, .72), r=.02)
    pockets += [ck.outline_cutter(grille, 2.0, 2.7)]
    slit = quad((.755, .47), (.845, .50), (.845, .69), (.775, .66), r=.015)
    pockets += both(slit, 2.02, 2.7)
    for side in (LEFT, RIGHT):
        pockets.append(ck.side_cutter(quad((-.54, .42), (-.86, .50), (-.92, .80), (-.72, .78), r=.03), .74, 1.2, side))
    parts = ck.body(s, pockets, lenses)
    fixed = common(s, parts)
    for x in (LEFT, RIGHT):
        for dx, dz in ((.64, .525), (.75, .572)):
            fixed.append(lamp_unit(x * dx, s.front_y(dx, dz) + .045, dz, .030))
        fixed.append(strip_light([(x * a, s.front_y(a, b) + .02, b) for a, b in ((.50, .485), (.62, .50), (.72, .518), (.82, .59))], .006, "lamp"))
        fixed.append(strip_light([(x * a, s.rear_y(a, b) - .025, b) for a, b in ((.40, .798), (.55, .807), (.70, .817), (.84, .828))], .010, "tail"))
        fixed.append(box("Skirt", (x * .935, -.02, .125), (.07, 1.80, .035), "carbon", .012, 2))
        fixed.append(box("Blade", (x * .885, .66, .60), (.012, .26, .22), "carbon", .004, 1, tilt=-14))
    fixed += [*[bars(x * .60 - .22, x * .60 + .22, .22, .36, .055, 11, 6, .005, "trim", s) for x in (LEFT, RIGHT)]]
    fixed += tail_floor(s, .70) + ck.tips((-.49, -.36, .36, .49), lambda x: s.rear_y(x, .44) + .012, .32, .048, 0, 20, "metal")
    fixed += [ck.tail_fin(x, s.rear_y(x, .44) + .004, .150, .36, .46, .012) for x in (-.70, -.59, -.25, -.15, -.05, .05, .15, .25, .59, .70)]
    for x in (LEFT, RIGHT):
        fixed += lamp_housing(s, [(x * .36, .765), (x * .87, .798), (x * .87, .857), (x * .36, .825)], (), 0, 0)
    s.rear_parts += [
        ck.tail_ring(s, grille, .012, "carbon", .008, .05), ck.tail_mesh(s, -.645, .645, .562, .718, .022, .048, .007, "metal"),
        ck.tail_strip(s, [(.662, -.020), (.656, -.012), (.624, -.012), (.618, -.020)], .17, "trim", 6),
        ck.lettering("WEDGE", 0, .640, .026, "chrome", lambda x, z: s.rear_y(x, z) - .011, .007, 1.2, 1.45, .028),
        ck.shut_line(s, [(-.70, .742), (.70, .742)]),
        ck.tail_strip(s, [(.556, -.003), (.549, .010), (.540, .013), (.424, .012), (.418, -.02)], .27, "black", 8),
        *ck.number_plate(s, .487, "Z1P 770", sink=-.016),
        # Carbon blades either side of the plate, then the big diffuser.
        *valance(s, .76, .440, .225, "carbon", .10)]
    for x in (LEFT, RIGHT):
        s.rear_parts += ck.reflector(s, x * .50, .500, .22, .018)
        hole = [(x * a, b) for a, b in slit]
        s.rear_parts += [ck.tail_ring(s, hole, .008, "carbon", .005, .05)] + side_slats(s, x, .765, .845, (.54, .58, .62), "carbon")
    fixed += wing(-1.90, 1.20, .90, .30, .034, "carbon", 9, .46, .27)
    fixed += [splitter(s, .88)]
    # Slats over the engine
    for i in range(4):
        a = -1.36 - i * .10
        fixed.append(box("Slat", (0, -a, s.top_z(0, a) + .008), (.62 - i * .03, .06, .008), "black", .003, 1, tilt=-6))
    hood = [vent(s, x, 1.62, .20, .20) for x in (-.33, .33)]
    return s, parts, fixed, hood, dict(spokes=10, kind="mesh")


class Hatch(Style):
    """A rally hatch: tall, short and boxy, with wide arches."""
    width = [(2.02, .82), (1.80, .895), (1.38, .945), (.4, .915), (-.6, .92), (-1.38, .95), (-1.8, .915), (-2.00, .86)]
    shoulder = [(2.02, .71), (1.80, .79), (1.38, .87), (.8, .90), (-.6, .945), (-1.4, .98), (-2.00, .975)]
    deck = [(2.02, .755), (1.80, .845), (1.38, .925), (.90, .995), (-.6, 1.0), (-1.6, 1.01), (-2.00, .99)]
    floor = [(2.02, .24), (1.7, .20), (0, .20), (-1.6, .22), (-2.00, .36)]
    crease_line = [(2.2, .74), (.6, .755), (-.6, .785), (-2.2, .83)]
    cabin_top = [(1.10, .975), (.65, 1.20), (.20, 1.385), (-.25, 1.435), (-1.0, 1.42), (-1.55, 1.36), (-1.80, 1.16), (-1.98, .985)]
    cabin_width = [(1.10, .755), (-.2, .785), (-1.2, .775), (-1.98, .74)]
    belt = [(1.10, .92), (-.2, .93), (-1.2, .96), (-1.98, .97)]
    screen, back_glass = (1.02, .20), (-1.58, -1.93)
    side_glass, pillars = (.76, -1.44), ((-.42, -.50), (-1.12, -1.20))
    roof_width = .63
    corner = .10
    bow_front, bow_rear, lean_front, lean_rear = .26, .12, .06, -.03
    flare, flare_reach, arch_r = .062, .20, .425
    haunch = .02
    crease = .018
    hood = (1.84, .98)
    doors = (.76, -.42)
    nose_from, tail_from = 1.76, -1.80
    bumper_top = .62
    back_bow = .10


def hatch():
    s = Hatch()
    rear_ready(s)
    head = quad((.45, .655), (.74, .66), (.87, .72), (.87, .80), (.70, .795), (.45, .735), r=.018)
    lenses = [(c, "lens") for c in both(head, -2.6, -1.60)]
    lenses += [(c, "taillens") for c in both(quad((.60, .78), (.95, .78), (.95, .95), (.70, .95), (.60, .88), r=.02), 1.86, 2.6)]
    pockets = [ck.outline_cutter(quad((-.42, .655), (.42, .655), (.42, .735), (-.42, .735), r=.012), -2.6, -1.95)]
    pockets += [ck.outline_cutter(quad((-.60, .33), (.60, .33), (.54, .56), (-.54, .56), r=.03), -2.6, -1.90)]
    pockets += both(quad((.66, .36), (.84, .38), (.84, .54), (.70, .54), r=.02), -2.6, -1.80)
    pockets += [ck.outline_cutter(quad((-.765, .15), (.765, .15), (.765, .435), (-.765, .435), r=.015), 1.86, 2.6)]
    tag, slot = slab(.262, .628, .772, .016), slab(.30, .470, .548, .02)
    pockets += [tail_pocket(s, tag, .045), tail_pocket(s, slot, .12)]
    parts = ck.body(s, pockets, lenses)
    fixed = common(s, parts)
    for x in (LEFT, RIGHT):
        for dx, dz in ((.58, .705), (.73, .735)):
            fixed.append(lamp_unit(x * dx, s.front_y(dx, dz) + .035, dz, .036))
        fixed.append(strip_light([(x * a, s.front_y(a, b) + .02, b) for a, b in ((.49, .67), (.62, .675), (.74, .685), (.83, .73))], .006, "lamp"))
        fixed.append(strip_light([(x * a, s.rear_y(a, b) - .03, b) for a, b in ((.64, .80), (.72, .82), (.80, .86), (.84, .92))], .010, "tail"))
        fixed.append(lamp_unit(x * .755, -1.86, .455, .055, "lamp", .04))
        fixed.append(box("MudFlap", (x * .84, 1.86, .27), (.26, .012, .28), "red", .004, 1))
        fixed.append(box("Skirt", (x * .915, -.02, .21), (.06, 1.76, .05), "trim", .012, 2))
    fixed += [bars(-.42, .42, .66, .73, .055, 1, 4, .006, "trim", s), bars(-.54, .54, .35, .54, .055, 22, 7, .005, "trim", s)]
    fixed += tail_floor(s, .56, "metal") + ck.tips((-.49, -.36, .36, .49), lambda x: s.rear_y(x, .45) + .012, .33, .046, 0, 18, "metal")
    fixed += [ck.tail_fin(x, s.rear_y(0, .44) - .012, .215, .36, .30, .014, "trim") for x in (-.20, 0, .20)]
    for x in (LEFT, RIGHT):
        fixed += lamp_housing(s, [(x * .60, .78), (x * .915, .78), (x * .915, .95), (x * .70, .95), (x * .60, .88)], (), 0, 0)
    s.rear_parts += [
        ck.tail_ring(s, tag, .012, "black", .007, .04), *ck.number_plate(s, .700, "MUD 360"),
        ck.lettering("RALLY", -.42, .700, .038, "black", lambda x, z: s.rear_y(x, z) + .001, .006, 1.0, 1.15, .02),
        ck.shut_line(s, [(-.575, .93), (-.565, .625), (-.54, .600), (.54, .600), (.565, .625), (.575, .93)]),
        ck.tail_strip(s, [(.800, .000), (.797, .016), (.786, .018), (.776, .000)], .28, "black", 8),
        # Bare black plastic below the tailgate, made to be scraped.
        ck.tail_strip(s, [(.586, -.003), (.580, .014), (.570, .019), (.556, .019), (.552, .010)], .80, "trim", 26, fade=.06),
        ck.tail_ring(s, slot, .012, "trim", .012, .06), ck.tail_mesh(s, -.30, .30, .470, .548, .020, .036, .006, "metal"),
        ck.tail_strip(s, [(.464, .004), (.440, .004)], .31, "trim", 8), *valance(s, .76, .455, .265, "trim", .06), tow_loop(s, -.42, .470)]
    for x in (LEFT, RIGHT):
        s.rear_parts += [ck.tail_strip(s, [(.556, .008), (.552, .012), (.446, .012), (.440, .000)], .246, "trim", 8, centre=x * .546)]
        s.rear_parts += ck.reflector(s, x * .62, .500, .10, .050)
    fixed += wing(-1.70, 1.455, .66, .34, .036, "paint", 5, .50, .09, plates=True, plate_colour="paint")
    fixed += [splitter(s, .84)]
    fixed += [box("RoofScoop", (0, -.02, 1.462), (.34, .34, .07), "carbon", .02, 2, (.8, .75)), box("ScoopMouth", (0, -.188, 1.462), (.26, .012, .04), "black", .005, 1)]
    fixed += [stripe_side(s, x) for x in (LEFT, RIGHT)]
    hood = [vent(s, 0, 1.38, .34, .22)] + spot_pod(s)
    return s, parts, fixed, hood, dict(spokes=8, kind="split", rim="white")


class Sedan(Style):
    width = [(2.32, .78), (2.05, .875), (1.40, .905), (.4, .905), (-.6, .905), (-1.42, .90), (-2.0, .875), (-2.32, .80)]
    shoulder = [(2.32, .66), (2.05, .75), (1.40, .84), (.8, .89), (-.6, .945), (-1.6, .985), (-2.32, .955)]
    deck = [(2.32, .71), (2.05, .82), (1.40, .92), (.96, .985), (-.6, 1.0), (-1.7, 1.04), (-2.32, 1.01)]
    floor = [(2.32, .24), (1.9, .20), (0, .20), (-1.9, .22), (-2.32, .36)]
    crease_line = [(2.3, .74), (.6, .755), (-.6, .80), (-2.3, .85)]
    cabin_top = [(1.12, .965), (.65, 1.18), (.20, 1.375), (-.25, 1.435), (-.75, 1.42), (-1.25, 1.28), (-1.80, 1.03)]
    cabin_width = [(1.12, .745), (-.2, .775), (-1.0, .755), (-1.80, .66)]
    belt = [(1.12, .91), (-.2, .935), (-1.0, .97), (-1.80, 1.0)]
    screen, back_glass = (1.04, .20), (-.86, -1.66)
    side_glass, pillars = (.80, -1.30), ((-.10, -.18), (-.92, -.98))
    axle_front, axle_rear, wheel_r, arch_r, track, wheel_w = 1.42, -1.40, .35, .395, .79, .22
    flare, haunch, crease = .015, .008, .014
    hood = (2.06, 1.0)
    doors = (.88, -.13)
    nose_from, tail_from = 1.98, -2.02
    bumper_top = .60
    roof_width = .60
    detail = .72


def sedan():
    s = Sedan()
    head = quad((.44, .65), (.78, .66), (.86, .74), (.86, .79), (.46, .735), r=.018)
    lenses = [(c, "lens") for c in both(head, -2.9, -1.90)]
    lenses += [(c, "taillens") for c in both(quad((.46, .80), (.92, .80), (.92, .93), (.46, .90), r=.02), 2.12, 2.9)]
    pockets = [ck.outline_cutter(quad((-.40, .54), (.40, .54), (.42, .71), (-.42, .71), r=.03), -2.9, -2.22)]
    pockets += [ck.outline_cutter(quad((-.62, .30), (.62, .30), (.56, .44), (-.56, .44), r=.03), -2.9, -2.20)]
    parts = ck.body(s, pockets, lenses)
    fixed = common(s, parts)
    for x in (LEFT, RIGHT):
        for dx, dz in ((.56, .69), (.72, .705)):
            fixed.append(lamp_unit(x * dx, s.front_y(dx, dz) + .035, dz, .036, segments=12))
        fixed.append(strip_light([(x * a, s.rear_y(a, .86) - .03, .86) for a in (.50, .62, .74, .82)], .018, "tail"))
        fixed.append(box("Signal", (x * .80, s.front_y(.80, .72) + .03, .73), (.05, .02, .03), "indicator", .006, 1))
    fixed += [bars(-.40, .40, .56, .70, .055, 14, 5, .006, "chrome", s), bars(-.56, .56, .32, .43, .055, 1, 4, .008, "trim", s)]
    fixed += plate(s.rear_y(0, .72) + .004, .72) + plate(s.front_y(0, .48) - .006, .48, False) + exhausts((-.55,), 2.26, .30, .032)
    fixed += rear_door_line(s, -.92)
    return s, parts, fixed, [], dict(spokes=10, kind="split")


class Van(Style):
    width = [(2.40, .82), (2.15, .92), (1.55, .965), (.4, .975), (-1.5, .975), (-2.2, .965), (-2.42, .93)]
    shoulder = [(2.40, .76), (2.15, .88), (1.55, 1.02), (1.2, 1.08), (0, 1.12), (-2.42, 1.12)]
    deck = [(2.40, .82), (2.15, .97), (1.55, 1.13), (1.2, 1.18), (0, 1.14), (-2.42, 1.14)]
    floor = [(2.40, .28), (2.0, .24), (0, .24), (-2.0, .26), (-2.42, .38)]
    crease_line = [(2.4, .82), (0, .86), (-2.4, .88)]
    cabin_top = [(1.92, 1.05), (1.45, 1.42), (1.0, 1.80), (.5, 1.965), (-.5, 2.0), (-2.05, 1.98), (-2.30, 1.90), (-2.42, 1.12)]
    cabin_width = [(1.92, .80), (1.0, .91), (0, .93), (-2.42, .92)]
    belt = [(1.92, .98), (1.0, 1.07), (0, 1.09), (-2.42, 1.09)]
    screen, back_glass = (1.84, .98), (-2.31, -2.41)
    side_glass, pillars = (1.50, .22), ()
    axle_front, axle_rear, wheel_r, arch_r, track, wheel_w = 1.62, -1.50, .38, .425, .84, .23
    flare, haunch, crease = .012, .0, .012
    hood = (2.16, 1.75)
    doors = (1.36, .18)
    nose_from, tail_from = 2.08, -2.24
    bumper_top = .62
    roof_width = .80
    corner, crown = .13, .03
    screen_bow, back_bow = .20, .03
    bow_front, bow_rear, lean_front, lean_rear = .24, .05, .12, 0
    detail = .66


def van():
    s = Van()
    head = quad((.52, .72), (.80, .74), (.90, .92), (.80, .95), (.56, .84), r=.02)
    lenses = [(c, "lens") for c in both(head, -2.9, -1.80)]
    lenses += [(c, "taillens") for c in both(quad((.80, .74), (.99, .74), (.99, 1.08), (.80, 1.08), r=.015), 2.30, 2.9)]
    pockets = [ck.outline_cutter(quad((-.46, .62), (.46, .62), (.50, .78), (-.50, .78), r=.03), -2.9, -2.30)]
    pockets += [ck.outline_cutter(quad((-.62, .36), (.62, .36), (.56, .50), (-.56, .50), r=.03), -2.9, -2.28)]
    parts = ck.body(s, pockets, lenses)
    fixed = common(s, parts)
    for x in (LEFT, RIGHT):
        fixed.append(lamp_unit(x * .66, s.front_y(.66, .81) + .04, .805, .052, segments=14))
        fixed.append(box("Signal", (x * .82, s.front_y(.80, .88) + .03, .88), (.05, .02, .05), "indicator", .006, 1))
        fixed.append(box("TailLamp", (x * .885, 2.385, .97), (.07, .02, .15), "tail", .01, 1))
        fixed.append(box("Signal", (x * .885, 2.385, .81), (.07, .02, .08), "indicator", .01, 1))
        fixed.append(box("Rail", (x * (s.side_x(-.9, 1.0) + .002), .95, 1.02), (.014, 2.0, .035), "black", .004, 1))
        fixed.append(box("Handle", (x * (s.side_x(-.1, .98) + .012), .06, .96), (.02, .13, .024), "black", .006, 1))
    fixed += [bars(-.46, .46, .64, .77, .055, 1, 4, .012, "trim", s), bars(-.56, .56, .38, .49, .055, 1, 3, .010, "trim", s)]
    fixed += plate(s.rear_y(0, .70) + .006, .70) + plate(s.front_y(0, .56) - .006, .56, False)
    fixed += [box("DoorGap", (0, 2.432, 1.10), (.010, .012, 1.0), "black", 0), box("Bumper", (0, 2.44, .46), (1.76, .10, .12), "trim", .03, 2)]
    return s, parts, fixed, [], dict(spokes=0, kind="steel", rim="metal")


class Pickup(Style):
    width = [(2.62, .86), (2.35, .955), (1.75, .985), (.5, .975), (-.8, .985), (-1.7, .985), (-2.4, .975), (-2.62, .95)]
    shoulder = [(2.62, .93), (2.35, 1.0), (1.75, 1.06), (.8, 1.10), (-2.62, 1.14)]
    deck = [(2.62, .97), (2.35, 1.07), (1.75, 1.14), (1.0, 1.18), (-2.62, 1.16)]
    floor = [(2.62, .40), (2.2, .36), (0, .36), (-2.2, .38), (-2.62, .50)]
    crease_line = [(2.6, .92), (0, .93), (-2.6, .95)]
    cabin_top = [(1.20, 1.15), (.80, 1.42), (.45, 1.66), (.05, 1.765), (-.55, 1.77), (-.98, 1.70), (-1.14, 1.12)]
    cabin_width = [(1.20, .80), (0, .86), (-1.14, .84)]
    belt = [(1.20, 1.08), (0, 1.10), (-1.14, 1.10)]
    screen, back_glass = (1.13, .46), (-1.0, -1.12)
    side_glass, pillars = (.90, -.90), ((-.10, -.18),)
    axle_front, axle_rear, wheel_r, arch_r, track, wheel_w = 1.78, -1.62, .43, .50, .85, .27
    flare, flare_reach, haunch, crease = .035, .22, .01, .014
    hood = (2.36, 1.08)
    doors = (.98, -.14)
    nose_from, tail_from = 2.28, -2.44
    bumper_top = .76
    roof_width = .70
    corner = .10
    bow_front, bow_rear, lean_front, lean_rear = .16, .04, .02, 0
    detail = .70


def pickup():
    s = Pickup()
    lenses = [(c, "lens") for c in both(quad((.58, .80), (.90, .80), (.90, .955), (.58, .955), r=.02), -3.0, -2.30)]
    lenses += [(c, "taillens") for c in both(quad((.84, .78), (1.0, .78), (1.0, 1.08), (.84, 1.08), r=.012), 2.50, 3.0)]
    pockets = [ck.outline_cutter(quad((-.54, .72), (.54, .72), (.54, .96), (-.54, .96), r=.03), -3.0, -2.50)]
    pockets += [ck.outline_cutter(quad((-.60, .46), (.60, .46), (.56, .60), (-.56, .60), r=.03), -3.0, -2.50)]
    bed = box("Bed", (0, 1.88, 1.0), (1.66, 1.36, .76), "black", 0)
    parts = ck.body(s, pockets + [bed], lenses)
    fixed = common(s, parts)
    for x in (LEFT, RIGHT):
        fixed.append(lamp_unit(x * .70, s.front_y(.70, .88) + .04, .88, .055, segments=14))
        fixed.append(box("Signal", (x * .83, s.front_y(.83, .88) + .035, .88), (.05, .02, .10), "indicator", .006, 1))
        fixed.append(box("TailLamp", (x * .915, 2.60, .98), (.06, .02, .14), "tail", .01, 1))
        fixed.append(box("Rail", (x * .90, 1.88, 1.165), (.13, 1.44, .025), "trim", .008, 1))
        fixed.append(box("Step", (x * .97, .10, .36), (.12, 1.9, .05), "trim", .02, 2))
    fixed += [bars(-.52, .52, .74, .94, .055, 8, 4, .014, "chrome", s), bars(-.56, .56, .48, .59, .055, 1, 3, .010, "trim", s)]
    fixed += [box("Bumper", (0, 2.67, .56), (1.84, .14, .16), "chrome", .035, 2), box("BedFloor", (0, 1.88, .64), (1.64, 1.34, .02), "trim", 0)]
    fixed += plate(s.rear_y(0, .80) + .006, .80) + plate(s.front_y(0, .66) - .008, .66, False)
    fixed += rear_door_line(s, -.86)
    return s, parts, fixed, [], dict(spokes=6, kind="blade")


# ---------------------------------------------------------------- shared details
def common(s, parts):
    """What every car has: cabin, dark inside, underbody, mirrors, wipers, brakes."""
    fixed = [parts["Body"], parts["Liner"], parts.get("Pockets"), *parts["Covers"], *s.cabin()]
    belt = s.c_belt(s.side_glass[0] - .12)
    fixed += mirrors(s.side_glass[0] - .10, s.c_cabin_width(s.side_glass[0]) + .02, belt + .085)
    fixed.append(box("Under", (0, 0, s.c_floor(0) + .07), (1.30, s.front - s.rear - .7, .10), "black", .01, 1))
    fixed.append(box("Tub", (0, (-s.doors[0] - s.doors[1]) / 2, (s.c_floor(0) + belt) / 2), (1.55, s.doors[0] - s.doors[1] + .1, belt - s.c_floor(0) - .1), "black", 0))
    fixed += ck.calipers(s)
    for x in (LEFT, RIGHT):     # wipers lie across the foot of the screen
        a = s.screen[0] - .02
        z = s.c_cabin_top(a)
        fixed.append(ck.loft_bar([(x * .10 - .28, -a - .02, z + .012), (x * .10 + .02, -a - .015 + .03, z + .03), (x * .10 + .30, -a + .05, z + .035)], .006, "black", 5))
    return fixed


def strip_light(points, radius, colour):
    return ck.loft_bar(points, radius, colour, 6)


def splitter(s, half):
    """A flat blade under the nose that follows its curve."""
    import bmesh
    bm = bmesh.new()
    z = s.c_floor(s.front) - .012
    rows = []
    for i in range(17):
        x = -half + 2 * half * i / 16
        y = s.front_y(min(abs(x), s.c_width(s.front) - .03), z + .09) - .045
        if abs(x) > s.c_width(s.front) - .03:
            y += (abs(x) - s.c_width(s.front) + .03) * 2.2
        rows.append([bm.verts.new(p) for p in ((x, y, z), (x, y, z + .014), (x, y + .34, z + .014), (x, y + .34, z))])
    for a, b in zip(rows, rows[1:]):
        for k in range(4):
            bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
    bm.faces.new(rows[0])
    bm.faces.new(rows[-1])
    return sc.new_object("Splitter", bm, ["carbon"])


def rear_ready(s):
    """Racing cars only: asks for the detailed tail. rear_parts come off with the rear bumper."""
    s.rear_parts, s.rear_lip, s.neat_tail = [], "black", True
    ck.sketch(s)


def slab(half, low, high, r=.012, x=0.0):
    return quad((x - half, low), (x + half, low), (x + half, high), (x - half, high), r=r)


def tail_pocket(s, points, depth):
    """A shallow recess in the tail."""
    return ck.outline_cutter(points, min(s.rear_y(x, z) for x, z in points) - depth, 2.7)


def lamp_housing(s, points, ribs, low, high):
    """A dark frame round a lamp, with fine ribs behind the red cover."""
    out = [ck.tail_ring(s, points, .007, "black", .003, .045)]
    for x in ribs:
        out.append(box("Rib", (x, s.rear_y(x, (low + high) / 2) - .050, (low + high) / 2), (.004, .03, high - low), "chrome", 0))
    return out


def valance(s, half, top, low, colour="carbon", tuck=.075):
    """The dark lower panel. It leans in under the car towards the bottom."""
    skin = top + .02
    edge = lambda e: low + .055 * ck.smooth(.55, 1, abs(e))       # sweeps up at the corners
    return [ck.tail_strip(s, [(top, -.03), (top - .002, .008), (top - .018, .010), (top - .028, -.026), (edge, -tuck), (edge, -tuck - .10)], half, colour, 24, skin, .08)]


def tail_floor(s, half, colour="carbon"):
    """The ramp under the tail."""
    return [box("Diffuser", (0, -s.rear - .20, .20), (half * 2, .50, .02), colour, .005, 1, tilt=12)]


def side_slats(s, side, x0, x1, heights, colour="trim"):
    """Blades across a vent at the corner of the bumper."""
    out = []
    for z in heights:
        out.append(ck.tail_strip(s, [(z + .012, -.030), (z, -.006), (z - .006, -.006), (z - .006, -.030)], (x1 - x0) / 2, colour, 4, centre=side * (x0 + x1) / 2))
    return out


def tow_loop(s, x, z):
    """A towing eye."""
    y = s.rear_y(x, z) + .022
    return ck.loft_bar([(x + .030 * math.sin(a), y + .012 * math.cos(a), z + .030 * math.cos(a)) for a in (math.tau * i / 12 for i in range(13))], .0075, "red", 6)


def ducktail(s, half, high):
    """A lip that grows out of the trunk edge."""
    import bmesh
    bm = bmesh.new()
    rows = []
    for i in range(17):
        x = -half + 2 * half * i / 16
        e = abs(x / half)
        a = s.rear + .10 + .06 * e ** 3
        z = s.top_z(x, a + .10) - .012
        top = z + high * (1 - e ** 6)
        rows.append([bm.verts.new(p) for p in ((x, -a - .22, z + .004), (x, -a - .06, z + high * .45 * (1 - e ** 6)), (x, -a + .03, top + .006), (x, -a + .045, top - .012), (x, -a + .02, z - .02))])
    for a, b in zip(rows, rows[1:]):
        for k in range(4):
            bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    return sc.new_object("Ducktail", bm, ["paint"])


def on_hood(s, x0, x1, a0, a1, lift, colour, nx=4, ny=10):
    """A thin patch laid over the bodywork."""
    import bmesh
    bm = bmesh.new()
    grid = [[bm.verts.new((x0 + (x1 - x0) * i / nx, -(a0 + (a1 - a0) * j / ny), s.top_z(x0 + (x1 - x0) * i / nx, a0 + (a1 - a0) * j / ny) + lift)) for i in range(nx + 1)] for j in range(ny + 1)]
    for a, b in zip(grid, grid[1:]):
        for i in range(nx):
            f = bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
            f.normal_update()
            if f.normal.z < 0:
                f.normal_flip()
    mesh = bpy.data.meshes.new("Patch")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(sc.colour(colour))
    obj = bpy.data.objects.new("Patch", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def stripe(s, x, w, a0, a1):
    return on_hood(s, x - w / 2, x + w / 2, a0, a1, .0025, "stripe", 3, 14)


def vent(s, x, ahead, wide, long):
    """Louvres let into the hood."""
    parts = [on_hood(s, x - wide / 2, x + wide / 2, ahead + long / 2, ahead - long / 2, .002, "black", 3, 4)]
    for i in range(4):
        a = ahead + long / 2 - long * (i + .5) / 4
        z = s.top_z(x, a)
        parts.append(box("Louvre", (x, -a, z + .008), (wide * .96, long / 7, .005), "carbon", .002, 1, tilt=-9))
    return sc.join("Vent", parts)


def badge(s):
    y = s.front_y(0, .575)
    b = sc.lathe("Badge", [(.030, 0, 0), (.030, .006, 0), (.022, .009, 0)], 16, ["chrome"])
    b.data.transform(Matrix.Translation((0, y + .002, .575)) @ Matrix.Rotation(-math.pi / 2, 4, "Z"))
    return b


def stripe_side(s, side):
    """A rally flash along the doors."""
    import bmesh
    bm = bmesh.new()
    rows = []
    for i in range(24):
        a = .90 - i * 1.75 / 23
        zs = [.50 + .05 * k + .02 * i / 23 for k in range(3)]
        rows.append([bm.verts.new((side * (s.side_x(a, z) + .003), -a, z)) for z in zs])
    for a, b in zip(rows, rows[1:]):
        for k in range(2):
            f = bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
            f.normal_update()
            if f.normal.x * side < 0:
                f.normal_flip()
    mesh = bpy.data.meshes.new("Flash")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(sc.colour("stripe"))
    obj = bpy.data.objects.new("Flash", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def spot_pod(s):
    z = s.top_z(0, 1.72)
    out = [box("PodBar", (0, -1.72, z + .02), (1.05, .05, .03), "black", .01, 1)]
    for x in (-.42, -.14, .14, .42):
        shell = sc.lathe("Spot", [(.05, -.10, 0), (.088, -.05, 0), (.095, 0, 0), (.086, .004, 1), (.080, -.02, 1)], 20, ["black", "chrome"])
        shell.data.transform(Matrix.Translation((x, -1.76, z + .11)) @ Matrix.Rotation(-math.pi / 2, 4, "Z"))
        out += [shell, lamp_unit(x, -1.762, z + .11, .080, "lamp", .04, 20)]
    return out


def rear_door_line(s, ahead):
    """Four-door cars: a dark line for the back door, drawn on the body."""
    out = []
    for side in (LEFT, RIGHT):
        points = [(side * (s.side_x(ahead, z) - .003), -ahead, z) for z in (.32, .42, .52, .62, .72, .82, s.c_shoulder(ahead) - .04)]
        out.append(ck.loft_bar(points, .0055, "black", 4))
        for a in (s.doors[1] + .16, ahead + .16):
            out.append(box("Handle", (side * (s.side_x(a, s.c_crease_line(a) + .03) + .010), -a, s.c_crease_line(a) + .03), (.022, .15, .022), "chrome", .007, 2))
    return out


def door_parts(s, side):
    a = s.doors[1] + .16
    z = s.c_crease_line(a) + .03
    return [box("Handle", (side * (s.side_x(a, z) + .008), -a, z), (.020, .15, .020), "paint", .007, 2)]


MAKERS = {"Player": coupe, "Muscle": muscle, "Wedge": wedge_car, "Rally": hatch, "Sedan": sedan, "Van": van, "Pickup": pickup}


def make(kind, wreck=True):
    sc.reset()
    s, parts, fixed, hood, look = MAKERS[kind]()
    body = ck.join("Body", fixed)
    objects = [body]
    objects.append(ck.join("Hood", ck.with_lip(parts["Hood"]) + hood, (0, -s.hood[1], s.top_z(0, s.hood[1]))))
    for key, side in (("DoorL", LEFT), ("DoorR", RIGHT)):
        objects.append(ck.join(key, ck.with_lip(parts[key]) + door_parts(s, side), (side * .90, -s.doors[0], .5)))
    objects.append(ck.join("BumperF", ck.with_lip(parts["BumperF"]), (0, -s.nose_from - .1, .4)))
    objects.append(ck.join("BumperR", ck.with_lip(parts["BumperR"]) + getattr(s, "rear_parts", []), (0, -s.tail_from + .1, .45)))
    for name, ahead, side in (("WheelFL", s.axle_front, LEFT), ("WheelFR", s.axle_front, RIGHT), ("WheelRL", s.axle_rear, LEFT), ("WheelRR", s.axle_rear, RIGHT)):
        objects.append(wheel(name, ahead, side, s, **look))
    racer = MODELS[kind][0].startswith(("Player", "Rival"))
    spare = sc.copies_for_wreck(objects) if racer and wreck else []
    ck.finish(objects)
    total = sc.report(objects)
    if total > (RACER_TRIS if racer else TRAFFIC_TRIS):
        print(f"[Model] WARNING: {kind} has {total} tris")
    for name in MODELS[kind]:
        sc.export_fbx(objects, name)
    for _, copy in spare:
        copy.hide_render = True
    tall = 1.0 if kind == "Van" else .62
    sc.render_previews(MODELS[kind][0].split("_")[0], (0, 0, tall), 2.05 * (s.front - s.rear))
    for _, copy in spare:
        copy.hide_render = False
    if spare:
        sc.export_wreck(spare, None, MODELS[kind][0], True, ck.finish)
        for other in MODELS[kind][1:]:
            sc.export_fbx([o for o in bpy.data.objects if o.name in {n for n, _ in spare}], other + "_Wreck")


def main():
    chosen = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    wreck = "nowreck" not in chosen
    for kind in [c for c in chosen if c in MAKERS] or list(MAKERS):
        print("[Model] ----", kind)
        make(kind, wreck)


if __name__ == "__main__":
    main()
