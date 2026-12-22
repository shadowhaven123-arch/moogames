"""Synthesizes Slamway's sound effects as WAV files. No samples are used.
Run with any Python 3 that has numpy (Blender's bundled one works)."""
import os
import wave

import numpy as np

# ---- settings --------------------------------------------------
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Audio")
RATE = 44100
ENGINE_CYCLE = 25          # engine cycles per second at normal pitch (about 3,000 rpm)
CYLINDERS = 8
ENGINE_SECONDS = 2
LEVEL = {"EngineLoop": -15, "WindLoop": -20, "BoostLoop": -15, "BoostStart": -13, "Slam": -14, "Crash": -14, "Glass": -19, "Impact": -15, "ScreechLoop": -19}   # average loudness, dB
SEED = 3
# ----------------------------------------------------------------

rng = np.random.default_rng(SEED)


def shape_spectrum(x, gain):
    """Filters in a circle, so a loop still joins perfectly."""
    f = np.fft.rfftfreq(len(x), 1 / RATE)
    return np.fft.irfft(np.fft.rfft(x) * gain(f), len(x))


def peak(f, centre, width, height):
    return height * np.exp(-.5 * (np.log2(np.maximum(f, 1) / centre) / width) ** 2)


def noise(seconds):
    return rng.standard_normal(int(seconds * RATE))


def save(name, x):
    x = x - x.mean()
    x *= 10 ** (LEVEL[name] / 20) / x.std()
    x = np.tanh(x * .9) / .9 if abs(x).max() > .95 else x
    x *= min(1, .97 / abs(x).max())
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
        f.setnchannels(1); f.setsampwidth(2); f.setframerate(RATE)
        f.writeframes(np.round(x * 32767).astype("<i2").tobytes())
    print(f"[Sound] {name}: {len(x) / RATE:.2f} s, peak {abs(x).max():.2f}, join step {abs(x[0] - x[-1]):.3f}")


def engine():
    n = ENGINE_SECONDS * RATE
    x = np.zeros(n)
    uneven = 1 + .35 * rng.standard_normal(CYLINDERS) * .6      # each cylinder a little different: that is the growl
    late = .06 * rng.standard_normal(CYLINDERS)
    burst_len = int(.012 * RATE)
    t = np.arange(burst_len) / RATE
    for cycle in range(ENGINE_CYCLE * ENGINE_SECONDS):
        for c in range(CYLINDERS):
            at = int((cycle + (c + late[c]) / CYLINDERS) / ENGINE_CYCLE * RATE + rng.normal(0, 6))
            bang = np.exp(-t * 420) * (np.sin(2 * np.pi * 130 * t) + .5 * rng.standard_normal(burst_len) * np.exp(-t * 500))
            x[(at + np.arange(burst_len)) % n] += bang * uneven[c] * rng.normal(1, .06)
    x = shape_spectrum(x, lambda f: .25 + peak(f, 95, .6, 2.2) + peak(f, 240, .45, 1.6) + peak(f, 620, .5, .9) + peak(f, 1500, .6, .45))
    x = np.tanh(x / x.std() * 1.1)
    return shape_spectrum(x, lambda f: (f > 30) / (1 + (f / 4200) ** 4))


def wind():
    n = 4
    low = shape_spectrum(noise(n), lambda f: peak(f, 420, .9, 1) + peak(f, 1300, .7, .45))
    t = np.arange(len(low)) / RATE
    gusts = 1 + .22 * np.sin(2 * np.pi * .75 * t) + .12 * np.sin(2 * np.pi * 2.25 * t + 1)
    return low * gusts


def boost_loop():
    n = 3
    t = np.arange(n * RATE) / RATE
    roar = shape_spectrum(noise(n), lambda f: peak(f, 160, .8, 1.3) + peak(f, 750, .7, .7) + peak(f, 2600, .6, .28))
    flutter = shape_spectrum(noise(n), lambda f: (f > 6) * (f < 38) * 1.0)
    roar *= 1 + .38 * flutter / flutter.std()
    rumble = np.sin(2 * np.pi * 52 * t + 1.5 * np.sin(2 * np.pi * 3 * t))
    whine = np.sin(2 * np.pi * 880 * t + 3 * np.sin(2 * np.pi * 2 * t))
    return np.tanh(roar / roar.std() * .9) + .55 * rumble + .06 * whine


def boost_start():
    seconds = .9
    t = np.arange(int(seconds * RATE)) / RATE
    thump = np.sin(2 * np.pi * (48 * t + 70 * (1 - np.exp(-t * 22)) / 22)) * np.exp(-t * 7)
    bands = [(shape_spectrum(noise(seconds), lambda f, c=c: peak(f, c, .4, 1)), c) for c in (300, 700, 1500, 3200)]
    whoosh = sum(b / b.std() * np.exp(-.5 * ((t - .04 - .05 * k) / (.09 + .03 * k)) ** 2) for k, (b, _) in enumerate(bands))
    fade = np.minimum(1, (seconds - t) / .2) * np.minimum(1, t / .003)
    return (1.6 * thump + .5 * whoosh) * fade


