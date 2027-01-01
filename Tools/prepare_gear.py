"""
Prepares the player character, E gear, drone hazard and traffic vehicles for Unity.

Headless (Blender 5.3):
  blender -b --factory-startup --python Tools/prepare_gear.py -- <job> <src> <out_dir> [textures_dir]

  character  <sample.glb>                    -> <out>/Character_Courier.glb   (1.8 m tall, faces forward)
  rocket     <TheRocketAnimation.fbx> <tex>  -> <out>/Gear_Rocket.glb         (ride-on jet, engine forward)
  drone      <AV drone.glb>                  -> <out>/Hazard_Drone.glb        (gun removed, faces the player)
  vehicles   <Ai.fbx>                        -> <out>/Vehicle_<Name>.glb      (one per vehicle, face the player)

Facing (same as prepare_props.py; Blender -> Unity via glTF / glTFast: +X -> -X, +Y -> -Z, +Z -> +Y):
  Blender -Y = Unity +Z = the way the player runs. The character and the rocket face that way.
  Oncoming things (vehicles, the drone) face Blender +Y = Unity -Z, i.e. toward the player.
Every model: cameras / lights / armatures dropped (static pose at frame 0), meshes joined, origin at the
bottom centre, textures shrunk, exported as GLB without animation.
"""
import bpy, sys, os, math, mathutils
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
JOB, SRC, OUT = args[0], args[1], args[2]
TEX = args[3] if len(args) > 3 else None
os.makedirs(OUT, exist_ok=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def load(path):
    if path.lower().endswith(".fbx"): bpy.ops.import_scene.fbx(filepath=path)
    else: bpy.ops.import_scene.gltf(filepath=path)
    bpy.context.scene.frame_set(0)
    for o in list(bpy.context.scene.objects):
        if o.type in ("CAMERA", "LIGHT"): bpy.data.objects.remove(o)


def meshes():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def bake_and_join(objs, name):
    """Freeze each mesh in its current pose (armature applied), bake world transforms, join into one object."""
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        bpy.context.view_layer.objects.active = o
        for m in list(o.modifiers):
            if m.type == "ARMATURE":
                bpy.ops.object.modifier_apply(modifier=m.name)
        o.animation_data_clear()
        if o.data.shape_keys: o.shape_key_clear()
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    bpy.ops.object.make_single_user(object=True, obdata=True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(objs) > 1: bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    return obj


def drop_everything_but(keep):
    for o in list(bpy.context.scene.objects):
        if o not in keep: bpy.data.objects.remove(o)


def bounds(o):
    ws = [o.matrix_world @ v.co for v in o.data.vertices]
    lo = Vector([min(w[i] for w in ws) for i in range(3)])
    hi = Vector([max(w[i] for w in ws) for i in range(3)])
    return lo, hi


def transform(o, m):
    o.data.transform(m)
    o.data.update()


def ground(o):
    """Origin at the bottom centre."""
    lo, hi = bounds(o)
    c = (lo + hi) / 2
    transform(o, mathutils.Matrix.Translation((-c.x, -c.y, -lo.z)))


def turn_around(o):
    transform(o, mathutils.Matrix.Rotation(math.pi, 4, "Z"))


def scale_height(o, h):
    lo, hi = bounds(o)
    transform(o, mathutils.Matrix.Scale(h / (hi.z - lo.z), 4))


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def export(o, name, max_tex):
    for img in bpy.data.images:
        if img.size[0] == 0: continue
        w, h = img.size
        if max(w, h) > max_tex:
            f = max_tex / max(w, h)
            img.scale(max(1, int(w * f)), max(1, int(h * f)))
        img.pack()
    drop_everything_but([o])
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    o.location = (0, 0, 0)
    path = os.path.join(OUT, f"{name}.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_apply=True,
                              export_animations=False, export_yup=True, export_cameras=False, export_lights=False,
                              export_skins=False)
    lo, hi = bounds(o)
    print(f"GEAR {name}: {tris(o)} tris, size {[round(x, 2) for x in (hi - lo)]}")


# ---------------------------------------------------------------- jobs
def character():
    reset(); load(SRC)
    o = bake_and_join(meshes(), "Courier")
    drop_everything_but([o])
    scale_height(o, 1.8)          # Faces Blender -Y (Unity +Z, running direction) as authored.
    ground(o)
    export(o, "Character_Courier", 1024)


def rocket():
    reset(); load(SRC)
    # One shared material ("Test") with no textures hooked up: wire the PBR set from the archive.
    mat = bpy.data.materials.new("Rocket")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    def tex(file, colour):
        p = os.path.join(TEX, file)
        if not os.path.exists(p): return None
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(p)
        if not colour: n.image.colorspace_settings.name = "Non-Color"
        return n
    if (n := tex("Color.png", True)): nt.links.new(n.outputs["Color"], bsdf.inputs["Base Color"])
    if (n := tex("Metallic.png", False)): nt.links.new(n.outputs["Color"], bsdf.inputs["Metallic"])
    if (n := tex("Roughness.png", False)): nt.links.new(n.outputs["Color"], bsdf.inputs["Roughness"])
    if (n := tex("Normal.png", False)):
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nt.links.new(n.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    if (n := tex("Emissive.png", True)):
        nt.links.new(n.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 1.0
    ms = meshes()
    for o in ms:
        o.data.materials.clear()
        o.data.materials.append(mat)
    o = bake_and_join(ms, "Rocket")
    drop_everything_but([o])
    # Engine (VentMain) sits at the Blender -Y end, the tail fin at +Y: it already faces the running direction.
    ground(o)
    export(o, "Gear_Rocket", 1024)


def drone():
    reset(); load(SRC)
    for o in list(bpy.context.scene.objects):
        if o.type == "MESH" and (o.name.startswith("gun_attach") or o.name == "Icosphere"):
            bpy.data.objects.remove(o)   # The gun, and a 2 m helper sphere with no material.
    o = bake_and_join(meshes(), "Drone")
    drop_everything_but([o])
    turn_around(o)                # Its front (where the gun was) was Blender -Y: face the player instead.
    ground(o)
    export(o, "Hazard_Drone", 1024)


def vehicles():
    reset(); load(SRC)
    ms = meshes()
    # Bodies: anything over 3 m long (BodyAmbulance ... plus SedanBody and Terra, which skip the prefix). Wheels etc. join the body they sit under.
    bodies = [o for o in ms if max(o.dimensions) > 3.0]
    def box(o):
        ps = [o.matrix_world @ Vector(c) for c in o.bound_box]
        return Vector([min(p[i] for p in ps) for i in range(3)]), Vector([max(p[i] for p in ps) for i in range(3)])
    groups = {b: [b] for b in bodies}
    for o in ms:
        if o in groups: continue
        lo, hi = box(o); c = (lo + hi) / 2
        def score(b):
            blo, bhi = box(b)
            inside = blo.x - 0.4 <= c.x <= bhi.x + 0.4 and blo.y - 0.4 <= c.y <= bhi.y + 0.4
            return (0 if inside else 1, ((blo + bhi) / 2 - c).xy.length)
        groups[min(bodies, key=score)].append(o)
    names = []
    for b, parts in groups.items():
        name = b.name.replace("Body", "").replace(" ", "_") or b.name
        for o in list(bpy.context.scene.objects): o.hide_set(False)
        # Work on copies so the other vehicles survive this one's export.
        copies = []
        for p in parts:
            cp = p.copy(); cp.data = p.data.copy(); bpy.context.scene.collection.objects.link(cp); copies.append(cp)
        o = bake_and_join(copies, "Vehicle")
        turn_around(o)            # The pack's fronts face Blender -Y: turn them to face the player.
        ground(o)
        # Export just this one (export() would delete the rest, so select-only here).
        for img in bpy.data.images:
            if img.size[0] and max(img.size) > 512:
                f = 512 / max(img.size); img.scale(max(1, int(img.size[0] * f)), max(1, int(img.size[1] * f)))
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True); bpy.context.view_layer.objects.active = o
        path = os.path.join(OUT, f"Vehicle_{name}.glb")
        bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_apply=True,
                                  export_animations=False, export_yup=True, export_cameras=False, export_lights=False)
        lo, hi = bounds(o)
        print(f"GEAR Vehicle_{name}: {len(parts)} parts, {tris(o)} tris, size {[round(x, 2) for x in (hi - lo)]}")
        bpy.data.objects.remove(o)
        names.append(name)
    print("GEAR vehicles:", names)


def barriers():
    """
    Road barriers -> <out>/Barrier_<Name>.glb, long side across the road (Blender X = Unity X), origin bottom centre.
      <src> = the barrier/fence set (wall1..wall5: short jersey barrier, tall T-wall slab, three fenced barriers)
      [textures_dir] reused as a second source: the striped concrete barrier (.glb) -> Barrier_Striped
    """
    def one(objs, name):
        o = bake_and_join(objs, name)
        lo, hi = bounds(o)
        if hi.y - lo.y > hi.x - lo.x: transform(o, mathutils.Matrix.Rotation(math.pi / 2, 4, "Z"))
        ground(o)
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True); bpy.context.view_layer.objects.active = o
        for img in bpy.data.images:
            if img.size[0] and max(img.size) > 1024:
                f = 1024 / max(img.size); img.scale(max(1, int(img.size[0] * f)), max(1, int(img.size[1] * f)))
        bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f"Barrier_{name}.glb"), export_format="GLB", use_selection=True,
                                  export_apply=True, export_animations=False, export_yup=True, export_cameras=False, export_lights=False)
        lo, hi = bounds(o)
        print(f"GEAR Barrier_{name}: {tris(o)} tris, size {[round(x, 2) for x in (hi - lo)]}")
        bpy.data.objects.remove(o)

    reset(); load(SRC)
    for src in sorted(meshes(), key=lambda o: o.name):
        cp = src.copy(); cp.data = src.data.copy(); bpy.context.scene.collection.objects.link(cp)
        one([cp], src.name.capitalize())
    if TEX:
        reset(); load(TEX)
        one(meshes(), "Striped")


