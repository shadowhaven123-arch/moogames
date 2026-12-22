"""Shopfronts, lit signs, paving and side-street asphalt. Every name and logo is made up. Needs numpy.
python Tools/Textures/city_textures.py [Shops Signs Paving Street Arrows]"""
import sys

import numpy as np

from make_textures import F, Paint, cells, hexa, mix, noise, normal, save, step

# ---------------------------------------------------------------- settings
SHOPS = [   # name, sign colour, frame colour, inside light, kind
    ("LUCKY SLICE", "ff5a2a", "2a2623", "ffd9a0", "cafe"), ("PIXEL PALACE", "35d0ff", "1b1d28", "a68cff", "shop"),
    ("ODDS + SODS", "ffd23a", "3b2a1c", "ffe2b0", "shop"), ("CLOSED", "000000", "4b4f54", "000000", "shutter"),
    ("NITE OWL DINER", "ff3f6e", "7c1f24", "ffe9c4", "cafe"), ("TREADS TYRES", "ffffff", "20242a", "e8f0ff", "shop"),
    ("BLUE HERON", "6fb7ff", "18303f", "ffdca8", "cafe"), ("CORNER MART", "4dff9a", "243028", "f2f7ff", "shop")]
BOARDS = [("VOLTA COLA", "PLUG IN", "d0141e", "ffffff"), ("ORBIT AIR", "ANYWHERE BY MORNING", "10286b", "ffc23d"),
          ("NITE OWL 98.6", "LOUD ALL NIGHT", "2a0d3f", "ff4fa3"), ("BRUNO TOOLS", "HIT IT HARDER", "f0a800", "17171a")]
BLADES = [("HOTEL", "ff3b30"), ("NOODLES", "ffb020"), ("ARCADE", "28e0ff"), ("PIZZA", "4dff6a"),
          ("JAZZ", "b06bff"), ("DINER", "ff4f9a"), ("TATTOO", "ff6a2a"), ("BOWL", "7fd4ff")]
# ----------------------------------------------------------------
# Letters as strokes on a grid 4 wide and 6 tall.
FONT = {
    "A": ["00 04 26 44 40", "02 42"], "B": ["00 06 36 45 44 33 03", "33 42 41 30 00"], "C": ["45 36 16 05 01 10 30 41"], "D": ["00 06 26 44 42 20 00"],
    "E": ["46 06 00 40", "03 33"], "F": ["46 06 00", "03 33"], "G": ["45 36 16 05 01 10 30 41 43 23"], "H": ["00 06", "40 46", "03 43"], "I": ["20 26"],
    "J": ["46 41 30 10 01"], "K": ["00 06", "46 03 40"], "L": ["06 00 40"], "M": ["00 06 23 46 40"], "N": ["00 06 40 46"], "O": ["10 01 05 16 36 45 41 30 10"],
    "P": ["00 06 36 45 44 33 03"], "Q": ["10 01 05 16 36 45 41 30 10", "22 40"], "R": ["00 06 36 45 44 33 03", "23 40"], "S": ["45 36 16 05 04 13 33 42 41 30 10 01"],
    "T": ["06 46", "26 20"], "U": ["06 01 10 30 41 46"], "V": ["06 20 46"], "W": ["06 10 23 30 46"], "X": ["00 46", "06 40"], "Y": ["06 23 46", "23 20"], "Z": ["06 46 00 40"],
    "0": ["10 01 05 16 36 45 41 30 10"], "1": ["15 26 20"], "6": ["45 36 16 05 01 10 30 41 42 33 13 02"], "8": ["13 04 05 16 36 45 44 33 13 02 01 10 30 41 42 33"],
    "9": ["01 10 30 41 45 36 16 05 04 13 33 44"], ".": ["20 21"], "+": ["12 52", "31 34"], " ": []}


