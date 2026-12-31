"""
Repaints the BACK of a character's suit in its main colour, for models generated with a near-black back.

    blender -b --factory-startup --python Tools/paint_back.py -- <rigged.fbx> <texture.png> [<out.png>]

Finds the mesh triangles facing backwards (+Y in Blender: the rigged characters face -Y) on the torso and legs
(not the boots, the helmet / head or the T-posed arms), rasterises them in UV space, and repaints those texels in
the suit's main colour (the median of its bright, saturated texels) keeping a little of the original shading.
Run it after Tools/brighten_texture.py. out defaults to overwriting the texture.
"""
import bpy, sys
import numpy as np
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
fbx, tex = args[0], args[1]
out_path = args[2] if len(args) > 2 else tex
FLOOR = 0.8          # Darkest repainted texel, relative to the main colour.
FACING = 0.25        # Normal's +Y component above this = facing backwards.

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
mesh = next(o for o in bpy.context.scene.objects if o.type == "MESH")
me = mesh.data
me.calc_loop_triangles()
uv = me.uv_layers.active.data
mw = mesh.matrix_world
nm = mw.to_3x3().inverted().transposed()
zs = [(mw @ v.co).z for v in me.vertices]
z0, z1 = min(zs), max(zs); H = z1 - z0

img = bpy.data.images.load(tex)
img.colorspace_settings.name = "Non-Color"
w, h = img.size
px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
rgb = px[..., :3]
v = rgb.max(axis=2)
s = np.where(v > 1e-4, (v - rgb.min(axis=2)) / np.maximum(v, 1e-4), 0.0)
lit = (v > 0.6) & (s > 0.4)
ref = np.median(rgb[lit], axis=0)

mask = np.zeros((h, w), dtype=bool)
yy, xx = np.mgrid[0:h, 0:w]
count = 0
for tri in me.loop_triangles:
    n = (nm @ tri.normal).normalized()
    c = mw @ Vector(np.mean([me.vertices[i].co for i in tri.vertices], axis=0))
    rel = (c.z - z0) / H
    if n.y < FACING or rel < 0.13 or rel > 0.80 or abs(c.x) > 0.2 * H: continue
    p = np.array([(uv[l].uv.x * w, uv[l].uv.y * h) for l in tri.loops])
    x0, x1 = int(max(0, np.floor(p[:, 0].min()) - 1)), int(min(w - 1, np.ceil(p[:, 0].max()) + 1))
    y0, y1 = int(max(0, np.floor(p[:, 1].min()) - 1)), int(min(h - 1, np.ceil(p[:, 1].max()) + 1))
    if x1 < x0 or y1 < y0: continue
    X = xx[y0:y1 + 1, x0:x1 + 1] + 0.5; Y = yy[y0:y1 + 1, x0:x1 + 1] + 0.5
    (ax, ay), (bx, by), (cx, cy) = p
    d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(d) < 1e-9: continue
    l1 = ((by - cy) * (X - cx) + (cx - bx) * (Y - cy)) / d
    l2 = ((cy - ay) * (X - cx) + (ax - cx) * (Y - cy)) / d
    l3 = 1 - l1 - l2
    e = -1.5 / max(abs(d) ** 0.5, 1.0)   # Grow each triangle ~1.5 px so seams don't leave dark lines.
    mask[y0:y1 + 1, x0:x1 + 1] |= (l1 >= e) & (l2 >= e) & (l3 >= e)
    count += 1

detail = np.clip(v / 0.35, 0.0, 1.0)
shade = FLOOR + (1.0 - FLOOR) * detail
painted = np.clip(ref[None, None, :] * shade[..., None], 0.0, 1.0)
rgb[mask] = painted[mask]
px[..., :3] = rgb
img.pixels[:] = px.ravel()
img.filepath_raw = out_path
img.file_format = "PNG"
img.save()
print(f"PAINTBACK {count} back-facing triangles, {mask.sum()} texels repainted in {tuple(round(float(x), 2) for x in ref)} -> {out_path}")