def heightbar():
    """
    The slide obstacle, built from scratch -> <out>/Barrier_HeightBar.glb (<src> unused, pass "-").
    A height-limit gantry: two posts, a crossbar, and a hanging warning sign that fills EXACTLY the slide
    hit box (2.6 m wide, 1.1..2.3 m up, 0.12 m thick): yellow/black hazard bands top and bottom, a white
    plate saying DUCK! on both faces. Origin on the ground under the sign's centre. Metres, Z up.
    """
    reset()
    def mat(name, rgb, metal=0.0, rough=0.5, glow=0.0):
        m = bpy.data.materials.new(name); m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value = (*rgb, 1)
        b.inputs["Metallic"].default_value = metal
        b.inputs["Roughness"].default_value = rough
        if glow > 0:
            b.inputs["Emission Color"].default_value = (*rgb, 1)
            b.inputs["Emission Strength"].default_value = glow
        return m
    yellow = mat("HazardYellow", (1.0, 0.72, 0.02), glow=0.25)
    black = mat("HazardBlack", (0.02, 0.02, 0.02))
    white = mat("SignWhite", (0.92, 0.92, 0.9), glow=0.1)
    steel = mat("Steel", (0.55, 0.56, 0.58), metal=0.8, rough=0.35)
    parts = []

    def box(name, centre, size, m):
        bpy.ops.mesh.primitive_cube_add(size=1, location=centre)
        o = bpy.context.active_object; o.name = name; o.scale = size
        o.data.materials.append(m); parts.append(o); return o

    def post(name, x, z0, z1, r, m):
        bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=z1 - z0, location=(x, 0, (z0 + z1) / 2), vertices=16)
        o = bpy.context.active_object; o.name = name
        o.data.materials.append(m); parts.append(o); return o

    W, Z0, Z1, T = 2.6, 1.1, 2.3, 0.12
    box("Panel", (0, 0, (Z0 + Z1) / 2), (W, T, Z1 - Z0), black)
    # Hazard bands: alternating yellow blocks along the top and bottom edges, on both faces.
    n, band = 10, 0.22
    for face in (-1, 1):
        y = face * (T / 2 + 0.004)
        for zc in (Z0 + band / 2, Z1 - band / 2):
            for i in range(n):
                if i % 2: continue
                w = W / n
                box("Stripe", (-W / 2 + w * (i + 0.5), y, zc), (w, 0.006, band), yellow)
        box("Plate", (0, y, (Z0 + Z1) / 2), (W - 0.2, 0.006, Z1 - Z0 - band * 2 - 0.1), white)
        # DUCK! in black on the plate, reading the right way round from each side.
        cu = bpy.data.curves.new("Duck", "FONT"); cu.body = "DUCK!"; cu.size = 0.48
        cu.align_x = "CENTER"; cu.align_y = "CENTER"; cu.extrude = 0.004
        t = bpy.data.objects.new("Text", cu); bpy.context.scene.collection.objects.link(t)
        t.location = (0, y + face * 0.006, (Z0 + Z1) / 2)
        t.rotation_euler = (math.pi / 2, 0, 0 if face < 0 else math.pi)
        bpy.context.view_layer.objects.active = t; t.select_set(True)
        bpy.ops.object.convert(target="MESH")
        t = bpy.context.active_object; t.data.materials.clear(); t.data.materials.append(black); parts.append(t)
    # Gantry: posts just outside the sign, a crossbar on top, two hangers down to the sign.
    for x in (-1.45, 1.45):
        post("Post", x, 0.0, 2.62, 0.075, steel)
        box("Foot", (x, 0, 0.03), (0.3, 0.3, 0.06), steel)
    box("Crossbar", (0, 0, 2.62), (3.05, 0.12, 0.12), yellow)
    for x in (-0.9, 0.9):
        post("Hanger", x, Z1, 2.57, 0.02, steel)

    o = bake_and_join(parts, "HeightBar")
    drop_everything_but([o])
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "Barrier_HeightBar.glb"), export_format="GLB", use_selection=True,
                              export_apply=True, export_animations=False, export_yup=True, export_cameras=False, export_lights=False)
    lo, hi = bounds(o)
    print(f"GEAR Barrier_HeightBar: {tris(o)} tris, size {[round(x, 2) for x in (hi - lo)]}, min {[round(x, 2) for x in lo]}")


