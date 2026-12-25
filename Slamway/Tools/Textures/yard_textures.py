"""Rusty corrugated sheeting for the shortcuts, 4.8 m a tile: python Tools/Textures/yard_textures.py"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, "Tools/Textures")
import make_textures
from make_textures import F, mix, noise, normal, save, step


def sheeting():
    rng = np.random.default_rng(301)
    n = 1024
    v, u = np.mgrid[0:n, 0:n].astype(F) / n
    rib = .5 + .5 * np.tanh(2.2 * np.sin(u * np.pi * 2 * 24))
    big, mid, fine = noise(rng, n, n, 1.6, 2), noise(rng, n, n, 1.1, 8), noise(rng, n, n, .3, 50)
    runs = noise(rng, n, n, 1.0, 4, None, 14.0)         # streaks down the sheet
    sheet = np.floor(u * 6).astype(int)
    shade = np.array([.94, 1.06, .98, .86, 1.1, 1.0], F)[sheet] * (np.where(v > .5, 1.0, .92))
    seam = np.exp(-((u * 6 - np.round(u * 6)) / .02) ** 2) + np.exp(-((v * 2 - np.round(v * 2)) / .008) ** 2)
    colour = np.array([.36, .37, .355], F) * (shade * (.72 + .3 * rib + .25 * (mid - .5) + .2 * (fine - .5)))[..., None]
    rust = step(.52, .72, .45 * big + .4 * runs + .25 * mid + .12 * np.clip(seam, 0, 1))
    brown = mix(np.array([.20, .085, .04], F), np.array([.38, .17, .075], F), fine)
    colour = mix(colour, brown * (.75 + .35 * rib)[..., None], rust * .9)
    dark = np.clip(seam, 0, 1) * .5 + .45 * step(.58, .8, runs) * (1 - rust)
    colour *= (1 - .7 * np.clip(dark, 0, 1))[..., None]
    save("Sheeting", colour, .46 - .3 * rust + .1 * (fine - .5))
    normal("Sheeting", rib * .8 + .06 * fine - .3 * np.clip(seam, 0, 1) + .08 * rust * mid, 9)


if __name__ == "__main__":
    if len(sys.argv) > 1:
        make_textures.OUT = sys.argv[1]
    sheeting()
