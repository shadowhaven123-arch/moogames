"""Draws every menu and HUD image in Slamway from polygons. No fonts, photos or downloads. Needs numpy.
python Tools/Textures/ui_textures.py                      (all, to TestOutput/agent-ui)
python Tools/Textures/ui_textures.py Logo Burst           (some)
python Tools/Textures/ui_textures.py --out Assets/Art/UI  (straight into the project)
Sizes below are canvas units at 1920x1080. Images are SCALE times bigger, so import at 100 * SCALE pixels per unit."""
import os
import sys

import numpy as np

import make_textures
from make_textures import F, hexa, mix, step

# ---------------------------------------------------------------- settings
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "TestOutput", "agent-ui")
SCALE = 2
LEAN = .25                                  # sideways per unit up, close to the slope of the italic text
INK, YELLOW, HOT, WHITE = hexa("090910"), hexa("ffd11f"), hexa("ff4a1c"), hexa("ffffff")
CYAN = hexa("4ce0ff")
DIAL_FROM, DIAL_TO = 45, 315                # degrees clockwise from straight down
BOOST_ZONE = 168 / 220                      # where the dial turns blue: normal top speed / end of dial
# ----------------------------------------------------------------

# Heavy block letters, 100 tall. The first outline is the letter, any others are holes.
LETTERS = {
    "S": (68, [[(0, 0), (56, 0), (68, 12), (68, 50), (57, 61), (27, 61), (27, 75), (68, 75), (68, 100), (12, 100), (0, 88), (0, 49), (11, 38), (41, 38), (41, 25), (0, 25)]]),
    "L": (58, [[(0, 0), (58, 0), (58, 26), (28, 26), (28, 100), (0, 100)]]),
    "A": (74, [[(0, 0), (28, 0), (28, 22), (46, 22), (46, 0), (74, 0), (74, 84), (58, 100), (16, 100), (0, 84)], [(28, 45), (46, 45), (46, 76), (28, 76)]]),
    "M": (96, [[(0, 0), (27, 0), (27, 56), (48, 26), (69, 56), (69, 0), (96, 0), (96, 100), (70, 100), (48, 66), (26, 100), (0, 100)]]),
    "W": (96, [[(0, 100), (27, 100), (27, 44), (48, 74), (69, 44), (69, 100), (96, 100), (96, 0), (70, 0), (48, 34), (26, 0), (0, 0)]]),
    "Y": (78, [[(25, 0), (53, 0), (53, 38), (78, 62), (78, 100), (50, 100), (50, 72), (39, 61), (28, 72), (28, 100), (0, 100), (0, 62), (25, 38)]]),
}


def polygon(loops, x, y):
    """Signed distance to a shape, negative inside."""
    far = np.full(x.shape, 1e9, F)
    inside = np.zeros(x.shape, bool)
    for loop in loops:
        for (ax, ay), (bx, by) in zip(loop, loop[1:] + loop[:1]):
            ex, ey = bx - ax, by - ay
            px, py = x - ax, y - ay
            t = np.clip((px * ex + py * ey) / (ex * ex + ey * ey), 0, 1)
            far = np.minimum(far, (px - t * ex) ** 2 + (py - t * ey) ** 2)
            if ay != by:
                inside ^= ((ay > y) != (by > y)) & (x < (bx - ax) * (y - ay) / (by - ay) + ax)
    far = np.sqrt(far)
    return np.where(inside, -far, far)


def slab(x, y, x0, y0, x1, y1, lean):
    """A leaning strip filling the box. lean is how far the top is shifted, in units."""
    return polygon([[(x0, y0), (x1 - lean, y0), (x1, y1), (x0 + lean, y1)]], x, y)


def rounded(x, y, cx, cy, w, h, r):
    qx, qy = np.abs(x - cx) - w / 2 + r, np.abs(y - cy) - h / 2 + r
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r


def line(x, y, a, b, thick):
    ex, ey = b[0] - a[0], b[1] - a[1]
    t = np.clip(((x - a[0]) * ex + (y - a[1]) * ey) / (ex * ex + ey * ey), 0, 1)
    return np.hypot(x - a[0] - t * ex, y - a[1] - t * ey) - thick / 2