def mystery():
    """
    The Priority Mystery Parcel, built from scratch -> <out>/Pickup_Mystery.glb (<src> unused, pass "-").
    An original design (not any game's item block): a purple courier crate, 0.8 m cube with bevelled
    edges, crossed gold PRIORITY tape over the top and down every side, and a round white label with a
    big purple "?" on each of the four sides and the top. Origin at the centre (it spins and bobs).
    """
    reset()
    def mat(name, rgb, rough=0.6, glow=0.0):
        m = bpy.data.materials.new(name); m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value = (*rgb, 1); b.inputs["Roughness"].default_value = rough
        if glow > 0:
            b.inputs["Emission Color"].default_value = (*rgb, 1); b.inputs["Emission Strength"].default_value = glow
        return m
    purple = mat("CratePurple", (0.32, 0.08, 0.55))
    gold = mat("PriorityTape", (1.0, 0.66, 0.05), rough=0.35, glow=0.35)
    white = mat("Label", (0.95, 0.95, 0.92), glow=0.15)
    ink = mat("Ink", (0.24, 0.04, 0.42))
    parts = []
    S = 0.8
    bpy.ops.mesh.primitive_cube_add(size=S)
    crate = bpy.context.active_object; crate.data.materials.append(purple)
    bev = crate.modifiers.new("Bevel", "BEVEL"); bev.width = 0.035; bev.segments = 3
    bpy.ops.object.modifier_apply(modifier=bev.name)
    parts.append(crate)

    def box(centre, size, m):
        bpy.ops.mesh.primitive_cube_add(size=1, location=centre)
        o = bpy.context.active_object; o.scale = size; o.data.materials.append(m); parts.append(o); return o

    t, w, h = 0.012, 0.14, S / 2 + 0.006
    # Two tape bands crossing over the top and running down all four sides to the bottom.
    box((0, 0, h), (w, S + 0.012, t), gold); box((0, 0, h), (S + 0.012, w, t), gold)
    for sx in (-1, 1):
        box((sx * h, 0, 0), (t, w, S), gold); box((0, sx * h, 0), (w, t, S), gold)

    def text(body, size, loc, rot, m, extrude=0.006):
        cu = bpy.data.curves.new("T", "FONT"); cu.body = body; cu.size = size
        cu.align_x = "CENTER"; cu.align_y = "CENTER"; cu.extrude = extrude
        o = bpy.data.objects.new("T", cu); bpy.context.scene.collection.objects.link(o)
        o.location = loc; o.rotation_euler = rot
        bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
        bpy.ops.object.convert(target="MESH")
        o = bpy.context.active_object; o.data.materials.clear(); o.data.materials.append(m); parts.append(o); return o

    def label(normal, rot):
        n = Vector(normal)
        d = h + 0.014
        bpy.ops.mesh.primitive_cylinder_add(radius=0.21, depth=0.014, vertices=48, location=n * d)
        o = bpy.context.active_object; o.rotation_euler = rot; o.data.materials.append(white); parts.append(o)
        text("?", 0.36, n * (d + 0.008), rot, ink)
    hp = math.pi / 2
    label((0, -1, 0), (hp, 0, 0)); label((0, 1, 0), (hp, 0, math.pi))
    label((1, 0, 0), (hp, 0, hp)); label((-1, 0, 0), (hp, 0, -hp))
    label((0, 0, 1), (0, 0, 0))
    # PRIORITY printed along the tape on the four sides, under the labels.
    for normal, rot in (((0, -1, 0), (hp, 0, 0)), ((0, 1, 0), (hp, 0, math.pi)), ((1, 0, 0), (hp, 0, hp)), ((-1, 0, 0), (hp, 0, -hp))):
        n = Vector(normal)
        o = text("PRIORITY", 0.055, n * (h + 0.008) + Vector((0, 0, -0.32)), rot, ink, extrude=0.002)

    o = bake_and_join(parts, "MysteryParcel")
    drop_everything_but([o])
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "Pickup_Mystery.glb"), export_format="GLB", use_selection=True,
                              export_apply=True, export_animations=False, export_yup=True, export_cameras=False, export_lights=False)
    lo, hi = bounds(o)
    print(f"GEAR Pickup_Mystery: {tris(o)} tris, size {[round(x, 2) for x in (hi - lo)]}")


def exclaim():
    """
    The next-house marker, built from scratch -> <out>/Marker_Exclaim.glb (<src> unused, pass "-"): a chunky
    glowing orange "!" (rounded, tapered bar over a ball).
    1.3 m tall, origin at its centre (the beacon bobs and spins it).
    """
    reset()
    def mat(name, rgb, glow):
        m = bpy.data.materials.new(name); m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value = (*rgb, 1); b.inputs["Roughness"].default_value = 0.35
        if glow:
            b.inputs["Emission Color"].default_value = (*rgb, 1); b.inputs["Emission Strength"].default_value = glow
        return m
    fill = mat("ExclaimOrange", (1.0, 0.45, 0.05), 2.0)
    parts = []
    def bar(scale, m):
        bpy.ops.mesh.primitive_cone_add(vertices=32, radius1=0.12 * scale, radius2=0.19 * scale, depth=0.8 * scale, location=(0, 0, 0.25))
        o = bpy.context.active_object
        bpy.ops.object.shade_smooth()
        bv = o.modifiers.new("Round", "BEVEL"); bv.width = 0.05 * scale; bv.segments = 4
        o.data.materials.append(m); parts.append(o)
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.14 * scale, location=(0, 0, -0.43), segments=32, ring_count=16)
        d = bpy.context.active_object; bpy.ops.object.shade_smooth(); d.data.materials.append(m); parts.append(d)
    bar(1.0, fill)   # Round from every side, so it reads the same however the camera sees it.
    o = bake_and_join(parts, "Exclaim")
    drop_everything_but([o])
    lo, hi = bounds(o)
    transform(o, mathutils.Matrix.Translation(-(lo + hi) / 2))
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "Marker_Exclaim.glb"), export_format="GLB", use_selection=True,
                              export_apply=True, export_animations=False, export_yup=True, export_cameras=False, export_lights=False)
    lo, hi = bounds(o)
    print(f"GEAR Marker_Exclaim: {tris(o)} tris, size {[round(x, 2) for x in (hi - lo)]}")


def base_image(o):
    """(material, image texture node) feeding Base Color on the object's first material."""
    m = o.data.materials[0]
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    link = next(l for l in m.node_tree.links if l.to_socket == bsdf.inputs["Base Color"])
    node = link.from_node
    while node.type != "TEX_IMAGE":   # Skip any mix / colour nodes in between.
        node = next(l.from_node for l in m.node_tree.links if l.to_node == node)
    return m, node


def recolor_shirt(o, rgb, name):
    """
    Repaints the grey T-shirt: texels that are unsaturated and not dark (the shirt; skin is warm, the jeans blue,
    hair dark) take `rgb`, keeping their shading. Writes a new image and points the material at it.
    """
    import numpy as np
    m, node = base_image(o)
    src = node.image
    w, h = src.size
    px = np.array(src.pixels[:], dtype=np.float32).reshape(-1, 4)
    rgbx = px[:, :3]
    mx, mn = rgbx.max(1), rgbx.min(1)
    sat = (mx - mn) / np.maximum(mx, 1e-4)
    lum = rgbx @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
    mask = np.clip((0.2 - sat) / 0.08, 0, 1) * np.clip((lum - 0.25) / 0.1, 0, 1)
    # Only where the texture lands on the shirt's part of the body (hips to collar): the pale face highlights
    # and the white sneakers are just as grey. Rasterise those faces' UV triangles into a texel mask.
    me = o.data
    zs = [v.co.z for v in me.vertices]; z0, H = min(zs), max(zs) - min(zs)
    region = np.zeros((h, w), dtype=bool)
    uv = me.uv_layers.active.data
    for poly in me.polygons:
        zc = sum(me.vertices[i].co.z for i in poly.vertices) / len(poly.vertices) - z0
        if not (0.47 * H < zc < 0.84 * H): continue
        pts = [(uv[li].uv.x * w, uv[li].uv.y * h) for li in poly.loop_indices]
        for k in range(1, len(pts) - 1):
            (ax, ay), (bx, by), (cx, cy) = pts[0], pts[k], pts[k + 1]
            x0, x1 = int(max(0, min(ax, bx, cx))), int(min(w - 1, max(ax, bx, cx)) + 1)
            y0, y1 = int(max(0, min(ay, by, cy))), int(min(h - 1, max(ay, by, cy)) + 1)
            if x1 <= x0 or y1 <= y0: continue
            X, Y = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
            d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
            if abs(d) < 1e-9: continue
            l1 = ((by - cy) * (X - cx) + (cx - bx) * (Y - cy)) / d
            l2 = ((cy - ay) * (X - cx) + (ax - cx) * (Y - cy)) / d
            inside = (l1 >= -0.02) & (l2 >= -0.02) & (1 - l1 - l2 >= -0.02)
            region[y0:y1, x0:x1] |= inside
    for _ in range(2):   # Grow 2 texels so island edges don't keep a grey seam.
        g = region.copy()
        g[1:, :] |= region[:-1, :]; g[:-1, :] |= region[1:, :]; g[:, 1:] |= region[:, :-1]; g[:, :-1] |= region[:, 1:]
        region = g
    mask *= region.ravel()
    shade = lum / max(float(np.median(lum[mask > 0.9])) if (mask > 0.9).any() else 0.6, 1e-3)
    tinted = np.clip(np.array(rgb, dtype=np.float32)[None, :] * shade[:, None], 0, 1)
    rgbx[:] = rgbx * (1 - mask[:, None]) + tinted * mask[:, None]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.pixels.foreach_set(px.ravel())
    img.pack()
    node.image = img
    print(f"GEAR {name}: repainted {100 * float((mask > 0.5).mean()):.1f}% of the texture")


