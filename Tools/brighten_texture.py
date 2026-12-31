"""
Lifts the shadows baked into a texture (scanned / AI-made models often come with dark, shaded textures).

    blender -b --factory-startup --python Tools/brighten_texture.py -- <in.png> <out.png> [gamma] [gain]

Only COLOURED pixels are lifted: each pixel's brightness (its max channel, 0..1 as stored) becomes
min(1, gain * value ** gamma), blended in by its saturation, so a shaded yellow suit brightens while black and
grey parts (visors, boots, gloves, trim) stay as they are. Hue and saturation are kept. Defaults 0.5, 1.15.
Alpha is kept.
"""
import bpy, sys
import numpy as np

args = sys.argv[sys.argv.index("--") + 1:]
src, dst = args[0], args[1]
gamma = float(args[2]) if len(args) > 2 else 0.5
gain = float(args[3]) if len(args) > 3 else 1.15
# Hue range (degrees) of the model's main colour, lifted even when nearly black. Default: yellows.
HUE_BAND = (float(args[4]), float(args[5])) if len(args) > 5 else (38.0, 75.0)
FLOOR = 0.78   # Repainted dark main-colour areas: at least this bright, relative to its lit colour.

img = bpy.data.images.load(src)
img.colorspace_settings.name = "Non-Color"   # Work on the stored values, no colour conversion.
w, h = img.size
px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
before = px[..., :3].mean()
rgb = px[..., :3]
v = rgb.max(axis=2)
s = np.where(v > 1e-4, (v - rgb.min(axis=2)) / np.maximum(v, 1e-4), 0.0)
f = np.clip((s - 0.15) / 0.30, 0.0, 1.0); f = f * f * (3 - 2 * f)   # Smoothstep: greys 0, colours 1.
d = np.clip((v - 0.06) / 0.10, 0.0, 1.0); d = d * d * (3 - 2 * d)   # Near-black (a tinted visor) stays as it is...
# ...unless it's the main colour gone very dark (a back painted almost black): hue within HUE_BAND degrees.
r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
hue = (np.degrees(np.arctan2(np.sqrt(3.0) * (g - b), 2 * r - g - b)) + 360.0) % 360.0
lo_h, hi_h = HUE_BAND
in_band = ((hue >= lo_h) & (hue <= hi_h) & (v > 0.008)).astype(np.float32)
f *= np.maximum(d, in_band)
lifted = np.minimum(1.0, gain * np.power(v, gamma))
v_new = v + (lifted - v) * f
scale = np.where(v > 1e-4, v_new / np.maximum(v, 1e-4), 1.0)
out = np.clip(rgb * scale[..., None], 0.0, 1.0)

# The darkest parts of the main colour (a back painted near-black) are mostly compression noise once lifted:
# repaint them in the main colour itself (sampled from its well-lit pixels), never darker than FLOOR of it.
def box_blur(a, r):
    """Mean over a (2r+1)^2 square (summed-area table), edges clamped."""
    p = np.pad(a, r + 1, mode="edge")
    c = p.cumsum(0).cumsum(1)
    k = 2 * r + 1
    return (c[k:, k:] - c[:-k, k:] - c[k:, :-k] + c[:-k, :-k])[: a.shape[0], : a.shape[1]] / (k * k)

lit = (in_band > 0) & (v > 0.6) & (s > 0.4)
if lit.sum() > 100:
    ref = np.median(rgb[lit], axis=0)
    ref_v = ref.max()
    dark_main = ((in_band > 0) & (s > 0.3) & (v < 0.35)).astype(np.float32)
    # A region, not single pixels: noisy specks inside a dark-yellow area join it (blurred mask), large neutral
    # blacks (boots, gloves, trim) don't (they'd need most of their neighbourhood to be dark yellow).
    region = np.clip((box_blur(dark_main, 6) - 0.2) / 0.3, 0.0, 1.0)
    region = region * region * (3 - 2 * region)
    detail = np.clip(box_blur(v, 1) / 0.2, 0.0, 1.0)   # A little of the original shading (seams, folds).
    shade = FLOOR + (1.0 - FLOOR) * detail
    painted = np.clip(ref[None, None, :] * shade[..., None], 0.0, 1.0)
    out = out + (painted - out) * region[..., None]
px[..., :3] = out
img.pixels[:] = px.ravel()
img.filepath_raw = dst
img.file_format = "PNG"
img.save()
print(f"BRIGHTEN {src} -> {dst}: {w}x{h}, mean {before:.3f} -> {px[..., :3].mean():.3f} (gamma {gamma}, gain {gain})")
