"""Brick, stone and one trim sheet for the city's landmarks: colour, bumps, metal/AO/shine and night light.
python Tools/Textures/landmark_textures.py . Needs numpy. The layout of the trim sheet is shared with make_landmarks.py."""
import os
import struct
import sys
import zlib

import numpy as np

# ---------------------------------------------------------------- settings
OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Art", "Textures", "Surfaces"))
SIZE = 2048
# Strips repeat along the sheet: first row, rows, metres along, metres up.
STRIPS = {"tower": (0, 512, 32, 8), "steel": (512, 128, 8, .5), "rust": (640, 512, 16, 4), "copper": (1152, 256, 16, 2), "concrete": (1408, 256, 16, 2)}
# Panels are used once each, on the bottom rows: first column, first row, columns, rows.
PANELS = {"clock": (0, 1664, 384, 384), "pane": (384, 1664, 192, 384), "louvre": (576, 1664, 128, 384), "lantern": (704, 1664, 192, 384), "bronze": (896, 1664, 128, 384),
          "red": (1024, 1664, 64, 384), "warm": (1088, 1664, 64, 384), "roof": (1152, 1664, 128, 384), "dark": (1280, 1664, 128, 384), "soot": (1408, 1664, 128, 384), "window": (1536, 1664, 256, 384), "door": (1792, 1664, 256, 384)}
# ----------------------------------------------------------------
F = np.float32