def feminise(o, H):
    """Woman: softer, narrower jaw and chin, slightly narrower shoulders, slightly wider hips, long hair."""
    import bmesh
    me = o.data
    vs = [v.co for v in me.vertices]
    head = [v for v in vs if v.z > 0.87 * H]
    hx = sum(v.x for v in head) / len(head); hy = sum(v.y for v in head) / len(head)
    def band(z, lo, hi):   # 0 outside, 1 in the middle, smooth edges.
        if z <= lo or z >= hi: return 0.0
        t = (z - lo) / (hi - lo); return math.sin(t * math.pi)
    for v in me.vertices:
        c = v.co
        # Jaw + chin (lower face): pull in sideways and a touch back.
        j = band(c.z, 0.855 * H, 0.925 * H)
        if j and c.y < hy:   # Front half of the head.
            c.x = hx + (c.x - hx) * (1 - 0.14 * j)
            c.y = hy + (c.y - hy) * (1 - 0.06 * j)
        # Shoulders / upper chest a little narrower, fading out down the arms.
        s = band(c.z, 0.62 * H, 0.86 * H)
        c.x *= 1 - 0.06 * s
        # Hips a little wider.
        hp = band(c.z, 0.44 * H, 0.6 * H)
        c.x *= 1 + 0.05 * hp
    me.update()

    lo, hi = bounds(o)
    head = [o.matrix_world @ v.co for v in me.vertices if v.co.z > 0.87 * H]
    top = max(v.z for v in head)
    r = (max(v.x for v in head) - min(v.x for v in head)) / 2
    hz = top - r * 1.05                     # Centre of the skull.
    hair = bpy.data.materials.new("Hair"); hair.use_nodes = True
    b = next(n for n in hair.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (0.09, 0.05, 0.03, 1); b.inputs["Roughness"].default_value = 0.55
    parts = []
    # Long hair as ONE shell: a dome just over the skull whose lower half falls straight down past the ears to
    # the shoulders (flaring a little), open at the face and the front of the neck.
    bpy.ops.mesh.primitive_uv_sphere_add(radius=1, segments=40, ring_count=24)
    shell = bpy.context.active_object
    bm = bmesh.new(); bm.from_mesh(shell.data)
    cut = []
    fall = r * 2.5                           # Skull centre to the ends of the hair (about the shoulders).
    for v in bm.verts:
        x, y, z = v.co
        if z < -0.97 or (y < -0.3 and z < 0.32): cut.append(v); continue   # Bottom pole; face + throat opening.
        if z >= 0:
            v.co = Vector((x * r * 1.13, y * r * 1.1, z * r * 1.2))
        else:
            t = -z
            hl = max((x * x + y * y) ** 0.5, 1e-4)
            k = 1 + 0.15 * t                 # Flares out toward the ends.
            v.co = Vector((x / hl * r * 1.13 * k, y / hl * r * 1.1 * k, -t * fall))
    bmesh.ops.delete(bm, geom=cut, context="VERTS"); bm.to_mesh(shell.data); bm.free()
    shell.location = (hx, hy + r * 0.06, hz + r * 0.05)
    sol = shell.modifiers.new("Solid", "SOLIDIFY"); sol.thickness = 0.014
    shell.modifiers.new("Smooth", "SUBSURF").levels = 1   # Softens the stepped edge round the face.
    parts.append(shell)
    for p in parts: p.data.materials.append(hair)
    hair_obj = bake_and_join(parts, "Hair")
    return hair_obj


def people():
    """
    <sample (1).glb> -> Prop_Person_Man_A/B/C.glb, Prop_Person_Woman_A/B.glb: street extras. Men 1.78 m,
    women 1.65 m; each a different shirt colour. Turned to face Blender -X (= Unity +X: the road, from the
    LEFT sidewalk, like every Prop_*), grounded. Static (no rig): they stand and watch you go by.
    """
    variants = [("Man_A", False, (0.62, 0.08, 0.08)), ("Man_B", False, (0.1, 0.36, 0.2)), ("Man_C", False, (0.12, 0.18, 0.45)),
                ("Woman_A", True, (0.85, 0.35, 0.55)), ("Woman_B", True, (0.95, 0.75, 0.2))]
    for name, woman, shirt in variants:
        reset(); load(SRC)
        o = bake_and_join(meshes(), "Person")
        drop_everything_but([o])
        ground(o)
        lo, hi = bounds(o); H = hi.z - lo.z
        recolor_shirt(o, shirt, "Shirt_" + name)
        if woman:
            hair = feminise(o, H)
            bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); hair.select_set(True)
            bpy.context.view_layer.objects.active = o
            bpy.ops.object.join()
            o = bpy.context.view_layer.objects.active
        scale_height(o, 1.65 if woman else 1.78)
        transform(o, mathutils.Matrix.Rotation(-math.pi / 2, 4, "Z"))   # Face -X (Unity +X).
        ground(o)
        export(o, "Prop_Person_" + name, 1024)