def write(h, w, text, x, y, tall, thick, down=False):
    """Distance-based letters centred at (x, y) pixels. Returns solid letters and a soft glow."""
    far = np.full((h, w), 1e4, F)
    unit = tall / 6
    step_x = unit * 5.6
    Y, X = np.mgrid[0:h, 0:w].astype(F)
    for i, letter in enumerate(text):
        if down:
            ox, oy = x - 2 * unit, y + (len(text) / 2 - i - 1) * tall * 1.32 + tall * .16
        else:
            ox, oy = x + (i - len(text) / 2) * step_x + .8 * unit, y - tall / 2
        for stroke in FONT[letter]:
            p = [(ox + int(q[0]) * unit, oy + int(q[1]) * unit) for q in stroke.split()]
            for (ax, ay), (bx, by) in zip(p, p[1:]):
                pad = int(thick * 5 + 4)
                x0, x1 = int(max(0, min(ax, bx) - pad)), int(min(w, max(ax, bx) + pad))
                y0, y1 = int(max(0, min(ay, by) - pad)), int(min(h, max(ay, by) + pad))
                if x1 <= x0 or y1 <= y0:
                    continue
                xs, ys = X[y0:y1, x0:x1] - ax, Y[y0:y1, x0:x1] - ay
                dx, dy = bx - ax, by - ay
                t = np.clip((xs * dx + ys * dy) / (dx * dx + dy * dy), 0, 1)
                far[y0:y1, x0:x1] = np.minimum(far[y0:y1, x0:x1], np.hypot(xs - t * dx, ys - t * dy))
    return np.clip(thick / 2 - far + .5, 0, 1), np.exp(-far / (thick * 1.3))


def tone(rng, low=.35, high=.95):
    """A quiet packaging colour: mostly greys and creams, now and then a soft hue."""
    hue, strength = rng.random(), .07 if rng.random() < .5 else .20
    return (rng.uniform(low, high) * (1 - strength + strength * np.sin(6.28 * (hue + np.arange(3) / 3)))).astype(F)


def poster(p, rng, x, y, wide, tall, ink):
    """A sheet of paper with a picture block and lines of print."""
    paper, ink = np.array([.88, .85, .78], F), np.asarray(ink, F)
    p.box(x, x + wide, y, y + tall, paper)
    p.box(x + wide * .1, x + wide * .9, y + tall * .42, y + tall * .92, ink)
    p.oval(x + wide * .5, y + tall * .67, wide * .22, tall * .15, paper)
    for k, long in enumerate((.9, .75, .55)):
        p.box(x + wide * .1, x + wide * long, y + tall * (.30 - k * .1), y + tall * (.34 - k * .1), (.25, .24, .24))


def goods(p, rng, x0, x1, y, room, style):
    """One shelf of things standing at height y. Runs of the same product, as real shops stack them."""
    x = x0 + .004
    while x < x1 - .02:
        c = tone(rng)
        kind = rng.integers(3) if style == "mart" else rng.integers(6)
        wide = (rng.uniform(.026, .040), .017, .022)[kind] if kind < 3 else rng.uniform(.04, .065)
        tall = room * (rng.uniform(.62, .92), rng.uniform(.80, .95), rng.uniform(.45, .55))[kind] if kind < 3 else room * rng.uniform(.5, .9)
        for _ in range(rng.integers(3, 7) if style == "mart" else 1 + (kind < 3) * rng.integers(0, 3)):
            if x + wide > x1:
                break
            a, b, m = x + .0015, x + wide - .0015, x + wide / 2
            if kind == 0:       # carton with a label
                p.box(a, b, y, y + tall, c)
                p.box(a + wide * .15, b - wide * .15, y + tall * .35, y + tall * .7, c * .35 + .55)
            elif kind == 1:     # bottle
                p.box(a, b, y, y + tall * .66, c * .8)
                p.box(m - .0035, m + .0035, y + tall * .6, y + tall, c * .8)
                p.box(a, b, y + tall * .2, y + tall * .45, c * .3 + .6)
            elif kind == 2:     # tin, two high
                for k in range(2):
                    p.box(a, b, y + k * tall * .9, y + (k + .85) * tall * .9, c)
                    p.box(a, b, y + (k + .3) * tall * .9, y + (k + .55) * tall * .9, c * .3 + .6)
            elif kind == 3:     # old radio
                p.box(a, b, y, y + tall * .6, c * .6)
                p.oval(a + wide * .32, y + tall * .3, wide * .2, wide * .26, (.16, .15, .14))
                p.box(a + wide * .6, b - wide * .1, y + tall * .34, y + tall * .48, (.9, .82, .6))
            elif kind == 4:     # vase
                p.oval(m, y + tall * .34, wide * .36, tall * .34, c * .85)
                p.box(m - wide * .13, m + wide * .13, y + tall * .55, y + tall * .9, c * .85, top=1.4)
            else:               # clock
                p.oval(m, y + wide * .62, wide * .45, wide * .6, c * .5)
                p.oval(m, y + wide * .62, wide * .34, wide * .45, (.92, .90, .82))
                p.box(m - .002, m + .002, y + wide * .6, y + wide * .95, (.1, .1, .1))
            x += wide
        x += .004