class Art:
    def __init__(self, w, h, scale=SCALE):
        self.scale = scale
        self.y, self.x = (np.mgrid[0:round(h * scale), 0:round(w * scale)].astype(F) + .5) / scale
        self.rgb, self.a = np.zeros(self.x.shape + (3,), F), np.zeros(self.x.shape, F)

    def cover(self, d):
        return np.clip(.5 - d * self.scale, 0, 1)

    def put(self, amount, colour, alpha=1.0):
        a = np.clip(amount * alpha, 0, 1)
        self.rgb = self.rgb * (1 - a[..., None]) + np.asarray(colour, F) * a[..., None]
        self.a = self.a * (1 - a) + a

    def shape(self, d, colour, alpha=1.0):
        self.put(self.cover(d), colour, alpha)

    def save(self, name, edge=INK):
        """edge colours the clear pixels, so scaling never drags in a wrong fringe."""
        solid = self.a > .002
        rgb = np.where(solid[..., None], self.rgb / np.maximum(self.a, .002)[..., None], edge)
        make_textures.save(name, rgb, self.a)


# ---------------------------------------------------------------- logo
def logo():
    """The word is hit from the side: everything under the slash has been knocked back."""
    art = Art(760, 170)
    left, base, tall, gap = 26, 27, 1.14, 6
    v = (art.y - base) / tall
    u = (art.x - left) / tall - LEAN * v
    total = sum(LETTERS[c][0] for c in "SLAMWAY") + gap * 6
    cut = 33 + 15 * u / total                       # the slash climbs to the right and opens up
    half = 1.6 + 2.6 * np.clip(u / total, 0, 1)

    def word(shift):
        d, at = np.full(art.x.shape, 1e9, F), shift
        for c in "SLAMWAY":
            wide, loops = LETTERS[c]
            d = np.minimum(d, polygon([[(px + at, py) for px, py in loop] for loop in loops], u, v))
            at += wide + gap
        return d

    top = np.maximum(word(0), cut + half - v)
    low = np.maximum(word(-9), v - cut + half)
    blade = polygon([[(-20, 33 - .5), (total + 26, 48 + 2.2), (total + 44, 49), (total + 20, 48 - 2.4)]], u, v)
    whole = np.minimum(np.minimum(top, low), blade + 1) * tall
    dy, dx = 5 * SCALE, 4 * SCALE
    fallen = np.roll(np.roll(whole, -dy, 0), dx, 1)
    art.put(np.exp(-np.maximum(fallen - 6, 0) ** 2 / 40), INK, .55)
    art.shape(np.minimum(whole, fallen) - 8.5, INK)
    art.put(art.cover(top * tall), mix(hexa("ffb90f"), hexa("ffe45c"), step(40, 100, v)))
    art.put(art.cover(low * tall), mix(hexa("ff4a1c"), hexa("ffa016"), step(0, 44, v)))
    art.put(art.cover(np.maximum(top, 96.5 - v) * tall), WHITE, .75)
    art.shape(blade * tall, WHITE)
    art.save("Logo")


# ---------------------------------------------------------------- panels
def panels():
    a = Art(200, 120)                               # big box: options, pause, help
    d = slab(a.x, a.y, 0, 0, 200, 120, 30)
    a.put(a.cover(d), INK, mix([.86], [.93], a.y / 120)[..., 0])
    a.shape(np.maximum(d, a.x - 9 - 30 * a.y / 120), YELLOW)
    a.shape(np.maximum(d, 118 - a.y), WHITE, .22)
    a.save("Panel")
    for name, colour, alpha, mark in (("Strip", INK, .84, True), ("StripHot", YELLOW, 1, False), ("TabOff", INK, .74, False)):
        a = Art(120, 56)
        d = slab(a.x, a.y, 0, 0, 120, 56, 14)
        a.shape(d, colour, alpha)
        if mark:
            a.shape(np.maximum(d, a.x - 6 - 14 * a.y / 56), YELLOW)
        a.save(name, colour)
    a = Art(120, 56)
    d = slab(a.x, a.y, 0, 0, 120, 56, 14)
    a.shape(d, INK, .96)
    a.shape(np.maximum(d, a.y - 7), YELLOW)
    a.put(a.cover(np.maximum(d, 7 - a.y)) * np.exp(-(a.y - 7) / 13), YELLOW, .3)
    a.save("TabOn")
    a = Art(8, 128, 1)                              # darkens the bottom of the menu picture, no visible edge
    a.put(1 - step(25, 128, a.y), INK, .93)
    a.save("Scrim")


