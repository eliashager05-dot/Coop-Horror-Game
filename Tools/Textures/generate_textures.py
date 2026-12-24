#!/usr/bin/env python3
"""Generates the tileable PBR surface textures of the game (no third-party images involved).

Every surface is built from a physical description: a height field, a colour, a roughness and a
metalness. From these it writes, into Assets/Nachtwache/Resources/Nachtwache/Surfaces:

    <Name>_Color.jpg    colour, sRGB (kept fairly neutral, the game tints it per material)
    <Name>_Normal.jpg   tangent-space normal map, OpenGL convention (+Y up) as Unity expects
    <Name>_Mask.png     R = metallic, G = ambient occlusion, A = smoothness (Standard shader layout)

    pip install numpy scipy pillow
    python3 Tools/Textures/generate_textures.py [Name ...]

The real-world size of one tile (the metres argument) must match the Surface table in Gfx.cs.
"""
import os
import sys
from multiprocessing import Pool

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.fft import irfft2, rfft2
from scipy.spatial import cKDTree

S = 1024
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                   "../../Assets/Nachtwache/Resources/Nachtwache/Surfaces")
Y, X = np.mgrid[0:S, 0:S].astype(np.float32) / S  # 0..1, both wrap


# ------------------------------------------------------------------ building blocks (all tileable)
def rng(seed):
    return np.random.default_rng(seed)


def noise(seed, lo=2, hi=512, beta=2.0, ax=1.0, ay=1.0):
    """Fractal noise with features of lo..hi cycles per tile, mean 0, std 1.
    ax/ay > 1 stretch the features along x/y."""
    f = rfft2(rng(seed).standard_normal((S, S), dtype=np.float32))
    ky = np.fft.fftfreq(S, 1 / S)[:, None] * ay
    kx = np.fft.rfftfreq(S, 1 / S)[None, :] * ax
    k = np.sqrt(kx * kx + ky * ky)
    amp = np.where((k >= lo) & (k <= hi), np.maximum(k, 1e-3) ** (-beta / 2 - 0.5), 0)
    n = irfft2(f * amp, s=(S, S)).astype(np.float32)
    return (n - n.mean()) / (n.std() + 1e-9)


def u01(n, spread=2.2):
    """Unit-variance noise to 0..1."""
    return np.clip(n / (2 * spread) + 0.5, 0, 1)


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    if np.ndim(t) == 2 and (np.ndim(a) in (1, 3) or np.ndim(b) in (1, 3)):
        t = t[..., None]
    return np.asarray(a, np.float32) * (1 - t) + np.asarray(b, np.float32) * t


def blur(a, px):
    return ndi.gaussian_filter(a, px, mode="wrap")


def warp(a, dx, dy):
    """Shift the lookup by dx/dy pixels."""
    return ndi.map_coordinates(a, [Y * S + dy, X * S + dx], order=1, mode="grid-wrap")


def cells(seed, n, warp_px=0.0, warp_seed=0):
    """Worley noise: distance to nearest and second nearest of n points (in tiles), cell index."""
    pts = rng(seed).random((n, 2))
    q = np.stack([Y, X], -1).reshape(-1, 2).astype(np.float64)
    if warp_px:
        q[:, 0] += (noise(warp_seed, 2, 40, 3.2) * warp_px / S).ravel()
        q[:, 1] += (noise(warp_seed + 1, 2, 40, 3.2) * warp_px / S).ravel()
        q %= 1.0
    d, i = cKDTree(pts, boxsize=1.0).query(np.clip(q, 0, 1 - 1e-9), k=2, workers=1)
    return (d[:, 0].reshape(S, S).astype(np.float32), d[:, 1].reshape(S, S).astype(np.float32), i[:, 0].reshape(S, S))


def cracks(seed, n, width, warp_px=14):
    """Thin branching lines along the borders of warped cells, 0..1."""
    d1, d2, _ = cells(seed, n, warp_px, seed + 50)
    gap = d2 - d1
    # where the warp stretches space the gap grows slowly: divide by its slope for an even width
    gx, gy = (np.roll(gap, -1, 1) - np.roll(gap, 1, 1)) * S / 2, (np.roll(gap, -1, 0) - np.roll(gap, 1, 0)) * S / 2
    slope = blur(np.hypot(gx, gy), 2)
    return (1 - step(0, width, gap / np.clip(slope, 0.25, 2))) * step(0.25, 0.7, slope)


def pick(seed, idx, lo, hi):
    """One random value per integer id."""
    m = int(idx.max()) + 1
    return rng(seed).uniform(lo, hi, m).astype(np.float32)[idx]


def srgb(*c):
    return np.array(c, np.float32)


