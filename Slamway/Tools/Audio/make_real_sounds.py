"""Cuts the game's impact layers, engines and whooshes out of the recordings in Tools/Audio/recordings. Nothing is synthesized.

    blender -b --factory-startup -P Tools/Audio/decode_recordings.py -- <decoded folder>
    python Tools/Audio/make_real_sounds.py <decoded folder> [output folder]      default: Assets/Audio

It never writes Takedown.wav or TakenDown.wav.
"""
import os
import sys
import wave

import numpy as np

RATE = 48000
SRC = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Audio")
KEEP = {"Takedown", "TakenDown"}
rng = np.random.default_rng(5)
loaded = {}


def rec(name):
    if name not in loaded: loaded[name] = np.load(os.path.join(SRC, name + ".npy")).mean(0).astype(np.float64)
    return loaded[name]


def cut(name, start, seconds, fade_in=.002, fade_out=.06):
    x = rec(name)[int(start * RATE):int((start + seconds) * RATE)].copy()
    a, b = int(fade_in * RATE), int(fade_out * RATE)
    x[:a] *= np.linspace(0, 1, a)
    x[-b:] *= np.linspace(1, 0, b) ** 2
    return x


def eq(x, *bands, low=0, high=0, loop=False):
    """bands: (centre Hz, octaves, dB). low / high: gentle cuts below / above, Hz."""
    pad = 0 if loop else 4096
    y = np.concatenate([np.zeros(pad), x, np.zeros(pad)]) if pad else x
    f = np.maximum(np.fft.rfftfreq(len(y), 1 / RATE), 1)
    db = np.zeros(len(f))
    for centre, octaves, gain in bands: db += gain * np.exp(-.5 * (np.log2(f / centre) / octaves) ** 2)
    g = 10 ** (db / 20)
    if low: g /= np.sqrt(1 + (low / f) ** 6)
    if high: g /= np.sqrt(1 + (f / high) ** 4)
    y = np.fft.irfft(np.fft.rfft(y) * g, len(y))
    return y[pad:pad + len(x)] if pad else y


def slower(x, factor):
    """Plays slower and deeper."""
    n = int(len(x) * factor)
    return np.interp(np.arange(n) / factor, np.arange(len(x)), x)