def png(name, data):
    h, w, n = data.shape
    raw = np.clip(data * 255 + .5, 0, 255).astype(np.uint8)
    rows = b"".join(b"\0" + raw[y].tobytes() for y in range(h))
    chunk = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))
    with open(os.path.join(OUT, name + ".png"), "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {1: 0, 3: 2, 4: 6}[n], 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows, 6)) + chunk(b"IEND", b""))
    print("saved", name, w, h)


def noise(seed, h, w, power=1.7, low=.3, sx=1.0, sy=1.0):
    """Tiling noise, 0 to 1 round .5. A bigger sx or sy squeezes it that way, so sx=6 gives streaks up and down."""
    r = np.random.default_rng(seed)
    fy, fx = np.fft.fftfreq(h)[:, None] * h, np.fft.rfftfreq(w)[None] * h       # the same scale both ways, even on a long strip
    f = np.hypot(fy * sy, fx / sx)
    a = np.where(f < low, 0, 1 / np.maximum(f, .7) ** power)
    v = np.fft.irfft2(a * np.exp(2j * np.pi * r.random(a.shape)), (h, w)).astype(F)
    return np.clip(.5 + v / (v.std() * 5), 0, 1)


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def hexa(s):
    return np.array([int(s[i:i + 2], 16) / 255 for i in (0, 2, 4)], F)


def mix(a, b, t):
    return a + (b - a) * (t[..., None] if np.ndim(t) == 2 else t)


def blur(a, r):
    for axis in (0, 1):
        a = sum(np.roll(a, k, axis) * (1 - abs(k) / (r + 1)) for k in range(-r, r + 1)) / (r + 1)
    return a


def bumps(name, height, strength):
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * strength
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * strength
    n = np.stack([-dx, dy, np.ones_like(dx)], -1)
    png(name + "_N", n / np.linalg.norm(n, axis=-1, keepdims=True) * .5 + .5)


def finish(name, colour, height, metal, shine, strength, light=None):
    ao = np.clip(1 - np.maximum(blur(height, 9) - height, 0) * 2.2 - np.maximum(blur(height, 3) - height, 0) * 1.2, .25, 1)
    png(name, np.clip(colour * (ao ** .7)[..., None], 0, 1))
    bumps(name, height, strength)
    png(name + "_M", np.stack([metal, ao, np.zeros_like(ao), np.clip(shine, 0, 1)], -1).astype(F))
    if light is not None:
        png(name + "_E", np.clip(light, 0, 1))


def brick(n=1024, metres=8.0):
    """English bond laid in soft old brick: 8 m across, with soot, patched courses and white salt."""
    rows, cols = 104, 36
    y, x = np.mgrid[0:n, 0:n].astype(F) / n
    row = np.floor(y * rows).astype(int)
    header = row % 2 == 1
    across = np.where(header, x * cols * 2 + .5, x * cols)
    col = np.floor(across).astype(int) % np.where(header, cols * 2, cols)
    u, v = across % 1, y * rows % 1
    wide = np.where(header, metres / cols / 2, metres / cols)
    edge = np.minimum(np.minimum(u, 1 - u) * wide, np.minimum(v, 1 - v) * metres / rows)
    body = step(.002, .009, edge + (noise(1, n, n, 1.1) - .5) * .006)
    r = np.random.default_rng(4)
    pick = r.random((rows, cols * 2)).astype(F)[row, col]
    tone = r.random((rows, cols * 2)).astype(F)[row, col]
    c = mix(hexa("5d3a2e"), hexa("764a39"), pick)
    c = mix(c, hexa("4a2a24") * np.ones_like(c), (tone > .86) * .8)
    c = mix(c, hexa("876149") * np.ones_like(c), (tone < .07) * .6)
    c = mix(hexa("7d756a") * np.ones_like(c), c, body)
    c *= (.82 + .36 * noise(2, n, n, 1.0))[..., None]
    soot = step(.45, .78, noise(3, n, n, 1.7, sx=3.5))
    c = mix(c, hexa("26211f") * np.ones_like(c), soot * .42)
    salt = step(.66, .85, noise(5, n, n, 1.5, sx=2))
    c = mix(c, hexa("a79c8e") * np.ones_like(c), salt * .20)
    finish("LandmarkBrick", c, body * .7 + noise(6, n, n, 1.0) * .3 + tone * .12 * body, np.zeros((n, n), F), .16 + .12 * body - .08 * soot, 2.2)


def stone(n=1024, metres=8.0):
    """Limestone blocks .67 m high with drafted edges, water stains under the joints and black crust."""
    rows, cols = 12, 6
    y, x = np.mgrid[0:n, 0:n].astype(F) / n
    row = np.floor(y * rows).astype(int)
    across = x * cols + (row % 2) * .5
    col = np.floor(across).astype(int) % cols
    u, v = across % 1, y * rows % 1
    edge = np.minimum(np.minimum(u, 1 - u) * metres / cols, np.minimum(v, 1 - v) * metres / rows)
    body = step(.002, .012, edge + (noise(11, n, n, 1.2) - .5) * .006)
    tone = np.random.default_rng(12).random((rows, cols)).astype(F)[row, col]
    c = mix(hexa("a2988a"), hexa("b8ae9c"), tone) * (.84 + .32 * noise(13, n, n, 1.2))[..., None]
    c = mix(hexa("7a7266") * np.ones_like(c), c, body)
    run = step(.42, .8, noise(14, n, n, 1.5, sx=7)) * (.45 + .55 * np.exp(-v * 2.2))
    c = mix(c, hexa("4b463f") * np.ones_like(c), run * .55)
    crust = step(.62, .82, noise(15, n, n, 1.8))
    c = mix(c, hexa("2f2c29") * np.ones_like(c), crust * .5)
    finish("LandmarkStone", c, body * .45 + noise(16, n, n, 1.1) * .2, np.zeros((n, n), F), .2 + .1 * body - .08 * crust, 2.6)


def grime(n=512):
    """Laid over the brick and stone at 48 m to a repeat: soot, streaks and paler washed patches. Grey .5 leaves things alone."""
    big, streak = noise(21, n, n, 1.9), noise(22, n, n, 1.4, sx=9)
    g = .5 + (big - .5) * .42 + (streak - .5) * .30
    c = np.stack([g * 1.01, g, g * .97], -1)
    png("LandmarkGrime_M", np.clip(c, .2, .72))


def trim():
    n = SIZE
    c, height = np.zeros((n, n, 3), F), np.full((n, n), .5, F)
    metal, shine, light = np.zeros((n, n), F), np.full((n, n), .3, F), np.zeros((n, n, 3), F)
    r = np.random.default_rng(31)

    def put(area, colour, h=None, m=0., s=.3, e=None):
        y0, rows, x0, cols = area
        at = np.s_[y0:y0 + rows, x0:x0 + cols]
        c[at] = colour
        if h is not None:
            height[at] = h
        metal[at], shine[at] = m, s
        if e is not None:
            light[at] = e

    def strip(name):
        y0, rows, along, up = STRIPS[name]
        y, x = np.mgrid[0:rows, 0:n].astype(F)
        return (y0, rows, 0, n), rows, x / n * along, (rows - y - .5) / rows * up      # metres, up from the bottom

    def panel(name):
        x0, y0, cols, rows = PANELS[name]
        y, x = np.mgrid[0:rows, 0:cols].astype(F)
        return (y0, rows, x0, cols), rows, cols, (x + .5) / cols, (rows - y - .5) / rows

    # Office floors, two high and sixteen bays long. Dark bronze glass between stone mullions.
    area, h, x, y = strip("tower")
    bay, floor = np.floor(x / 2).astype(int) % 16, np.floor(y / 4).astype(int)
    u, v = x % 2, y % 4
    grain, stain = noise(32, h, n, 1.2), noise(33, h, n, 1.5, sx=14)
    pier = 1 - step(.20, .23, np.minimum(u, 2 - u))
    glass = (1 - pier) * step(1.18, 1.21, v) * (1 - step(3.72, 3.75, v))
    bar = np.maximum(1 - step(.025, .045, abs(u - 1)), 1 - step(.025, .045, abs(v - 1.95))) * glass
    k = r.random((2, 16, 4)).astype(F)[floor, bay]
    sky = hexa("1a2226") + (y % 4 / 4)[..., None] * np.array([.035, .05, .055], F) + (k[..., 0:1] - .5) * .05
    blind = step(3.72 - 2.4 * k[..., 1] ** 2.2 - .02, 3.72 - 2.4 * k[..., 1] ** 2.2 + .02, v) * (k[..., 2] > .42)
    sky = mix(sky, hexa("7d7768") * (.55 + .35 * k[..., 3:4]) * (.9 + .1 * np.sign(np.sin(y * 120)))[..., None], blind * .8)
    wall = mix(hexa("8f8779"), hexa("aba18f"), grain)
    wall = mix(wall, hexa("3f3a34") * np.ones_like(wall), step(.4, .8, stain) * .62)
    spandrel = mix(hexa("3a332b"), hexa("55493a"), grain) * (.8 + .3 * stain)[..., None]
    face = mix(spandrel, wall, pier)
    face = mix(face, sky, glass)
    face = mix(face, hexa("2c2823") * np.ones_like(face), bar)
    lit = np.where(k[..., 0] > .57, .35 + .65 * k[..., 3], 0) * (1 - .75 * blind) * glass * (1 - bar)
    warm = mix(hexa("ffce8a"), hexa("dfeaff"), (k[..., 1] > .72).astype(F))
    room = (.45 + .55 * step(1.2, 3.7, v))
    ribs = .06 * (np.sin(u * 28) > 0) * (1 - pier) * (1 - glass)
    put(area, face, .25 + .55 * pier + .2 * (1 - glass) * (1 - pier) + .08 * bar + ribs, (1 - pier) * (1 - glass) * .6, .25 + glass * .62 * (1 - .5 * blind) + (1 - pier) * (1 - glass) * .2, warm * (lit * room)[..., None])

    # Painted girder: a plate with flanges and rivets, rust coming through.
    area, h, x, y = strip("steel")
    near = np.minimum(y, .5 - y)
    rivet = np.maximum(0, 1 - np.hypot((x + .0625) % .125 - .0625, near - .06) / .021) ** .5
    flange = 1 - step(.105, .115, near)
    rust = step(.50, .72, noise(34, h, n, 1.35) + .10 * flange + .12 * rivet)
    paint = mix(hexa("3c4643"), hexa("525c57"), noise(35, h, n, 1.0))
    colour = mix(paint, mix(hexa("3d2417"), hexa("63402a"), noise(36, h, n, .9)), rust)
    put(area, colour * (.88 + .12 * flange)[..., None], .4 + .22 * flange + .3 * rivet - .1 * rust + .05 * noise(37, h, n, .8), .35 * (1 - rust), .42 - .26 * rust)

    # The gasholder's bell: lapped sheets 2 m by 1.33 m, scabby red lead and long rust runs.
    area, h, x, y = strip("rust")
    row = np.floor(y / 4 * 3).astype(int)
    u, v = (x + row % 2) % 2, y % (4 / 3)
    seam = np.minimum(np.minimum(u, 2 - u), np.minimum(v, 4 / 3 - v))
    ru = np.minimum(np.hypot((x + .04) % .08 - .04, np.minimum(v, 4 / 3 - v) - .045), np.hypot((y + .04) % .08 - .04, np.minimum(u, 2 - u) - .045))
    rivet = np.maximum(0, 1 - ru / .016) ** .5
    tone = r.random((3, 16)).astype(F)[row, np.floor((x + row % 2) / 2).astype(int) % 16]
    run, spot = noise(38, h, n, 1.45, sx=12), noise(39, h, n, 1.3)
    colour = mix(hexa("45291e"), hexa("68402d"), noise(40, h, n, 1.0)) * (.8 + .35 * tone)[..., None]
    old = step(.50, .62, spot + (tone - .5) * .3)
    colour = mix(colour, mix(hexa("5d6460"), hexa("757a72"), tone), old * .72)
    colour = mix(colour, hexa("2b1a14") * np.ones_like(colour), step(.52, .85, run) * .75)
    colour = mix(colour, hexa("85522f") * np.ones_like(colour), step(.66, .9, 1 - run) * .3)
    put(area, colour, .45 + .1 * (1 - step(.08, .09, seam)) + .25 * rivet + .1 * noise(41, h, n, .9) + .06 * tone, .18 * old, .16 + .2 * old)

    # Copper roofing gone green, a standing seam every metre.
    area, h, x, y = strip("copper")
    u = x % 1
    seam = 1 - step(.03, .05, np.minimum(u, 1 - u))
    fold = 1 - step(.012, .03, np.minimum(y, 2 - y))
    tone = r.random(16).astype(F)[np.floor(x).astype(int) % 16]
    run = noise(42, h, n, 1.4, sx=10)
    colour = mix(hexa("587067"), hexa("82978b"), noise(43, h, n, 1.2)) * (.84 + .22 * tone)[..., None]
    colour = mix(colour, hexa("2e2a22") * np.ones_like(colour), step(.46, .82, run) * .78)
    colour = mix(colour, hexa("6b4a31") * np.ones_like(colour), step(.66, .86, noise(44, h, n, 1.5)) * .55)
    put(area, colour * (1 - .35 * fold)[..., None], .4 + .4 * seam - .15 * fold + .06 * noise(45, h, n, 1.0), .25, .32 - .1 * run)

    # Board-marked concrete, for the pylon. Runs lengthways.
    area, h, x, y = strip("concrete")
    board = np.floor(y / .25).astype(int)
    tone = r.random(8).astype(F)[board % 8]
    joint = np.maximum(1 - step(.006, .02, np.minimum(y % .25, .25 - y % .25)) * 1., 1 - step(.01, .03, np.minimum(x % 4, 4 - x % 4)))
    colour = mix(hexa("817c73"), hexa("9e988c"), noise(46, h, n, 1.1)) * (.92 + .13 * tone)[..., None]
    colour = mix(colour, hexa("3d3a35") * np.ones_like(colour), step(.45, .82, noise(47, h, n, 1.5, sx=.18)) * .62)
    put(area, colour * (1 - .3 * joint)[..., None], .6 - .25 * joint + .05 * tone + .12 * noise(48, h, n, .9), 0, .22)

    # A cream clock face with iron numerals, lit from behind.
    area, h, w, x, y = panel("clock")
    dx, dy = (x - .5) * 2, (y - .5) * 2
    d, a = np.hypot(dx, dy), np.arctan2(dx, dy)
    dirt = noise(50, h, w, 1.6)
    hour, minute = a / (2 * np.pi) * 12, a / (2 * np.pi) * 60
    ink = (1 - step(.13, .17, abs(hour - np.round(hour)) * d * 1.2)) * step(.64, .66, d) * (1 - step(.86, .88, d)) * (.0 + (np.abs(np.sin(hour * np.pi * 6)) < .8))
    ink = np.maximum(ink, (1 - step(.13, .2, abs(minute - np.round(minute)))) * step(.90, .91, d) * (1 - step(.945, .955, d)))
    for turn, long, thick in ((2 * np.pi * (10 / 12 + 9 / 720), .50, .045), (2 * np.pi * 9 / 60, .80, .028)):
        along, off = dx * np.sin(turn) + dy * np.cos(turn), abs(dx * np.cos(turn) - dy * np.sin(turn))
        ink = np.maximum(ink, (1 - step(thick * .8, thick, off + np.maximum(along - long * .7, 0) * thick / long * 2.4)) * (along > -.14) * (along < long))
    ink = np.maximum(ink, 1 - step(.055, .065, d))
    ring = step(.955, .965, d)
    colour = mix(hexa("c9bf9f"), hexa("8d8267"), step(.35, .8, dirt))
    colour = mix(colour, hexa("14130f") * np.ones_like(colour), np.maximum(ink, ring))
    glow = hexa("ffe0a0") * ((1 - ink) * (1 - ring) * (.72 + .28 * (1 - d)) * (1 - .35 * dirt))[..., None]
    put(area, colour, .4 + .3 * np.maximum(ink, ring), 0, .4, glow)

    # Tall works window: iron bars, 6 panes by 12, some broken, some patched.
    area, h, w, x, y = panel("pane")
    px, py = x * 6 % 1, y * 12 % 1
    k = r.random((12, 6, 3)).astype(F)[np.floor(y * 12).astype(int), np.floor(x * 6).astype(int)]
    bar = 1 - step(.07, .10, np.minimum(np.minimum(px, 1 - px), np.minimum(py, 1 - py)))
    bar = np.maximum(bar, 1 - step(.012, .017, np.minimum(abs(x - .5), np.minimum(x, 1 - x))))
    dirty = noise(51, h, w, 1.4)
    colour = mix(hexa("2a3230"), hexa("59615a"), np.clip(dirty * .7 + (k[..., 0] - .5) * .5, 0, 1))
    colour = np.where((k[..., 1] > .93)[..., None], hexa("0c0d0d"), colour)
    colour = np.where((k[..., 1] < .05)[..., None], hexa("6b604f"), colour)
    colour = mix(colour, mix(hexa("2a201a"), hexa("4b2c1c"), dirty), bar)
    on = (1 - bar) * np.where((k[..., 1] > .93) | (k[..., 1] < .05), 0, .30 + .45 * k[..., 2]) * (.6 + .4 * (1 - dirty))
    put(area, colour, .3 + .5 * bar + .1 * (k[..., 0] > .5), .2 * bar, .62 * (1 - bar) * (1 - .5 * dirty) + .2 * bar, hexa("ffb765") * on[..., None])

    area, h, w, x, y = panel("louvre")
    v = y * 24 % 1
    colour = mix(hexa("2b2a26"), hexa("55514a"), v) * (.75 + .5 * noise(52, h, w, 1.3, sx=5))[..., None]
    put(area, colour, .2 + .6 * v, .2, .25)

    # Lantern glass: bright panels between thin bronze ribs.
    area, h, w, x, y = panel("lantern")
    px, py = x * 4 % 1, y * 8 % 1
    bar = 1 - step(.05, .08, np.minimum(np.minimum(px, 1 - px), np.minimum(py, 1 - py) * 1.0))
    colour = mix(mix(hexa("8a8c80"), hexa("b3ae98"), noise(53, h, w, 1.4)), hexa("2b241b") * np.ones((h, w, 3), F), bar)
    put(area, colour, .4 + .4 * bar, .4 * bar, .55, hexa("ffd79a") * ((1 - bar) * (.8 + .2 * noise(54, h, w, 1.2)))[..., None])

    area, h, w, x, y = panel("bronze")
    g, run = noise(55, h, w, 1.2), noise(56, h, w, 1.4, sx=7)
    colour = mix(hexa("5d4a30"), hexa("80683f"), g)
    colour = mix(colour, hexa("2a2a24") * np.ones_like(colour), step(.4, .8, run) * .7)
    colour = mix(colour, hexa("55705f") * np.ones_like(colour), step(.6, .85, noise(57, h, w, 1.5, sx=4)) * .5)
    put(area, colour, .5 + .06 * g, .75, .5 - .25 * run)
    for name, shade, power in (("red", "ff1a0c", 1.), ("warm", "ffc987", 1.)):
        area, h, w, x, y = panel(name)
        put(area, hexa(shade) * .5, .5, 0, .6, hexa(shade) * power)

    area, h, w, x, y = panel("roof")
    lap = 1 - step(.01, .02, np.minimum(x * 4 % 1, 1 - x * 4 % 1))
    g = noise(58, h, w, 1.4)
    colour = mix(hexa("2f2d2b"), hexa("55524c"), g)
    colour = mix(colour, hexa("6e6250") * np.ones_like(colour), step(.62, .85, noise(59, h, w, 1.7)) * .5)
    put(area, colour * (1 - .25 * lap)[..., None], .5 + .1 * lap + .1 * g, 0, .15 + .15 * step(.6, .8, g))
    area, h, w, x, y = panel("soot")
    put(area, mix(hexa("131211"), hexa("2b2724"), noise(60, h, w, 1.4)), .5, 0, .18)

    # A sash window in a stone frame with a keystone, for the older buildings.
    area, h, w, x, y = panel("window")
    g, run = noise(61, h, w, 1.2), noise(62, h, w, 1.4, sx=6)
    pane = step(.17, .175, x) * (1 - step(.825, .83, x)) * step(.12, .125, y) * (1 - step(.86, .865, y))
    bar = np.maximum(1 - step(.010, .016, abs(x - .5)), 1 - step(.008, .014, np.minimum(abs(y - .49), np.minimum(abs(y - .3), abs(y - .68))))) * pane
    colour = mix(hexa("8f8779"), hexa("aba18f"), g)
    frame = step(.08, .09, x) * (1 - step(.91, .92, x)) * step(.05, .06, y) * (1 - step(.93, .94, y))
    colour = mix(colour, hexa("3f3a34") * np.ones_like(colour), step(.4, .8, run) * (.35 + .5 * (y < .12)))
    colour = mix(colour, hexa("1b2225") + (y * .07)[..., None], pane)
    colour = mix(colour, hexa("3b352c") * np.ones_like(colour), bar)
    put(area, colour, .35 + .25 * frame - .3 * pane + .15 * bar, 0, .25 + .55 * pane * (1 - bar), hexa("ffc27a") * (pane * (1 - bar) * (.22 + .3 * y))[..., None])
    frame_, height_, shine_ = c[1664:, 1536:1792:2].copy(), height[1664:, 1536:1792:2].copy(), shine[1664:, 1536:1792:2].copy()
    put((1664, 384, 1280, 128), frame_, height_, 0, shine_)          # the same window with nobody in

    # Grand double door, or a works door with rust.
    area, h, w, x, y = panel("door")
    g = noise(63, h, w, 1.2)
    leaf = x * 2 % 1
    inset = step(.14, .16, leaf) * (1 - step(.84, .86, leaf)) * step(.12, .16, y * 4 % 1) * (1 - step(.84, .88, y * 4 % 1))
    colour = mix(hexa("23302c"), hexa("35443d"), g) * (1 - .22 * inset)[..., None]
    colour = mix(colour, hexa("5a3822") * np.ones_like(colour), step(.6, .8, noise(64, h, w, 1.5) + (1 - y) * .12) * .7)
    gap = 1 - step(.006, .012, np.minimum(abs(x - .5), np.minimum(x, 1 - x)))
    put(area, colour * (1 - .8 * gap)[..., None], .5 - .15 * inset - .3 * gap, .2, .35)
    finish("LandmarkTrim", c, height, metal, shine, 2.0, light)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for job in (sys.argv[1:] or ["brick", "stone", "grime", "trim"]):
        globals()[job]()