# ------------------------------------------------------------------ output
def save(name, metres, height_mm, colour, rough, metal=0.0, ao_strength=1.0, detail=1.0):
    h = np.asarray(height_mm, np.float32)
    px_mm = metres * 1000.0 / S
    # derivative of the real height -> real slope
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / (2 * px_mm) * detail
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / (2 * px_mm) * detail
    # rows run downwards in the image, v runs upwards in Unity: +dh/drow = -dh/dv
    n = np.stack([-gx, gy, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    # occlusion: how far a point lies below its surroundings, at several scales
    ao = np.ones_like(h)
    for r in (3, 9, 27):
        depth = np.clip(blur(h, r) - h, 0, None)
        ao *= 1 - np.clip(depth / (r * px_mm * 0.9), 0, 1) * 0.55 * ao_strength
    c = np.clip(colour, 0, 1)
    rough = np.clip(np.broadcast_to(rough, h.shape), 0.04, 1)
    metal = np.clip(np.broadcast_to(np.asarray(metal, np.float32), h.shape), 0, 1)
    b = lambda a: np.round(np.clip(a, 0, 1) * 255).astype(np.uint8)
    os.makedirs(OUT, exist_ok=True)
    p = os.path.join(OUT, name)
    Image.fromarray(b(c)).save(p + "_Color.jpg", quality=92, subsampling=0)
    Image.fromarray(b(n * 0.5 + 0.5)).save(p + "_Normal.jpg", quality=95, subsampling=0)
    Image.fromarray(np.stack([b(metal), b(ao), np.zeros_like(b(ao)), b(1 - rough)], -1), "RGBA").save(p + "_Mask.png")
    lum = float((c @ np.array([0.299, 0.587, 0.114], np.float32)).mean())
    return f"{name:11s} mean luminance {lum:.2f}  roughness {rough.mean():.2f}  slope {np.abs(gx).mean():.3f}"


# ------------------------------------------------------------------ wood
def grain(seed, stretch=14.0, rings=26, along="x"):
    """Wood figure: warped growth rings plus fine pores, fibres along x. Returns figure 0..1, pores 0..1."""
    base = noise(seed, 1, 24, 2.4, ax=stretch)
    v = Y * rings + base * 1.15
    ring = np.abs((v % 1.0) * 2 - 1)                     # periodic because rings is an integer
    ring = ring ** 1.6
    fibre = u01(noise(seed + 1, 20, 512, 0.6, ax=stretch * 4))
    pores = step(0.62, 0.85, u01(noise(seed + 2, 60, 512, 0.2, ax=stretch * 3)))
    return np.clip(ring * 0.6 + fibre * 0.4, 0, 1), pores


def wood_floor(name="WoodFloor", metres=2.0, rows=16, seed=100, worn=1.0):
    r = rng(seed)
    row = np.minimum((Y * rows).astype(int), rows - 1)
    fy = Y * rows - row
    # two or three boards per row with random joints
    ids = np.zeros((S, S), int)
    joint = np.full((S, S), 9.0, np.float32)
    k = 0
    for i in range(rows):
        m = row == i
        off = r.random()
        cuts = np.sort(np.array([off, off + r.uniform(0.38, 0.62)]) % 1.0)
        x = X[m]
        inside = (x >= cuts[0]) & (x < cuts[1])
        ids[m] = np.where(inside, k, k + 1)
        k += 2
        dj = np.min([np.abs((x - c + 0.5) % 1.0 - 0.5) for c in cuts], 0)
        joint[m] = dj * metres * 1000
    edge = np.minimum(fy, 1 - fy) / rows * metres * 1000  # mm to the long edge
    # every board gets its own piece of figure
    fig, pores = grain(seed + 1, rings=48)
    ox, oy = (pick(seed + 2, ids, 0, S)).astype(int), (pick(seed + 3, ids, 0, S)).astype(int)
    iy, ix = (Y * S).astype(int), (X * S).astype(int)
    fig, pores = fig[(iy + oy) % S, (ix + ox) % S], pores[(iy + oy) % S, (ix + ox) % S]
    tone = pick(seed + 4, ids, 0.72, 1.12)
    warmth = pick(seed + 5, ids, -0.035, 0.035)
    gap = np.maximum(1 - step(0.6, 2.4, edge + noise(seed + 6, 4, 80) * 0.25), 1 - step(0.5, 1.8, joint))
    cup = (1 - (fy * 2 - 1) ** 2) * 0.35 * pick(seed + 7, ids, -0.6, 1.0)
    traffic = step(0.42, 0.95, u01(noise(seed + 8, 1, 60, 2.1)))       # where feet wore the varnish off
    scratches = step(0.80, 0.97, u01(noise(seed + 9, 6, 512, 0.3, ax=1, ay=26))) * traffic
    dirt = np.clip(blur(gap, 7) * 1.6, 0, 1) * u01(noise(seed + 10, 2, 60)) + step(0.62, 1.0, u01(noise(seed + 11, 2, 200, 1.7))) * 0.40
    nail = np.zeros((S, S), np.float32)
    d = np.hypot(joint - 14, np.minimum(np.abs(fy - 0.22), np.abs(fy - 0.78)) / rows * metres * 1000)
    nail = 1 - step(2.2, 3.6, d)

    c = mix(srgb(0.52, 0.375, 0.25), srgb(0.86, 0.69, 0.50), fig)
    c = c * tone[..., None] + warmth[..., None] * srgb(1, 0.1, -1)
    c = c * (1 - 0.35 * pores[..., None])
    grey = c.mean(-1, keepdims=True)
    c = mix(c, grey * srgb(1.12, 1.07, 0.98) + 0.03, traffic * 0.34 * worn)
    c = c * (1 - 0.18 * scratches[..., None])
    c = mix(c, srgb(0.17, 0.135, 0.10), np.clip(dirt * 0.62, 0, 1))
    c = mix(c, srgb(0.035, 0.028, 0.022), gap)
    c = mix(c, srgb(0.13, 0.11, 0.10), nail)
    h = fig * 0.10 - pores * 0.16 - gap * 2.6 + cup - scratches * 0.10 - nail * 0.5 + pick(seed + 12, ids, -0.35, 0.35)
    rough = 0.42 + 0.22 * traffic * worn + 0.12 * pores + 0.22 * dirt + 0.3 * gap - 0.06 * fig + noise(seed + 13, 2, 40) * 0.03
    return save(name, metres, h, c, rough)


def wood(name="Wood", metres=1.0, seed=200):
    fig, pores = grain(seed, stretch=11, rings=22)
    big = u01(noise(seed + 5, 1, 6, 2.5, ax=3))
    wear = step(0.62, 1.0, u01(noise(seed + 6, 2, 200, 1.6)))
    scratch = step(0.86, 0.98, u01(noise(seed + 7, 5, 512, 0.3, ax=9, ay=1)))
    c = mix(srgb(0.55, 0.40, 0.27), srgb(0.92, 0.76, 0.58), fig * 0.75 + big * 0.25)
    c *= (1 - 0.4 * pores[..., None]) * (0.88 + 0.2 * big[..., None])
    c = mix(c, srgb(0.30, 0.22, 0.16), wear * 0.35)
    c = mix(c, c * 1.18, scratch * 0.6)
    h = fig * 0.09 - pores * 0.13 - scratch * 0.07 + noise(seed + 8, 1, 8) * 0.10
    rough = 0.36 + 0.16 * pores + 0.24 * wear + 0.12 * scratch - 0.05 * fig + noise(seed + 9, 2, 60) * 0.035
    return save(name, metres, h, c, rough)


# ------------------------------------------------------------------ masonry
def layout(rows, per_row, seed, jitter, shift=0.5):
    """Running bond: brick id, distance to the joint in units of one course height (warped edges)."""
    wob = noise(seed, 3, 40) * jitter
    wob2 = noise(seed + 1, 3, 40) * jitter
    yy = (Y * rows + wob) % rows
    row = np.minimum(yy.astype(int), rows - 1)
    fy = yy - row
    r = rng(seed + 2)
    n = np.array([per_row] * rows)
    off = np.array([(i % 2) * shift for i in range(rows)]) + r.uniform(-0.12, 0.12, rows)
    # uneven brick lengths: move every joint a little
    move = r.uniform(-0.13, 0.13, (rows, per_row + 1))
    move[:, per_row] = move[:, 0]
    xx = (X * n[row] + off[row] + wob2 * per_row / rows) % per_row
    col = np.minimum(xx.astype(int), per_row - 1)
    fx = xx - col
    left, right = move[row, col], move[row, col + 1]
    before, after = fx < left, fx > 1 + right
    col2 = np.where(before, (col - 1) % per_row, np.where(after, (col + 1) % per_row, col))
    dl = np.where(before, -(fx - left), np.where(after, fx - 1 - right, np.minimum(fx - left, 1 + right - fx)))
    aspect = rows / per_row                       # length of a brick in course heights
    d = np.minimum(np.minimum(fy, 1 - fy), dl * aspect)
    return row * per_row + col2, d


def bricks(name="Bricks", metres=2.0, seed=300):
    """Old hand-made cellar bricks: 25 courses of 8 cm would be too fine, 20 courses of 10 cm."""
    rows, per = 20, 8
    ids, d = layout(rows, per, seed, 0.035)
    rough_edge = noise(seed + 10, 12, 200, 1.9) * 0.02
    body = step(0.055, 0.135, d + rough_edge)
    chip = step(0.72, 0.8, u01(noise(seed + 11, 8, 120, 1.8))) * (1 - step(0.12, 0.34, d))
    body = body * (1 - chip * 0.85)
    tone = pick(seed + 12, ids, 0, 1)
    burnt = (pick(seed + 13, ids, 0, 1) > 0.86).astype(np.float32)
    soft = blur(np.clip(d, 0, 0.35) / 0.35, 2)
    pits = step(0.70, 0.86, u01(noise(seed + 14, 40, 400, 0.8)))
    grit = noise(seed + 15, 60, 512, 0.6)
    c = mix(srgb(0.60, 0.50, 0.44), srgb(0.80, 0.66, 0.55), tone)
    c = mix(c, srgb(0.40, 0.36, 0.35), burnt * 0.8)
    c = c * (1 + 0.055 * grit[..., None] + 0.10 * noise(seed + 16, 4, 60)[..., None])
    c = mix(c, c * 0.6, pits * 0.7)
    mortar = srgb(0.55, 0.52, 0.47) * (1 + 0.09 * grit[..., None])
    c = mix(mortar * 0.82, c, body)
    # salts and soot, damp climbing in patches
    salt = step(0.66, 0.92, u01(noise(seed + 17, 2, 50, 1.9))) * u01(noise(seed + 18, 20, 300, 1))
    damp = step(0.48, 0.95, u01(noise(seed + 19, 1, 120, 2.0)))
    c = mix(c, srgb(0.86, 0.85, 0.82), salt * 0.5)
    c = c * (1 - 0.08 * damp[..., None])
    c = mix(c, srgb(0.27, 0.30, 0.20), damp * (1 - body) * 0.2)
    h = body * 10.0 * (0.72 + 0.28 * soft) + pick(seed + 20, ids, -1.6, 1.6) * body - pits * 1.1 + grit * 0.22 \
        + (1 - body) * noise(seed + 21, 15, 200) * 0.6
    rough = 0.88 - 0.24 * damp - 0.04 * body + 0.05 * pits
    return save(name, metres, h, c, rough)


def flagstones(name="Flagstones", metres=2.0, seed=400):
    """Worn stone slabs of the cellar floor, about 50 x 40 cm."""
    rows, per = 5, 4
    ids, d = layout(rows, per, seed, 0.03, 0.45)
    mm = d * metres * 1000 / rows
    body = step(4, 11, mm + noise(seed + 10, 8, 160, 2.0) * 2.0)
    tone = pick(seed + 11, ids, 0.80, 1.12)
    layer = noise(seed + 12, 2, 300, 1.9)
    pits = step(0.72, 0.9, u01(noise(seed + 13, 30, 400, 0.9)))
    crack = cracks(seed + 14, 9, 0.006, 26) * (pick(seed + 15, ids, 0, 1) > 0.55) * body
    wet = step(0.45, 0.85, u01(noise(seed + 16, 1, 120, 2.0)))
    c = mix(srgb(0.58, 0.56, 0.52), srgb(0.76, 0.735, 0.68), u01(layer)) * tone[..., None]
    c = c * (1 + 0.05 * noise(seed + 17, 50, 512, 0.5)[..., None])
    c = mix(c, srgb(0.38, 0.35, 0.30), pits * 0.5)
    c = mix(srgb(0.25, 0.22, 0.18) * (1 + 0.15 * noise(seed + 18, 20, 300, 0.8)[..., None]), c, body)
    c = mix(c, srgb(0.12, 0.11, 0.10), crack * 0.85)
    c = c * (1 - 0.24 * wet[..., None])
    crown = np.clip(mm / 110, 0, 1) ** 0.5
    h = body * (4.2 + 1.6 * crown) + layer * 0.75 * body + pick(seed + 19, ids, -1.2, 1.2) * body - pits * 0.7 - crack * 2.2 \
        + (1 - body) * noise(seed + 20, 15, 200) * 0.8
    rough = 0.80 - 0.50 * wet * (0.55 + 0.45 * u01(-layer)) - 0.10 * crown * body + 0.08 * pits
    return save(name, metres, h, c, rough)


def rock(name="Rock", metres=2.0, seed=500):
    """Rough hewn stone of vault and crypt: facets, tool marks, fissures."""
    d1, d2, idx = cells(seed, 42, 34, seed + 1)
    facet = pick(seed + 2, idx, -1, 1) * (X - 0.5) * 0 + blur(pick(seed + 3, idx, -1, 1), 9)
    big = noise(seed + 4, 1, 256, 2.3)
    fine = noise(seed + 5, 40, 512, 1.0)
    ridge = 1 - np.abs(noise(seed + 6, 3, 200, 2.0)) * 0.6
    fissure = cracks(seed + 7, 26, 0.007, 40) * step(0.35, 0.7, u01(noise(seed + 8, 2, 12)))
    tool = np.sin((Y * 60 + noise(seed + 9, 2, 20) * 1.2) * 2 * np.pi) * step(0.55, 0.8, u01(noise(seed + 10, 2, 10)))
    damp = step(0.45, 0.95, u01(noise(seed + 11, 1, 120, 2.0, ax=1.8)))
    c = mix(srgb(0.46, 0.44, 0.41), srgb(0.75, 0.72, 0.66), u01(big * 0.7 + facet * 0.6 + fine * 0.35))
    c = mix(c, srgb(0.60, 0.50, 0.38), step(0.62, 0.9, u01(noise(seed + 12, 3, 80))) * 0.4)
    c = mix(c, srgb(0.10, 0.095, 0.09), fissure * 0.85)
    c = c * (1 - 0.26 * damp[..., None])
    h = big * 4.2 + facet * 3.0 + ridge * 2.0 + fine * 0.45 + tool * 0.35 - fissure * 5
    rough = 0.90 - 0.45 * damp + 0.03 * fine
    return save(name, metres, h, c, rough)


def plaster(name="Plaster", metres=2.0, seed=600):
    """Aged lime plaster: trowel waves, hairline cracks, water stains, patches down to the undercoat."""
    trowel = noise(seed, 2, 40, 2.2)
    fine = noise(seed + 1, 60, 512, 0.7)
    mask = u01(noise(seed + 2, 2, 120, 2.0))
    gone = step(0.835, 0.85, mask)
    lip = step(0.815, 0.835, mask) * (1 - gone)
    crack = cracks(seed + 3, 16, 0.0035, 46) * step(0.4, 0.6, u01(noise(seed + 4, 1, 8)))
    # a water stain has a crisp brown rim where the last tide dried
    stain = u01(noise(seed + 5, 1, 20, 2.8))
    inside = step(0.56, 0.62, stain)
    rim = np.exp(-((stain - 0.575) / 0.014) ** 2)
    c = mix(srgb(0.80, 0.78, 0.73), srgb(0.90, 0.885, 0.84), u01(trowel * 0.8 + fine * 0.3))
    c = mix(c, c * srgb(0.86, 0.79, 0.66), inside * 0.45)
    c = mix(c, srgb(0.52, 0.42, 0.29), rim * 0.28)
    c = mix(c, srgb(0.62, 0.55, 0.46) * (1 + 0.10 * noise(seed + 6, 30, 400, 0.8)[..., None]), gone)
    c = mix(c, srgb(0.22, 0.20, 0.18), crack * 0.8)
    c = mix(c, srgb(0.33, 0.33, 0.29), step(0.70, 0.95, u01(noise(seed + 7, 6, 200, 1.4))) * inside * 0.6)  # mould
    h = trowel * 0.55 + fine * 0.05 - gone * 2.8 + gone * noise(seed + 8, 20, 300, 1) * 0.45 + lip * 0.25 - crack * 1.0
    rough = 0.86 + 0.06 * gone - 0.12 * inside
    return save(name, metres, h, c, rough)


def tiles(name="Tiles", metres=2.0, seed=700):
    """Chequered marble floor, 25 cm tiles."""
    n = 8
    tx, ty = np.minimum((X * n).astype(int), n - 1), np.minimum((Y * n).astype(int), n - 1)
    fx, fy = X * n - tx, Y * n - ty
    ids = ty * n + tx
    mm = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy)) * metres * 1000 / n
    body = step(1.0, 2.2, mm + noise(seed, 20, 200) * 0.18)
    corner = np.hypot(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy)) * metres * 1000 / n
    broken = (corner < pick(seed + 1, ids, -60, 34) + noise(seed + 2, 10, 120) * 4).astype(np.float32)
    dark = ((tx + ty) % 2).astype(np.float32)
    # marble veins, moved per tile so that no two match
    veins = np.abs(noise(seed + 3, 1, 160, 2.2))
    veins2 = np.abs(noise(seed + 4, 2, 200, 2.0))
    iy, ix = (Y * S).astype(int), (X * S).astype(int)
    oy, ox = pick(seed + 5, ids, 0, S).astype(int), pick(seed + 6, ids, 0, S).astype(int)
    v = np.exp(-veins[(iy + oy) % S, (ix + ox) % S] * 16) + 0.6 * np.exp(-veins2[(iy + ox) % S, (ix + oy) % S] * 22)
    cloud = u01(noise(seed + 7, 2, 100, 2.2)[(iy + oy) % S, (ix + ox) % S])
    light = mix(srgb(0.84, 0.82, 0.77), srgb(0.93, 0.915, 0.87), cloud)
    light = mix(light, srgb(0.50, 0.48, 0.45), np.clip(v, 0, 1) * 0.42)
    black = mix(srgb(0.17, 0.165, 0.16), srgb(0.27, 0.26, 0.25), cloud)
    black = mix(black, srgb(0.66, 0.64, 0.60), np.clip(v, 0, 1) * 0.42)
    c = mix(light, black, dark) * pick(seed + 8, ids, 0.90, 1.05)[..., None]
    crack = cracks(seed + 9, 12, 0.0028, 20) * (pick(seed + 10, ids, 0, 1) > 0.62)
    grime = np.clip(blur(1 - body, 7) * 1.3, 0, 1) * u01(noise(seed + 11, 3, 80)) + step(0.62, 0.92, u01(noise(seed + 12, 1, 60, 2))) * 0.4
    c = mix(c, srgb(0.36, 0.32, 0.26), np.clip(grime * 0.45, 0, 1))
    solid = body * (1 - broken)
    c = mix(srgb(0.27, 0.25, 0.22) * (1 + 0.12 * noise(seed + 13, 30, 400, 0.6)[..., None]), c, solid)
    c = mix(c, srgb(0.10, 0.09, 0.08), crack * 0.85)
    tilt = (fx - 0.5) * pick(seed + 14, ids, -0.35, 0.35) + (fy - 0.5) * pick(seed + 15, ids, -0.35, 0.35)
    h = solid * (1.5 + tilt) - crack * 0.6 - broken * 1.6 + noise(seed + 16, 2, 14) * 0.05
    scuff = step(0.5, 0.85, u01(noise(seed + 17, 2, 120, 1.7)))
    rough = mix(0.9, 0.20 + 0.20 * scuff + 0.35 * np.clip(grime, 0, 1), solid)
    return save(name, metres, h, c, rough)