def wire_pbr(objs, name, files):
    """One new material from loose texture files {socket: filename in TEX} on every mesh in objs."""
    mat = bpy.data.materials.new(name); mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    for socket, file in files.items():
        p = os.path.join(TEX, file)
        if not os.path.exists(p): continue
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(p)
        if socket != "Base Color": n.image.colorspace_settings.name = "Non-Color"
        if socket == "Normal":
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nt.links.new(n.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
        else:
            nt.links.new(n.outputs["Color"], bsdf.inputs[socket])
    for o in objs:
        o.data.materials.clear(); o.data.materials.append(mat)


def axis_rise(o):
    """(axis, sign): the horizontal axis (0 = X, 1 = Y) along which the mesh gets taller, and which way."""
    vs = [o.matrix_world @ v.co for v in o.data.vertices]
    best = (0, 1, 0.0)
    for ax in (0, 1):
        n = len(vs); mx = sum(v[ax] for v in vs) / n; mz = sum(v.z for v in vs) / n
        cov = sum((v[ax] - mx) * (v.z - mz) for v in vs) / n
        sd = (sum((v[ax] - mx) ** 2 for v in vs) / n) ** 0.5 or 1
        if abs(cov / sd) > abs(best[2]): best = (ax, 1 if cov > 0 else -1, cov / sd)
    return best[0], best[1]


def face_rise_forward(o):
    """Turn the mesh so it rises toward Blender -Y (= Unity +Z, the running direction)."""
    ax, sign = axis_rise(o)
    # Rotation about Z taking the rising direction onto -Y.
    angle = {(1, 1): math.pi, (1, -1): 0.0, (0, 1): -math.pi / 2, (0, -1): math.pi / 2}[(ax, sign)]
    transform(o, mathutils.Matrix.Rotation(angle, 4, "Z"))


def drum():
    """<hazards (4).fbx> -> Hazard_TrafficDrum.glb: ONE drum lying on its side (axis along X), centred, 1 m across."""
    reset(); load(SRC)
    ms = meshes()
    keep = min(ms, key=lambda o: abs(o.matrix_world.translation.y))   # The drum at the origin.
    for o in ms:
        if o is not keep: bpy.data.objects.remove(o)
    o = bake_and_join([keep], "Drum")
    drop_everything_but([o])
    transform(o, mathutils.Matrix.Rotation(math.pi / 2, 4, "Y"))      # Standing axis (Z) -> X: it rolls.
    lo, hi = bounds(o)
    transform(o, mathutils.Matrix.Translation(-(lo + hi) / 2))         # Centred: it spins about its middle.
    transform(o, mathutils.Matrix.Scale(1 / (hi.z - lo.z), 4))
    export(o, "Hazard_TrafficDrum", 1024)


def shield():
    """
    <Sheild_Stager.glb> -> Gear_Shield.glb: the round shield the courier carries on his back (Bubble Wrap power-up).
    Front turned to face BACKWARDS (Blender +Y = Unity -Z: the chase camera sees it), the hollow centre filled with
    a metal boss (the source is a cut-away stager model), centred, 1 m across.
    """
    reset(); load(SRC)
    o = bake_and_join(meshes(), "Shield")
    drop_everything_but([o])
    transform(o, mathutils.Matrix.Rotation(math.pi, 4, "Z"))     # Front (-Y in the source) -> +Y.
    lo, hi = bounds(o)
    transform(o, mathutils.Matrix.Translation(-(lo + hi) / 2))
    lo, hi = bounds(o)
    transform(o, mathutils.Matrix.Scale(1 / max(hi.x - lo.x, hi.z - lo.z), 4))
    lo, hi = bounds(o)
    t = hi.y - lo.y
    # The boss: a flattened metal dome over the centre hole, bulging out of the front.
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=0.17, location=(0, 0, 0))
    boss = bpy.context.active_object
    boss.scale = (1, 0.45, 1)
    bpy.ops.object.shade_smooth()
    bpy.ops.object.transform_apply(scale=True)
    mat = bpy.data.materials.new("Boss")
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (0.55, 0.56, 0.58, 1)
    bsdf.inputs["Metallic"].default_value = 0.8
    bsdf.inputs["Roughness"].default_value = 0.35
    boss.data.materials.append(mat)
    bpy.ops.object.select_all(action="DESELECT")
    boss.select_set(True); o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.join()
    export(o, "Gear_Shield", 1024)


def plane():
    """<LooL.glb> -> Gear_Plane.glb: the jet, nose forward, 4.5 m long, wheels on the ground, origin at the cockpit."""
    reset(); load(SRC)
    o = bake_and_join(meshes(), "Plane")
    drop_everything_but([o])
    # The source is ~920k triangles: far too heavy for something on the player. Collapse to ~5 %.
    dec = o.modifiers.new("Decimate", "DECIMATE"); dec.ratio = 0.05
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier=dec.name)
    lo, hi = bounds(o)
    # Length axis = the one the tall tail fin is NOT centred on... simpler: the fin's top is at the back.
    vs = [o.matrix_world @ v.co for v in o.data.vertices]
    top = max(vs, key=lambda v: v.z)
    if abs(hi.x - lo.x) > abs(hi.y - lo.y) * 1.3 and abs(top.x) > abs(top.y):   # Lying along X: turn onto Y.
        transform(o, mathutils.Matrix.Rotation(math.pi / 2, 4, "Z")); vs = [o.matrix_world @ v.co for v in o.data.vertices]; top = max(vs, key=lambda v: v.z)
    lo, hi = bounds(o)
    if top.y < (lo.y + hi.y) / 2: turn_around(o)                       # Tail to +Y, nose to -Y (= Unity +Z).
    # Length = fuselage (Y) span, not the wingspan.
    lo, hi = bounds(o)
    transform(o, mathutils.Matrix.Scale(4.5 / (hi.y - lo.y), 4))
    ground(o)
    lo, hi = bounds(o)
    cockpit = lo.y + (hi.y - lo.y) * 0.22                               # 22 % back from the nose.
    transform(o, mathutils.Matrix.Translation((0, -cockpit, 0)))
    export(o, "Gear_Plane", 1024)


def stairs():
    """<building_staircase_low_poly.glb> -> Prop_Stairs.glb: climbing toward the running direction, grounded."""
    reset(); load(SRC)
    o = bake_and_join(meshes(), "Stairs")
    drop_everything_but([o])
    lo, hi = bounds(o)
    transform(o, mathutils.Matrix.Scale(3.0 / (hi.z - lo.z), 4))      # Real-ish metres (stretched to fit in Unity).
    face_rise_forward(o)
    ground(o)
    export(o, "Prop_Stairs", 1024)


def train():
    """<TrainWagon_01.fbx> <textures> -> Vehicle_Train.glb: the carriage along Y, grounded, PBR wired."""
    reset(); load(SRC)
    ms = meshes()
    wire_pbr(ms, "TrainWagon", {"Base Color": "TrainWagon_01_Diff.jpg", "Metallic": "TrainWagon_01_Metallic.jpg",
                                "Roughness": "TrainWagon_01_Rough.jpg", "Normal": "TrainWagon_01_NRM.jpg"})
    o = bake_and_join(ms, "Train")
    drop_everything_but([o])
    lo, hi = bounds(o)
    if hi.x - lo.x > hi.y - lo.y: transform(o, mathutils.Matrix.Rotation(math.pi / 2, 4, "Z"))
    ground(o)
    export(o, "Vehicle_Train", 1024)


def skateramp():
    """<Ramp.fbx> <textures> -> Prop_SkateRamp.glb: the quarter-pipe rising toward the running direction."""
    reset(); load(SRC)
    ms = meshes()
    wire_pbr(ms, "SkateRamp", {"Base Color": "Ramp_Base_Color.jpg", "Metallic": "Ramp_Metallic.jpg",
                               "Roughness": "Ramp_Roughness.jpg", "Normal": "Ramp_Normal_OGL.jpg"})
    o = bake_and_join(ms, "SkateRamp")
    drop_everything_but([o])
    face_rise_forward(o)
    ground(o)
    straighten_rise(o)
    export(o, "Prop_SkateRamp", 1024)


def straighten_rise(o, bins=48):
    """
    Bends a curved ramp (rising toward -Y) so its riding surface is a straight slope from the ground at the back
    to the full height at the front: the shape of the game's Wedge() collider, so the courier rides ON the ramp
    instead of floating over a quarter-pipe's dip. Each vertex's height is scaled by (straight / curve) at its
    position along the ramp; the sides and underside follow the surface.
    """
    me = o.data
    lo, hi = bounds(o)
    L, H = hi.y - lo.y, hi.z - lo.z
    def t_of(y):   # 0 at the back (+Y), 1 at the front (-Y, the top).
        return min(1.0, max(0.0, (hi.y - y) / L))
    top = [0.0] * bins
    for v in me.vertices:
        w = o.matrix_world @ v.co
        i = min(bins - 1, int(t_of(w.y) * bins))
        top[i] = max(top[i], w.z - lo.z)
    for i in range(1, bins):   # Rising surface: never lower than the slice behind it.
        top[i] = max(top[i], top[i - 1])
    inv = o.matrix_world.inverted()
    for v in me.vertices:
        w = o.matrix_world @ v.co
        t = t_of(w.y)
        f = (t * bins) - 0.5
        i0 = max(0, min(bins - 1, int(math.floor(f)))); i1 = min(bins - 1, i0 + 1); k = max(0.0, min(1.0, f - i0))
        curve = top[i0] * (1 - k) + top[i1] * k
        straight = t * H
        ratio = min(4.0, straight / max(curve, 0.03 * H))
        w.z = lo.z + (w.z - lo.z) * ratio
        v.co = inv @ w
    me.update()
    print(f"GEAR straightened the rise: mid-ramp height {top[bins // 2] / H:.2f} -> 0.50 of {H:.2f} m")