def calm(x, amount=.6, N=2048):
    """Pulls down notes that ring on, so metal thuds instead of singing."""
    hop, w = N // 4, np.hanning(N)
    y = np.concatenate([np.zeros(N), x, np.zeros(N)]); out = np.zeros(len(y)); norm = np.zeros(len(y))
    for i in range(0, len(y) - N, hop):
        F = np.fft.rfft(y[i:i + N] * w); m = np.abs(F) + 1e-9
        k = 41; around = np.exp(np.convolve(np.pad(np.log(m), k // 2, "edge"), np.ones(k) / k, "valid"))
        over = np.maximum(m / (around * 1.8), 1)
        out[i:i + N] += np.fft.irfft(F / over ** amount, N) * w; norm[i:i + N] += w * w
    return (out / np.maximum(norm, 1e-3))[N:N + len(x)]


def add(*parts):
    """(sound, gain, delay seconds)"""
    n = max(int(d * RATE) + len(x) for x, g, d in parts); y = np.zeros(n)
    for x, g, d in parts: a = int(d * RATE); y[a:a + len(x)] += x / np.abs(x).max() * g
    return y


def dirty(x, drive):
    x = x / np.abs(x).max()
    return np.tanh(x * drive) / np.tanh(drive)


def loud(x, window=.05):
    n = min(len(x), int(window * RATE))
    return 10 * np.log10(np.convolve(x * x, np.ones(n) / n, "valid").max() + 1e-12)


def save(name, x, level, window=.05):
    assert name not in KEEP
    x = x - x.mean()
    x = x * 10 ** ((level - loud(x, window)) / 20)
    top = 10 ** (-1.5 / 20); knee = top * .7; m = np.abs(x)
    x = np.where(m > knee, np.sign(x) * (knee + (top - knee) * np.tanh((m - knee) / (top - knee))), x)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.setnchannels(1); f.setsampwidth(2); f.setframerate(RATE); f.writeframes(np.round(x * 32767).astype("<i2").tobytes())
    F = np.abs(np.fft.rfft(x)) ** 2; q = np.fft.rfftfreq(len(x), 1 / RATE)
    print(f"{name:14s} {len(x) / RATE:5.2f}s  centre {int((F * q).sum() / F.sum()):5d} Hz  below 150: {100 * F[q < 150].sum() / F.sum():3.0f}%  above 5k: {100 * F[q > 5000].sum() / F.sum():3.0f}%")


# ------------------------------------------------ impacts
def impacts():
    # Crack: the first moment only. Broad, never ringing.
    cracks = [("675257", 11.02), ("321482", .175), ("569555", 6.095), ("569555", 11.055), ("406559", .0), ("798843", 23.36)]
    x406 = rec("406559"); cracks[4] = ("406559", max(0, np.argmax(np.abs(x406)) / RATE - .004))
    body = cut("675257", 11.02, .22, fade_out=.15)
    for i, (n, t) in enumerate(cracks):
        x = calm(cut(n, t, .24, .001, .16), .8)
        save(f"Crack{i + 1}", dirty(eq(add((x, 1, 0), (body, .55 if i else 0, 0)), (2300, .9, 5), (7000, .7, -5), low=120, high=8500), 2.2), -9, .02)
    # Thump: a real car body, struck, and played deeper.
    for i, t in enumerate((7.905, 13.80, 18.98, 23.36, 6.63)):
        x = slower(cut("798843", t, .42, .001, .25), (1.55, 1.35, 1.7, 1.45, 1.6)[i])
        save(f"Thump{i + 1}", dirty(eq(calm(x, .5), (62, .7, 9), (110, .6, 3), low=32, high=260), 1.8), -7)
    # Crumple: panels folding.
    for i, (n, t, s) in enumerate((("675475", .12, .55), ("675475", 1.08, .95), ("675475", 3.34, .95), ("675475", 6.5, .85), ("675475", 8.93, .5), ("675475", 9.75, .45), ("675475", 12.48, .7), ("675850", 38.06, .5), ("675850", 40.06, .9), ("675850", 42.78, .7))):
        x = slower(cut(n, t, s, .003, s * .5), 1.22)
        save(f"Crumple{i + 1}", dirty(eq(calm(x, .5), (420, 1, 6), (1300, .8, 2), (5500, .8, -4), low=70, high=7500), 1.7), -11)
    # Glass: kept dark enough not to tinkle.
    for i, (n, t, s) in enumerate((("669718", 2.98, 1.0), ("669718", 8.62, 1.1), ("452668", 10.92, 1.1), ("452668", 13.54, 1.2))):
        save(f"Glass{i + 1}", eq(calm(cut(n, t, s, .002, s * .6), .5), (8500, .6, -5), low=500, high=10500), -14)
    # Debris: what keeps landing after a wreck.
    for i, (a, t, s, b, u) in enumerate((("487143", 7.4, 2.6, "587443", 4.74), ("487143", 16.3, 2.9, "587443", 7.97), ("487143", 17.6, 2.6, "587443", 12.08), ("487143", 8.9, 2.4, "587443", 15.2))):
        far = slower(cut(a, t, s, .05, s * .75), 1.15)
        near = calm(cut(b, u, 1.7, .01, 1.2), .7)
        save(f"Debris{i + 1}", eq(add((far, 1, 0), (near, .5, .12)), (300, 1, 5), (6500, .8, -6), low=60, high=7500), -14, .1)
    # Wreck: whole recorded crashes, for weight and length.
    whole = ((("675849", 6.3, 2.1),), (("675257", 11.0, 1.3), ("487143", 7.6, 2.0)), (("675256", 6.25, 2.0), ("675850", 42.78, .7)), (("675912", 11.38, 1.3), ("487143", 16.6, 2.0)))
    for i, takes in enumerate(whole):
        x = add(*[(slower(cut(n, t, s, .003, s * .6), 1.18), (1, .8)[k], .09 * k) for k, (n, t, s) in enumerate(takes)])
        save(f"Wreck{i + 1}", dirty(eq(calm(x, .5), (90, .8, 7), (350, .9, 3), (5000, .9, -3), low=35, high=8000), 1.6), -10, .1)
    # Car against car: body panels punched in. The weight sits at 200-1500 Hz, where the engine can't cover it.
    for i, (t, c, a, n) in enumerate(((7.905, .12, .55, "675475"), (13.80, 3.34, .7, "675475"), (18.98, 9.75, .45, "675475"), (23.36, 40.06, .7, "675850"), (6.63, 12.48, .6, "675475"))):
        x = add((slower(cut("798843", t, .4, .001, .22), 1.2), 1, 0), (cut("675257", 11.02, .3, .001, .2), .7, 0), (slower(cut(n, c, a, .002, a * .55), 1.12), .85, .012))
        save(f"Bash{i + 1}", dirty(eq(calm(x, .7), (110, .7, 4), (330, .8, 7), (1100, .8, 5), (6000, .8, -5), low=60, high=7000), 2.4), -6)
    # A rival slamming into you: a door slam's body with more bite.
    x = add((slower(cut("798843", 7.905, .4, .001, .25), 1.5), 1, 0), (cut("675257", 11.02, .7, .001, .5), .9, 0), (slower(cut("675475", 3.8, .9, .003, .6), 1.25), .75, .04))
    save("HardHit", dirty(eq(calm(x, .6), (75, .7, 8), (500, .9, 3), (6000, .8, -5), low=35, high=7500), 2), -8)


# ------------------------------------------------ loops
def track(name, points, spread=.1):
    """Follows the note of an engine. points: (seconds, Hz) guesses along it."""
    x, N = rec(name), 8192
    t = np.arange(points[0][0], points[-1][0], .02); f = []
    for at in t:
        g = np.exp(np.interp(at, [p[0] for p in points], np.log([p[1] for p in points]))); i = int(at * RATE) - N // 2
        s = x[max(0, i):i + N]; F = np.abs(np.fft.rfft(s * np.hanning(len(s)), N * 4)); q = np.arange(len(F)) * RATE / (N * 4)
        ok = (q > g * (1 - spread)) & (q < g * (1 + spread)); f.append(q[ok][np.argmax(F[ok])])
    f = np.array(f); k = 9
    f = np.array([np.median(f[max(0, i - k):i + k + 1]) for i in range(len(f))])
    return t, np.convolve(np.pad(f, 8, "edge"), np.ones(17) / 17, "valid")


def steady(name, points, a, b, note, spread=.1):
    """A piece of a sweep with its pitch held at one note."""
    t, f = track(name, points, spread)
    x = rec(name); at = np.arange(int(a * RATE), int(b * RATE)); speed = np.interp(at / RATE, t, f) / note
    place = np.concatenate([[0], np.cumsum(speed)])[:-1]
    return np.interp(np.arange(int(place[-1])), place, x[at])


def loop(x, seconds, note, grain=.22):
    """Endless version: overlapping pieces from random places, lined up with the engine's beat."""
    n = int(round(seconds * note) * RATE / note); g = int(grain * RATE); hop = g // 2; count = int(np.ceil(n / hop)); hop = n / count
    w = np.sin(np.pi * (np.arange(g) + .5) / g); y = np.zeros(n); reach = int(RATE / note * 2) + 1; prev = None; last = -1
    first = None
    for i in range(count):
        spot = int(i * hop); idx = (spot + np.arange(g)) % n
        for _ in range(20):
            s = int(rng.integers(0, max(1, len(x) - g - reach)))
            if last < 0 or abs(s - last) > g * .3: break
        half = g // 2
        if prev is not None:
            score = [np.dot(prev[-half:], x[s + k:s + k + half]) for k in range(0, reach, 3)]
            if i == count - 1: score = [v + np.dot(first[:half], x[s + k * 3 + half:s + k * 3 + 2 * half]) for k, v in enumerate(score)]
            s += int(np.argmax(score)) * 3
        prev = x[s:s + g]; last = s
        if first is None: first = prev
        y[idx] += prev * w
    return y


def seam(x):
    """How big the jump at the loop point is, next to a normal step."""
    return abs(x[0] - x[-1]) / (np.abs(np.diff(x)).mean() + 1e-9)


SUPRA = [(11.8, 150), (15, 157), (18.2, 165), (20, 185), (22.5, 272), (24, 345), (25.35, 405)]
SUPRA_OFF = [(25.6, 398), (26.5, 300), (27.5, 200), (28.6, 112)]


def engines():
    def engine(name, x, note, level, *bands, high=9000, drive=1.3, low=35):
        y = eq(loop(x, 2.6, note), *bands, low=low, high=high, loop=True)
        y = dirty(y, drive); print(f"   seam {seam(y):.1f}", end="  "); save(name, y, level, .4)
    fat = ((110, .7, 13), (260, .8, 1), (3500, .8, -3))
    engine("EngineOnLow", steady("496171", SUPRA, 13, 18, 155), 155, -14, *fat, high=6500)
    engine("EngineOnMid", steady("496171", SUPRA, 21, 22.8, 240), 240, -14, *fat, high=7500)
    engine("EngineOnHigh", steady("496171", SUPRA, 23.7, 25.3, 370), 370, -14, *fat, high=9000)
    soft = ((110, .7, 12), (2500, 1, -4))
    engine("EngineOffLow", steady("496171", SUPRA_OFF, 27.4, 28.5, 155), 155, -17, *soft, high=3500, drive=1.1)
    engine("EngineOffMid", steady("496171", SUPRA_OFF, 26.6, 27.4, 240), 240, -17, *soft, high=4000, drive=1.1)
    engine("EngineOffHigh", steady("496171", SUPRA_OFF, 25.65, 26.4, 370), 370, -17, *soft, high=4500, drive=1.1)
    engine("TurboLoop", steady("496171", SUPRA, 23.7, 25.3, 370), 370, -20, (4200, .5, 6), low=1800, high=9000, drive=1.05)
    # Every rival has its own car: Lamborghini, WRX, AMG V8, Mini, and a Maserati V8 slowed right down.
    engine("EngineZipper", steady("112075", [(39.6, 366), (41.3, 366)], 39.7, 41.2, 366), 366, -14, (250, .8, 4), (2600, .8, 3), low=90, high=8500)
    engine("EngineMudbug", steady("273334", [(25.2, 150), (26.0, 112), (26.9, 76)], 25.25, 26.7, 110, .15), 55, -14, (60, .6, -8), (330, .8, 12), (1000, .8, 9), low=50, high=5500, drive=1.8)
    engine("EngineBruiser", steady("505321", [(1.7, 144), (2.4, 144)], 1.72, 2.4, 144, .15), 144, -14, (110, .6, 8), (300, .7, 7), (900, .8, 5), (3500, .8, -4), high=5500, drive=1.7)
    engine("EngineSugarRush", steady("669622", [(6.0, 146), (7.8, 205)], 6.1, 7.7, 180, .12), 180, -14, (700, .7, 5), (1700, .7, 4), low=110, high=8000)
    engine("EngineOldGrudge", slower(steady("585215", [(10.1, 160), (12.1, 192)], 10.2, 12.0, 180), 1.6), 112.5, -14, (65, .5, 2), (200, .7, 9), (650, .8, 8), (2500, .9, -4), high=4000, drive=2.6)
    # Traffic: a small car at a cruise, and one pickup at different revs, slowed for the heavier vehicles.
    ranger = np.load(os.path.join(SRC, "779214.npy")).mean(0).astype(float)
    engine("EngineSedan", steady("669622", [(26.2, 124), (31, 122)], 26.5, 30.5, 122, .06), 122, -16, (130, .8, 3), (900, 1, 3), (4500, .8, -8), high=4500, drive=1.1)
    engine("EnginePickup", ranger[100 * RATE:104 * RATE], 60, -16, (120, 1, 5), high=4000, drive=1.3)
    engine("EngineVan", slower(ranger[130 * RATE:134 * RATE], 1.2), 60, -16, (170, .7, 7), (1200, .8, 3), low=60, high=3000, drive=1.2)
    engine("EngineTruck", slower(ranger[160 * RATE:163 * RATE], 1.6), 60, -15, (60, .7, 0), (260, .9, 9), (800, .8, 6), high=3000, drive=2)
    engine("EngineBus", slower(ranger[60 * RATE:63 * RATE], 1.9), 60, -15, (55, .6, 8), (380, .6, 7), high=1800, drive=1.4)
    rail = calm(cut("385939", .1, 3.9, .01, .01), .4)
    slide = np.concatenate([calm(cut("675467", a, 1.1, .05, .05), .75) for a in (3.1, 5.9, 11.0, 18.5)]); slide = slower(slide, 1.3)[:len(rail)]
    crush = slower(cut("675475", 1.1, 3.3, .01, .01), 1.1)[:len(rail)]; crush = np.resize(crush, len(rail)); slide = np.resize(slide, len(rail))
    grit = add((eq(rail, low=160), 1, 0), (slide, .55, 0), (crush, .7, 0))
    engine("ScrapeLoop", grit, 40, -14, (220, .8, 4), (900, .9, 4), (6000, .8, -4), high=7000, drive=2, low=90)


def extras():
    for i, t in enumerate((1.36, 1.55, 1.96, 2.16, 5.26)):
        save(f"Pop{i + 1}", dirty(eq(cut("797835", t, .13, .001, .09), (140, .8, 7), (3000, .8, -3), low=45, high=5500), 2), -11, .02)
    save("BlowOff", eq(cut("496171", 25.42, .5, .02, .4), (3000, .7, 6), low=1300, high=8000), -20)
    save("Shift", dirty(eq(calm(cut("669623", 0, 0.01) if False else cut("798843", 22.27, .16, .001, .1), .6), (180, .8, 6), low=60, high=2500), 1.5), -16, .02)
    pas = rec("180324"); n = RATE // 20
    e = np.sqrt((pas[:len(pas) // n * n].reshape(-1, n) ** 2).mean(1))
    spots = []
    for lo, hi in ((12, 19), (38, 45), (60, 66), (87, 95)): spots.append((lo * 20 + int(np.argmax(e[lo * 20:hi * 20]))) / 20)
    print("   passes at", spots)
    for i, t in enumerate(spots):
        x = slower(cut("180324", t - .42, 1.0, .3, .5), .8)
        save(f"Whoosh{i + 1}", eq(x, (260, 1, 5), (1500, 1, 3), low=70, high=6500), -13, .1)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    impacts(); engines(); extras()