# ------------------------------------------------------------------ walls and cloth
def wallpaper(name="Wallpaper", metres=1.0, seed=800):
    """Damask: ogee lattice with a palmette in every cell (half drop), aged, stained, lifting at the seams."""
    cols, rows_ = 4, 2  # motifs per tile (25 cm wide, 50 cm high)
    motif = np.full((S, S), 9.0, np.float32)
    for shift in (0, 1):
        px = ((X * cols + 0.5 * shift) % 1.0 - 0.5)
        py = ((Y * rows_ + 0.5 * shift) % 1.0 - 0.5) * -2.0  # up is positive, cell is twice as high
        ax = np.abs(px)
        ang = np.arctan2(ax, py)                            # 0 = straight up
        rad = np.hypot(ax, py)
        # palmette: pointed leaves fanning out from a stem
        leaves = rad - (0.27 + 0.105 * np.abs(np.cos(ang * 3.5)) ** 0.7 - 0.085 * ang)
        inner = rad - (0.12 + 0.05 * np.abs(np.cos(ang * 3.5)) ** 0.7)
        d = np.maximum(leaves, -np.maximum(inner, -(rad - 0.06)))
        # scrolls to both sides below, a bud above
        sx, sy = ax - 0.175, py + 0.38
        sr, sa = np.hypot(sx, sy), np.arctan2(sy, sx)
        scroll = np.abs(sr - (0.045 + 0.018 * (sa + np.pi))) - 0.017
        scroll = np.where(sr < 0.17, scroll, 9)
        stem = np.maximum(ax - 0.014 - 0.01 * np.cos(py * 9), np.abs(py + 0.36) - 0.24)
        bud = np.hypot(ax * 1.9, (py - 0.62)) - 0.13 * (1 - 0.35 * np.sign(py - 0.62) * np.abs(py - 0.62) / 0.13)
        motif = np.minimum.reduce([motif, d, scroll, stem, bud])
        # ogee frame around the motif
        w = 0.25 + 0.215 * np.cos(np.clip(py, -1, 1) * np.pi)
        frame = np.abs(ax - w) - 0.0125
        motif = np.minimum(motif, frame)
    pat = 1 - step(-0.004, 0.006, motif)
    worn = u01(noise(seed + 1, 3, 200, 1.6))
    pat = pat * step(0.18, 0.42, worn + 0.12)
    paper = noise(seed + 2, 60, 512, 0.5)
    thread = np.sin(Y * 256 * 2 * np.pi) * 0.5
    c = mix(srgb(0.93, 0.905, 0.85), srgb(0.70, 0.675, 0.625), pat)
    c = c * (1 + 0.018 * paper[..., None] + 0.05 * noise(seed + 3, 1, 12, 2)[..., None])
    # water running down: stretched vertically, with tide lines
    st = u01(noise(seed + 4, 1, 40, 2.5, ay=2.6))
    wet = step(0.58, 0.68, st)
    rim = np.exp(-((st - 0.60) / 0.012) ** 2)
    c = mix(c, c * srgb(0.80, 0.70, 0.54), wet * 0.22)
    c = mix(c, srgb(0.42, 0.33, 0.22), rim * 0.12)
    foxing = step(0.80, 0.92, u01(noise(seed + 5, 25, 200, 1.0))) * step(0.45, 0.7, u01(noise(seed + 6, 1, 10)))
    c = mix(c, srgb(0.52, 0.40, 0.26), foxing * 0.45)
    # torn away in a few places: undercoat shows
    tear = u01(noise(seed + 7, 2, 90, 2.0, ay=1.6))
    gone = step(0.95, 0.957, tear)
    curl = step(0.92, 0.95, tear) * (1 - gone)
    c = mix(c, srgb(0.70, 0.64, 0.56) * (1 + 0.08 * noise(seed + 8, 30, 300, 1)[..., None]), gone)
    c = mix(c, c * 1.08, curl)
    # seams of the 50 cm wide strips
    sm = np.abs((X * 2) % 1.0 - 0.0)
    seam = 1 - step(0.0, 0.0035, np.minimum(sm, 1 - sm))
    c = c * (1 - 0.38 * seam[..., None])
    bubble = np.clip(noise(seed + 9, 2, 14, 1.5), 0.6, None)
    h = pat * 0.16 + paper * 0.022 + thread * 0.018 + curl * 1.0 - gone * 0.5 + bubble * 0.45 - seam * 0.35
    rough = mix(0.74, 0.50, pat) + 0.16 * gone - 0.10 * wet * (1 - gone)
    return save(name, metres, h, c, rough)


