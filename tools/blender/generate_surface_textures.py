"""Génère les textures PBR originales de beam-mg (passe art 2C).

Utilisation (Blender headless, reproductible) :
    Blender -b --python tools/blender/generate_surface_textures.py

Sortie : Assets/_Project/Resources/BeamMG/Textures/*.png
  - rally_paint_{albedo,normal,mask}.png   peinture bleu rally (voiture)
  - rubber_{albedo,normal,mask}.png        pneu (bande de roulement + flancs)
  - rim_metal_{albedo,normal,mask}.png     jante aluminium brossé
  - brake_steel_{albedo,normal,mask}.png   disque de frein acier usiné
  - caliper_red_albedo.png                 étrier peint rouge
  - interior_fabric_{albedo,normal,mask}.png  tissu sombre intérieur

Toutes les images sont procédurales (bruit périodique + motifs), sans aucune
texture ou image tierce. Les masques suivent la convention URP Lit :
R = metallic, G/B = 1, A = smoothness.
"""

import os

import bpy
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Resources", "BeamMG", "Textures")


def periodic_noise(width, height, seed, freqs=(1, 2, 3, 5, 8, 13), anisotropy=1.0):
    """Bruit périodique tileable (somme d'ondes sinusoïdales entières)."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:height, 0:width].astype(np.float32)
    u = x / width
    v = y / height
    out = np.zeros((height, width), dtype=np.float32)
    for _ in range(24):
        kx = int(rng.integers(-freqs[-1], freqs[-1] + 1))
        ky = int(rng.integers(-freqs[-1], freqs[-1] + 1))
        if kx == 0 and ky == 0:
            continue
        if abs(kx) not in freqs and abs(ky) not in freqs:
            continue
        if rng.random() < 0.5 * (1.0 - anisotropy):
            kx = 0
        amp = 1.0 / (abs(kx) + abs(ky)) ** 0.85
        phase = rng.uniform(0.0, 2.0 * np.pi)
        out += amp * np.sin(2.0 * np.pi * (kx * u + ky * v) + phase)
    out -= out.mean()
    out /= max(out.std(), 1e-6)
    return out


def normal_from_height(height, strength):
    """Normal map OpenGL (R=+X, G=+Y, B=+Z) à partir d'une hauteur tileable."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5
    nx = -dx * strength
    ny = -dy * strength
    nz = np.ones_like(height)
    length = np.sqrt(nx * nx + ny * ny + nz * nz)
    nx /= length
    ny /= length
    nz /= length
    rgb = np.stack((nx * 0.5 + 0.5, ny * 0.5 + 0.5, nz * 0.5 + 0.5), axis=-1)
    return np.clip(rgb, 0.0, 1.0).astype(np.float32)


def save_png(filename, rgb, alpha=None):
    """Sauvegarde une image (h, w, 3) + alpha optionnel en PNG via Blender."""
    os.makedirs(OUT_DIR, exist_ok=True)
    rgb = np.clip(rgb, 0.0, 1.0).astype(np.float32)
    height, width = rgb.shape[:2]
    if alpha is not None:
        rgba = np.concatenate((rgb, np.clip(alpha, 0.0, 1.0)[..., None]), axis=-1)
    else:
        rgba = np.ones((height, width, 4), dtype=np.float32)
        rgba[..., :3] = rgb
    # Blender stocke les pixels de bas en haut : on inverse les lignes.
    rgba = rgba[::-1].copy()
    image = bpy.data.images.new(filename, width=width, height=height, alpha=True)
    image.colorspace_settings.name = "sRGB"
    image.pixels.foreach_set(rgba.ravel())
    path = os.path.join(OUT_DIR, filename)
    image.filepath_raw = path
    image.file_format = "PNG"
    image.save()
    bpy.data.images.remove(image)
    size_kb = os.path.getsize(path) / 1024.0
    print(f"texture {filename}: {width}x{height} ({size_kb:.0f} KiB)")


def colorize(value, color):
    value = value[..., None]
    return np.clip(color[None, None, :] + value, 0.0, 1.0).astype(np.float32)