ARM_PARTS = ("Arm", "ForeArm", "Hand", "Thumb", "Index", "Middle", "Ring", "Pinky")


def tidy_weights(mesh, arm, H):
    """
    Clean-ups for a scanned body on the Mixamo skeleton (after separate_arms):
      1. fingers -> hand: a scan's fingers are fused into one lump, so curling finger bones only smears it;
         the hand moves as one rigid piece;
      2. collar: nothing below the head joint follows the head (its Head weight goes to the Neck), so turning
         the head doesn't sweep the shirt collar up round the face;
      3. backpack: skin well behind the back (between hips and shoulders) rides the upper chest only, so the
         bag stays on the back instead of sliding round with a shoulder.
    The model faces Blender -Y, so +Y is behind.
    """
    s = H / 1.78
    B = lambda n: arm.data.bones["mixamorig:" + n].head_local
    vg = lambda n: mesh.vertex_groups.get("mixamorig:" + n) or mesh.vertex_groups.new(name="mixamorig:" + n)
    names = {g.index: g.name.replace("mixamorig:", "") for g in mesh.vertex_groups}
    fingers = {i: ("Left" if n.startswith("Left") else "Right") for i, n in names.items()
               if any(n.startswith(sd + "Hand" + f) for sd in ("Left", "Right") for f in ("Thumb", "Index", "Middle", "Ring", "Pinky"))}
    head_z, neck_z = B("Head").z, B("Neck").z
    collar_hi = neck_z + 0.55 * (head_z - neck_z)
    head_i = mesh.vertex_groups.get("mixamorig:Head")
    neck = vg("Neck"); chest = vg("Spine2")
    spine_y = (B("Spine").y + B("Spine1").y + B("Spine2").y) / 3
    lo_z, hi_z = B("Hips").z + 0.1 * s, B("LeftArm").z + 0.1 * s
    n_fing = n_collar = n_bag = 0
    for v in mesh.data.vertices:
        p = v.co
        # 3. Backpack: rigid on the upper chest.
        if lo_z < p.z < hi_z and p.y - spine_y > 0.17 * s and abs(p.x) < 0.32 * s:
            for g in list(v.groups):
                if g.group != chest.index: mesh.vertex_groups[g.group].remove([v.index])
            chest.add([v.index], 1.0, "REPLACE"); n_bag += 1
            continue
        # 1. Fingers into the hand.
        moved = {"Left": 0.0, "Right": 0.0}
        for g in list(v.groups):
            if g.group in fingers and g.weight > 0:
                moved[fingers[g.group]] += g.weight
                mesh.vertex_groups[g.group].remove([v.index])
        for sd, w in moved.items():
            if w > 0:
                hand = vg(sd + "Hand")
                cur = next((g.weight for g in v.groups if g.group == hand.index), 0.0)
                hand.add([v.index], cur + w, "REPLACE"); n_fing += 1
        # 2. Collar off the head.
        # The Head joint sits about mouth level on a scan, so only the lower neck (the collar) lets go of the head,
        # fading out well below the chin: all of it at the neck joint, none 55% of the way up to the head joint.
        f = (collar_hi - p.z) / max(collar_hi - neck_z, 1e-4)
        if head_i is not None and f > 0:
            f = min(1.0, f)
            w = next((g.weight for g in v.groups if g.group == head_i.index), 0.0)
            if w > 0:
                head_i.add([v.index], w * (1 - f), "REPLACE")
                cur = next((g.weight for g in v.groups if g.group == neck.index), 0.0)
                neck.add([v.index], cur + w * f, "REPLACE"); n_collar += 1
    print(f"GEAR tidy: {n_fing} finger verts -> hand, {n_collar} collar verts off the head, {n_bag} backpack verts -> upper chest")


def cap_slits(bm, cls, ripped, uv=None):
    """
    After the rip, each side of a slit is an open edge chain: seen through when the arm swings away (the torso was
    never modelled under the fused arm). Close each side with a fan of triangles to a new centre vertex sunk a
    little into its own side (body caps into the body, arm caps into the arm), UVs from the chain's average.
    Returns the number of caps.
    """
    import bmesh
    from mathutils import Vector
    caps = 0
    for side in (0, 1):
        # Boundary edges whose one face is on this side.
        ok = lambda e: e in ripped and e.is_valid and e.is_boundary and e.link_faces and e.link_faces[0][cls] == side
        edges = [e for e in ripped if ok(e)]   # Only the rip's own edges: the scan's own openings stay as they are.
        seen = set()
        for start in edges:
            if start in seen: continue
            # Collect the connected chain of boundary edges on this side.
            chain, stack = [], [start]
            while stack:
                e = stack.pop()
                if e in seen: continue
                seen.add(e); chain.append(e)
                for v in e.verts:
                    for e2 in v.link_edges:
                        if e2 not in seen and ok(e2):
                            stack.append(e2)
            if len(chain) < 3: continue
            verts = {v for e in chain for v in e.verts}
            c = sum((v.co for v in verts), Vector()) / len(verts)
            n = sum((f.normal for e in chain for f in e.link_faces), Vector())
            inward = -n.normalized() if n.length > 1e-6 else Vector()
            span = max((v.co - c).length for v in verts)
            centre = bm.verts.new(c + inward * span * 0.25)
            uvs = [l[uv].uv.copy() for e in chain for f in e.link_faces for l in f.loops if l.vert in verts] if uv else []
            for e in chain:
                f0 = e.link_faces[0]
                a, b = e.verts
                # Wind the triangle opposite to the neighbouring face's use of this edge, so normals agree.
                loop = next(l for l in f0.loops if l.edge == e)
                if loop.vert is a: a, b = b, a
                try:
                    f = bm.faces.new((a, b, centre))
                except ValueError:
                    continue
                f[cls] = side
                f.material_index = f0.material_index
                f.smooth = f0.smooth
                if uv and uvs:
                    mid = sum((u for u in uvs), uvs[0] * 0) / len(uvs)
                    for l in f.loops:
                        if l.vert is centre: l[uv].uv = mid
                        else:
                            near = next((l2[uv].uv for l2 in l.vert.link_loops if l2.face is not f), mid)
                            l[uv].uv = near
            caps += 1
    bm.verts.ensure_lookup_table(); bm.verts.index_update()
    return caps