def weave(n, over=2):
    """Plain weave with n threads per tile: height 0..1 and which thread is on top."""
    u, v = X * n, Y * n
    iu, iv = u.astype(int), v.astype(int)
    fu, fv = u - iu - 0.5, v - iv - 0.5
    warp_up = ((iu + iv) % 2) == 0
    roundness = lambda f: np.sqrt(np.clip(1 - (f * 2 * 0.96) ** 2, 0, 1))
    a = roundness(fu) * (0.55 + 0.45 * np.cos(fv * np.pi))
    b = roundness(fv) * (0.55 + 0.45 * np.cos(fu * np.pi))
    return np.where(warp_up, a, b).astype(np.float32), warp_up, iu, iv


def fabric(name="Fabric", metres=0.25, seed=900):
    n = 96
    t, top, iu, iv = weave(n)
    r = rng(seed)
    yarn = np.where(top, r.uniform(0.86, 1.08, n + 1)[iu], r.uniform(0.86, 1.08, n + 1)[iv]).astype(np.float32)
    lint = u01(noise(seed + 1, 30, 512, 0.6))
    fold = noise(seed + 2, 1, 6, 2)
    stain = step(0.62, 0.8, u01(noise(seed + 3, 1, 24, 2.4)))
    c = srgb(0.86, 0.85, 0.83) * ((0.62 + 0.42 * t) * yarn * (0.92 + 0.14 * lint))[..., None]
    c = mix(c, c * srgb(0.80, 0.73, 0.62), stain * 0.12)
    h = t * 0.42 + fold * 0.10 + noise(seed + 4, 80, 512, 0.4) * 0.03
    return save(name, metres, h, c, 0.90 - 0.07 * t, detail=0.7)