def build_rally_paint():
    size = 512
    coarse = periodic_noise(size, size, 11, freqs=(1, 2, 3, 5))
    fine = periodic_noise(size, size, 12, freqs=(8, 13, 21, 34))
    rng = np.random.default_rng(13)
    flakes = rng.random((size, size)).astype(np.float32)
    flake_mask = (flakes > 0.988).astype(np.float32)
    flake_halo = (flakes > 0.965).astype(np.float32) * 0.35

    base = np.array([0.315, 0.495, 0.775], dtype=np.float32)
    albedo = np.empty((size, size, 3), dtype=np.float32)
    albedo[...] = base[None, None, :]
    albedo += (coarse * 0.012 + fine * 0.008)[..., None]
    albedo += (flake_mask * 0.10 + flake_halo * 0.025)[..., None] * np.array(
        [0.8, 0.9, 1.0], dtype=np.float32)
    # Légère profondeur de vernis (variation bleue).
    albedo[..., 2] += coarse * 0.008
    save_png("rally_paint_albedo.png", albedo)

    height = periodic_noise(size, size, 14, freqs=(5, 8, 13, 21)) * 0.45 + fine * 0.20
    save_png("rally_paint_normal.png", normal_from_height(height, 0.12))

    metallic = np.clip(0.30 + flake_mask * 0.30 + coarse * 0.03, 0.0, 1.0)
    smoothness = np.clip(0.60 + fine * 0.02 + coarse * 0.015, 0.0, 1.0)
    mask = np.ones((size, size, 4), dtype=np.float32)
    mask[..., 0] = metallic
    mask[..., 3] = smoothness
    save_png("rally_paint_mask.png", mask[..., :3], alpha=mask[..., 3])


def build_rubber():
    width, height = 512, 256
    # u = 4 tours de circonférence (voir tire.obj), v = section du pneu.
    y, x = np.mgrid[0:height, 0:width].astype(np.float32)
    u = x / width
    v = y / height
    noise = periodic_noise(width, height, 21, freqs=(2, 5, 9, 17))
    fine = periodic_noise(width, height, 22, freqs=(17, 29, 43))

    # Bande de roulement : v ~ 0.31..0.63 ; flancs de part et d'autre.
    tread_mask = np.clip(1.0 - np.abs(v - 0.47) / 0.17, 0.0, 1.0)
    tread_mask = np.clip(tread_mask * 4.0, 0.0, 1.0)

    # Rainures circonférentielles + pavés en chevron.
    groove_circ = np.exp(-((v - 0.405) / 0.018) ** 2) + np.exp(-((v - 0.535) / 0.018) ** 2)
    chevron = np.abs(np.sin(2.0 * np.pi * (u * 8.0 + np.abs(v - 0.47) * 5.2)))
    groove_chev = np.clip((chevron - 0.82) / 0.18, 0.0, 1.0)
    # Entailles latérales sur les pavés.
    sipe = np.clip((np.abs(np.sin(2.0 * np.pi * (u * 16.0 + v * 1.4))) - 0.92) / 0.08, 0.0, 1.0)
    groove = np.clip((groove_circ * 0.9 + groove_chev * 0.75 + sipe * 0.35) * tread_mask, 0.0, 1.0)

    # Flancs : stries concentriques discrètes.
    sidewall = (1.0 - tread_mask)
    ribs = 0.5 + 0.5 * np.sin(2.0 * np.pi * (v * 34.0))
    side_height = sidewall * ribs * 0.35

    albedo = np.empty((height, width, 3), dtype=np.float32)
    base = np.array([0.070, 0.070, 0.078], dtype=np.float32)
    albedo[...] = base[None, None, :]
    albedo += (noise * 0.006 + fine * 0.004)[..., None]
    albedo *= (1.0 - groove * 0.55)[..., None]
    albedo += (sidewall * (ribs - 0.5) * 0.006)[..., None]
    # Poussière légère dans les rainures.
    dust = groove * np.clip(0.5 + noise * 0.5, 0.0, 1.0) * 0.012
    albedo += dust[..., None] * np.array([1.0, 0.86, 0.70], dtype=np.float32) * 1.8
    save_png("rubber_albedo.png", albedo)

    height_map = (tread_mask * (1.0 - groove * 0.85) + side_height +
                  (noise * 0.04) * tread_mask)
    save_png("rubber_normal.png", normal_from_height(height_map, 5.0))

    mask = np.ones((height, width, 4), dtype=np.float32)
    mask[..., 0] = 0.0
    mask[..., 3] = np.clip(0.24 - groove * 0.10 + noise * 0.02, 0.05, 0.4)
    save_png("rubber_mask.png", mask[..., :3], alpha=mask[..., 3])


def build_rim_metal():
    size = 256
    streaks = periodic_noise(size, size, 31, freqs=(2, 4, 8, 16, 32), anisotropy=0.08)
    fine = periodic_noise(size, size, 32, freqs=(16, 32, 48), anisotropy=0.10)
    # Brossage linéaire : lignes fines le long de v.
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    u = x / size
    v = y / size
    brush = np.sin(2.0 * np.pi * (u * 46.0 + 0.4 * np.sin(2.0 * np.pi * v * 3.0)))
    brush += 0.45 * np.sin(2.0 * np.pi * (u * 89.0 + 0.5))
    brush *= 0.5

    albedo = np.empty((size, size, 3), dtype=np.float32)
    base = np.array([0.80, 0.82, 0.85], dtype=np.float32)
    albedo[...] = base[None, None, :]
    albedo += (streaks * 0.028 + fine * 0.016 + brush * 0.016)[..., None]
    # Voile de poussière de frein très léger dans les creux.
    albedo -= np.clip(streaks, 0.0, 2.0)[..., None] * 0.008
    save_png("rim_metal_albedo.png", albedo)

    height_map = streaks * 0.25 + fine * 0.15 + brush * 0.18
    save_png("rim_metal_normal.png", normal_from_height(height_map, 0.8))

    mask = np.ones((size, size, 4), dtype=np.float32)
    mask[..., 0] = 0.58
    mask[..., 3] = np.clip(0.63 + streaks * 0.025 + brush * 0.02, 0.4, 0.9)
    save_png("rim_metal_mask.png", mask[..., :3], alpha=mask[..., 3])


