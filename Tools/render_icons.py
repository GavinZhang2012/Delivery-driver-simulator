"""
Renders the power-up icons for the HUD (transparent PNGs, Assets/_Game/Art/UI/Icons):

    blender -b --factory-startup --python Tools/render_icons.py -- <project Assets/_Game folder>

    Icon_EspressoOverdrive.png    the car you turn into (Art/Vehicles/Vehicle_Cubara.glb)
    Icon_BubbleWrapShield.png     the shield on your back (Art/Gear/Gear_Shield.glb)
    Icon_PackageMagnet.png        a red horseshoe magnet (modelled here)
    Icon_ExpressDroneLift.png     the drone you hang from (Art/Hazards/Hazard_Drone.glb)
    Icon_DoubleTipMultiplier.png  a gold "x2" coin (modelled here)
    Icon_Badge.png                a white disc the HUD tints per power-up (behind the icon)
    Icon_Ring.png                 a white ring the HUD fills radially: the time left

Icons are named after PowerUpType, so RunHUD finds them by name.
"""
import bpy, sys, os, math
import numpy as np
from mathutils import Vector

GAME = sys.argv[sys.argv.index("--") + 1]
OUT = os.path.join(GAME, "Art", "UI", "Icons")
os.makedirs(OUT, exist_ok=True)
SIZE = 256


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def material(name, rgb, metallic=0.0, rough=0.5):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)        # Workbench MATERIAL colour.
    m.metallic = metallic
    m.roughness = rough
    return m


def render(path, view, color_type, zoom=1.12):
    """Frames every mesh (orthographic, along `view`, looking at their centre) and writes a transparent PNG."""
    sc = bpy.context.scene
    pts = [o.matrix_world @ Vector(c) for o in mesh_objects() for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    c = (lo + hi) / 2
    d = Vector(view).normalized()
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    cam.data.type = "ORTHO"
    cam.location = c + d * 20
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    # Ortho size: the bounds' corners projected onto the camera plane.
    bpy.context.view_layer.update()
    inv = cam.matrix_world.inverted()
    corners = [inv @ Vector((x, y, z)) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z)]
    span = max(max(p.x for p in corners) - min(p.x for p in corners), max(p.y for p in corners) - min(p.y for p in corners))
    cam.data.ortho_scale = span * zoom
    sc.camera = cam
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.light = "STUDIO"
    sc.display.shading.color_type = color_type
    sc.display.shading.show_object_outline = True
    sc.display.shading.object_outline_color = (0.05, 0.05, 0.08)
    sc.display.shading.show_cavity = True
    sc.display.shading.cavity_type = "WORLD"
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = SIZE
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("ICON", os.path.basename(path))


def import_glb(rel):
    bpy.ops.import_scene.gltf(filepath=os.path.join(GAME, rel))


# ---------------------------------------------------------------- the five icons

reset(); import_glb("Art/Vehicles/Vehicle_Cubara.glb")
render(os.path.join(OUT, "Icon_EspressoOverdrive.png"), (1.0, -1.2, 0.7), "TEXTURE", zoom=0.86)

reset(); import_glb("Art/Gear/Gear_Shield.glb")
render(os.path.join(OUT, "Icon_BubbleWrapShield.png"), (-0.35, 1.0, 0.15), "TEXTURE", zoom=1.05)

reset(); import_glb("Art/Hazards/Hazard_Drone.glb")
render(os.path.join(OUT, "Icon_ExpressDroneLift.png"), (0.6, -0.8, 1.1), "TEXTURE", zoom=0.82)

# Magnet: an upside-down U (half torus + two legs), red with silver tips.
reset()
red, silver = material("Red", (0.85, 0.08, 0.06)), material("Silver", (0.85, 0.87, 0.9), 0.8, 0.3)
bpy.ops.mesh.primitive_torus_add(major_radius=0.6, minor_radius=0.22, major_segments=48, minor_segments=16, rotation=(math.pi / 2, 0, 0))
arc = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
me = arc.data
import bmesh
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -1e-4], context="VERTS")
bm.to_mesh(me); bm.free()
arc.data.materials.append(red)
for x in (-0.6, 0.6):
    bpy.ops.mesh.primitive_cylinder_add(radius=0.22, depth=0.55, location=(x, 0, -0.275))
    bpy.context.active_object.data.materials.append(red)
    bpy.ops.mesh.primitive_cylinder_add(radius=0.225, depth=0.25, location=(x, 0, -0.675))
    bpy.context.active_object.data.materials.append(silver)
for o in mesh_objects():
    bpy.context.view_layer.objects.active = o; o.select_set(True)
bpy.ops.object.shade_smooth()
render(os.path.join(OUT, "Icon_PackageMagnet.png"), (0.35, -1.0, 0.25), "MATERIAL", zoom=1.18)

# Double tips: a gold coin standing up with "x2" on its face.
reset()
gold, green = material("Gold", (1.0, 0.78, 0.2)), material("Brown", (0.4, 0.22, 0.04))
bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=1.0, depth=0.18, rotation=(math.pi / 2, 0, 0))
coin = bpy.context.active_object; coin.data.materials.append(gold)
bpy.ops.object.shade_smooth()
bpy.ops.object.text_add(location=(0, -0.1, 0), rotation=(math.pi / 2, 0, 0))
txt = bpy.context.active_object
txt.data.body = "x2"
txt.data.align_x = "CENTER"; txt.data.align_y = "CENTER"
txt.data.size = 1.05
txt.data.extrude = 0.05
txt.data.materials.append(green)
bpy.ops.object.convert(target="MESH")
render(os.path.join(OUT, "Icon_DoubleTipMultiplier.png"), (0.15, -1.0, 0.1), "MATERIAL", zoom=1.08)


# ---------------------------------------------------------------- badge + ring (drawn, not rendered)

def save_rgba(arr, name):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.pixels[:] = np.flipud(arr).ravel()
    img.filepath_raw = os.path.join(OUT, name + ".png")
    img.file_format = "PNG"
    img.save()
    print("ICON", name + ".png")


yy, xx = np.mgrid[0:SIZE, 0:SIZE] + 0.5
r = np.hypot(xx - SIZE / 2, yy - SIZE / 2) / (SIZE / 2)          # 0 centre .. 1 edge
aa = 1.5 / (SIZE / 2)                                             # Anti-aliasing width.
disc = np.clip((0.98 - r) / aa, 0, 1)
shade = 1.0 - 0.28 * np.clip((yy / SIZE), 0, 1)                   # Lighter at the top.
rim = np.clip((r - 0.86) / 0.04, 0, 1) * 0.25                     # A slightly darker rim.
badge = np.zeros((SIZE, SIZE, 4), np.float32)
badge[..., :3] = (shade * (1 - rim))[..., None]
badge[..., 3] = disc
save_rgba(badge, "Icon_Badge")

ring = np.zeros((SIZE, SIZE, 4), np.float32)
ring[..., :3] = 1.0
ring[..., 3] = np.clip((0.98 - r) / aa, 0, 1) * np.clip((r - 0.84) / aa, 0, 1)
save_rgba(ring, "Icon_Ring")