def shop_room(name, light, kind, rng):
    """What you see through a shop's glass, as light. The glass runs from .13 to .74 up, with the door on the right."""
    n = 512
    p = Paint(n, n)
    lamp, dark = hexa(light), np.array([.07, .065, .065], F)
    p.c[:] = (.34 + .20 * step(.1, .7, p.y))[..., None]         # back wall
    p.box(0, 1, 0, .16, (.20, .19, .18))
    p.box(0, 1, .655, 1, (.50, .50, .50))                       # ceiling
    p.box(0, 1, .650, .657, (.22, .22, .22))
    if kind == "cafe":
        wood = np.array({"NITE OWL DINER": (.46, .19, .17), "BLUE HERON": (.21, .27, .30)}.get(name, (.34, .25, .18)), F)
        p.box(0, 1, .13, .30, wood * .8)                        # panelling
        for x in np.arange(.02, 1, .035):
            p.box(x, x + .002, .13, .30, wood * .5)
        p.box(0, 1, .298, .306, wood * 1.4)
        if name == "NITE OWL DINER":                            # chequered band
            for k in range(60):
                p.box(k / 60, (k + 1) / 60, .262 + k % 2 * .018, .280 + k % 2 * .018, (.72, .69, .63))
        # Menu boards or a big picture, and a shelf of bottles and cups behind the counter.
        if name == "BLUE HERON":
            p.box(.085, .295, .425, .585, wood * .6)
            p.box(.093, .287, .436, .574, (.62, .66, .66))
            p.box(.093, .287, .436, .485, (.34, .42, .46))
            p.oval(.235, .535, .020, .027, (.86, .80, .66))
            for x, tall in ((.12, .07), (.135, .09), (.155, .06)):
                p.box(x, x + .003, .455, .455 + tall, (.20, .25, .26))
        for x in (.08, .19) if name != "BLUE HERON" else ():
            p.box(x, x + .10, .43, .58, wood * .7)
            p.box(x + .006, x + .094, .438, .572, dark)
            for k in range(6):
                p.box(x + .014, x + rng.uniform(.045, .065), .552 - k * .019, .558 - k * .019, (.62, .60, .55))
                p.box(x + .074, x + .086, .552 - k * .019, .558 - k * .019, (.62, .60, .55))
        for y in (.41, .50):
            p.box(.40, .66, y - .008, y, wood * 1.2)
            goods(p, rng, .41, .65, y, .066, "mart")
        # Counter with a cake case and a coffee machine.
        p.box(.385, .69, .13, .305, wood * 1.1)
        p.box(.38, .70, .30, .315, (.66, .60, .52))
        p.box(.41, .52, .315, .385, (.72, .69, .62))
        for x in (.425, .455, .485):
            p.box(x, x + .02, .325, .345, (.50, .34, .20), top=.7)
        p.box(.56, .63, .315, .385, (.42, .42, .43))
        p.box(.57, .62, .325, .35, dark)
        # Tables, chairs and a couple of guests, dark against the light.
        for k, x in enumerate((.12, .27)):
            p.box(x - .055, x + .055, .272, .282, dark)
            p.box(x - .005, x + .005, .13, .275, dark)
            for s in (-1, 1):
                p.box(x + s * .066 - .006, x + s * .066 + .006, .13, .35, dark)
                p.box(x + s * .052 - .018, x + s * .052 + .018, .215, .228, dark)
            if rng.random() < .75:
                s = 1 if k else -1
                p.box(x + s * .045 - .024, x + s * .045 + .024, .215, .375, dark * 1.4, top=.7)
                p.oval(x + s * .043, .408, .016, .025, dark * 1.4)
            p.box(x - .008, x + .008, .282, .302, (.80, .78, .72))
        for x in (.12, .27, .45, .60, .825):                    # hanging lamps
            p.box(x - .0015, x + .0015, .56, .74, dark)
            p.glow(x, .52, .075, .10, (.26, .25, .22))
            p.box(x - .030, x + .030, .535, .575, dark * 2, top=.3)
            p.box(x - .022, x + .022, .526, .537, (1.25, 1.2, 1.1))
        if name == "NITE OWL DINER":                            # laid out the other way round
            p.c[:, 25:349] = p.c[:, 25:349][:, ::-1].copy()
    elif name == "PIXEL PALACE":
        p.c *= .55
        for x in (.03, .20, .37, .54):                          # strip lights along the wall
            p.glow(x + .08, .60, .10, .06, (.16, .16, .17))
            p.box(x + .01, x + .15, .596, .604, (.95, .95, 1.0))
        poster(p, rng, .085, .43, .06, .13, (.36, .42, .48))
        poster(p, rng, .235, .43, .06, .13, (.50, .36, .38))
        poster(p, rng, .500, .43, .06, .13, (.40, .44, .36))
        screens = ((.42, .62, .68), (.66, .50, .42), (.46, .62, .46), (.60, .46, .62), (.64, .60, .42), (.42, .52, .70))
        for k, x in enumerate((.115, .220, .325, .430, .535, .640)):
            ink = np.array(screens[k], F)
            p.glow(x, .34, .05, .06, ink * .18)
            p.box(x - .043, x + .043, .13, .475, (.10, .10, .12))                       # cabinet
            p.box(x - .037, x + .037, .420, .465, ink * 1.1)                            # lit title
            p.box(x - .024, x + .024, .436, .449, ink * .3)
            p.box(x - .035, x + .035, .305, .408, (.03, .03, .04))
            p.box(x - .030, x + .030, .313, .400, ink * .55)                            # screen
            for q in range(5):
                a, b = rng.integers(0, 6) * .009 - .027, rng.integers(0, 6) * .013 + .318
                p.box(x + a, x + a + .008, b, b + .010, ink * .4 + .6)
            p.box(x - .043, x + .043, .262, .290, (.30, .30, .34), top=.85)             # controls
            p.box(x - .020, x - .016, .275, .300, (.75, .72, .70))
            for q in (.004, .016, .028):
                p.oval(x + q, .278, .004, .005, (.85, .60, .50))
            p.box(x - .014, x + .014, .165, .215, (.20, .20, .23))
            p.box(x - .005, x + .005, .182, .200, (.70, .55, .35))
        p.box(.79, .86, .13, .40, (.10, .10, .12))
        p.box(.797, .853, .20, .37, (.45, .47, .54))
    elif name == "TREADS TYRES":
        def tyre(x, y, r):
            p.oval(x, y, r, r * 1.333, (.05, .05, .055))
            p.oval(x, y, r * .97, r * 1.29, (.16, .16, .17), hole=.93)
            p.oval(x, y, r * .64, r * .853, (.62, .63, .65))
            p.oval(x, y, r * .54, r * .72, (.14, .14, .15))
            for k in range(5):
                a = k * 2 * np.pi / 5 + .3
                for t in np.linspace(.1, .55, 7):
                    p.oval(x + np.cos(a) * r * t, y + np.sin(a) * r * t * 1.333, r * .085, r * .113, (.66, .67, .69))
            p.oval(x, y, r * .13, r * .173, (.7, .7, .72))
        for y in (.335, .490):                                  # racks
            p.box(.06, .50, y - .012, y, (.46, .40, .30))
            for x in np.arange(.105, .49, .088):
                tyre(x, y + .053, .040)
        for x in (.058, .278, .498):
            p.box(x, x + .007, .13, .63, (.46, .40, .30))
        for x in (.115, .225, .335, .445):                      # stacks on the floor
            for k in range(3):
                y = .135 + k * .052
                p.box(x - .046, x + .046, y, y + .049, (.06, .06, .065))
                p.box(x - .046, x + .046, y + .021, y + .025, (.20, .20, .21))
                p.box(x - .042, x + .042, y + .043, y + .048, (.24, .24, .25))
        poster(p, rng, .535, .42, .10, .19, (.34, .42, .52))
        p.box(.52, .67, .13, .285, (.40, .42, .45))             # desk and till
        p.box(.515, .675, .28, .295, (.72, .72, .72))
        p.box(.56, .61, .295, .355, dark)
        poster(p, rng, .79, .38, .07, .15, (.52, .42, .32))
        for x in (.10, .30, .50):
            p.box(x, x + .13, .685, .705, (1.25, 1.25, 1.25))
    else:
        mart = name == "CORNER MART"
        rows = (.145, .245, .345, .445, .545) if mart else (.150, .275, .400, .510)
        for x0, x1 in ((.055, .215), (.222, .358), (.372, .520), (.527, .678)) if mart else ((.055, .358), (.372, .678)):
            p.box(x0, x1, .13, .645, (.26, .26, .26) if mart else (.22, .16, .11))
            for y in rows:
                tall = (.080 if mart else .088)
                p.box(x0 + .004, x1 - .004, y, y + tall + .008, (.44, .44, .44) if mart else (.36, .30, .24))
                p.box(x0 + .004, x1 - .004, y + tall * .75, y + tall + .008, (.28, .28, .28) if mart else (.22, .18, .14))
                goods(p, rng, x0 + .006, x1 - .006, y, tall, "mart" if mart else "odds")
                p.box(x0, x1, y - .012, y, (.74, .74, .72) if mart else (.42, .31, .21))
                if mart:
                    for x in np.arange(x0 + .015, x1 - .02, .034):
                        p.box(x, x + .014, y - .010, y - .002, (.92, .86, .62))
        if mart:                                                # drinks fridge behind the door, papers on the glass
            p.box(.752, .90, .13, .60, (.72, .74, .76))
            for y in (.15, .26, .37, .48):
                goods(p, rng, .765, .888, y, .085, "mart")
                p.box(.765, .888, y - .008, y, (.40, .42, .44))
            poster(p, rng, .070, .40, .085, .17, (.52, .30, .27))
            poster(p, rng, .580, .43, .075, .14, (.30, .42, .36))
        else:
            p.box(.75, .90, .13, .33, (.30, .22, .15))
            goods(p, rng, .755, .895, .33, .12, "odds")
            poster(p, rng, .79, .48, .07, .12, (.46, .34, .24))
        for x in (.08, .29, .50):
            p.box(x, x + .14, .685, .705, (1.25, 1.25, 1.25))
    tint = lamp if name != "PIXEL PALACE" else lamp * .5 + .42
    return np.clip(p.c * (.80 + .28 * step(.13, .65, p.y))[..., None], 0, 1.25) * tint * {"cafe": 1.02}.get(kind, .76 if name == "CORNER MART" else .92)


