"""
Prepares the roadside decoration models for Unity: Assets/_Game/Art/Props/Prop_<Name>.glb

Headless (Blender 5.3):
  blender -b --factory-startup --python Tools/prepare_props.py -- <src_dir> <out_dir>
  <src_dir> holds street_light.glb, rusty_fire_hydrant.glb, tree_animate.glb, bike.glb, grass.glb and the
  unzipped harley-davidson-police/, retro-bike/, wooden-bench/ folders.

Per model: drop cameras / lights / floors / display stands, merge into one mesh, decimate to a game budget
(the bikes came in at 0.5-1.5 million triangles), scale to real size, stand it on its origin
(bottom centre, Z up), shrink textures to 512 px and export GLB without animation.
Canonical facing (Blender -> Unity via glTF / glTFast: Blender +X -> Unity -X, +Y -> -Z, +Z -> +Y):
  long axis along Blender Y (= along the road in Unity), and the side that should face the road
  (bench seat, street-lamp arm) toward Blender -X (= Unity +X, the road from the LEFT sidewalk).
The street light keeps ONE pole plus the 20 m of wire to the next pole (toward Blender -Y = Unity +Z), so
poles every 20 m join up into one continuous line along the street.
"""
import bpy, bmesh, sys, os, mathutils

args = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = args[0], args[1]
os.makedirs(OUT, exist_ok=True)
MAX_TEX = 512


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def load(path):
    if path.lower().endswith(".fbx"): bpy.ops.import_scene.fbx(filepath=path)
    else: bpy.ops.import_scene.gltf(filepath=path)
    for o in list(bpy.context.scene.objects):
        if o.type in ("CAMERA", "LIGHT"): bpy.data.objects.remove(o)
    bpy.context.scene.frame_set(0)


def meshes():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def keep_only(objs):
    keep = set(objs)
    for o in list(bpy.context.scene.objects):
        if o.type == "MESH" and o not in keep: bpy.data.objects.remove(o)