# ---------------------------------------------------------------- race HUD
def boost():
    a = Art(160, 44)
    d = slab(a.x, a.y, 0, 0, 160, 44, 11)
    a.shape(d, INK, .92)
    a.shape(np.abs(d + 2.6) - .9, WHITE, .55)
    a.save("BoostFrame")
    a = Art(120, 28)
    a.shape(slab(a.x, a.y, 0, 0, 120, 28, 7), WHITE)
    a.save("BoostTrack", WHITE)
    # The glow only spills above and below. An empty bar is then truly empty.
    a = Art(120, 52)
    d = slab(a.x, a.y, 0, 12, 120, 40, 7)
    a.put(np.exp(-(np.maximum(d, 0) / 5.5) ** 2) * step(0, 5, a.y) * step(52, 47, a.y), WHITE, .6)
    v = (a.y - 12) / 28
    a.put(a.cover(d), mix([.74] * 3, [1] * 3, step(.1, .75, v)))
    a.save("BoostFill", WHITE)


def dial():
    a = Art(280, 280)
    dx, dy = a.x - 140, a.y - 140
    r, turn = np.hypot(dx, dy), np.degrees(np.arctan2(-dx, -dy)) % 360
    start, end = turn - DIAL_FROM, DIAL_TO - turn
    band = np.maximum(np.abs(r - 118) - 9, -np.minimum(start, end) * np.pi / 180 * r)
    a.shape(r - 137, INK, .84)
    a.shape(np.abs(r - 135) - 1, WHITE, .4)
    share = start / (DIAL_TO - DIAL_FROM)
    a.put(a.cover(band), np.where((share > BOOST_ZONE)[..., None], CYAN, WHITE), .24)
    for i in range(23):                             # one mark every 10 mph on a 220 dial, long ones every 20
        angle = np.radians(DIAL_FROM + (DIAL_TO - DIAL_FROM) * i / 22)
        ux, uy = -np.sin(angle), -np.cos(angle)
        inner = 95 if i % 2 == 0 else 100
        a.shape(line(dx, dy, (ux * inner, uy * inner), (ux * 104, uy * 104), 3 if i % 2 == 0 else 1.6),
                CYAN if i / 22 > BOOST_ZONE else WHITE, .9 if i % 2 == 0 else .5)
    a.save("SpeedDial")
    a = Art(280, 280)
    a.put(np.exp(-(np.maximum(band, 0) / 5) ** 2) * (r < 134), WHITE, .45)
    a.put(a.cover(band), mix([.8] * 3, [1] * 3, step(110, 125, r)))
    a.save("SpeedArc", WHITE)


def burst():
    """Dark in the middle with a white rim. Tinting it colours only the rim."""
    a = Art(1000, 260)
    rng = np.random.default_rng(11)
    t = np.linspace(0, 2 * np.pi, 4001)
    c, s = np.cos(t), np.sin(t)
    edge = (np.abs(c) ** 6 + np.abs(s) ** 6) ** (-1 / 6)       # a box with soft corners, so wide words fit
    bx, by = 455 * edge * c, 96 * edge * s
    along = np.concatenate([[0], np.cumsum(np.hypot(np.diff(bx), np.diff(by)))])
    count, points = 24, []
    for i in range(count * 2):                      # spikes evenly spaced along the edge
        k = np.searchsorted(along, along[-1] * (i + .5 + rng.uniform(-.25, .25)) / (count * 2))
        out = rng.uniform(17, 31) if i % 2 else rng.uniform(-6, 2)
        points.append((500 + bx[k] + out * (1.3 * edge[k] * c[k] + .35), 130 + by[k] + out * np.sign(s[k]) * min(1, abs(edge[k] * s[k]))))
    d = polygon([points], a.x, a.y)
    a.shape(d, WHITE)
    a.shape(d + 6, INK)
    a.save("Burst")


def badge():
    a = Art(310, 150)
    a.shape(slab(a.x, a.y, 0, 0, 296, 134, 34), YELLOW)
    a.shape(slab(a.x, a.y, 10, 9, 308, 148, 35) - .5, INK, 1)
    a.shape(np.abs(slab(a.x, a.y, 14, 13, 304, 144, 33) + 1) - .8, WHITE, .35)
    a.save("PositionBadge")