def separate_arms(mesh, arm, H):
    """
    For scans whose arms hang against the body (arms-down rest pose, weights already copied):
      1. each vertex below the shoulders is sorted ARM or BODY by its distance to the arm bones vs the torso /
         leg bones (each over its typical radius). Arm weights come off body skin and vice versa, so a hand by
         the hip no longer drags the hip (and hip skin no longer pins the hand);
      2. faces still bridging arm and body (the scan fused them where they touched) are cut, so nothing
         stretches into a sheet when the arm swings away.
    """
    import bmesh
    from mathutils.geometry import intersect_point_line
    s = H / 1.78
    B = lambda n: arm.data.bones["mixamorig:" + n]
    def seg_dist(p, a, b):
        t = max(0.0, min(1.0, intersect_point_line(p, a, b)[1]))
        return (p - a.lerp(b, t)).length
    arms = {}
    for side in ("Left", "Right"):
        sh, el, wr = B(side + "Arm").head_local, B(side + "ForeArm").head_local, B(side + "Hand").head_local
        tip = wr + (wr - el).normalized() * 0.18 * s
        arms[side] = [(sh, el), (el, wr), (wr, tip)]
    R_SEG = [0.055 * s, 0.05 * s, 0.08 * s]   # Upper arm, forearm, hand (a flat hand is wide: keep all of it on the arm).
    spine = [B(n).head_local for n in ("Hips", "Spine", "Spine1", "Spine2", "Neck")]
    torso = list(zip(spine[:-1], spine[1:]))
    legs = [(B(sd + "UpLeg").head_local, B(sd + "Leg").head_local) for sd in ("Left", "Right")]
    shoulder_z = min(B("LeftArm").head_local.z, B("RightArm").head_local.z) - 0.04 * s
    armpit_z = shoulder_z - 0.09 * s   # The armpit: where the arm starts touching the body.
    R_ARM, R_TORSO, R_LEG = 0.05 * s, 0.14 * s, 0.09 * s

    groups = {vg.index: vg.name.replace("mixamorig:", "") for vg in mesh.vertex_groups}
    is_arm_group = lambda n: any(n.startswith(sd + part) for sd in ("Left", "Right") for part in ARM_PARTS)
    body_keep = ("Spine2", "LeftShoulder", "RightShoulder")
    arm_side = {}
    for v in mesh.data.vertices:
        p = v.co
        if p.z > shoulder_z: continue
        side = "Left" if p.x > 0 else "Right"
        d_arm = min(seg_dist(p, a, b) / r for (a, b), r in zip(arms[side], R_SEG))
        d_body = min(min(seg_dist(p, a, b) for a, b in torso) / R_TORSO, min(seg_dist(p, a, b) for a, b in legs) / R_LEG)
        arm_side[v.index] = d_arm < d_body
    # Whole faces go one way (majority of their corners), then the mesh is RIPPED along the arm/body boundary:
    # those edges get their own vertices on each side, so the arm comes away cleanly. No face is deleted (holes
    # showed as "peeled skin") and none stretches into a sheet when the arm lifts off the body.
    bm = bmesh.new(); bm.from_mesh(mesh.data)
    bm.verts.ensure_lookup_table()
    cls = bm.faces.layers.int.new("arm_class")
    for f in bm.faces:
        votes = [arm_side[v.index] for v in f.verts if v.index in arm_side]
        f[cls] = 1 if votes and sum(votes) * 2 > len(votes) else 0
    # Smooth the split: a face whose edge-neighbours mostly disagree with it joins them (a few passes). The raw
    # per-face vote zig-zags, and every zig is a loose spike of jacket that flaps with the arm.
    for _ in range(4):
        flips = []
        for f in bm.faces:
            if min(v.co.z for v in f.verts) > shoulder_z: continue
            nb = [g[cls] for e in f.edges for g in e.link_faces if g is not f]
            if len(nb) >= 2 and sum(1 for c in nb if c != f[cls]) * 3 >= len(nb) * 2:
                flips.append(f)
        if not flips: break
        for f in flips: f[cls] = 1 - f[cls]
    # Only BELOW THE ARMPIT, where the scan fused arm and body: above it (the shoulder cap) arm and body stay one
    # skin, so the deltoid doesn't tear open into flaps when the arm moves.
    seam_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.link_faces[0][cls] != e.link_faces[1][cls]
                  and max(v.co.z for v in e.verts) < armpit_z]
    ripped = set(bmesh.ops.split_edges(bm, edges=seam_edges)["edges"]) if seam_edges else set()
    bm.verts.ensure_lookup_table()
    capped = cap_slits(bm, cls, ripped, uv=bm.loops.layers.uv.active)
    below = {v.index for v in bm.verts if v.co.z <= shoulder_z}
    arm_side = {}
    for v in bm.verts:
        if v.index not in below or not v.link_faces: continue
        arm_side[v.index] = sum(f[cls] for f in v.link_faces) * 2 > len(v.link_faces)
    bm.faces.layers.int.remove(cls)
    bm.to_mesh(mesh.data); bm.free(); mesh.data.update()
    seam = len(seam_edges)
    stripped = 0
    for v in mesh.data.vertices:
        if v.index not in arm_side: continue
        if v.co.z >= armpit_z and v.groups: continue   # Shoulder cap: one skin, keep its blended weights.
        on_arm = arm_side[v.index]
        for g in list(v.groups):
            n = groups[g.group]
            drop = (not on_arm and is_arm_group(n)) or (on_arm and not is_arm_group(n) and n not in body_keep)
            if drop and g.weight > 0:
                mesh.vertex_groups[g.group].remove([v.index]); stripped += 1
        if not any(g.weight > 0 for g in v.groups):   # Lost everything: the nearest bone of its own kind.
            p = v.co; side = "Left" if p.x > 0 else "Right"
            if on_arm:
                names = [side + "Arm", side + "ForeArm", side + "Hand"]
                i = min(range(3), key=lambda k: seg_dist(p, *arms[side][k]))
                n = names[i]
            else:
                n = "Spine" if p.z > B("Hips").head_local.z + 0.08 * s else ("LeftUpLeg" if p.x > 0 else "RightUpLeg")
            vg = mesh.vertex_groups.get("mixamorig:" + n) or mesh.vertex_groups.new(name="mixamorig:" + n)
            vg.add([v.index], 1.0, "REPLACE")
    print(f"GEAR arms: {sum(arm_side.values())} arm verts, {stripped} weights stripped, {seam} edges ripped below the armpit, "
          f"{capped} slit caps")