def workwear(name="Workwear", metres=0.5, seed=1000):
    """Heavy cotton twill of the jackets, soft creases, rubbed and dirty."""
    n = 128
    dia = np.abs((((X + Y) * n) % 1.0) * 2 - 1)
    cross = np.abs(((X * n * 2) % 1.0) * 2 - 1)
    twill = step(0.12, 0.8, dia) * (0.8 + 0.2 * cross)
    crease = 1 - np.clip(np.abs(noise(seed, 2, 24, 2.0)) * 2.6, 0, 1)
    crease = blur(crease, 5)
    soft = noise(seed + 1, 1, 10, 2.2)
    rub = step(0.55, 0.85, u01(noise(seed + 2, 2, 60, 1.8)))
    dirt = step(0.60, 0.9, u01(noise(seed + 3, 1, 80, 1.9)))
    c = srgb(0.80, 0.80, 0.785) * (0.80 + 0.22 * twill[..., None]) * (1 + 0.035 * noise(seed + 4, 40, 512, 0.6)[..., None])
    c = mix(c, c * 1.16, rub * 0.7 + crease * 0.25)
    c = mix(c, srgb(0.34, 0.31, 0.26), dirt * 0.32)
    h = twill * 0.16 + crease * 1.1 + soft * 1.1
    return save(name, metres, h, c, 0.86 - 0.08 * rub + 0.05 * dirt, detail=0.8)