# ---------------------------------------------------------------- icons
def icons():
    a = Art(96, 96)
    dx, dy = a.x - 48, a.y - 48
    r = np.hypot(dx, dy)
    d = r - 19
    for i in range(8):
        c, s = np.cos(i * np.pi / 4), np.sin(i * np.pi / 4)
        d = np.minimum(d, polygon([[(c * 26 - s * 6, s * 26 + c * 6), (c * 41, s * 41), (c * 26 + s * 6, s * 26 - c * 6)]], dx, dy))
    a.shape(d - 5, INK, .95)
    a.shape(d, YELLOW)
    a.save("IconDay")
    a = Art(96, 96)
    d = np.maximum(r - 32, 27 - np.hypot(dx - 15, dy - 10))
    star = np.abs(dx - 20) ** .6 + np.abs(dy - 14) ** .6 - 12 ** .6
    d = np.minimum(d, star * 2.2)
    a.shape(d - 5, INK, .95)
    a.shape(d, hexa("a9dcff"))
    a.save("IconNight")

    def cap(w=56):
        k = Art(w, 48)
        k.shape(rounded(k.x, k.y, w / 2, 24, w, 48, 10), WHITE)
        k.shape(rounded(k.x, k.y, w / 2, 26, w - 5, 39, 8), INK)
        return k
    cap().save("KeyCap", WHITE)                     # words go on top as normal text
    for name, ux, uy in (("Left", -1, 0), ("Right", 1, 0), ("Up", 0, 1), ("Down", 0, -1)):
        k = cap()
        px, py = k.x - 28, k.y - 26
        k.shape(polygon([[(ux * 12, uy * 12), (-ux * 8 - uy * 12, -uy * 8 + ux * 12), (-ux * 8 + uy * 12, -uy * 8 - ux * 12)]], px, py), WHITE)
        k.save("Key" + name, WHITE)

    def round_button():
        b = Art(48, 48)
        b.shape(np.hypot(b.x - 24, b.y - 24) - 23.5, WHITE)
        b.shape(np.hypot(b.x - 24, b.y - 24) - 20.5, INK)
        return b
    round_button().save("PadButton", WHITE)
    b = round_button()
    b.shape(np.hypot(b.x - 24, b.y - 24) - 11, WHITE)
    b.shape(np.hypot(b.x - 24, b.y - 24) - 7, INK, .35)
    b.save("PadStick", WHITE)
    b = Art(64, 48)                                 # shoulder trigger, and START
    d = np.maximum(rounded(b.x, b.y, 32, 24, 64, 48, 20), -b.y)
    d = np.minimum(d, rounded(b.x, b.y, 32, 12, 64, 24, 7))
    b.shape(d, WHITE)
    b.shape(d + 3, INK)
    b.save("PadTrigger", WHITE)
    b = Art(64, 48)
    d = rounded(b.x, b.y, 32, 24, 64, 38, 19)
    b.shape(d, WHITE)
    b.shape(d + 3, INK)
    b.save("PadPill", WHITE)
    b = Art(48, 48)
    d = np.minimum(rounded(b.x, b.y, 24, 24, 46, 18, 4), rounded(b.x, b.y, 24, 24, 18, 46, 4))
    b.shape(d, WHITE)
    b.shape(d + 3, INK)
    b.save("PadDpad", WHITE)



def marker():
    """Points down at a rival. Small and plain, so the road stays visible."""
    b = Art(36, 30)
    d = polygon([[(5, 26), (18, 5), (31, 26)]], b.x, b.y)
    b.shape(d - 2.5, INK)
    b.shape(d, WHITE)   # tinted in the game: blue, amber or red
    b.save("RivalMark", WHITE)


JOBS = {"Marker": marker, "Logo": logo, "Panels": panels, "Boost": boost, "Dial": dial, "Burst": burst, "Badge": badge, "Icons": icons}

if __name__ == "__main__":
    args = sys.argv[1:]
    if "--out" in args:
        at = args.index("--out")
        OUT = args[at + 1]
        del args[at:at + 2]
    make_textures.OUT = OUT
    os.makedirs(OUT, exist_ok=True)
    for job in args or JOBS:
        JOBS[job]()
