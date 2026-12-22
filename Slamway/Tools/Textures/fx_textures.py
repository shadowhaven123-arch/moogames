"""Particle textures for Slamway: smoke, dust and explosion flipbooks, exhaust flame, spark, glass, glow.

Everything is original and procedural. Smoke, dust and the explosion are small 3D density volumes that are
lit from above and ray-marched, one volume per frame, so shading and silhouette always agree.

    python fx_textures.py [output folder] [name ...]

Needs only numpy. Default output: TestOutput/agent-fx. Frames run left to right, top row first, which is
the order Unity's Texture Sheet Animation module plays them in.
Stretched sprites (flame, spark) lie along U with the end that leads the motion on the LEFT: the bead of a
spark, and the tip of a flame, because flame particles fly away from the nozzle.
"""
import os
import struct
import sys
import time
import zlib

import numpy as np

F = np.float32
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


# ---------------------------------------------------------------- helpers

def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def save_png(path, rgba):
    """rgba: float 0..1, already in display (sRGB) values."""
    data = (np.clip(rgba, 0, 1) * 255 + .5).astype(np.uint8)
    h, w, _ = data.shape
    # "Up" filter: compresses soft gradients far better than none.
    up = data.copy()
    up[1:] = data[1:] - data[:-1]
    raw = np.concatenate([np.full((h, 1), 2, np.uint8), up.reshape(h, -1)], axis=1).tobytes()

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= .0031308, x * 12.92, 1.055 * np.power(x, 1 / 2.4) - .055)


def cells(size, count, seed):
    """Tiling 3D inverted Worley noise: round blobs, 1 at each centre."""
    rng = np.random.default_rng(seed)
    points = rng.random((count, count, count, 3), dtype=F)
    axis = (np.arange(size, dtype=F) + .5) / size * count
    base = np.floor(axis).astype(int)
    best = np.full((size, size, size), 9, F)
    for i in (-1, 0, 1):
        for j in (-1, 0, 1):
            for k in (-1, 0, 1):
                p = points[np.ix_((base + i) % count, (base + j) % count, (base + k) % count)]
                dx = (base + i)[:, None, None] + p[..., 0] - axis[:, None, None]
                dy = (base + j)[None, :, None] + p[..., 1] - axis[None, :, None]
                dz = (base + k)[None, None, :] + p[..., 2] - axis[None, None, :]
                np.minimum(best, dx * dx + dy * dy + dz * dz, out=best)
    return 1 - np.clip(np.sqrt(best), 0, 1)


def billow_tile(seed, size=64):
    n = .56 * cells(size, 4, seed) + .29 * cells(size, 8, seed + 1) + .15 * cells(size, 16, seed + 2)
    n -= n.min()
    return (n / n.max()).astype(F)


def sample(tile, x, y, z):
    """Trilinear lookup into a tiling cube. Coordinates are in tiles."""
    s = tile.shape[0]
    out = []
    for c in (x, y, z):
        c = c * s
        i = np.floor(c)
        out.append((i.astype(np.int32) % s, (c - i).astype(F)))
    (xi, xf), (yi, yf), (zi, zf) = out
    flat = tile.ravel()
    xj, yj, zj = (xi + 1) % s, (yi + 1) % s, (zi + 1) % s

    def at(a, b, c):
        return flat[(a * s + b) * s + c]
    c00 = at(xi, yi, zi) * (1 - zf) + at(xi, yi, zj) * zf
    c01 = at(xi, yj, zi) * (1 - zf) + at(xi, yj, zj) * zf
    c10 = at(xj, yi, zi) * (1 - zf) + at(xj, yi, zj) * zf
    c11 = at(xj, yj, zi) * (1 - zf) + at(xj, yj, zj) * zf
    return (c00 * (1 - yf) + c01 * yf) * (1 - xf) + (c10 * (1 - yf) + c11 * yf) * xf


