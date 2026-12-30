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
    export(o, "Prop_SkateRamp", 1024)


def rig():
    """
    <Character_Courier.glb> <out> <Mixamo clip .fbx with skin> -> Character_Courier_Rigged.fbx
    Puts the courier (a static scan, arms down) on Mixamo's own skeleton so Mixamo clips play on him:
      1. the Mixamo armature (from any downloaded clip, its "Beta" dummy included) scaled to his height;
      2. its arms swung down to his, the dummy baked in that pose, that pose made the rest pose;
      3. the dummy's skin weights copied onto him (nearest surface): robust on a scan, unlike bone heat;
      4. arms swung back up: he is baked into Mixamo's exact T-pose, and the rest pose is T again.
    """
    reset()
    bpy.ops.import_scene.gltf(filepath=SRC)
    courier = bake_and_join(meshes(), "Courier")
    drop_everything_but([courier])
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
    dt = courier.modifiers.new("Weights", "DATA_TRANSFER")
    dt.object = dummy; dt.use_vert_data = True; dt.data_types_verts = {"VGROUP_WEIGHTS"}
    dt.vert_mapping = "POLYINTERP_NEAREST"; dt.layers_vgroup_select_src = "ALL"; dt.layers_vgroup_select_dst = "NAME"
    bpy.ops.object.select_all(action="DESELECT"); courier.select_set(True); bpy.context.view_layer.objects.active = courier
    bpy.ops.object.datalayout_transfer(modifier=dt.name)
    bpy.ops.object.modifier_apply(modifier=dt.name)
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
    path = os.path.join(OUT, "Character_Courier_Rigged.fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, add_leaf_bones=False,
                             bake_anim=False, path_mode="COPY", embed_textures=True, apply_scale_options="FBX_SCALE_ALL")
    lo, hi = bounds(courier)
    print(f"GEAR Character_Courier_Rigged: {tris(courier)} tris, size {[round(x, 2) for x in (hi - lo)]}")


{"character": character, "rocket": rocket, "drone": drone, "vehicles": vehicles, "barriers": barriers, "heightbar": heightbar,
 "rig": rig, "mystery": mystery, "drum": drum, "plane": plane, "stairs": stairs, "train": train, "skateramp": skateramp}[JOB]()