def join_all():
    """Bake every mesh's world transform into one object (empties / parents / animation dropped)."""
    ms = meshes()
    bpy.ops.object.select_all(action="DESELECT")
    for o in ms:
        o.animation_data_clear()
        if o.data.shape_keys:   # The tree's wind sway: the props are static.
            o.shape_key_clear()
        o.select_set(True)
    bpy.context.view_layer.objects.active = ms[0]
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    bpy.ops.object.make_single_user(object=True, obdata=True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(ms) > 1: bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    for o in list(bpy.context.scene.objects):
        if o != obj: bpy.data.objects.remove(o)
    obj.name = "Prop"
    return obj


def drop_small_islands(o, frac):
    """Delete loose parts smaller than frac x the model's size (bolts, cable ties: invisible in game)."""
    lo, hi = bounds(o)
    limit = frac * (hi - lo).length
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    seen, doomed = set(), []
    for v in bm.verts:
        if v.index in seen: continue
        stack, island = [v], []
        seen.add(v.index)
        while stack:
            a = stack.pop(); island.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b.index not in seen: seen.add(b.index); stack.append(b)
        cs = [x.co for x in island]
        size = (mathutils.Vector([max(c[i] for c in cs) - min(c[i] for c in cs) for i in range(3)])).length
        if size < limit: doomed.extend(island)
    bmesh.ops.delete(bm, geom=doomed, context="VERTS")
    bm.to_mesh(o.data); bm.free(); o.data.update()


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def decimate(o, target):
    """Collapse decimation, repeated: models made of hundreds of tiny parts only shrink a bit per pass."""
    for _ in range(6):
        n = tris(o)
        if n <= target * 1.1: return
        mod = o.modifiers.new("dec", "DECIMATE")
        mod.ratio = max(0.02, target / n)
        mod.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.modifier_apply(modifier=mod.name)
        if tris(o) > n * 0.95: return   # No progress.



def bounds(o):
    ws = [o.matrix_world @ v.co for v in o.data.vertices]
    lo = mathutils.Vector([min(w[i] for w in ws) for i in range(3)])
    hi = mathutils.Vector([max(w[i] for w in ws) for i in range(3)])
    return lo, hi


def transform(o, m):
    o.data.transform(m)
    o.data.update()


def mirror(o, axis):
    s = [1, 1, 1]; s[axis] = -1
    transform(o, mathutils.Matrix.Diagonal((*s, 1)))
    o.data.flip_normals()   # A mirror turns the faces inside out: flip them back.


def ground(o, origin=None):
    """Origin at bottom centre (or at `origin`, a point that becomes (0,0,0) with z = the bottom)."""
    lo, hi = bounds(o)
    c = (lo + hi) / 2 if origin is None else origin
    transform(o, mathutils.Matrix.Translation((-c.x, -c.y, -lo.z)))


def length_along_y(o):
    lo, hi = bounds(o)
    if hi.x - lo.x > hi.y - lo.y: transform(o, mathutils.Matrix.Rotation(1.5707963, 4, "Z"))


def scale_to(o, size):
    transform(o, mathutils.Matrix.Scale(size, 4))


def shrink_textures():
    for img in bpy.data.images:
        if img.size[0] == 0: continue
        w, h = img.size
        if max(w, h) > MAX_TEX:
            f = MAX_TEX / max(w, h)
            img.scale(max(1, int(w * f)), max(1, int(h * f)))
        img.pack()


def export(o, name):
    shrink_textures()
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    o.location = (0, 0, 0)
    path = os.path.join(OUT, f"Prop_{name}.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_apply=True,
                              export_animations=False, export_yup=True, export_cameras=False, export_lights=False)
    lo, hi = bounds(o)
    print(f"PROP {name}: {tris(o)} tris, size {[round(x, 2) for x in (hi - lo)]}, min {[round(x, 2) for x in lo]}")


def put_side_on_x(o, test, sign):
    """Mirror in X so the verts picked by `test` end up on the `sign` side of X (+1 or -1)."""
    lo, hi = bounds(o)
    cx = (lo.x + hi.x) / 2
    sel = [v.co.x for v in o.data.vertices if test(v.co, lo, hi)]
    if sel and (sum(sel) / len(sel) - cx) * sign < 0: mirror(o, 0)


def delete_faces(o, pred):
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if pred(f.calc_center_median())], context="FACES")
    bm.to_mesh(o.data); bm.free(); o.data.update()


def relink_images(folder):
    for img in bpy.data.images:
        p = os.path.join(folder, os.path.basename(bpy.path.abspath(img.filepath)))
        if img.size[0] == 0 and os.path.exists(p):
            img.filepath = p
            img.reload()


# ---------------------------------------------------------------- simple props
def simple(src, name, size_fn, target, fix=None, prep=None, small=0.0):
    reset(); load(os.path.join(SRC, src))
    if prep: prep()
    o = join_all()
    if small: drop_small_islands(o, small)
    decimate(o, target)
    length_along_y(o)
    if fix: fix(o)
    lo, hi = bounds(o)
    scale_to(o, size_fn(hi - lo))
    ground(o)
    export(o, name)


simple("rusty_fire_hydrant.glb", "Hydrant", lambda d: 0.85 / d.z, 3500)
simple("grass.glb", "Grass", lambda d: 1.6 / max(d.x, d.y), 14000)
simple("bike.glb", "Bike", lambda d: 1.75 / d.y, 60000, small=0.012)


def harley_prep():
    relink_images(os.path.join(SRC, "harley-davidson-police", "textures"))
    keep_only([o for o in meshes() if not any(m and m.name.lower() == "floor" for m in o.data.materials)])


simple(os.path.join("harley-davidson-police", "source", "3596744be93c4762ab0f915316798460.fbx"), "Harley",
       lambda d: 2.3 / d.y, 15000, prep=harley_prep)


def retro_prep():
    # The bike is everything under group2; the rest is the little grass globe and its flowers.
    def under_group2(o):
        p = o.parent
        while p is not None:
            if p.name.startswith("group2"): return True
            p = p.parent
        return False
    keep_only([o for o in meshes() if under_group2(o)])