def rig():
    """
    <Character_Courier.glb> <out> <Mixamo clip .fbx with skin> -> Character_Courier_Rigged.fbx
    Puts the courier (a static scan, arms down) on Mixamo's own skeleton so Mixamo clips play on him:
      1. the Mixamo armature (from any downloaded clip, its "Beta" dummy included) scaled to his height;
      2. its arms swung down to his, the dummy baked in that pose, that pose made the rest pose;
      3. the dummy's skin weights copied onto him (nearest surface): robust on a scan, unlike bone heat;
      4. arms swung back up: he is baked into Mixamo's exact T-pose, and the rest pose is T again.
    Optional 5th / 6th args: the output name (default Character_Courier_Rigged) and a turn in degrees about Z
    applied first, so the model faces Blender -Y (the street people are exported facing -X: pass 90).
    """
    out_name = args[4] if len(args) > 4 else "Character_Courier_Rigged"
    turn = float(args[5]) if len(args) > 5 else 0.0
    heat = len(args) > 6 and args[6] == "arms"   # 7th arg "arms": separate_arms() (scans whose arms touch the body).
    reset()
    bpy.ops.import_scene.gltf(filepath=SRC)
    courier = bake_and_join(meshes(), "Courier")
    drop_everything_but([courier])
    if turn:
        transform(courier, mathutils.Matrix.Rotation(math.radians(turn), 4, "Z"))
    ground(courier)   # Feet at z = 0 (some models come centred on their middle).
    lo, hi = bounds(courier); H = hi.z - lo.z

    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=TEX, automatic_bone_orientation=False)
    new = [o for o in bpy.context.scene.objects if o not in before]
    arm = next(o for o in new if o.type == "ARMATURE")
    beta = [o for o in new if o.type == "MESH"]
    for o in new:
        if o is not arm and o not in beta: bpy.data.objects.remove(o)
    arm.animation_data_clear()
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"; pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)

    def apply_all():
        bpy.ops.object.mode_set(mode="OBJECT") if bpy.context.object and bpy.context.object.mode != "OBJECT" else None
        bpy.ops.object.select_all(action="DESELECT")
        for o in [arm] + beta: o.select_set(True)
        bpy.context.view_layer.objects.active = arm
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        bpy.context.view_layer.update()

    apply_all()
    B = lambda n: arm.data.bones["mixamorig:" + n]
    # 1. Height: the top-of-head joint to his head top; hips over his hips (front/back by the waist slice).
    k = H / B("HeadTop_End").head_local.z
    arm.scale = (k, k, k); apply_all()
    vs = [courier.matrix_world @ v.co for v in courier.data.vertices]
    waist = [v for v in vs if 0.5 * H < v.z < 0.6 * H]
    cy = sum(v.y for v in waist) / len(waist)
    hips = B("Hips").head_local
    arm.location = (-hips.x, cy - hips.y, 0); apply_all()

    # 2. Arms down to his: aim each upper arm from the shoulder at the centroid of his hand.
    turned = {}
    for side in ("Left", "Right"):
        sh = B(side + "Arm").head_local
        band = [v for v in vs if 0.40 * H < v.z < 0.52 * H and v.x * sh.x > 0]
        band.sort(key=lambda v: -abs(v.x))
        hand = band[: max(10, len(band) // 25)]
        target = sum(hand, Vector()) / len(hand)
        rest_dir = (B(side + "Hand").head_local - sh).normalized()
        want = (target - sh).normalized()
        rot = rest_dir.rotation_difference(want)
        bq = B(side + "Arm").matrix_local.to_quaternion()
        q = bq.inverted() @ rot @ bq
        arm.pose.bones["mixamorig:" + side + "Arm"].rotation_quaternion = q
        turned[side + "Arm"] = q
        print(f"GEAR arm {side}: down {math.degrees(rest_dir.angle(want)):.0f} deg")
    bpy.context.view_layer.update()

    # Bake the dummy in that pose, then make the pose the rest pose.
    bpy.ops.object.select_all(action="DESELECT")
    for o in beta:
        bpy.context.view_layer.objects.active = o
        for m in list(o.modifiers):
            if m.type == "ARMATURE": bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.context.view_layer.objects.active = arm; arm.select_set(True)
    bpy.ops.object.mode_set(mode="POSE"); bpy.ops.pose.select_all(action="SELECT"); bpy.ops.pose.armature_apply(selected=False)
    bpy.ops.object.mode_set(mode="OBJECT")

    # 3. Weights: join the dummy, copy its vertex groups onto the courier by nearest surface.
    bpy.ops.object.select_all(action="DESELECT")
    for o in beta: o.select_set(True)
    bpy.context.view_layer.objects.active = beta[0]
    if len(beta) > 1: bpy.ops.object.join()
    dummy = bpy.context.view_layer.objects.active
    courier.parent = None

    def transfer(target):
        dt = target.modifiers.new("Weights", "DATA_TRANSFER")
        dt.object = dummy; dt.use_vert_data = True; dt.data_types_verts = {"VGROUP_WEIGHTS"}
        dt.vert_mapping = "POLYINTERP_NEAREST"; dt.layers_vgroup_select_src = "ALL"; dt.layers_vgroup_select_dst = "NAME"
        bpy.ops.object.select_all(action="DESELECT"); target.select_set(True); bpy.context.view_layer.objects.active = target
        bpy.ops.object.datalayout_transfer(modifier=dt.name)
        bpy.ops.object.modifier_apply(modifier=dt.name)

    transfer(courier)
    if heat:
        separate_arms(courier, arm, H)
        tidy_weights(courier, arm, H)

    # Hair (the women's added shell) rides the head only: never the arms or shoulders.
    hair_slot = next((i for i, m in enumerate(courier.data.materials) if m and m.name.startswith("Hair")), None)
    if hair_slot is not None:
        head = courier.vertex_groups.get("mixamorig:Head") or courier.vertex_groups.new(name="mixamorig:Head")
        hair_verts = {vi for p in courier.data.polygons if p.material_index == hair_slot for vi in p.vertices}
        for vg in courier.vertex_groups:
            if vg != head: vg.remove(list(hair_verts))
        head.add(list(hair_verts), 1.0, "REPLACE")
        print(f"GEAR hair: {len(hair_verts)} verts pinned to the head")

    bpy.ops.object.select_all(action="DESELECT"); courier.select_set(True); bpy.context.view_layer.objects.active = courier
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
    unweighted = sum(1 for v in courier.data.vertices if not any(g.weight > 0 for g in v.groups))
    print(f"GEAR weights: {len(courier.vertex_groups)} groups, {unweighted} of {len(courier.data.vertices)} verts unweighted")
    bpy.data.objects.remove(dummy)
    mod = courier.modifiers.new("Armature", "ARMATURE"); mod.object = arm
    courier.parent = arm

    # 4. Back to Mixamo's T-pose: undo the arm turn, bake him in it, make it the rest pose again.
    for name, q in turned.items(): arm.pose.bones["mixamorig:" + name].rotation_quaternion = q.inverted()
    bpy.context.view_layer.update()
    bpy.context.view_layer.objects.active = courier
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.context.view_layer.objects.active = arm; arm.select_set(True)
    bpy.ops.object.mode_set(mode="POSE"); bpy.ops.pose.select_all(action="SELECT"); bpy.ops.pose.armature_apply(selected=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    mod = courier.modifiers.new("Armature", "ARMATURE"); mod.object = arm

    # Textures to files next to the FBX (glTF images arrive packed), then embed them.
    for img in bpy.data.images:
        if img.size[0] == 0: continue
        w, h = img.size
        if max(w, h) > 1024: img.scale(max(1, w * 1024 // max(w, h)), max(1, h * 1024 // max(w, h)))
        img.filepath_raw = os.path.join(OUT, "".join(c for c in img.name if c.isalnum() or c in "_-") + ".png")
        img.file_format = "PNG"; img.save()
    bpy.ops.object.select_all(action="DESELECT"); arm.select_set(True); courier.select_set(True)
    bpy.context.view_layer.objects.active = arm
    path = os.path.join(OUT, out_name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, add_leaf_bones=False,
                             bake_anim=False, path_mode="COPY", embed_textures=True, apply_scale_options="FBX_SCALE_ALL")
    # Unity doesn't reliably wire FBX-embedded textures to the imported materials: also write each material's
    # base colour image beside the FBX as <out_name>_<material>.png (DevMapBuilder.Solid picks those up).
    for slot in courier.material_slots:
        mat = slot.material
        if mat is None or not mat.use_nodes:
            continue
        bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        link = bsdf.inputs["Base Color"].links[0] if bsdf and bsdf.inputs["Base Color"].is_linked else None
        node = link.from_node if link else None
        if node is None or node.type != "TEX_IMAGE" or node.image is None:
            continue
        png = os.path.join(OUT, f"{out_name}_{mat.name}.png")
        img = node.image.copy()
        img.file_format = "PNG"
        img.filepath_raw = png
        img.save(filepath=png)
        print(f"GEAR texture {os.path.basename(png)} {img.size[0]}x{img.size[1]}")
    lo, hi = bounds(courier)
    print(f"GEAR {out_name}: {tris(courier)} tris, size {[round(x, 2) for x in (hi - lo)]}")


{"character": character, "rocket": rocket, "drone": drone, "vehicles": vehicles, "barriers": barriers, "heightbar": heightbar,
 "rig": rig, "mystery": mystery, "people": people, "exclaim": exclaim, "drum": drum, "plane": plane, "shield": shield, "stairs": stairs, "train": train, "skateramp": skateramp}[JOB]()
