"""
Prepares the three map skies (equirectangular HDRIs) for Unity: Assets/_Game/Art/Skies/Sky_<Map>.hdr

Headless (Blender 5.3):
  blender -b --factory-startup --python Tools/prepare_skies.py -- <out_dir> \
      <partly_cloudy.exr> <overcast.exr> <night.exr>

Per sky: multiply by an exposure (baked in, so the skybox AND the reflections built from it sit at
the same brightness, Skybox Exposure stays 1), clamp very hot pixels (the clear sky's sun peaks at
~75,000: that would blow bloom and glossy reflections; the directional light is the real sun), and save
as Radiance .hdr (RGBE, far smaller than the 32-bit EXR, imported by Unity as an HDR cubemap).
Also prints the horizon / zenith / below-horizon averages that the TrackThemes use for fog and ambient.
"""
import bpy, sys, numpy as np

# name, exposure multiplier, max luminance
SKIES = [
    ("Sky_MainStreet", 1.0, 40.0),          # kloofendal_48d_partly_cloudy_puresky
    ("Sky_Frostbite", 1.0, 40.0),           # kloofendal_overcast_puresky (peak ~6, nothing clamped)
    ("Sky_ZeroG", 4.0, 40.0),               # NightSkyHDRI009: ~25x darker than the day skies; x4 keeps it night
]

args = sys.argv[sys.argv.index("--") + 1:]
out_dir, sources = args[0], args[1:]
LUM = np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)

for (name, exposure, max_lum), src in zip(SKIES, sources):
    img = bpy.data.images.load(src)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    rgb = px[:, :, :3] * exposure
    lum = rgb @ LUM
    hot = lum > max_lum
    rgb[hot] *= (max_lum / lum[hot])[:, None]
    px[:, :, :3] = rgb
    px[:, :, 3] = 1.0

    out = bpy.data.images.new(name, w, h, alpha=False, float_buffer=True)
    out.colorspace_settings.name = img.colorspace_settings.name   # Linear: written as-is.
    out.pixels.foreach_set(px.ravel())
    out.filepath_raw = f"{out_dir}/{name}.hdr"
    out.file_format = "HDR"
    out.save()

    def mean(a): return np.round(a.reshape(-1, 3).mean(0), 3).tolist()
    print(f"{name}: {w}x{h}, x{exposure}, {int(hot.sum())} px clamped | horizon {mean(rgb[h//2:int(h*0.53)])} "
          f"zenith {mean(rgb[int(h*0.9):])} upper {mean(rgb[h//2:])} below {mean(rgb[:h//2])}")
    bpy.data.images.remove(out)
    bpy.data.images.remove(img)
