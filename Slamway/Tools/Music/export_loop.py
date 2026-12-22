"""Exports "Guardrail Kiss.flp" from FL Studio and turns it into a seamless game loop.

Run with any Python 3 that has numpy (Blender's bundled one works). Close FL Studio first.
Edit the song in FL Studio, save it, then run this again to update the game's music.
"""
import os, shutil, struct, subprocess, sys, tempfile, wave
import numpy as np

# ---- settings --------------------------------------------------
FL = r"C:\Program Files\Image-Line\FL Studio 2026\FL64.exe"
HERE = os.path.dirname(os.path.abspath(__file__))
SONG = os.path.join(HERE, "Guardrail Kiss.flp")
OUT = os.path.join(HERE, "..", "..", "Assets", "Audio", "GuardrailKiss.wav")
BARS, BPM = 76, 180
PEAK = 0.89          # highest sample in the finished file
TIMEOUT = 90         # seconds to wait for FL Studio
# ----------------------------------------------------------------


def load(path):
    data = open(path, "rb").read()
    at = 12
    while at < len(data):
        tag, size = data[at:at + 4], struct.unpack("<I", data[at + 4:at + 8])[0]
        if tag == b"fmt ":
            _, channels, rate, _, _, bits = struct.unpack("<HHIIHH", data[at + 8:at + 24])
        if tag == b"data":
            body = data[at + 8:at + 8 + size]
        at += 8 + size + (size & 1)
    if bits != 16 or channels != 2:
        sys.exit("Expected a 16-bit stereo export; got %d-bit, %d channels" % (bits, channels))
    return rate, np.frombuffer(body, "<i2").reshape(-1, 2) / 32768


def main():
    with tempfile.TemporaryDirectory() as folder:      # FL needs a path without spaces
        shutil.copy(SONG, os.path.join(folder, "song.flp"))
        subprocess.run([FL, "/R", "/Ewav", os.path.join(folder, "song.flp")], timeout=TIMEOUT)
        rate, audio = load(os.path.join(folder, "song.wav"))
    length = round(BARS * 4 * 60 / BPM * rate)
    if len(audio) < length:
        sys.exit("The export is shorter than the song")
    loop, tail = audio[:length].copy(), audio[length:]
    loop[:len(tail)] += tail                           # ring-out carries over the join
    loop *= PEAK / abs(loop).max()
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with wave.open(OUT, "wb") as f:
        f.setnchannels(2); f.setsampwidth(2); f.setframerate(rate)
        f.writeframes(np.round(loop * 32767).astype("<i2").tobytes())
    print("[Loop] %s: %.3f s, tail wrapped %.2f s" % (os.path.normpath(OUT), length / rate, len(tail) / rate))


main()