def shops():
    n, rng = 512, np.random.default_rng(41)
    colour, glow = np.zeros((n, n * 8, 3), F), np.zeros((n, n * 8, 3), F)
    metal, smooth, height = np.zeros((n, n * 8), F), np.zeros((n, n * 8), F), np.zeros((n, n * 8), F)
    v, u = np.mgrid[0:n, 0:n].astype(F) / n
    for i, (name, sign, frame, light, kind) in enumerate(SHOPS):
        s = slice(i * n, i * n + n)
        dirt = noise(rng, n, n, 1.3, 3)
        c = np.broadcast_to(hexa(frame), (n, n, 3)) * (.8 + .4 * dirt)[..., None]
        g = np.zeros((n, n, 3), F)
        m, sm, ht = np.zeros((n, n), F), np.full((n, n), .35, F), np.zeros((n, n), F)
        if kind == "shutter":
            slats = .5 + .5 * np.sin(v * n / 9 * 2 * np.pi / 2)
            area = (u > .08) & (u < .92) & (v < .80)
            c = np.where(area[..., None], hexa("6d7278") * (.6 + .5 * slats + .25 * (dirt - .5))[..., None], c)
            # Spray paint across the shutter.
            for k in range(3):
                tag, soft = write(n, n, "SLAM"[k:k + 2 + k % 2], 130 + k * 130, 190 + 40 * (k % 2), 130, 20)
                c = mix(c, hexa(("e2366f", "35c3c9", "f1c232")[k]), tag * .85 * area)
            ht = slats * area
            sm = np.where(area, .45, .3).astype(F)
        else:
            door = (u > .72) & (u < .93)
            window = (u > .05) & (u < .68) & (v > .13) & (v < .74)
            glass = window | (door & (v > .05) & (v < .74) & (np.abs(u - .825) < .085))
            bars = (np.abs(u - .365) < .006) | (np.abs(v - .60) < .006)
            glass &= ~bars
            room = shop_room(name, light, kind, np.random.default_rng(410 + i))
            # By day the glass also mirrors a pale sky, in slanting sheets.
            slant = (u % .36) / .36 + .5 * v
            sheen = .03 + .07 * v + .05 * step(.55, .58, slant) * step(.86, .83, slant) + .03 * step(.91, .93, slant) * step(1.02, 1.0, slant)
            grey = room.mean(2, keepdims=True)
            c = np.where(glass[..., None], (room * .7 + grey * .3) * .42 + hexa("b8cad6") * sheen[..., None], c)
            g = np.where(glass[..., None], room, g)
            m, sm = np.where(glass, .25, 0).astype(F), np.where(glass, .93, .4).astype(F)
            ht = np.where(glass, -1.5, 0).astype(F)
            if i % 2 == 0:      # striped awning
                awn = (v > .70) & (v < .80)
                stripes = ((u * 12) % 1 < .5)[..., None]
                c = np.where(awn[..., None], np.where(stripes, hexa(sign) * .55, hexa("d8d2c4") * .8), c)
                g = np.where(awn[..., None], 0, g)
                m, sm = np.where(awn, 0, m), np.where(awn, .1, sm)
                ht = np.where(awn, 1, ht).astype(F)
            band = (v > .81) & (v < .985)
            c = np.where(band[..., None], hexa("121318"), c)
            size = min(58, 440 / (len(name) * 5.6 / 6))
            solid, soft = write(n, n, name, n / 2, n * .9, size, max(5, size * .13))
            c = mix(c, hexa(sign), solid)
            g = g + hexa(sign) * (solid * 1.0 + soft * .22 * band)[..., None]
        colour[:, s], glow[:, s], metal[:, s], smooth[:, s], height[:, s] = c, g, m, sm, ht
    save("Shops", colour, smooth)
    save("Shops_E", glow)
    save("Shops_M", np.dstack([metal, np.ones_like(metal), np.zeros_like(metal)]), smooth)
    normal("Shops", height, 2)