class Volume:
    """A unit box seen along z. Rows run downwards, so 'up' is towards row 0."""

    def __init__(self, size, depth, seed):
        self.tile = billow_tile(seed)
        a = (np.arange(size, dtype=F) + .5) / size * 2 - 1
        d = (np.arange(depth, dtype=F) + .5) / depth * 2 - 1
        self.y, self.x, self.z = np.meshgrid(-a, a, d * .9, indexing="ij")
        self.r = np.sqrt(self.x ** 2 + self.y ** 2 + self.z ** 2)
        self.dy, self.dz = 2 / size, 1.8 / depth
        # Forces every frame to nothing before its border, so neighbours never bleed in.
        flat = np.sqrt(self.x[..., 0] ** 2 + self.y[..., 0] ** 2)
        self.guard = 1 - smooth(.84, .965, flat)

    def density(self, radius, churn, rise, detail, edge, bite, squash=1.0, swirl=0.0, lobes=None, rough=1.05):
        """A clump of balls whose surface is pushed in and out by billows.
        churn changes the billows over time, rise scrolls them upwards, bite eats holes into it."""
        x, y, z = self.x, self.y / squash, self.z
        near = np.full(x.shape, 9, F)
        for cx, cy, cz, size in lobes if lobes is not None else [(0, 0, 0, 1)]:
            np.minimum(near, np.sqrt((x - cx) ** 2 + (y - cy) ** 2 + (z - cz) ** 2) / size, out=near)
        if swirl:  # turn the billows inside out around a ring, the way a puff rolls
            a = swirl * (self.r - .35)
            c, s = np.cos(a), np.sin(a)
            x, y = x * c - y * s, x * s + y * c
        k = detail * .30
        n = sample(self.tile, x * k + .13, y * k - rise, z * k + churn)
        n = .70 * n + .30 * sample(self.tile, x * k * 2.3 - churn * .7, y * k * 2.3 - rise * 1.6 + .4, z * k * 2.3)
        return np.clip(((radius - near) / radius + (n - .5) * rough - bite) / edge, 0, 1).astype(F), n

    def march(self, density, thick, shadow, ambient=.42):
        """Returns (light, alpha, transmittance per slice). Light comes from above and slightly in front."""
        above = (np.cumsum(density, axis=0) - density) * self.dy
        front = (np.cumsum(density, axis=2) - density) * self.dz
        sun = np.exp(-shadow * (.8 * above + .35 * front))
        sky = np.exp(-shadow * .45 * front)
        light = ambient * sky + (1 - ambient) * sun
        step = 1 - np.exp(-thick * density * self.dz)
        through = np.exp(-thick * front)
        weight = through * step
        alpha = weight.sum(axis=2)
        shade = (weight * light).sum(axis=2) / np.maximum(alpha, 1e-4)
        return shade, alpha, weight


def fill_colour(rgb, alpha):
    """Carries colour out past the edge, so filtering and mipmaps never pull in black."""
    a = alpha[..., None] + 1e-5
    total, weight = rgb * a, a
    for _ in range(6):
        for axis in (0, 1):
            for step in (3, -3):
                total = total + .5 * np.roll(total, step, axis)
                weight = weight + .5 * np.roll(weight, step, axis)
        top = weight.max()
        total, weight = total / top, weight / top
    spread = total / np.maximum(weight, 1e-12)
    keep = smooth(0, .08, alpha)[..., None]
    return rgb * keep + spread * (1 - keep)


def sheet(frames, columns):
    rows = [np.concatenate(frames[i:i + columns], axis=1) for i in range(0, len(frames), columns)]
    return np.concatenate(rows, axis=0)


def clump(seed, count, reach):
    """Offsets and sizes for the balls that make up one puff."""
    rng = np.random.default_rng(seed)
    angle = np.arange(count) * 2 * np.pi / count + rng.uniform(-.45, .45, count)
    out = rng.uniform(.65, 1, count) * reach
    ring = np.stack([np.cos(angle) * out, np.sin(angle) * out, rng.uniform(-.5, .5, count) * reach, rng.uniform(.62, .86, count)], 1)
    return np.vstack([ring, [[0, 0, 0, .9]]])


def spread(lobes, amount):
    return lobes * np.array([amount, amount, amount, 1])


def say(name, i, n, start):
    if (i + 1) % 8 == 0:
        print(f"  {name} {i + 1}/{n}  {time.time() - start:.0f}s", flush=True)