# ------------------------------------------------------------------ metal
def rust(name="Rust", metres=1.0, seed=1100):
    """Blackened iron with rust eating through the coating."""
    n1 = u01(noise(seed, 2, 300, 1.8) * 0.8 + noise(seed + 1, 30, 400, 1) * 0.35)
    r = step(0.50, 0.66, n1)
    deep = step(0.64, 0.86, n1)
    grit = noise(seed + 2, 60, 512, 0.6)
    scratch = step(0.90, 0.985, u01(noise(seed + 3, 4, 512, 0.2, ax=22, ay=1)))
    iron = srgb(0.60, 0.60, 0.61) * (1 + 0.06 * noise(seed + 4, 2, 60)[..., None])
    iron = mix(iron, srgb(0.86, 0.86, 0.86), scratch * 0.6)
    orange = mix(srgb(0.60, 0.35, 0.20), srgb(0.40, 0.235, 0.16), u01(noise(seed + 5, 5, 200, 1.4) + grit * 0.3))
    c = mix(iron, orange, r)
    c = c * (1 + 0.07 * grit[..., None] * r[..., None])
    h = r * 0.30 + deep * 0.5 * u01(grit) + noise(seed + 6, 1, 8, 2) * 0.25 - scratch * 0.05 + r * grit * 0.10
    metal = (1 - r) * 0.75
    rough = mix(0.40 + 0.05 * noise(seed + 7, 3, 80), 0.88, r) - scratch * 0.08
    return save(name, metres, h, c, rough, metal)