def signs():
    """Top half: four billboards, two by two. Bottom half: eight tall blade signs."""
    rng = np.random.default_rng(42)
    out = np.zeros((2048, 2048, 3), F)
    v, u = np.mgrid[0:512, 0:1024].astype(F)
    for i, (big, small, back, ink) in enumerate(BOARDS):
        b, f = hexa(back), hexa(ink)
        c = mix(b * .75, np.clip(b * 1.25, 0, 1), v / 512)
        if i == 0:      # fizz
            for k in range(60):
                x, y, r = rng.uniform(0, 1024), rng.uniform(0, 512), rng.uniform(4, 30)
                c = mix(c, f, .22 * np.exp(-((np.hypot(u - x, v - y) - r) / 2) ** 2))
        elif i == 1:    # planet and ring
            d = np.hypot(u - 850, v - 330)
            c = mix(c, f, step(92, 88, d))
            c = mix(c, hexa("fff0c0"), .9 * np.exp(-((np.hypot((u - 850) / 1.9, (v - 330 - (u - 850) * .3) * 2) - 86) / 5) ** 2))
        elif i == 2:    # sound bars
            bars = np.abs(np.sin(np.floor(u / 32) * 1.7) * np.sin(np.floor(u / 32) * .6)) * 150
            c = mix(c, hexa("3fd0ff"), ((v < 40 + bars) & (u % 32 < 22)) * .8)
        else:           # hazard stripes
            c = mix(c, f, (((u + v) % 90 < 45) & ((v < 60) | (v > 452))) * 1.0)
        size = min(170, 880 / (len(big) * 5.6 / 6))
        solid, _ = write(512, 1024, big, 512 if i != 1 else 370, 300, size if i != 1 else size * .8, size * .19)
        c = mix(c, f, solid)
        solid, _ = write(512, 1024, small, 512, 125 if i != 2 else 205, min(58, 800 / (len(small) * .94)), 9)
        c = mix(c, f if i != 1 else np.ones(3, F), solid)
        x, y = i % 2 * 1024, 1024 + (1 - i // 2) * 512
        out[y:y + 512, x:x + 1024] = c
    v, u = np.mgrid[0:1024, 0:256].astype(F)
    for i, (word, tint) in enumerate(BLADES):
        c = np.zeros((1024, 256, 3), F) + hexa(tint) * .05
        tall = min(150, 940 / (len(word) * 1.32))
        solid, soft = write(1024, 256, word, 128, 512, tall, tall * .12, True)
        c = c + hexa(tint) * (soft * .5)[..., None]
        c = mix(c, np.clip(hexa(tint) * .5 + .6, 0, 1), solid)
        rim = np.minimum(np.minimum(u, 255 - u), np.minimum(v, 1023 - v))
        c = mix(c, np.clip(hexa(tint) * 1.1 + .15, 0, 1), np.exp(-((rim - 12) / 4) ** 2))
        out[0:1024, i * 256:i * 256 + 256] = c
    save("Signs", out)


def paving():
    rng = np.random.default_rng(43)
    n = 1024        # 4 m, slabs 50 cm by 100 cm in running bond
    Y, X = np.mgrid[0:n, 0:n]
    row = Y // 128
    shift = (row % 2) * 128
    joint = (np.minimum(Y % 128, 127 - Y % 128) < 2.2) | (np.minimum((X + shift) % 256, 255 - (X + shift) % 256) < 2.2)
    shade = rng.random((8, 4)).astype(F)[row, ((X + shift) // 256) % 4]
    big, fine = noise(rng, n, n, 1.5, 2), noise(rng, n, n, .3, 60)
    _, _, v = cells(rng, n, n, 24, 24)
    d, _, _ = cells(rng, n, n, 24, 24)
    gum = (d < .16) * (v > .72)
    tone = .40 + .09 * (shade - .5) + .14 * (big - .5) + .10 * (fine - .5) - .16 * joint - .10 * gum
    save("Paving", np.dstack([tone * 1.02, tone, tone * .95]), .24 + .1 * (big - .5))
    normal("Paving", .35 * fine + .4 * shade - 1.6 * joint, 2.5)


def street():
    """Unmarked asphalt for side streets and lots, 12 m a tile."""
    rng = np.random.default_rng(44)
    n = 1024
    big, mid, fine = noise(rng, n, n, 1.6, 2), noise(rng, n, n, 1.1, 10), noise(rng, n, n, .25, 60)
    warp = noise(rng, n, n, 1.5, 2)
    f1, f2, _ = cells(rng, n, n, 5, 5)
    crack = np.exp(-(np.abs(f2 - f1 + (warp - .5) * .12) / .012) ** 2) * step(.45, .6, big)
    tone = .19 + .07 * (big - .5) + .05 * (mid - .5) + .09 * (fine - .5) - .07 * crack
    save("Street", np.dstack([tone * .985, tone, tone * 1.03]), .26 + .12 * (big - .5) + .2 * crack)
    normal("Street", .5 * fine + .3 * mid - .4 * crack, 3)


def arrows():
    """Bend board: glowing arrows on black. The bottom half is red and white stripes."""
    v, u = np.mgrid[0:512, 0:512].astype(F)
    t = (u + np.abs(v - 384) * .9) % 256
    on = (t > 70) & (t < 165) & (v > 266) & (v < 502)
    c = np.where(on[..., None], hexa("ffb300"), hexa("101114"))
    stripe = ((u + v) % 128 < 64)
    c = np.where((v < 256)[..., None], np.where(stripe[..., None], hexa("b81c1c"), hexa("dcdcd8")), c)
    save("Arrows", c.astype(F), np.full((512, 512), .4, F))


JOBS = {"Shops": shops, "Signs": signs, "Paving": paving, "Street": street, "Arrows": arrows}
if __name__ == "__main__":
    for name in sys.argv[1:] or JOBS:
        JOBS[name]()
