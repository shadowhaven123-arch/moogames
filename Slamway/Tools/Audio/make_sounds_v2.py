"""Synthesizes Slamway's sound effects as WAV files, second version: more realistic, quieter, less harsh.
No samples are used. Run with any Python 3 that has numpy (Blender's bundled one works).

    python make_sounds_v2.py [output folder]      default: TestOutput/agent-sounds

Hits, wrecks and takedowns are made by make_crash_sounds.py.
"""
import os
import sys
import wave
import zlib

import numpy as np

# ---- settings --------------------------------------------------
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
OUT = sys.argv[1] if len(sys.argv) > 1 and __name__ == "__main__" else os.path.join(ROOT, "TestOutput", "agent-sounds")
RATE = 44100
ENGINE_CYCLE = 25          # engine cycles per second at normal pitch (about 3,000 rpm)
FIRING = (0, 1, 1, 0, 1, 0, 0, 1)   # which exhaust side each of the eight cylinders fires into; uneven, so it burbles
# average loudness and highest allowed peak, both dB
LEVEL = {"EngineLoop": (-19, -7), "WindLoop": (-24, -11), "BoostLoop": (-20, -8), "BoostStart": (-19, -6),
         "ScreechLoop": (-24, -11), "Glass": (-27, -10)}
SEED = 11
# ----------------------------------------------------------------

rng = np.random.default_rng(SEED)
TAU = 2 * np.pi


def clock(seconds):
    return np.arange(int(round(seconds * RATE))) / RATE


def noise(count):
    return rng.standard_normal(count)


def unit(x):
    return x / x.std()


def bell(f, centre, octaves, height=1.0):
    return height * np.exp(-.5 * (np.log2(np.maximum(f, 1) / centre) / octaves) ** 2)


def lowpass(f, corner, steep=2):
    return 1 / np.sqrt(1 + (f / corner) ** (2 * steep))


def highpass(f, corner, steep=2):
    return 1 - 1 / (1 + (f / corner) ** (2 * steep))


def shape(x, gain, loop=False):
    """Filters by spectrum. Loops are filtered in a circle, so the join stays perfect; one-shots are padded instead."""
    n = len(x) if loop else 2 * len(x)
    return np.fft.irfft(np.fft.rfft(x, n) * gain(np.fft.rfftfreq(n, 1 / RATE)), n)[:len(x)]


def convolve(a, b):
    n = len(a) + len(b)
    return np.fft.irfft(np.fft.rfft(a, n) * np.fft.rfft(b, n), n)[:len(a)]


def drift(count, low, high):
    """Slow random movement that joins in a loop. Average 0, spread 1."""
    return unit(shape(noise(count), lambda f: (f >= low) * (f <= high) * 1.0, True))


def soft_limit(x, top):
    """Leaves everything under 60% of the top alone and rounds off the rest."""
    knee = .6 * top
    over = np.abs(x) - knee
    return np.where(over > 0, np.sign(x) * (knee + (top - knee) * np.tanh(over / (top - knee))), x)


def save(name, x, loop):
    level, top = (10 ** (v / 20) for v in LEVEL[name])
    if loop:
        x = x - x.mean()
    x = soft_limit(x * level / np.sqrt((x ** 2).mean()), top)
    if loop:   # start where the wave crosses zero, so starting it does not click either
        x = np.roll(x, -int(np.argmin(np.abs(x) + np.abs(np.roll(x, 1)))))
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.setnchannels(1); f.setsampwidth(2); f.setframerate(RATE)
        f.writeframes(np.round(x * 32767).astype("<i2").tobytes())
    print(f"[Sound] {name}: {len(x) / RATE:.2f} s, peak {abs(x).max():.2f}, join step {abs(x[0] - x[-1]):.4f}")


# ---- loops -----------------------------------------------------