def brass(name="Brass", metres=0.5, seed=1200):
    tarnish = step(0.35, 1.0, u01(noise(seed, 2, 200, 1.7)))
    scratch = step(0.86, 0.98, u01(noise(seed + 1, 8, 512, 0.2, ax=16, ay=1)))
    c = mix(srgb(0.95, 0.93, 0.88), srgb(0.55, 0.50, 0.42), tarnish)
    c = mix(c, srgb(0.42, 0.52, 0.44), step(0.80, 0.95, u01(noise(seed + 2, 4, 160, 1.5))) * 0.55)
    h = noise(seed + 3, 2, 20, 2) * 0.10 + tarnish * 0.03 - scratch * 0.03
    return save(name, metres, h, c, 0.24 + 0.34 * tarnish + 0.10 * scratch, 0.85 - 0.45 * tarnish)


# ------------------------------------------------------------------ bodies
def flesh(name="Flesh", metres=0.5, seed=1300):
    """Dead, waxy skin of the Hollow: mottled, veined, dry wrinkles, dirt in every fold."""
    mott = noise(seed, 2, 60, 1.8)
    blot = step(0.55, 0.85, u01(noise(seed + 1, 2, 40, 2.0)))
    v1 = np.exp(-np.abs(noise(seed + 2, 2, 60, 2.6)) * 26) * step(0.35, 0.65, u01(noise(seed + 3, 1, 10)))
    v2 = np.exp(-np.abs(noise(seed + 4, 4, 90, 2.4)) * 30) * step(0.4, 0.7, u01(noise(seed + 5, 1, 12)))
    vein = blur(np.clip(v1 + 0.7 * v2, 0, 1), 1.6)
    d1, d2, _ = cells(seed + 6, 9000, 6, seed + 7)
    skinlines = 1 - step(0, 0.0035, d2 - d1)
    wrinkle = 1 - np.clip(np.abs(noise(seed + 8, 5, 120, 1.9, ax=3.0)) * 2.4, 0, 1)
    dirt = step(0.55, 1.0, u01(noise(seed + 9, 1, 160, 1.7)))
    c = mix(srgb(0.78, 0.73, 0.67), srgb(0.90, 0.87, 0.81), u01(mott))
    c = mix(c, srgb(0.55, 0.42, 0.44), blot * 0.42)                 # livor mortis
    c = mix(c, srgb(0.34, 0.35, 0.45), vein * 0.55)
    c = mix(c, srgb(0.45, 0.38, 0.32), wrinkle * 0.30)
    c = mix(c, srgb(0.23, 0.19, 0.155), dirt * 0.62)
    c = c * (1 - 0.10 * skinlines[..., None])
    h = -skinlines * 0.09 - wrinkle * 0.42 + vein * 0.42 + mott * 0.16
    rough = 0.56 + 0.10 * u01(mott) + 0.22 * dirt - 0.06 * vein
    return save(name, metres, h, c, rough)


def skin(name="Skin", metres=0.25, seed=1400):
    d1, d2, _ = cells(seed, 14000, 4, seed + 1)
    pores = 1 - step(0.0008, 0.0030, d1)
    lines = 1 - step(0, 0.0028, d2 - d1)
    red = u01(noise(seed + 2, 2, 60, 1.8))
    c = mix(srgb(0.99, 0.90, 0.86), srgb(0.93, 0.955, 0.93), red) * (1 - 0.07 * pores[..., None])
    c = mix(c, c * srgb(0.80, 0.70, 0.62), step(0.84, 0.95, u01(noise(seed + 3, 30, 160, 1))) * 0.35)  # freckles
    c = c * (1 + 0.02 * noise(seed + 4, 4, 200)[..., None])
    h = -pores * 0.045 - lines * 0.018 + noise(seed + 5, 2, 20) * 0.03
    return save(name, metres, h, c, 0.50 + 0.10 * red + 0.06 * pores)


def hair(name="Hair", metres=0.25, seed=1500):
    """Strands along v."""
    strand = noise(seed, 30, 512, 0.5, ax=1, ay=40)
    clump = noise(seed + 1, 4, 40, 1.4, ax=1, ay=9)
    t = u01(strand * 0.75 + clump * 0.65)
    c = srgb(0.92, 0.90, 0.88) * (0.42 + 0.68 * t[..., None])
    return save(name, metres, strand * 0.10 + clump * 0.35, c, 0.50 + 0.12 * (1 - t), ao_strength=1.0)


