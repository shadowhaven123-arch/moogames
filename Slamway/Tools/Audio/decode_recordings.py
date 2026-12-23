"""blender -b --factory-startup -P Tools/Audio/decode_recordings.py -- <folder out>
Turns Tools/Audio/recordings/*.ogg into 48 kHz .npy arrays (channels, samples) for make_real_sounds.py."""
import os, sys
import aud
import numpy as np
here = os.path.dirname(os.path.abspath(__file__))
out = sys.argv[sys.argv.index("--") + 1]
os.makedirs(out, exist_ok=True)
for name in sorted(os.listdir(os.path.join(here, "recordings"))):
    if not name.endswith(".ogg"): continue
    sound = aud.Sound.file(os.path.join(here, "recordings", name))
    if sound.specs[0] != 48000: sound = sound.resample(48000, 3)
    x = np.asarray(sound.data(), np.float32)
    x = x.T if x.ndim == 2 else x[None]
    np.save(os.path.join(out, name[:-4] + ".npy"), x)
    print("[Decoded]", name, x.shape, round(float(np.abs(x).max()), 2))