def engine():
    """V8: each firing is a pressure pulse into one of two exhausts, which ring and echo. The game plays this at
    0.22x to 1.9x speed, so the top end is kept low enough to stay soft at 1.9x."""
    seconds, cylinders = 2, len(FIRING)
    n = seconds * RATE
    strength = 1 + .13 * noise(cylinders)
    late = .035 * noise(cylinders)
    t = clock(.03)
    pulse = (1 - np.exp(-t / .0003)) * np.exp(-t / .0022) - .42 * (1 - np.exp(-t / .003)) * np.exp(-t / .006)
    sides, intake = np.zeros((2, n)), np.zeros(n)
    slow = drift(n, .4, 6)
    for cycle in range(ENGINE_CYCLE * seconds):
        for c, side in enumerate(FIRING):
            at = int(((cycle + (c + late[c]) / cylinders) / ENGINE_CYCLE + rng.normal(0, 1.1e-4)) * RATE)
            where = (at + np.arange(len(t))) % n
            power = strength[c] * rng.normal(1, .07) * (1 + .05 * slow[at % n])
            sides[side, where] += power * pulse
            intake[where] += power * noise(len(t)) * np.exp(-t / .004)      # rush of gas with each firing

    def exhaust(length, bright):
        """An open pipe: echoes with alternating sign, duller each time, plus the muffler's own body."""
        def gain(f):
            echo = -.5 * lowpass(f, 700, 1) * np.exp(-1j * TAU * f * length)
            return (1 / (1 - echo)) * (.45 + bell(f, 1500, .6, .35) + bell(f, 105, .55, 1.1) + bell(f, 330, .5, .8) + bell(f, 640, .45, bright))
        return gain
    x = unit(shape(sides[0], exhaust(.0061, .55), True) + .85 * shape(sides[1], exhaust(.0074, .45), True))
    x += .2 * unit(shape(intake, lambda f: bell(f, 480, .8) + bell(f, 1300, .6, .35), True))
    x = np.tanh(.8 * x)
    return shape(x, lambda f: highpass(f, 32) * lowpass(f, 1900, 2), True)


def wind():
    n = 4 * RATE
    body = unit(shape(noise(n), lambda f: highpass(f, 60) * lowpass(f, 330, 1) * lowpass(f, 2600, 2), True))
    edge = unit(shape(noise(n), lambda f: bell(f, 900, .9), True))
    return body * (1 + .13 * drift(n, .25, 2)) + .4 * edge * (1 + .22 * drift(n, .25, 3))


def boost_loop():
    n = 3 * RATE
    roar = unit(shape(noise(n), lambda f: highpass(f, 45) * (bell(f, 120, .7, 1.4) + bell(f, 380, .8, .8)), True))
    jet = unit(shape(noise(n), lambda f: bell(f, 1100, .95), True))
    x = roar * (1 + .2 * drift(n, 8, 45)) + .3 * jet * (1 + .25 * drift(n, 4, 30))
    return shape(np.tanh(.6 * x), lambda f: lowpass(f, 3400, 2), True)


def screech():
    """Rubber gripping and letting go: noise squeezed into a few bands that wander. No pure tones."""
    n = 2 * RATE
    t = clock(2)
    wander = drift(n, .5, 7)
    x = np.zeros(n)
    for f, width, level in ((640, 42, 1), (905, 60, .75), (1290, 95, .38)):
        bend = np.cumsum(f * (.022 * wander + .008 * drift(n, 2, 20)))
        bend = (bend - np.linspace(0, bend[-1], n)) / RATE
        band = shape(noise(n), lambda q: np.exp(-.5 * (q / width) ** 2), True), shape(noise(n), lambda q: np.exp(-.5 * (q / width) ** 2), True)
        angle = TAU * (f * t + bend)
        x += level * unit(band[0] * np.cos(angle) + band[1] * np.sin(angle))
    scrub = unit(shape(noise(n), lambda f: highpass(f, 180) * bell(f, 800, 1.15), True))
    x = unit(x) * (1 + .12 * drift(n, 25, 70)) + .75 * scrub
    x /= np.sqrt(shape(x ** 2, lambda f: np.exp(-.5 * (f / 5) ** 2), True))      # even out swells that would repeat
    return shape(x, lambda f: lowpass(f, 3000, 2), True)


# ---- one-shots -------------------------------------------------

def finish(x, fade):
    """Clean start and end."""
    t = clock(len(x) / RATE)
    left = (t[-1] - t) / fade
    return x * np.minimum(1, t / .0012) * np.where(left < 1, .5 - .5 * np.cos(np.pi * np.minimum(left, 1)), 1)


def thump(t, low, high, drop, decay):
    """A body hit: the note falls from high to low as it fades."""
    return np.sin(TAU * (low * t + (high - low) * (1 - np.exp(-t * drop)) / drop)) * np.exp(-t * decay)


def crunch(t, centre, decay, grain):
    """Sheet metal folding: noise that comes in many little buckles, getting duller as it fades."""
    n = len(t)
    buckles = np.zeros(n)
    times = rng.exponential(1 / decay, grain)
    for at in times[times < t[-1] * .9]:
        k = int(at * RATE)
        buckles[k:] += rng.uniform(.3, 1) * np.exp(-(t[:n - k]) / rng.uniform(.002, .009))
    body = unit(shape(noise(n), lambda f: bell(f, centre, .9)))
    top = unit(shape(noise(n), lambda f: bell(f, centre * 2.4, .6)))
    x = buckles * np.exp(-t * decay * .6) * (body + .5 * top * np.exp(-t * decay))
    return x / np.sqrt((x[:int(.1 * RATE)] ** 2).mean())