simple(os.path.join("retro-bike", "source", "12345.fbx"), "RetroBike", lambda d: 1.75 / d.y, 12000, prep=retro_prep)
# Bench: the backrest (top quarter) goes on +X, so the seat faces Blender -X (the road).
simple(os.path.join("wooden-bench", "source", "Bench.fbx"), "Bench", lambda d: 1.6 / d.y, 5000,
       fix=lambda o: put_side_on_x(o, lambda c, lo, hi: c.z > lo.z + 0.75 * (hi.z - lo.z), +1))

# ---------------------------------------------------------------- trees: three trees in one file -> three props
reset(); load(os.path.join(SRC, "tree_animate.glb"))
o = join_all()
lo, hi = bounds(o)
# The canopies overlap in X, so split halfway between the three TRUNKS (verts near the ground).
tx = sorted(v.co.x for v in o.data.vertices if v.co.z < lo.z + 0.08 * (hi.z - lo.z))
groups = [[tx[0]]]
for x in tx[1:]:
    if x - groups[-1][-1] > 0.05 * (hi.x - lo.x): groups.append([x])
    else: groups[-1].append(x)
trunks = sorted(sum(g) / len(g) for g in sorted(groups, key=len, reverse=True)[:3])
cuts = [(trunks[0] + trunks[1]) / 2, (trunks[1] + trunks[2]) / 2]
print("PROP tree trunks", [round(t, 2) for t in trunks], "cuts", [round(c, 2) for c in cuts])
for idx, (a, b) in enumerate(((-1e9, cuts[0]), (cuts[0], cuts[1]), (cuts[1], 1e9))):
    t = o.copy(); t.data = o.data.copy(); bpy.context.scene.collection.objects.link(t)
    delete_faces(t, lambda c: not (a <= c.x < b))
    decimate(t, 5000)
    tl, th = bounds(t)
    d = th - tl
    scale_to(t, min(5.5 / d.z, 4.4 / max(d.x, d.y)))   # 5.5 m tall, canopy at most 4.4 m (over the sidewalk, clear of the lanes).
    ground(t)
    bpy.ops.object.select_all(action="DESELECT")
    export(t, "Tree_" + "ABC"[idx])
    bpy.data.objects.remove(t)

# ---------------------------------------------------------------- street light: one pole + 20 m of wire
reset(); load(os.path.join(SRC, "street_light.glb"))
o = join_all()
lo, hi = bounds(o)
base = [v.co for v in o.data.vertices if v.co.z < lo.z + 0.03 * (hi.z - lo.z)]
ys = sorted(c.y for c in base)
clusters = [[ys[0]]]
for y in ys[1:]:
    if y - clusters[-1][-1] > 0.05 * (hi.y - lo.y): clusters.append([y])
    else: clusters[-1].append(y)
poles = [sum(c) / len(c) for c in clusters]
print("PROP light poles at y", [round(p, 1) for p in poles])
p0, p1 = poles[0], poles[1]
near = sorted(c.x for c in base if abs(c.y - p0) < 0.05 * (hi.y - lo.y))
px = near[len(near) // 2]   # Median: a second wire line ~6 m to the side also touches the ground here.
span = p1 - p0
# Keep pole 0 and its wires up to (not including) pole 1; drop the second wire line well off to the side.
delete_faces(o, lambda c: c.y > p1 - 0.01 * span or c.y < p0 - 0.02 * span or abs(c.x - px) > 0.1 * span)
ground(o, origin=mathutils.Vector((px, p0, 0)))
scale_to(o, 20.0 / span)                         # Poles exactly 20 m apart.
lo, hi = bounds(o)
if hi.y > -lo.y: mirror(o, 1)                    # Wire runs toward -Y (Unity +Z).
lo, hi = bounds(o)
arm = [v.co.x for v in o.data.vertices if v.co.z > lo.z + 0.7 * (hi.z - lo.z) and abs(v.co.y) < 1.5]
print("PROP light arm mean x", round(sum(arm) / max(1, len(arm)), 3), "n", len(arm))
if arm and sum(arm) / len(arm) > 0: mirror(o, 0)  # Lamp arm toward -X (over the road).
decimate(o, 6000)
export(o, "StreetLight")