# ---------------------------------------------------------------- textures

def smoke(size=256, count=64, columns=8):
    """Tyre smoke: a tight curling puff that swells, rolls, then tears into wisps."""
    v, frames, start, lobes = Volume(size, 52, 11), [], time.time(), clump(5, 6, .40)
    for i in range(count):
        t = i / (count - 1)
        grow = 1 - (1 - t) ** 1.8
        dens, _ = v.density(.50 + .17 * grow, churn=.60 * t, rise=.30 * t, detail=1.75 - .35 * grow, edge=.42 + .30 * t,
                            bite=-.04 + .40 * t ** 1.4, swirl=.75 * t, lobes=spread(lobes, .72 + .42 * grow), rough=1.35 + .75 * t)
        shade, alpha, _ = v.march(dens, thick=5.0 * (1 - .60 * t), shadow=2.7 * (1 - .40 * t))
        # Deepest shade stays well above black: tyre smoke is bright and scatters a lot of light.
        grey = .44 + .56 * smooth(.15, .95, shade)
        alpha = alpha * v.guard * (1 - .45 * smooth(.70, 1, t))
        rgb = np.stack([grey * .985, grey * .992, grey], -1)
        frames.append(np.dstack([fill_colour(rgb, alpha), alpha]).astype(F))
        say("smoke", i, count, start)
    return sheet(frames, columns)


def dust(size=256, count=16, columns=4):
    """Road dust and grit: flatter, browner and more broken up than smoke."""
    v, frames, start, lobes = Volume(size, 48, 47), [], time.time(), clump(21, 7, .46)
    for i in range(count):
        t = i / (count - 1)
        dens, n = v.density(.46 + .20 * t ** .6, churn=.35 * t, rise=.12 * t, detail=2.2, edge=.62 + .3 * t,
                            bite=.04 + .30 * t, squash=.84, lobes=spread(lobes, .8 + .3 * t), rough=1.7 + .5 * t)
        shade, alpha, _ = v.march(dens, thick=3.4 * (1 - .65 * t), shadow=2.2)
        grey = .60 + .40 * smooth(.15, .9, shade)
        alpha = alpha * v.guard
        rgb = grey[..., None] * np.array([.80, .725, .62], F)
        frames.append(np.dstack([fill_colour(rgb, alpha), alpha]).astype(F))
        say("dust", i, count, start)
    return sheet(frames, columns)


def fire_colour(heat):
    """Heat 0..1 to linear colour: soot, deep red, orange, yellow, near white."""
    stops = np.array([0, .18, .36, .55, .76, 1], F)
    table = np.array([[.0, .0, .0], [.10, .010, .002], [.55, .075, .008], [.95, .27, .025], [1, .62, .14], [1, .93, .66]], F)
    return np.stack([np.interp(heat, stops, table[:, c]) for c in range(3)], -1).astype(F)


def explosion(size=256, count=64, columns=8):
    """Fuel fireball: flash, rolling fire, then dark smoke with embers glowing in the folds."""
    v, frames, start, lobes = Volume(size, 52, 83), [], time.time(), clump(9, 6, .42)
    for i in range(count):
        t = i / (count - 1)
        grow = 1 - (1 - t) ** 3.2
        radius = .26 + .37 * grow
        dens, n = v.density(radius, churn=.60 * t, rise=.38 * t, detail=2.5 - .8 * grow, edge=.16 + .42 * t ** 1.2,
                            bite=-.06 + .36 * t ** 1.5, swirl=.8 * t, lobes=spread(lobes, .35 + .75 * grow), rough=1.15 + .75 * t)
        shade, alpha, weight = v.march(dens, thick=11 * (1 - .74 * t ** .7), shadow=4.2 * (1 - .45 * t), ambient=.34)
        # Hot in the creases and the middle, cooling from the outside in and from the top down.
        core = 1 - v.r / (radius * 1.25)
        heat = 1.42 - 2.35 * t ** .62 + .85 * (.52 - n) + .45 * core - .16 * v.y
        glow = (weight[..., None] * fire_colour(np.clip(heat, 0, 1))).sum(axis=2) / np.maximum(alpha, 1e-4)[..., None]
        soot = (.018 + .115 * smooth(.1, .95, shade) * (.55 + .9 * t))[..., None] * np.array([1, .96, .93], F)
        alpha = alpha * v.guard * (1 - smooth(.62, 1, t) * .72)
        rgb = srgb(soot + glow)
        frames.append(np.dstack([fill_colour(rgb, alpha), alpha]).astype(F))
        say("explosion", i, count, start)
    return sheet(frames, columns)