def metal(seconds, count, low, high, decay):
    """Bent sheet metal: many short, out-of-tune ringing tones."""
    t = np.arange(int(seconds * RATE)) / RATE
    out = np.zeros(len(t))
    for _ in range(count):
        start = rng.uniform(0, seconds * .12)
        f, late = np.exp(rng.uniform(np.log(low), np.log(high))), np.maximum(t - start, 0)
        out += (t > start) * np.sin(2 * np.pi * f * late + rng.uniform(0, 6)) * np.exp(-late * decay * rng.uniform(.6, 1.6)) * rng.uniform(.3, 1)
    return out / out.std()


def slam():
    seconds = .45
    t = np.arange(int(seconds * RATE)) / RATE
    thud = np.sin(2 * np.pi * (62 * t + 90 * (1 - np.exp(-t * 40)) / 40)) * np.exp(-t * 13)
    crack = shape_spectrum(noise(seconds), lambda f: peak(f, 900, 1.1, 1)); crack = crack / crack.std() * np.exp(-t * 32)
    return (2.6 * thud + .8 * crack + .28 * metal(seconds, 22, 300, 2600, 22)) * np.minimum(1, (seconds - t) / .06)


def crash():
    seconds = 1.7
    t = np.arange(int(seconds * RATE)) / RATE
    x = np.zeros(len(t))
    for at, size in ((0, 1), (.13, .55), (.31, .7), (.62, .4), (.9, .28)):   # first hit, then tumbling
        late = np.maximum(t - at, 0)
        on = t >= at
        boom = np.sin(2 * np.pi * (44 * late + 80 * (1 - np.exp(-late * 26)) / 26)) * np.exp(-late * 9)
        crunch = shape_spectrum(noise(seconds), lambda f: peak(f, 700, 1.3, 1)); crunch = crunch / crunch.std() * np.exp(-late * 15)
        x += on * size * (2.2 * boom + 1.0 * crunch)
        k = int(at * RATE)
        x[k:] += size * .3 * metal(seconds, 34, 250, 3600, 9)[:len(t) - k]
    for _ in range(70):   # glass
        at = rng.uniform(.02, 1.0)
        late = np.maximum(t - at, 0)
        x += (t > at) * np.sin(2 * np.pi * rng.uniform(3500, 9500) * late) * np.exp(-late * rng.uniform(30, 90)) * rng.uniform(.03, .16)
    return x * np.minimum(1, (seconds - t) / .35)


def glass():
    """A sharp burst, then shards landing for a second."""
    seconds = 1.1
    t = np.arange(int(seconds * RATE)) / RATE
    burst = shape_spectrum(noise(seconds), lambda f: peak(f, 6500, .8, 1))
    x = burst / burst.std() * np.exp(-t * 26) * .8
    for _ in range(130):
        at = rng.exponential(.22)
        if at > .95:
            continue
        late = np.maximum(t - at, 0)
        x += (t > at) * np.sin(2 * np.pi * rng.uniform(2600, 10500) * late) * np.exp(-late * rng.uniform(25, 110)) * rng.uniform(.05, .4) * np.exp(-at * 2)
    return x * np.minimum(1, (seconds - t) / .2)


def impact():
    seconds = .6
    t = np.arange(int(seconds * RATE)) / RATE
    thud = np.sin(2 * np.pi * (52 * t + 60 * (1 - np.exp(-t * 34)) / 34)) * np.exp(-t * 11)
    crunch = shape_spectrum(noise(seconds), lambda f: peak(f, 480, 1.4, 1))
    return (2.2 * thud + .9 * crunch / crunch.std() * np.exp(-t * 20) + .35 * metal(seconds, 26, 180, 2200, 13)) * np.minimum(1, (seconds - t) / .1)


def screech():
    """Tyre squeal: a few wavering tones through hiss. Whole cycles in the loop, so it joins cleanly."""
    seconds = 2.0
    t = np.arange(int(seconds * RATE)) / RATE
    x = np.zeros(len(t))
    for f, level in ((870, 1), (1045, .7), (1310, .45), (1740, .35), (2090, .2)):
        wobble = .9 * np.sin(2 * np.pi * 5.5 * t + f) + .5 * np.sin(2 * np.pi * 13 * t + f * 2)
        x += level * np.sin(2 * np.pi * f * t + wobble) * (1 + .3 * np.sin(2 * np.pi * 8 * t + f))
    hiss = shape_spectrum(noise(seconds), lambda f: peak(f, 1900, .9, 1))
    return x + .8 * hiss / hiss.std()


save("EngineLoop", engine())
save("WindLoop", wind())
save("BoostLoop", boost_loop())
save("BoostStart", boost_start())
save("Slam", slam())
save("Glass", glass())
save("Impact", impact())
save("ScreechLoop", screech())
save("Crash", crash())
