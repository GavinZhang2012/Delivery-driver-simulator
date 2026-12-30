"""
Prepares the three map skies (equirectangular HDRIs) for Unity: Assets/_Game/Art/Skies/Sky_<Map>.exr

Headless (Blender 5.3):
  blender -b --factory-startup --python Tools/prepare_skies.py -- <out_dir> \
      <partly_cloudy.exr> <overcast.exr> <night.exr>

Per sky:
  0. Outputs Sky_<Map>.exr (full 4K: the skybox, drawn as a panorama, no cubemap downsizing) and
     Sky_<Map>_Reflect.exr (1024 wide: Unity convolves it into the reflection cubemap).
  1. Keep only the CLEAR TOP of the image. The "puresky" HDRIs have a blurred fake reflection below the
     horizon and a hazy band just above it, and the chase camera (looking ~17 deg down) sees almost nothing
     but that. So the source from CLEAR_FROM deg up to the zenith is remapped to fill output elevations
     MIRROR_AT .. 90 deg (a gentle vertical squeeze), and below MIRROR_AT the remapped sky is mirrored.
     The horizon you see in game is then real clear sky / clouds.
  2. Multiply by an exposure (baked in, so the skybox AND the reflections built from it match; Skybox
     Exposure stays 1) and clamp very hot pixels (the sun peaks at ~75,000: that would blow bloom and
     glossy reflections; the directional light is the real sun).
  3. Save as half-float EXR (PIZ, lossless): plain linear data. (Blender's Radiance .hdr writer applied the
     view transform and flattened the sky: never use .hdr here.)
Also prints horizon / zenith averages (used for the TrackThemes' fog colours) and where the sun ended up.
"""
import bpy, sys, numpy as np

# name, exposure, max luminance, CLEAR_FROM (deg above the source horizon where the haze ends)
SKIES = [
    ("Sky_MainStreet", 1.0, 40.0, 8.0),     # kloofendal_48d_partly_cloudy_puresky: haze + distant cloud bank to ~8 deg
    ("Sky_Frostbite", 1.0, 40.0, 5.0),      # kloofendal_overcast_puresky: flat grey band to ~5 deg
    ("Sky_ZeroG", 4.0, 40.0, 0.0),          # NightSkyHDRI009: stars all the way down; just drop the green ground haze
]
MIRROR_AT = -4.0    # Output elevation where the remapped sky is mirrored (the far end of the road sits at ~-1 deg).
SHARPEN = 0.6       # Unsharp mask (log space, so no halos round the sun): 4K over 360 deg is ~11 px/deg vs ~15 on screen.
REFLECT_W = 1024    # The small copy Unity turns into the reflection cubemap (Sky_<Map>_Reflect.exr).

args = sys.argv[sys.argv.index("--") + 1:]
out_dir, sources = args[0], args[1:]
LUM = np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)

def blur(a, sigma=1.2):
    r = int(sigma * 3); k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2); k /= k.sum()
    out = sum(np.roll(a, i, axis=1) * k[i + r] for i in range(-r, r + 1))            # wraps round 360 deg
    pad = np.concatenate([out[:1].repeat(r, 0), out, out[-1:].repeat(r, 0)], 0)
    return sum(pad[r + i: r + i + a.shape[0]] * k[i + r] for i in range(-r, r + 1))

def sharpen(rgb):
    lg = np.log(np.maximum(rgb, 1e-4))
    return np.exp(lg + SHARPEN * (lg - blur(lg))).astype(np.float32)

def remap_rows(px, clear_from):
    """Rows: Blender row 0 = bottom = -90 deg. Output elevation e -> source elevation s (linear between rows)."""
    h = px.shape[0]
    e = (np.arange(h) + 0.5) / h * 180.0 - 90.0
    k = (90.0 - clear_from) / (90.0 - MIRROR_AT)
    s = clear_from + (np.abs(e - MIRROR_AT)) * k          # mirrored below MIRROR_AT
    s = np.minimum(s, 90.0)
    f = (s + 90.0) / 180.0 * h - 0.5
    i0 = np.clip(np.floor(f).astype(int), 0, h - 1); i1 = np.clip(i0 + 1, 0, h - 1)
    t = (f - i0).astype(np.float32)[:, None, None]
    return px[i0] * (1 - t) + px[i1] * t

for (name, exposure, max_lum, clear_from), src in zip(SKIES, sources):
    img = bpy.data.images.load(src)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = remap_rows(px.reshape(h, w, 4), clear_from)
    px[:, :, :3] = sharpen(px[:, :, :3])
    rgb = px[:, :, :3] * exposure
    lum = rgb @ LUM
    sun_row, sun_col = np.unravel_index(np.argmax(lum), lum.shape)
    hot = lum > max_lum
    rgb[hot] *= (max_lum / lum[hot])[:, None]
    px[:, :, :3] = rgb
    px[:, :, 3] = 1.0

    out = bpy.data.images.new(name, w, h, alpha=False, float_buffer=True)
    out.colorspace_settings.name = img.colorspace_settings.name   # Linear: written as-is.
    out.pixels.foreach_set(np.ascontiguousarray(px).ravel())
    s = bpy.context.scene.render.image_settings
    s.file_format = "OPEN_EXR"
    s.color_depth = "16"            # half float
    s.exr_codec = "PIZ"
    s.color_mode = "RGB"
    out.save_render(f"{out_dir}/{name}.exr", scene=bpy.context.scene)   # EXR = linear, no view transform.
    small = bpy.data.images.new(name + "_Reflect", w, h, alpha=False, float_buffer=True)
    small.colorspace_settings.name = img.colorspace_settings.name
    small.pixels.foreach_set(np.ascontiguousarray(px).ravel())
    small.scale(REFLECT_W, REFLECT_W // 2)
    small.save_render(f"{out_dir}/{name}_Reflect.exr", scene=bpy.context.scene)
    bpy.data.images.remove(small)

    def mean(a): return np.round(a.reshape(-1, 3).mean(0), 3).tolist()
    print(f"{name}: {w}x{h}, clear from {clear_from} deg, x{exposure}, {int(hot.sum())} px clamped | "
          f"horizon {mean(rgb[h//2:int(h*0.53)])} zenith {mean(rgb[int(h*0.9):])} | "
          f"brightest at elev {(sun_row + 0.5) / h * 180 - 90:.1f} deg, u {sun_col / w:.3f}")
    bpy.data.images.remove(out)
    bpy.data.images.remove(img)