def flame(w=256, h=128, columns=4, rows=4):
    """Boost flame, additive. Tip on the left, nozzle end on the right. Loops over its 16 frames."""
    tile = billow_tile(131)
    count, frames = columns * rows, []
    u = (np.arange(w, dtype=F) + .5) / w
    y = (np.arange(h, dtype=F) + .5) / h * 2 - 1
    for i in range(count):
        turn = i / count
        yy, uu = np.meshgrid(y, u, indexing="ij")
        spin = np.full_like(uu, .5)
        # Scrolls one whole tile per loop, so the last frame runs into the first.
        wide = sample(tile, uu * .8 - turn, yy * .3 + .2, spin) - .5
        fine = sample(tile, uu * 1.7 - turn * 2, yy * .62 + .6, spin * .4) - .5
        bend = yy + (wide * .55 + fine * .22) * smooth(.05, .9, uu)
        half = .46 * np.sqrt(np.clip(uu / .20, 0, 1)) * (1 - .82 * smooth(.16, .97, uu))
        across = np.abs(bend) / np.maximum(half, .02)
        body = np.exp(-(across ** 2) * 1.5) * (1 - smooth(.55, .97, uu + wide * .35 + fine * .25))
        core = np.exp(-(across * 2.1) ** 2) * (1 - smooth(.18, .72, uu + fine * .3))
        # Shock diamonds, as in any over-pressured exhaust.
        core *= 1 + .45 * np.cos((uu - .10) * 2 * np.pi / .135) * np.exp(-uu * 3.2)
        ends = smooth(0, .16, uu) * (1 - smooth(.93, .995, uu)) * (1 - smooth(.80, .97, np.abs(yy)))
        body, core = body * ends, np.clip(core * ends, 0, 1.4)
        # White, so the particle's own colour-over-lifetime still picks blue or orange.
        level = np.clip(.40 * body + .52 * core, 0, 1)
        tint = np.clip(core * 1.1, 0, 1)[..., None]
        rgb = (1 - tint) * np.array([.78, .86, 1], F) + tint
        frames.append(np.dstack([rgb, level]).astype(F)[:, ::-1])
    return sheet(frames, columns)


def spark(w=256, h=64):
    """A white-hot bead on the left with a tail thinning to the right."""
    u = (np.arange(w, dtype=F) + .5) / w
    y = (np.arange(h, dtype=F) + .5) / h * 2 - 1
    yy, uu = np.meshgrid(y, u, indexing="ij")
    head = .15
    width = np.where(uu < head, .34 * np.sqrt(np.clip(1 - ((head - uu) / .115) ** 2, 0, 1)), .34 * (1 - (uu - head) / (1 - head)) ** 1.15)
    along = np.where(uu < head, 1, np.exp(-(uu - head) * 1.9)) * (1 - smooth(.72, .98, uu))
    q = np.abs(yy) / np.maximum(width, .012)
    core = np.exp(-(q * 1.35) ** 2) * along * (width > 0)
    halo = np.exp(-(yy / .42) ** 2) * np.exp(-((uu - head - .10) / np.where(uu < head + .1, .10, .34)) ** 2) * .26
    level = np.clip(core + halo, 0, 1) * smooth(.03, .10, uu) * (1 - smooth(.7, .95, np.abs(yy)))
    tint = smooth(.25, .85, level)[..., None]
    rgb = (1 - tint) * np.array([1, .72, .42], F) + tint * np.array([1, .98, .92], F)
    return np.dstack([rgb, level]).astype(F)