def porcelain(name="Porcelain", metres=0.25, seed=1600):
    """Glazed doll face: craquelure with dirt drawn into the lines."""
    fine = cracks(seed, 700, 0.0016, 5) * step(0.30, 0.65, u01(noise(seed + 1, 1, 8)))
    main = cracks(seed + 2, 24, 0.0022, 26) * step(0.35, 0.6, u01(noise(seed + 3, 1, 6)))
    grime = step(0.60, 0.92, u01(noise(seed + 4, 1, 60, 2.0)))
    c = mix(srgb(0.96, 0.945, 0.915), srgb(0.90, 0.87, 0.81), u01(noise(seed + 5, 1, 30)))
    c = mix(c, srgb(0.58, 0.48, 0.36), np.clip(blur(main, 5) * 0.9 + fine * 0.42, 0, 1) * 0.7)
    c = mix(c, srgb(0.16, 0.12, 0.09), main * 0.85)
    c = mix(c, srgb(0.62, 0.54, 0.42), grime * 0.34)
    h = -main * 0.12 - fine * 0.018 + noise(seed + 6, 1, 6) * 0.04
    return save(name, metres, h, c, 0.14 + 0.34 * grime + 0.4 * main)


# ------------------------------------------------------------------ rest
def paper(name="Paper", metres=0.25, seed=1700):
    lines = 14
    r = rng(seed)
    fy = (Y * lines) % 1.0
    row = np.minimum((Y * lines).astype(int), lines - 1)
    # illegible handwriting: a wandering pen line per row with gaps between words
    pen = 0.45 + 0.20 * np.sin(X * 2 * np.pi * 46 + noise(seed + 1, 4, 60) * 2.2) * u01(noise(seed + 2, 10, 90, 1)) * 1.6
    word = (np.sin(X * 2 * np.pi * r.integers(4, 9, lines)[row] + r.uniform(0, 6, lines)[row]) > -0.72)
    ends = (X > 0.09) & (X < r.uniform(0.62, 0.92, lines)[row])
    ink = (1 - step(0.035, 0.085, np.abs(fy - pen))) * word * ends
    age = u01(noise(seed + 3, 1, 40, 2.2))
    c = mix(srgb(0.95, 0.91, 0.80), srgb(0.80, 0.71, 0.54), step(0.45, 0.85, age))
    c = c * (1 + 0.02 * noise(seed + 4, 60, 512, 0.5)[..., None])
    c = mix(c, srgb(0.17, 0.12, 0.10), ink * 0.86)
    crease = 1 - step(0, 0.004, np.abs(X - 0.5)) + 1 - step(0, 0.004, np.abs(Y - 0.5))
    c = c * (1 - 0.14 * np.clip(crease, 0, 1)[..., None])
    return save(name, metres, noise(seed + 5, 2, 30) * 0.12 - np.clip(crease, 0, 1) * 0.12, c, 0.88)


def macro(name="Macro", metres=7.0, seed=1900):
    """Large soft light/dark clouds around mid grey, multiplied over walls and floors so that the
    smaller tiles do not visibly repeat. Only the colour map is used."""
    n = noise(seed, 1, 60, 2.0)
    path = os.path.join(OUT, name + "_Color.jpg")
    c = np.clip(0.5 + n * 0.062, 0, 1)[..., None] * srgb(1.0, 0.995, 0.985)
    os.makedirs(OUT, exist_ok=True)
    Image.fromarray(np.round(c * 255).astype(np.uint8)).resize((512, 512), Image.LANCZOS).save(path, quality=92, subsampling=0)
    return name


def ground(name="Ground", metres=2.0, seed=1800):
    """Bare wet earth with stones and rotting leaves outside the house."""
    d1, d2, idx = cells(seed, 1300, 8, seed + 1)
    stone = (1 - step(0.004, 0.0105, d1)) * (pick(seed + 2, idx, 0, 1) > 0.6)
    soil = noise(seed + 3, 2, 512, 1.6)
    e1, e2, li = cells(seed + 4, 900, 16, seed + 5)
    leaf = (step(0.004, 0.007, e2 - e1)) * (pick(seed + 6, li, 0, 1) > 0.62)
    wet = step(0.5, 0.75, u01(noise(seed + 7, 1, 10, 2.4)))
    c = mix(srgb(0.44, 0.38, 0.31), srgb(0.70, 0.62, 0.52), u01(soil))
    leafc = mix(srgb(0.62, 0.44, 0.26), srgb(0.42, 0.33, 0.24), pick(seed + 8, li, 0, 1))
    c = mix(c, leafc, leaf * 0.7)
    c = mix(c, srgb(0.72, 0.70, 0.66) * pick(seed + 9, idx, 0.7, 1.1)[..., None], stone)
    c = c * (1 - 0.34 * wet[..., None])
    h = soil * 3.2 + stone * 9 + leaf * 2.0
    return save(name, metres, h, c, 0.92 - 0.42 * wet)


SURFACES = {f.__defaults__[0]: f for f in (
    wood_floor, wood, bricks, flagstones, rock, plaster, tiles, wallpaper, fabric, workwear, rust, brass,
    flesh, skin, hair, porcelain, paper, ground, macro)}


def run(name):
    return SURFACES[name]()


if __name__ == "__main__":
    names = sys.argv[1:] or list(SURFACES)
    with Pool(min(4, os.cpu_count() or 1)) as pool:
        for line in pool.imap(run, names):
            print(line, flush=True)
