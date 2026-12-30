# Splits the Tokyo scene into standalone shop buildings for Delivery Driver houses.
# Each building: one "Body" mesh (all non-glass materials) + one "Glass" mesh (single material), turned so the
# shopfront (side with the neon strip) faces Blender -X (= Unity +X after glTF import), front face at x = 0,
# centred on y, bottom at z = 0. All buildings are exported as root nodes of ONE glb (shared textures).
import bpy, sys, json, re, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
src, out, info_out = argv[0], argv[1], argv[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
scene = bpy.context.scene

SKIP = ("Nami", "Sora", "East_Avenue")
roots = [o for o in scene.objects if o.parent is None and o.type == 'EMPTY' and "______" in o.name and not o.name.startswith(SKIP)]

def mat_name(o):
    return o.material_slots[0].material.name if o.material_slots and o.material_slots[0].material else ""

def bbox(objs):
    mn = Vector((1e9, 1e9, 1e9)); mx = -mn
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            mn = Vector(map(min, mn, w)); mx = Vector(map(max, mx, w))
    return mn, mx

keep, info = [], []
for i, r in enumerate(sorted(roots, key=lambda o: o.name)):
    meshes = [o for o in r.children_recursive if o.type == 'MESH']
    if not meshes: continue
    mn, mx = bbox(meshes)
    marks = [o for o in meshes if mat_name(o).startswith("Neon")] or [o for o in meshes if mat_name(o).startswith("Porcelain")]
    if not marks:
        print("skip (no front marker)", r.name); continue
    cmn, cmx = bbox(marks)
    c = (cmn + cmx) / 2
    d = {(-1, 0): c.x - mn.x, (1, 0): mx.x - c.x, (0, -1): c.y - mn.y, (0, 1): mx.y - c.y}
    front = min(d, key=d.get)
    angle = {(-1, 0): 0.0, (1, 0): math.pi, (0, -1): -math.pi / 2, (0, 1): math.pi / 2}[front]
    rot = Matrix.Rotation(angle, 4, 'Z')

    # Bake world transforms into unique mesh data, then rotate.
    for o in meshes:
        o.data = o.data.copy()
        o.data.transform(o.matrix_world)
        o.parent = None
        o.matrix_world = Matrix.Identity(4)
        o.data.transform(rot)

    glass = [o for o in meshes if mat_name(o).lower().startswith("solar glass") or "glass" in mat_name(o).lower()]
    body = [o for o in meshes if o not in glass]

    def join(objs, name):
        if not objs: return None
        bpy.ops.object.select_all(action='DESELECT')
        for o in objs: o.select_set(True)
        bpy.context.view_layer.objects.active = objs[0]
        if len(objs) > 1: bpy.ops.object.join()
        j = bpy.context.view_layer.objects.active
        j.name = name; j.data.name = name
        return j

    ascii_name = re.sub(r"[^A-Za-z0-9]+", "", r.name.split("______")[0]) or "Shop"
    style = r.name.split("______")[-1]
    bname = "B%02d_%s_%s" % (i, ascii_name, style)
    b = join(body, bname + "_Body")
    g = join(glass, bname + "_Glass")
    if g is not None:
        m0 = g.material_slots[0].material
        for p in g.data.polygons: p.material_index = 0
        while len(g.material_slots) > 1:
            g.active_material_index = len(g.material_slots) - 1
            bpy.context.view_layer.objects.active = g
            bpy.ops.object.material_slot_remove()
        g.material_slots[0].material = m0

    parts = [p for p in (b, g) if p is not None]
    mn, mx = bbox(parts)
    t = Matrix.Translation(Vector((-mn.x, -(mn.y + mx.y) / 2, -mn.z)))
    for p in parts: p.data.transform(t)
    empty = bpy.data.objects.new(bname, None)
    scene.collection.objects.link(empty)
    for p in parts: p.parent = empty
    tris = sum(len(p.data.polygons) for p in parts)
    size = mx - mn
    info.append({"name": bname, "frontage": round(size.y, 2), "depth": round(size.x, 2), "height": round(size.z, 2),
                 "faces": tris, "glass": g is not None, "front": list(front)})
    keep.append(empty); keep.extend(parts)

# Remove everything else.
keepset = set(keep)
for o in list(scene.objects):
    if o not in keepset: bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.outliner.orphans_purge(do_recursive=True)

bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_apply=True)
json.dump(info, open(info_out, "w"), indent=1)
print("exported", len(info), "buildings")
