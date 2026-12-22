"""Paints every surface texture in Slamway from maths. No photos or downloads. Run with any Python 3 that has numpy:
python Tools/Textures/make_textures.py            (all)
python Tools/Textures/make_textures.py Road Rock  (some)
Colour files keep smoothness in their alpha channel. Every texture tiles."""
import os
import struct
import sys
import zlib

import numpy as np

# ---------------------------------------------------------------- settings
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Art", "Textures", "Surfaces")
SIZE = 1024
ROAD_WIDE, ROAD_LONG = 26.0, 48.0       # metres one road tile covers
LANE = 3.75
WINDOWS = 16                            # windows across and floors up in one facade tile
LIT = .34                               # share of windows lit at night
# ----------------------------------------------------------------
F = np.float32


def save(name, rgb, alpha=None):
    rgb = np.clip(rgb, 0, 1)
    if alpha is not None:
        rgb = np.dstack([rgb, np.clip(alpha, 0, 1)])
    data = (rgb * 255 + .5).astype(np.uint8)
    h, w, c = data.shape
    raw = np.empty((h, w * c + 1), np.uint8)
    raw[:, 0] = 0
    raw[:, 1:] = data[::-1].reshape(h, -1)      # row 0 is the bottom, as in Unity
    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    with open(os.path.join(OUT, name + ".png"), "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6 if c == 4 else 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw.tobytes(), 3)) + chunk(b"IEND", b""))
    print("[Texture]", name, w, "x", h, flush=True)


def noise(rng, h, w, power=1.8, low=1, high=None, stretch=1.0):
    """Tiling cloud-like noise from 0 to 1. A higher power is smoother."""
    fy, fx = np.fft.fftfreq(h)[:, None] * h, np.fft.rfftfreq(w)[None] * w
    f = np.sqrt((fy * stretch) ** 2 + fx ** 2)
    f[0, 0] = 1
    gain = f ** (-power) * (f >= low)
    if high:
        gain *= np.exp(-(f / high) ** 2)
    x = np.fft.irfft2(np.fft.rfft2(rng.standard_normal((h, w))) * gain, (h, w)).astype(F)
    x -= x.mean()
    return np.clip(.5 + x / (x.std() * 5), 0, 1)


def cells(rng, h, w, ny, nx):
    """Distance to the nearest and second nearest of many scattered points, and a random value per cell."""
    px, py, pv = rng.random((ny, nx)).astype(F), rng.random((ny, nx)).astype(F), rng.random((ny, nx)).astype(F)
    y, x = np.mgrid[0:h, 0:w].astype(F)
    y, x = y / h * ny, x / w * nx
    iy, ix = y.astype(int), x.astype(int)
    best, second, value = np.full((h, w), 9, F), np.full((h, w), 9, F), np.zeros((h, w), F)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            cy, cx = (iy + dy) % ny, (ix + dx) % nx
            d = np.hypot(iy + dy + py[cy, cx] - y, ix + dx + px[cy, cx] - x)
            nearer = d < best
            second = np.where(nearer, best, np.minimum(second, d))
            value = np.where(nearer, pv[cy, cx], value)
            best = np.where(nearer, d, best)
    return best, second, value


def normal(name, height, strength):
    """strength is how tall 1.0 of height is, in pixels."""
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * strength / 2
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * strength / 2
    n = 1 / np.sqrt(dx * dx + dy * dy + 1)
    save(name + "_N", np.dstack([-dx * n * .5 + .5, -dy * n * .5 + .5, n * .5 + .5]))


def mix(a, b, t):
    t = np.asarray(t, F)[..., None]
    return np.asarray(a, F) * (1 - t) + np.asarray(b, F) * t


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def hexa(s):
    return np.array([int(s[i:i + 2], 16) / 255 for i in (0, 2, 4)], F)


# ---------------------------------------------------------------- road
def road():
    rng = np.random.default_rng(1)
    w, h = 2048, 4096
    x = ((np.arange(w) + .5) / w - .5) * ROAD_WIDE
    y = (np.arange(h) + .5) / h * ROAD_LONG
    X, Y = np.meshgrid(x.astype(F), y.astype(F))
    big, mid, fine = noise(rng, h, w, 1.7, 2, None, .5), noise(rng, h, w, 1.1, 12), noise(rng, h, w, .25, 60)
    tone = .20 + .05 * (big - .5) + .045 * (mid - .5) + .10 * (fine - .5)
    smooth = .30 + .10 * (mid - .5)
    # Two darker, polished tracks per lane where tyres run, and a line of drips between them.
    for lane in (-2.5, -1.5, -.5, .5, 1.5, 2.5):
        for t in (-.82, .82):
            d = np.exp(-((X - lane * LANE - t) / .36) ** 2) * (.7 + .6 * big)
            tone -= .036 * d
            smooth += .10 * d
        tone -= .03 * np.exp(-((X - lane * LANE) / .22) ** 2) * step(.45, .75, mid)
    tone += .03 * step(11.6, 12.8, np.abs(X))       # dusty at the edges
    # Repairs: tar-edged patches.
    for k in range(5):
        cx, cy, a, b = (rng.integers(-3, 3) + .5) * LANE, rng.uniform(4, 44), rng.uniform(.9, 1.7), rng.uniform(1.5, 4.5)
        d = np.maximum(np.abs(X - cx) - a, np.abs(Y - cy) - b)
        inside = step(.02, -.02, d)
        tone += inside * rng.uniform(-.045, .03)
        tone -= .07 * np.exp(-(d / .045) ** 2)
        smooth += .15 * np.exp(-(d / .045) ** 2)
    # Long cracks, sealed with shiny tar.
    warp = noise(rng, h, w, 1.6, 2)
    warp2 = noise(rng, h, w, 1.6, 3)
    crack = np.abs((X + (warp - .5) * 5) - LANE * .98)
    crack2 = np.abs((X + (warp2 - .5) * 7) + LANE * 2.02)
    cross = np.abs((Y + (warp - .5) * 5) - 17)
    for c, keep in ((crack, warp2 > .47), (crack2, warp > .5), (cross, np.abs(X) < 9)):
        line = np.exp(-(c / .028) ** 2) * keep
        tone -= .09 * line
        smooth += .22 * line
    f1, f2, _ = cells(rng, h, w, 96, 52)
    alligator = (1 - step(0, .10, f2 - f1)) * step(.66, .78, big)
    tone -= .05 * alligator
    height = .5 * fine + .3 * mid - .5 * alligator
    colour = np.dstack([tone * .985, tone, tone * 1.03])
    # Paint: worn through where tyres cross it.
    wear = step(.30, .62, .6 * fine + .4 * mid + .12) * (.78 + .3 * big)
    def paint(mask, shade):
        nonlocal colour, smooth, height
        m = np.clip(mask * wear, 0, 1)
        colour = mix(colour, np.array(shade, F) * (.86 + .28 * mid[..., None]), m)
        smooth = smooth * (1 - m) + .42 * m
        height = height + .12 * m
    def line(centre, width):
        return step(width / 2 + .015, width / 2 - .015, np.abs(X - centre))
    dash = step(0, .06, Y % 12 - .05) * step(3.05, 2.99, Y % 12)
    for s in (-1, 1):
        paint(line(s * .20, .13), (.86, .60, .10))
        paint(line(s * LANE * 3, .18), (.86, .86, .83))
    # Plain has no lane markings, for stretches with one lane each way. It uses Road's bumps.
    plain, plain_smooth = colour, smooth
    for s in (-1, 1):
        for k in (1, 2):
            paint(line(s * LANE * k, .15) * dash, (.86, .86, .83))
    puddle = step(.52, .66, .75 * big + .25 * noise(rng, h, w, 1.5, 4))
    save("Road", colour, smooth)
    save("RoadPlain", plain, plain_smooth)
    # Wet version: water darkens the road, and pools shine.
    wet = colour * (1 - .32 * puddle[..., None]) * .74
    save("RoadPlainWet", plain * (1 - .32 * puddle[..., None]) * .74, np.clip(.62 + .16 * (mid - .5) + .30 * puddle, 0, .95))
    save("RoadWet", wet, np.clip(.62 + .16 * (mid - .5) + .30 * puddle, 0, .95))
    normal("Road", height, 3.0)
    normal("RoadWet", height * (1 - .9 * puddle), 2.0)


def asphalt():
    rng = np.random.default_rng(2)
    f1, f2, v = cells(rng, SIZE, SIZE, 150, 150)
    g1, _, u = cells(rng, SIZE, SIZE, 70, 70)
    stone = 1 - step(.15, .62, f1)
    grain = .5 + .28 * (v - .5) * stone + .22 * (noise(rng, SIZE, SIZE, .4, 30) - .5) + .10 * (u - .5) * (g1 < .3)
    save("AsphaltDetail", np.dstack([grain] * 3), np.full((SIZE, SIZE), .5, F))
    normal("AsphaltDetail", stone * (.6 + .4 * v) + .5 * (1 - step(.1, .5, g1)), 2.6)


# ---------------------------------------------------------------- ground
def rock():
    rng = np.random.default_rng(3)
    n = 2048
    warp, warp2 = noise(rng, n, n, 1.7, 2), noise(rng, n, n, 1.5, 3)
    y, x = np.mgrid[0:n, 0:n].astype(F) / n
    strata = np.zeros((n, n), F)
    for k, a in ((5, .5), (11, .3), (23, .2)):
        t = (y * k + (warp - .5) * 3.2 * k / 7 + (warp2 - .5) * .8) % 1
        strata += a * (step(0, .75, t) - step(.86, 1, t))
    f1, f2, v = cells(rng, n, n, 9, 7)
    g1, g2, u = cells(rng, n, n, 30, 22)
    height = .55 * strata + .35 * step(0, .30, f2 - f1) * (.6 + .4 * v) + .16 * step(0, .25, g2 - g1) + .5 * (noise(rng, n, n, 1.25, 4) - .5) + .10 * noise(rng, n, n, .5, 40)
    height = (height - height.min()) / (height.max() - height.min())
    tone = .55 + .75 * (height - .5) + .16 * (noise(rng, n, n, 1.0, 8) - .5)
    colour = mix(hexa("6f675c"), hexa("a39a8b"), np.clip(tone, 0, 1)) * (.72 + .5 * height)[..., None]
    colour = mix(colour, hexa("8a6f52"), .45 * step(.5, .7, warp2))
    colour = mix(colour, hexa("4b5138"), .35 * step(.58, .8, warp) * step(.45, .75, height))
    save("Rock", colour, .12 + .10 * height)
    normal("Rock", height, 34)


def grass():
    rng = np.random.default_rng(4)
    n = SIZE
    clump = noise(rng, n, n, 1.6, 3)
    blades = noise(rng, n, n, .55, 40, None, .45) * .6 + noise(rng, n, n, .55, 40, None, 2.0) * .4
    tone = np.clip(.5 + 1.5 * (blades - .5) + .6 * (clump - .5), 0, 1)
    colour = mix(hexa("28331a"), hexa("66713a"), tone)
    colour = mix(colour, hexa("8c8250"), .55 * step(.52, .8, noise(rng, n, n, 1.5, 4)) * step(.3, .7, blades))
    save("Grass", colour, .08 + .06 * tone)
    normal("Grass", blades + .6 * clump, 7)


def dirt():
    rng = np.random.default_rng(5)
    n = SIZE
    f1, f2, v = cells(rng, n, n, 46, 46)
    g1, _, u = cells(rng, n, n, 120, 120)
    pebble = (1 - step(.12, .42, f1)) * (v > .55)
    grit = (1 - step(.1, .5, g1)) * u
    base = noise(rng, n, n, 1.4, 3)
    colour = mix(hexa("57483a"), hexa("8b7860"), np.clip(.5 + 1.3 * (base - .5) + .4 * (grit - .4), 0, 1))
    colour = mix(colour, mix(hexa("7a746b"), hexa("a59d90"), v), pebble)
    save("Dirt", colour, .08 + .08 * pebble)
    normal("Dirt", .9 * pebble * (.6 + .4 * v) + .4 * grit + base, 9)


def sand():
    rng = np.random.default_rng(6)
    n = SIZE
    y, x = np.mgrid[0:n, 0:n].astype(F) / n
    warp = noise(rng, n, n, 1.8, 2)
    ripple = .5 + .5 * np.sin(2 * np.pi * (y * 22 + (warp - .5) * 9))
    grain = noise(rng, n, n, .2, 80)
    colour = mix(hexa("a68d69"), hexa("cfb891"), np.clip(.35 + .3 * ripple + .8 * (grain - .5) + .5 * (warp - .5), 0, 1))
    save("Sand", colour, .10 + .05 * grain)
    normal("Sand", .55 * ripple + .5 * grain + warp, 6)


def forest():
    rng = np.random.default_rng(7)
    n = SIZE
    base, twig = noise(rng, n, n, 1.4, 3), noise(rng, n, n, .7, 30, None, .3) * noise(rng, n, n, .7, 30, None, 3)
    _, _, v = cells(rng, n, n, 90, 90)
    colour = mix(hexa("2b2217"), hexa("6b5134"), np.clip(1.9 * twig + .35 * (v - .5), 0, 1))
    colour = mix(colour, hexa("3d4a22"), .75 * step(.50, .68, base))
    save("Forest", colour, .06 + .06 * base)
    normal("Forest", 1.6 * twig + .35 * v + base, 8)


def snow():
    rng = np.random.default_rng(8)
    n = SIZE
    drift, grain = noise(rng, n, n, 1.9, 2), noise(rng, n, n, .3, 80)
    colour = mix(hexa("c2cddb"), hexa("f2f5f8"), np.clip(.45 + 1.2 * (drift - .5) + .4 * (grain - .5), 0, 1))
    save("Snow", colour, .28 + .2 * grain)
    normal("Snow", 1.6 * drift + .25 * grain, 7)


def concrete():
    rng = np.random.default_rng(9)
    n = SIZE
    y, x = np.mgrid[0:n, 0:n].astype(F) / n
    big, mid, fine = noise(rng, n, n, 1.6, 2), noise(rng, n, n, 1.0, 10), noise(rng, n, n, .2, 80)
    streak = noise(rng, n, n, 1.2, 4, None, 12)
    f1, _, v = cells(rng, n, n, 60, 60)
    pit = (1 - step(.05, .16, f1)) * (v > .7)
    seam = np.minimum(np.abs((x * 2) % 1 - .5), np.abs((y * 2) % 1 - .5)) < .003
    tone = .52 + .16 * (big - .5) + .12 * (mid - .5) + .10 * (fine - .5) - .22 * np.clip(streak - .52, 0, 1) - .18 * pit - .14 * seam
    save("Concrete", np.dstack([tone * 1.01, tone, tone * .965]), .22 + .14 * mid)
    normal("Concrete", .25 * fine + .2 * mid - pit - 1.2 * seam, 3)


def metal():
    rng = np.random.default_rng(10)
    n = 512
    brush, mid = noise(rng, n, n, .5, 6, None, .04), noise(rng, n, n, 1.3, 3)
    tone = .56 + .12 * (brush - .5) + .20 * (mid - .5)
    save("Metal", np.dstack([tone, tone * 1.01, tone * 1.03]), .52 + .25 * (mid - .5))
    normal("Metal", .5 * brush + mid, 1.2)


def water():
    rng = np.random.default_rng(11)
    n = SIZE
    h = noise(rng, n, n, 1.35, 4, 200) + .6 * noise(rng, n, n, 1.2, 8, 220, 2.2)
    normal("Water", h, 26)


def sky_noise():
    """Four different cloud patterns, one per channel, for the sky shader."""
    rng = np.random.default_rng(12)
    n = 512
    save("SkyNoise", np.dstack([noise(rng, n, n, p, 2) for p in (1.55, 1.75, 1.25)]), noise(rng, n, n, 1.0, 6))


# ---------------------------------------------------------------- buildings
class Paint:
    """A small picture made of soft-edged shapes. Places are shares of its width and height, and row 0 is the bottom."""
    def __init__(self, h, w, colour=(0, 0, 0)):
        self.h, self.w = h, w
        self.c = np.zeros((h, w, 3), F) + np.asarray(colour, F)
        self.y, self.x = ((np.mgrid[0:h, 0:w] + .5) / np.array([h, w])[:, None, None]).astype(F)

    def part(self, x0, x1, y0, y1):
        a, b = max(0, int(x0 * self.w) - 2), min(self.w, int(x1 * self.w) + 3)
        c, d = max(0, int(y0 * self.h) - 2), min(self.h, int(y1 * self.h) + 3)
        return slice(c, max(c, d)), slice(a, max(a, b))

    def lay(self, at, cover, colour):
        self.c[at] += (np.asarray(colour, F) - self.c[at]) * np.asarray(cover, F)[..., None]

    def box(self, x0, x1, y0, y1, colour, a=1.0, top=None):
        """top is the share of the width left at the top edge, for lampshades and cups."""
        at = self.part(x0, x1, y0, y1)
        x, y = self.x[at], self.y[at]
        half = (x1 - x0) / 2
        if top is not None:
            half = half * (1 + (top - 1) * np.clip((y - y0) / (y1 - y0), 0, 1))
        across = np.clip((half - np.abs(x - (x0 + x1) / 2)) * self.w + .5, 0, 1)
        self.lay(at, a * across * np.clip(np.minimum(y - y0, y1 - y) * self.h + .5, 0, 1), colour)

    def oval(self, x, y, rx, ry, colour, a=1.0, hole=0.0):
        at = self.part(x - rx, x + rx, y - ry, y + ry)
        d = np.hypot((self.x[at] - x) / rx, (self.y[at] - y) / ry)
        r = min(rx * self.w, ry * self.h)
        cover = np.clip((1 - d) * r + .5, 0, 1)
        if hole:
            cover = cover * np.clip((d - hole) * r + .5, 0, 1)
        self.lay(at, a * cover, colour)

    def glow(self, x, y, rx, ry, colour):
        d = ((self.x - x) / rx) ** 2 + ((self.y - y) / ry) ** 2
        self.c += np.asarray(colour, F) * np.exp(-d)[..., None]


def interior(rng, h, w, style):
    """A lit room seen through one window, in shares of the lamp colour."""
    p = Paint(h, w)
    office = style in ("glass", "panel office")
    x0, x1, high = rng.uniform(.08, .24), rng.uniform(.76, .92), rng.uniform(.68, .80)
    off = np.maximum((x0 - p.x) / x0, (p.x - x1) / (1 - x1))        # over 0 on the side walls, 1 at the glass
    line = high + (1 - high) * np.clip(off, 0, 1)
    wall = rng.uniform(.60, .76)
    shade = np.where(off > 0, wall * (.80 - .22 * np.clip(off, 0, 1)), wall) * (.70 + .38 * p.y)
    shade = np.where(p.y > line, 1.0, shade)
    shade = shade * (1 - .22 * np.exp(-((p.y - line) * h / 1.6) ** 2))
    p.c[:] = shade[..., None]
    dark = np.array([.17, .16, .16], F)
    if office:
        # Ceiling panels, then desks, screens, cabinets and now and then somebody working late.
        for k in range(rng.integers(2, 4)):
            x = (k + .5) / 3 + rng.uniform(-.04, .04)
            p.box(x - .11, x + .11, high + .07, high + .15, (1.35, 1.35, 1.35), top=1.15)
        if rng.random() < .4:
            x = rng.uniform(.2, .7)
            p.box(x, x + .16, 0, rng.uniform(.42, .58), dark * 1.9)
        if rng.random() < .4:
            x = rng.uniform(.2, .6)
            p.box(x, x + .22, .42, .60, (.86, .88, .9))
            p.box(x + .03, x + .15, .52, .54, (.45, .47, .5))
            p.box(x + .03, x + .18, .47, .49, (.45, .47, .5))
        if rng.random() < .35:
            x = rng.uniform(.2, .8)
            p.box(x - .065, x + .065, .08, .36, dark, top=.75)
            p.oval(x, .43, .036, .055, dark)
        desk = rng.uniform(.14, .22)
        p.box(0, 1, 0, desk, dark * 1.5)
        for x in np.arange(rng.uniform(.06, .2), .95, rng.uniform(.24, .36)):
            p.box(x - .06, x + .06, desk + .03, desk + .15, dark)
            p.box(x - .012, x + .012, desk, desk + .04, dark)
    else:
        left = rng.random() < .5
        side = lambda x: x if left else 1 - x
        def item(a, b, *rest, **more):
            p.box(min(side(a), side(b)), max(side(a), side(b)), *rest, **more)
        if rng.random() < .55:      # pictures
            x, y, wide, tall = rng.uniform(.30, .52), rng.uniform(.40, .50), rng.uniform(.12, .24), rng.uniform(.13, .21)
            item(x, x + wide, y, y + tall, dark * 1.7)
            item(x + .025, x + wide - .025, y + .025, y + tall - .025, np.array([.88, .84, .78]) * rng.uniform(.6, 1))
        if rng.random() < .45:      # bookcase
            top = rng.uniform(.52, .66)
            item(.62, .88, 0, top, dark * 1.3)
            for y in np.arange(top - .15, 0, -.16):
                item(.64, .86, y, y + .12, (.56, .52, .47))
                x = .65
                while x < .82:
                    wide = rng.uniform(.018, .04)
                    item(x, x + wide, y, y + rng.uniform(.07, .11), np.array([.5, .38, .32]) * rng.uniform(.5, 1.2) + rng.uniform(-.05, .05, 3))
                    x += wide + .006
        if rng.random() < .45:      # hanging lamp
            x = side(rng.uniform(.35, .55))
            p.box(x - .006, x + .006, .74, 1, dark)
            p.glow(x, .66, .20, .20, (.28, .24, .17))
            p.box(x - .085, x + .085, .65, .76, (1.3, 1.2, 1.0), top=.4)
        else:                       # table lamp
            x = side(rng.uniform(.18, .34))
            p.glow(x, .42, .24, .26, (.34, .28, .18))
            p.box(x - .012, x + .012, .20, .36, dark)
            p.box(x - .08, x + .08, .34, .47, (1.35, 1.22, .98), top=.6)
            p.box(x - .13, x + .13, 0, .20, dark * 1.3)
        if rng.random() < .5:       # sofa back
            item(.36, .80, 0, .17, dark * 1.6)
            item(.38, .57, .15, .22, dark * 1.8)
            item(.59, .78, .15, .22, dark * 1.8)
        if rng.random() < .3:       # plant on the sill
            x = side(rng.uniform(.6, .85))
            p.box(x - .035, x + .035, 0, .09, dark * 1.4, top=1.3)
            for _ in range(9):
                p.oval(x + rng.normal(0, .04), .17 + rng.normal(0, .045), .022, .045, (.16, .20, .13))
    return p.c


CLOTH = ("bdb6a6", "9ea3a3", "ab9d89", "8f8378", "c6c2b8", "7f8a90")


def covering(rng, h, w, style):
    """Blinds or curtains over one window: how solid they are, their colour by day, and how much light they let out."""
    p = Paint(h, w)
    x, y = p.x, p.y
    solid, shade, through = np.zeros((h, w), F), np.ones((h, w), F), np.ones((h, w), F)
    odds = {"glass": (.62, .84, 1, 1), "panel office": (.40, .66, 1, 1)}.get(style, (.26, .46, .54, 1))
    r = rng.random()
    drop = float(np.clip(rng.beta(1.3, 1.6), .1, .92)) if rng.random() < .9 else 1.0
    if r < odds[0]:
        pass
    elif r < odds[1]:               # roller blind with a weighted hem
        solid = np.clip((y - (1 - drop)) * h + .5, 0, 1)
        hem = np.clip(1 - np.abs(y - (1 - drop) - .02) * h / 1.6, 0, 1)
        shade = .92 + .12 * y - .3 * hem
        through = rng.uniform(.55, .80) * (.88 + .16 * y) * (1 - .45 * hem)
    elif r < odds[2]:               # slats
        solid = np.clip((y - (1 - drop)) * h + .5, 0, 1)
        wave = .5 + .5 * np.sin((np.arange(h) + .5) / 5 * 2 * np.pi)[:, None]
        cord = 1 - .25 * ((np.abs(x - .2) * w < .8) | (np.abs(x - .8) * w < .8))
        shade = (.68 + .36 * wave) * cord
        through = (.34 + .62 * wave) * cord
    else:                           # curtains, open or nearly shut
        a, b = (rng.uniform(.14, .34, 2) if rng.random() < .72 else rng.uniform(.44, .52, 2))
        lean = .05 * np.cos(y * np.pi)
        solid = np.clip(np.maximum(a - lean - x, x - (1 - b + lean)) * w + .5, 0, 1)
        fold = .5 + .5 * np.sin(x * 2 * np.pi * rng.uniform(9, 12) + .5 * np.sin(y * 3))
        shade = .74 + .30 * fold
        through = .44 + .36 * fold
    return solid * np.ones((h, w), F), hexa(CLOTH[rng.integers(len(CLOTH))]) * (shade * np.ones((h, w), F))[..., None], through * np.ones((h, w), F)


def rooms(seed, window, style):
    """Every window's room, painted bay by bay so nothing crosses a tile edge.
    Returns cover, cloth colour, light let out, the room itself, and window frame bars."""
    n, bay = 2048, 2048 // WINDOWS
    rng = np.random.default_rng(seed + 500)
    l, r, b, t = window
    x0, x1, y0, y1 = int(l * bay), int(np.ceil(r * bay)), int(b * bay), int(np.ceil(t * bay))
    h, w = y1 - y0, x1 - x0
    solid, through, bars = np.zeros((n, n), F), np.ones((n, n), F), np.zeros((n, n), F)
    cloth, room = np.zeros((n, n, 3), F), np.zeros((n, n, 3), F)
    frame = Paint(h, w)
    one = (1, 1, 1)
    if style == "glass":
        frame.box(0, 1, .235, .262, one)
    elif style == "panel office":
        frame.box(.655, .685, 0, 1, one)
    elif style == "brick":
        frame.box(0, 1, .485, .525, one)
    else:
        frame.box(.485, .515, 0, 1, one)
        frame.box(.5, 1, .70, .725, one)
    for j in range(WINDOWS):
        for i in range(WINDOWS):
            at = slice(j * bay + y0, j * bay + y1), slice(i * bay + x0, i * bay + x1)
            room[at] = interior(rng, h, w, style)
            solid[at], cloth[at], through[at] = covering(rng, h, w, style)
            bars[at] = frame.c[..., 0]
    return solid, cloth, through, room, bars


def facade(name, seed, wall, window, frame, floor_line, style):
    """window is (left, right, bottom, top) as shares of one bay."""
    rng = np.random.default_rng(seed)
    n = 2048
    bay = n // WINDOWS
    u, v = np.meshgrid((np.arange(n) % bay + .5) / bay, (np.arange(n) % bay + .5) / bay)
    col, row = np.arange(n) // bay, np.arange(n) // bay
    pick = lambda table: table[row][:, col]
    l, r, b, t = window
    inside = np.maximum(np.maximum(l - u, u - r), np.maximum(b - v, v - t)).astype(F)
    glass = step(.012, -.012, inside)
    edge = step(.05, .02, np.abs(inside + .005)) * (frame is not None)
    grime = noise(rng, n, n, 1.4, 3, None, 4)
    if style == "brick":
        by = np.arange(n) // 8
        shift = (by % 2) * 10
        X, Y = np.meshgrid(np.arange(n), np.arange(n))
        joint = ((Y % 8) < 1.3) | (((X + shift[:, None]) % 20) < 1.4)
        shade = rng.random((n // 8 + 1, n // 20 + 2)).astype(F)[Y // 8, (X + shift[:, None]) // 20]
        base = mix(wall * .78, wall * 1.22, shade)
        base = mix(base, hexa("8d857b"), joint * .75)
        relief = .3 * ~joint
    else:
        panel = (np.minimum(u, 1 - u) < .008) | (np.minimum(v, 1 - v) < .010)
        base = np.broadcast_to(wall, (n, n, 3)) * (1 - .35 * panel)[..., None]
        relief = -.3 * panel
    base = base * (.72 + .5 * grime)[..., None]
    ledge = step(1 - floor_line, 1 - floor_line + .01, v) if floor_line else np.zeros((n, n), F)
    base = mix(base, np.clip(wall * 1.18, 0, 1), ledge * .8)
    tint = pick(rng.random((WINDOWS, WINDOWS)).astype(F))
    rng.random((WINDOWS, WINDOWS)), rng.uniform(.2, .8, (WINDOWS, WINDOWS))     # spare draws, so the lit windows stay put
    # By day: glass that mirrors sky at the top and street at the bottom, with blinds and curtains behind it.
    solid, cloth, through, room, bars = rooms(seed, window, style if style != "panel" or name != "FacadeOffice" else "panel office")
    look = np.random.default_rng(seed + 900)
    table = lambda low, high: pick(look.uniform(low, high, (WINDOWS, WINDOWS)).astype(F))
    across, inner = np.clip((u - l) / (r - l), 0, 1), np.clip((v - b) / (t - b), 0, 1)
    sky = np.clip(inner * .85 + table(-.12, .12), 0, 1)
    pane = mix(hexa("20282d"), hexa("667880"), sky) * (.82 + .36 * tint)[..., None]
    pane = pane * (.80 + .28 * np.clip(room.mean(2), 0, 1.2))[..., None]        # a hint of the room
    slant = across + .45 * inner - table(.1, 1.3)
    streak = step(-.02, .02, slant) * step(.30, .26, slant) + .6 * step(.34, .36, slant) * step(.44, .42, slant)
    streak = streak * pick((look.random((WINDOWS, WINDOWS)) < .5).astype(F))
    drawn = glass * solid
    pane = mix(pane, cloth * .62 + pane * .22, solid * (.55 if style == "glass" else .85))
    pane = mix(pane, hexa("9db2bf"), .13 * streak)
    pane = pane * (1 - .38 * step(.90, 1.0, inner) - .15 * step(.05, 0, across))[..., None]     # shade under the lintel
    colour = mix(base, pane, glass)
    bars = bars * glass
    if frame is not None:
        edge = np.maximum(edge, bars)
        lit_side = .88 + .22 * step(.10, 0, inner) + .06 * across
        colour = mix(colour, np.clip(frame * lit_side[..., None], 0, 1), edge)
    metalness = glass * (1 - .85 * drawn) * (1 - edge) * (.75 if style == "glass" else .35)
    smooth = .15 + .1 * grime
    smooth = smooth * (1 - glass) + glass * (.93 - .3 * drawn)
    smooth = smooth * (1 - edge) + .45 * edge
    save(name, colour, smooth)
    save(name + "_M", np.dstack([metalness, np.ones((n, n), F), np.zeros((n, n), F)]), smooth)
    # Lights: whole offices share a colour, homes differ from window to window.
    lit = rng.random((WINDOWS, WINDOWS)) < LIT
    if style == "glass":
        lit |= (rng.random((WINDOWS, 1)) < .16)
    warm = np.stack([mix(hexa("ffb469"), hexa("ffe3b8"), rng.random((WINDOWS, WINDOWS)).astype(F)), mix(hexa("cfe2ff"), hexa("fff3dc"), rng.random((WINDOWS, WINDOWS)).astype(F))])
    kind = (rng.random((WINDOWS, WINDOWS)) < (.65 if style == "glass" else .15)).astype(int)
    power = lit * rng.uniform(.5, 1, (WINDOWS, WINDOWS))
    power = np.where(lit & (look.random((WINDOWS, WINDOWS)) < .22), power * .5, power)          # a few dim ones
    lamp = np.where(kind[..., None] == 1, warm[1], warm[0]) * power[..., None]
    lamp = np.dstack([pick(lamp[..., k].astype(F)) for k in range(3)])
    glowing = mix(room, cloth / .72, solid) * (1 - solid + solid * through)[..., None]
    save(name + "_E", np.minimum(lamp * glowing * (glass * (1 - edge))[..., None], .97))
    normal(name, relief + .8 * ledge - 1.3 * glass + .5 * edge + .1 * grime, 2.2)


def facades():
    facade("FacadeGlass", 21, hexa("5d6a73"), (.03, .97, .20, .97), hexa("4b555c"), 0, "glass")
    facade("FacadeOffice", 22, hexa("a7a196"), (.14, .86, .24, .84), hexa("66655f"), .07, "panel")


def facades2():
    facade("FacadeBrick", 23, hexa("7d4a39"), (.26, .74, .24, .82), hexa("c9c2b4"), .05, "brick")
    facade("FacadeHomes", 24, hexa("c2b59f"), (.18, .82, .12, .80), hexa("6b665e"), .10, "panel")


# ---------------------------------------------------------------- plants
class Card:
    """A picture with see-through parts, built up from small strokes."""
    def __init__(self, size, seed):
        self.n, self.rng = size, np.random.default_rng(seed)
        self.rgb, self.a, self.h = np.zeros((size, size, 3), F), np.zeros((size, size), F), np.zeros((size, size), F)

    def leaf(self, x, y, angle, long, wide, colour, tip=1.0, fold=.25):
        """One leaf from its stalk at (x, y), all in shares of the card."""
        n = self.n
        c, s = np.cos(angle), np.sin(angle)
        ex, ey = x + c * long, y + s * long
        pad = wide + 2 / n
        x0, x1 = int(max(0, (min(x, ex) - pad) * n)), int(min(n, (max(x, ex) + pad) * n + 1))
        y0, y1 = int(max(0, (min(y, ey) - pad) * n)), int(min(n, (max(y, ey) + pad) * n + 1))
        if x1 <= x0 or y1 <= y0:
            return
        Y, X = np.mgrid[y0:y1, x0:x1].astype(F)
        X, Y = (X + .5) / n - x, (Y + .5) / n - y
        u, v = (X * c + Y * s) / long, (-X * s + Y * c)
        half = wide / 2 * np.sin(np.pi * np.clip(u, 0, 1) ** (.75 * tip)) ** .8 + .0006
        m = np.clip((half - np.abs(v)) * n + .5, 0, 1) * (u > 0) * (u < 1)
        shade = 1 + fold * np.sign(v) + .25 * (u - .5) - .3 * np.exp(-(v * n / 1.2) ** 2)
        k = m[..., None]
        self.rgb[y0:y1, x0:x1] = self.rgb[y0:y1, x0:x1] * (1 - k) + np.clip(colour * shade[..., None], 0, 1) * k
        self.a[y0:y1, x0:x1] = np.maximum(self.a[y0:y1, x0:x1], m)

    def save(self, name):
        # Spread leaf colour into the empty parts, so edges never show a dark halo.
        mean = (self.rgb * self.a[..., None]).sum((0, 1)) / max(1, self.a.sum())
        save(name, self.rgb + mean * (1 - self.a[..., None]), self.a)


def leaves():
    c = Card(1024, 31)
    r = c.rng
    twigs = []
    for i in range(26):     # twigs spread out from the bottom middle
        a = np.pi / 2 + r.uniform(-1.25, 1.25)
        long = r.uniform(.45, .92)
        twigs.append((a, long))
        for k in range(24):
            c.leaf(.5 + np.cos(a) * long * k / 24 * .5, .04 + np.sin(a) * long * k / 24, a, long / 20, .006, hexa("4a3a28"), 1, 0)
    for depth in range(3):
        for a, long in twigs:
            for k in range(20):
                t = r.uniform(.25, 1)
                x, y = .5 + np.cos(a) * long * t * .5 + r.normal(0, .02), .04 + np.sin(a) * long * t + r.normal(0, .02)
                tone = r.uniform(.55, 1.0) * (.7 + .15 * depth)
                c.leaf(x, y, a + r.uniform(-1.5, 1.5), r.uniform(.045, .075), r.uniform(.022, .036), mix(hexa("34501f"), hexa("6f8a34"), r.random()) * tone)
    # The game now uses the leaves from plant_textures.py.
    # c.save("Leaves")
    c = Card(1024, 32)
    r = c.rng
    stem = hexa("3f3022")
    def twig(x, y, a, long, level):
        for k in range(18):
            c.leaf(x + np.cos(a) * long * k / 18, y + np.sin(a) * long * k / 18, a, long / 14, .007 / level, stem, 1, 0)
        for k in range(int(150 * long) + 20):
            t = r.uniform(.05, 1)
            side = r.choice((-1, 1))
            c.leaf(x + np.cos(a) * long * t, y + np.sin(a) * long * t, a + side * r.uniform(.45, 1.0), r.uniform(.035, .06), .0050, mix(hexa("1b2f1c"), hexa("4a6a3b"), r.random()) * r.uniform(.7, 1.1), 1, .1)
    twig(.5, .02, np.pi / 2, .94, 1)
    for i in range(18):
        t = .06 + .80 * i / 17
        s = 1 if i % 2 else -1
        twig(.5, .02 + .94 * t, np.pi / 2 - s * r.uniform(.75, 1.05), (.46 * (1 - t) ** .8 + .06), 2)
    c.save("Pine")


def palms():
    c = Card(1024, 33)
    r = c.rng
    for k in range(40):
        c.leaf(.5, .01 + k * .0235, np.pi / 2, .04, .016 * (1 - k / 48), hexa("7d7a45"), 1, .1)
    for k in range(95):
        t = k / 95
        for s in (-1, 1):
            long = .46 * np.sin(np.pi * (.16 + .80 * t)) ** .7
            c.leaf(.5, .06 + .88 * t, np.pi / 2 - s * (1.15 - .75 * t + r.normal(0, .05)), long, .017, mix(hexa("3c5526"), hexa("7f8f45"), r.random()) * r.uniform(.75, 1.05), .8, .18)
    # c.save("Palm")  (see plant_textures.py)
    c = Card(512, 34)
    r = c.rng
    for k in range(170):
        x = r.uniform(.06, .94)
        c.leaf(x, -.01, np.pi / 2 + r.normal(0, .22), r.uniform(.35, .95), r.uniform(.012, .022), mix(hexa("3b4a22"), hexa("948a55"), r.random() ** 1.3) * r.uniform(.6, 1.05), .55, .12)
    c.save("GrassBlades")
    rng = np.random.default_rng(35)
    n = 512
    ridge = noise(rng, n, n, 1.0, 5, None, 5)
    plates = 1 - np.abs(ridge - .5) * 5
    tone = np.clip(.5 + 1.2 * (ridge - .5) + .3 * (noise(rng, n, n, .5, 30) - .5), 0, 1)
    save("Bark", mix(hexa("3a2c20"), hexa("85705a"), tone), .08 + 0 * tone)
    normal("Bark", ridge * 2 - .3 * np.clip(plates, 0, 1), 10)


JOBS = {"Road": road, "Asphalt": asphalt, "Rock": rock, "Grass": grass, "Dirt": dirt, "Sand": sand, "Forest": forest, "Snow": snow,
        "Concrete": concrete, "Metal": metal, "Water": water, "Sky": sky_noise, "Facades": facades, "Facades2": facades2, "Leaves": leaves, "Palms": palms}

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for name in sys.argv[1:] or JOBS:
        JOBS[name]()