def build_brake_steel():
    size = 256
    # u = 4 tours (disque.obj), v = rayon (longueur d'arc du profil).
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    u = x / size
    v = y / size
    noise = periodic_noise(size, size, 41, freqs=(2, 5, 9, 14))
    rings = np.sin(2.0 * np.pi * (v * 38.0 + 0.25 * np.sin(2.0 * np.pi * u * 2.0)))
    rings += 0.5 * np.sin(2.0 * np.pi * (v * 71.0))
    rings *= 0.5

    albedo = np.empty((size, size, 3), dtype=np.float32)
    base = np.array([0.56, 0.57, 0.60], dtype=np.float32)
    albedo[...] = base[None, None, :]
    albedo += (rings * 0.030 + noise * 0.020)[..., None]
    # Traces de chauffe bleutées très discrètes par plaques.
    heat = np.clip(periodic_noise(size, size, 42, freqs=(1, 2, 3)), 0.0, 2.0) * 0.018
    albedo[..., 0] -= heat * 0.35
    albedo[..., 2] += heat * 0.55
    save_png("brake_steel_albedo.png", albedo)

    height_map = rings * 0.55 + noise * 0.08
    save_png("brake_steel_normal.png", normal_from_height(height_map, 1.1))

    mask = np.ones((size, size, 4), dtype=np.float32)
    mask[..., 0] = 0.62
    mask[..., 3] = np.clip(0.46 + rings * 0.05 + noise * 0.02, 0.25, 0.8)
    save_png("brake_steel_mask.png", mask[..., :3], alpha=mask[..., 3])


def build_caliper_red():
    size = 256
    coarse = periodic_noise(size, size, 51, freqs=(1, 2, 4, 7))
    fine = periodic_noise(size, size, 52, freqs=(8, 15, 27))
    rng = np.random.default_rng(53)
    flakes = (rng.random((size, size)) > 0.985).astype(np.float32)
    albedo = np.empty((size, size, 3), dtype=np.float32)
    base = np.array([0.79, 0.155, 0.115], dtype=np.float32)
    albedo[...] = base[None, None, :]
    albedo += (coarse * 0.020 + fine * 0.012)[..., None]
    albedo += (flakes * 0.16)[..., None] * np.array([1.0, 0.8, 0.7], dtype=np.float32)
    save_png("caliper_red_albedo.png", albedo)


def build_interior_fabric():
    size = 256
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    u = x / size
    v = y / size
    noise = periodic_noise(size, size, 61, freqs=(2, 5, 9, 17))
    fine = periodic_noise(size, size, 62, freqs=(17, 31, 47))
    # Trame tissée : fils croisés + grain irrégulier.
    weave = (np.sin(2.0 * np.pi * u * 42.0) * np.sin(2.0 * np.pi * v * 42.0))
    weave = np.sign(weave) * np.abs(weave) ** 0.45
    albedo = np.empty((size, size, 3), dtype=np.float32)
    base = np.array([0.155, 0.162, 0.180], dtype=np.float32)
    albedo[...] = base[None, None, :]
    albedo += (weave * 0.030 + noise * 0.012 + fine * 0.008)[..., None]
    save_png("interior_fabric_albedo.png", albedo)

    height_map = weave * 0.5 + noise * 0.12 + fine * 0.08
    save_png("interior_fabric_normal.png", normal_from_height(height_map, 1.2))

    mask = np.ones((size, size, 4), dtype=np.float32)
    mask[..., 0] = 0.0
    mask[..., 3] = np.clip(0.20 + weave * 0.03 + noise * 0.015, 0.05, 0.4)
    save_png("interior_fabric_mask.png", mask[..., :3], alpha=mask[..., 3])


def main():
    reset = getattr(bpy.ops.wm, "read_factory_settings", None)
    if reset is not None:
        reset(use_empty=True)
    build_rally_paint()
    build_rubber()
    build_rim_metal()
    build_brake_steel()
    build_caliper_red()
    build_interior_fabric()
    print("original PBR textures written to", OUT_DIR)


if __name__ == "__main__":
    main()