def glass(size=128, columns=2, rows=2):
    """Four chips of tempered glass: pale body, bright cut edges, one glint each."""
    rng, frames, big = np.random.default_rng(7), [], size * 4
    a = (np.arange(big, dtype=F) + .5) / big * 2 - 1
    yy, xx = np.meshgrid(-a, a, indexing="ij")
    for i in range(columns * rows):
        corners = [4, 5, 3, 6][i]
        angles = (np.arange(corners) + rng.uniform(-.27, .27, corners)) * 2 * np.pi / corners + rng.uniform(0, 6)
        reach = rng.uniform(.60, .88, corners)
        px, py = np.cos(angles) * reach, np.sin(angles) * reach * rng.uniform(.68, .95)
        inside, facet = np.full_like(xx, 9), np.zeros_like(xx)
        for k in range(corners):
            m = (k + 1) % corners
            ex, ey = px[m] - px[k], py[m] - py[k]
            length = np.hypot(ex, ey)
            away = (ex * (yy - py[k]) - ey * (xx - px[k])) / length
            nearer = away < inside
            facet = np.where(nearer, .5 + .5 * np.cos(np.arctan2(ey, ex) - 2.2), facet)
            inside = np.minimum(inside, away)
        mask = smooth(-.006, .012, inside)
        bevel = (1 - smooth(.05, .085, inside)) * mask
        line = np.exp(-((inside - .068) / .012) ** 2) * mask
        tilt = rng.uniform(0, 3.1)
        sweep = np.cos(tilt) * xx + np.sin(tilt) * yy
        glint = np.exp(-((sweep - .08) / .07) ** 2) + .5 * np.exp(-((sweep + .16) / .03) ** 2)
        face = .50 + .16 * sweep
        value = face * (1 - bevel) + bevel * (.45 + .55 * facet) + .25 * line + .42 * glint * (1 - bevel)
        alpha = mask * np.clip(.40 + .45 * bevel * (.4 + .6 * facet) + .25 * line + .50 * glint, 0, 1)
        rgb = np.clip(value, 0, 1)[..., None] * np.array([.86, .985, .955], F) + .12 * glint[..., None]
        out = np.dstack([rgb * alpha[..., None], alpha])
        out = out.reshape(size, 4, size, 4, 4).mean(axis=(1, 3))
        alpha = out[..., 3]
        rgb = np.where(alpha[..., None] > .004, out[..., :3] / np.maximum(alpha, .004)[..., None], np.array([.7, .82, .8], F))
        frames.append(np.dstack([np.clip(rgb, 0, 1), alpha]).astype(F))
    return sheet(frames, columns)


def glow(size=256):
    """Lamp and flash glow: tight centre, long faint skirt, exactly zero at the rim."""
    a = (np.arange(size, dtype=F) + .5) / size * 2 - 1
    r = np.sqrt(a[None] ** 2 + a[:, None] ** 2)
    level = .62 * np.exp(-(r / .17) ** 2) + .38 * (1 / (1 + (r / .20) ** 2) - 1 / 26) / (1 - 1 / 26)
    level = np.clip(level, 0, 1) * (1 - smooth(.55, .99, r))
    # Half a grey level of noise hides banding in the skirt.
    level += np.random.default_rng(3).uniform(-.5, .5, level.shape) / 255 * (level > .004)
    return np.dstack([np.ones((size, size, 3), F), level]).astype(F)


TEXTURES = {
    "FxTyreSmoke": smoke, "FxExplosion": explosion, "FxDust": dust, "FxBoostFlame": flame,
    "FxSpark": spark, "FxGlassShard": glass, "FxGlow": glow,
}

if __name__ == "__main__":
    args = sys.argv[1:]
    folder = args.pop(0) if args and args[0] not in TEXTURES else os.path.join(ROOT, "TestOutput", "agent-fx")
    os.makedirs(folder, exist_ok=True)
    for name in args or TEXTURES:
        image = TEXTURES[name]()
        save_png(os.path.join(folder, name + ".png"), image)
        print(name, image.shape[1], "x", image.shape[0], "max alpha %.2f" % image[..., 3].max(), flush=True)
        del image