def panel(t, count, low, high, ring):
    """What the metal rings like: out-of-tune modes, high ones dying first."""
    out = np.zeros(len(t))
    for f in np.exp(rng.uniform(np.log(low), np.log(high), count)):
        out += (low / f) ** .3 * rng.uniform(.4, 1) * np.sin(TAU * f * t + rng.uniform(0, TAU)) * np.exp(-t * ring * (f / low) ** .55 * rng.uniform(.7, 1.4))
    return out


def struck(t, hit, count, low, high, ring):
    x = convolve(hit, panel(t, count, low, high, ring))
    return x / np.sqrt((x[:int(.1 * RATE)] ** 2).mean())


def debris(t, count, start, spread, low, high, ring):
    """Loose bits landing, each bouncing a few times, fewer and quieter as time goes on."""
    out = np.zeros(len(t))
    for _ in range(count):
        at, gap, loud = start + rng.exponential(spread), rng.uniform(.03, .11), rng.uniform(.2, 1) ** 2
        base = np.exp(rng.uniform(np.log(low), np.log(high)))
        modes = [(base * r, rng.uniform(.3, 1) / r) for r in (1, rng.uniform(1.4, 1.9), rng.uniform(2.2, 3.1))]
        for _ in range(rng.integers(1, 5)):
            if at > t[-1] - .02:
                break
            k = int(at * RATE)
            late = t[:min(len(t) - k, int(.15 * RATE))]
            tick = sum(a * np.sin(TAU * f * late) * np.exp(-late * ring * (f / low) ** .4) for f, a in modes if f < 11000)
            out[k:k + len(late)] += loud * np.exp(-(at - start) * 1.6) * tick * np.minimum(1, late / .0006)
            at += gap; gap *= rng.uniform(.55, .8); loud *= rng.uniform(.4, .65)
    return out


def with_street(x, amount, decay):
    """A short dull echo off the street, so hits do not stop dead."""
    t = clock(len(x) / RATE)
    room = shape(noise(len(t)), lambda f: highpass(f, 90) * lowpass(f, 1300, 1)) * np.exp(-t * decay) * np.minimum(1, t / .012)
    return x + amount * convolve(x, room / np.sqrt((room ** 2).sum()))


def glass():
    """The pane cracks, bursts, then pieces fall and bounce for a second."""
    t = clock(1.1)
    crack = unit(shape(noise(len(t)), lambda f: bell(f, 1500, .7) + .5 * bell(f, 6800, .5))) * (np.exp(-t * 95) + .22 * np.exp(-t * 17))
    x = .8 * crack + .35 * thump(t, 210, 420, 60, 38)
    x += .30 * debris(t, 70, .004, .05, 1300, 7500, 34)       # the burst
    x += .34 * debris(t, 75, .07, .30, 2300, 7800, 24)        # falling pieces
    x = shape(x, lambda f: (1 - bell(f, 3300, .5, .62)) * lowpass(f, 8500, 2))
    return finish(with_street(x, .12, 9), .3)


def boost_start():
    """Fuel lights with a soft pop, then a whoosh climbs and settles into the loop's low roar."""
    seconds = .9
    t = clock(seconds)
    pop = thump(t, 46, 105, 24, 7.5)
    x = 1.25 * pop
    for k, centre in enumerate((140, 280, 560, 1100, 2100)):
        peak_at, width = .05 + .045 * k, .10 + .015 * k
        band = unit(shape(noise(len(t)), lambda f: bell(f, centre, .45)))
        rise = np.exp(-.5 * ((t - peak_at) / np.where(t < peak_at, .035 + .012 * k, width)) ** 2)
        x += band * (.62 * .8 ** k * rise + .3 * .55 ** k * np.minimum(1, t / .15) * np.exp(-t * 1.5))
    return finish(x, .35)


if __name__ == "__main__":
    for name, make, loop in (("EngineLoop", engine, True), ("WindLoop", wind, True), ("BoostLoop", boost_loop, True), ("BoostStart", boost_start, False),
                             ("ScreechLoop", screech, True), ("Glass", glass, False)):
        rng = np.random.default_rng([SEED, zlib.crc32(name.encode())])   # each sound has its own dice: changing one leaves the rest alone
        save(name, make(), loop)
