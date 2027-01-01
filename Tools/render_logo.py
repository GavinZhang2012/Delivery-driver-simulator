"""
Renders the title screen art (Assets/_Game/Art/UI):

    blender -b --factory-startup --python Tools/render_logo.py -- <project Assets/_Game folder> [font.ttf]

    Logo.png       "DELIVERY / DRIVER" in chunky extruded letters (yellow face, dark sides, outline) with a
                   taped parcel box, tilted a little: the splash's title. Transparent.
    Vignette.png   white, transparent in the middle and opaque at the corners: tinted dark over the 3D street.
    Fade.png       a vertical white gradient (opaque at the bottom): bands behind text, tinted dark.
    KeyCap.png     a rounded keyboard key (white, soft bottom edge), tinted in the HUD: the "Enter" prompt.
"""
import bpy, sys, os, math
import numpy as np
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
GAME = args[0]
FONT = args[1] if len(args) > 1 else "C:/Windows/Fonts/ariblk.ttf"
OUT = os.path.join(GAME, "Art", "UI")
os.makedirs(OUT, exist_ok=True)


def mat(name, rgb):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    return m


OUTLINE = None


def text(body, size, loc, face, side, extrude=0.16, bevel=0.035, spacing=1.0):
    bpy.ops.object.text_add(location=loc)
    t = bpy.context.active_object
    t.data.body = body
    if os.path.exists(FONT): t.data.font = bpy.data.fonts.load(FONT)
    t.data.size = size
    t.data.align_x = "CENTER"; t.data.align_y = "CENTER"
    t.data.extrude = extrude
    t.data.bevel_depth = bevel
    t.data.bevel_resolution = 2
    t.data.space_character = spacing
    t.data.materials.append(face)
    t.data.materials.append(side)
    bpy.ops.object.convert(target="MESH")
    o = bpy.context.active_object
    # Faces pointing at the camera (+Z) get the face colour, the extruded sides / back the side colour.
    for p in o.data.polygons:
        p.material_index = 0 if p.normal.z > 0.6 else 1
    # A thick dark outline: the same word, grown, flat, just behind it (cartoon logo style).
    bpy.ops.object.text_add(location=(loc[0], loc[1], loc[2] - extrude - 0.12))
    ol = bpy.context.active_object
    ol.data.body = body
    if os.path.exists(FONT): ol.data.font = bpy.data.fonts.load(FONT)
    ol.data.size = size; ol.data.align_x = "CENTER"; ol.data.align_y = "CENTER"
    ol.data.space_character = spacing
    ol.data.offset = 0.075 * size
    ol.data.extrude = 0.06
    ol.data.materials.append(OUTLINE)
    bpy.ops.object.convert(target="MESH")
    return o


def box(size):
    """A cardboard parcel with a tape strip over the top and down the front, built at the origin, joined."""
    card, tape = mat("Card", (0.80, 0.53, 0.26)), mat("Tape", (0.96, 0.86, 0.6))
    bpy.ops.mesh.primitive_cube_add(size=1)
    b = bpy.context.active_object; b.scale = (size, size * 0.8, size * 0.8)
    bpy.ops.object.transform_apply(scale=True)
    bev = b.modifiers.new("b", "BEVEL"); bev.width = size * 0.06; bev.segments = 2
    bpy.ops.object.modifier_apply(modifier=bev.name)
    b.data.materials.append(card)
    parts = [b]
    for sc_ in ((size * 0.2, size * 0.82, size * 0.82), (size * 1.02, size * 0.2, size * 0.82)):
        bpy.ops.mesh.primitive_cube_add(size=1)
        t = bpy.context.active_object; t.scale = sc_
        bpy.ops.object.transform_apply(scale=True)
        t.data.materials.append(tape); parts.append(t)
    bpy.ops.object.select_all(action="DESELECT")
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = b
    bpy.ops.object.join()
    return b


# ---------------------------------------------------------------- the logo
bpy.ops.wm.read_factory_settings(use_empty=True)
OUTLINE = mat("Outline", (0.07, 0.035, 0.02))
yellow, brown = mat("Face", (1.0, 0.78, 0.08)), mat("Side", (0.55, 0.28, 0.02))
white, red = mat("Face2", (1.0, 1.0, 1.0)), mat("Side2", (0.62, 0.1, 0.04))
top = text("DELIVERY", 1.0, (0.0, 0.58, 0), yellow, brown, spacing=0.92)
bottom = text("DRIVER", 1.22, (0.15, -0.6, 0), white, red, extrude=0.2, spacing=0.92)
parcel = box(1.05)
parcel.location = (-2.62, 0.02, 0.7)
parcel.rotation_euler = (math.radians(20), math.radians(-28), math.radians(14))
# Speed streaks trailing behind the parcel (it flies right, into the words).
streak = mat("Streak", (1.0, 0.76, 0.05))
for y, w in ((0.35, 1.1), (0.0, 1.7), (-0.35, 0.9)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(-3.35 - w / 2, y, -0.2))
    st = bpy.context.active_object; st.scale = (w, 0.11, 0.06); st.data.materials.append(streak)
# One group, tilted up a few degrees (reads as motion).
root = bpy.data.objects.new("root", None); bpy.context.scene.collection.objects.link(root)
for o in [o for o in bpy.context.scene.objects if o.type == "MESH"]: o.parent = root
root.rotation_euler = (0, 0, math.radians(4))
bpy.context.view_layer.update()

sc = bpy.context.scene
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = "ORTHO"
cam.rotation_euler = (math.radians(-14), math.radians(10), 0)
pts = [o.matrix_world @ Vector(c) for o in sc.objects if o.type == "MESH" for c in o.bound_box]
centre = sum(pts, Vector()) / len(pts)
fwd = cam.rotation_euler.to_matrix() @ Vector((0, 0, -1))
cam.location = centre - fwd * 30
bpy.context.view_layer.update()
inv = cam.matrix_world.inverted()
q = [inv @ p for p in pts]
x0, x1 = min(v.x for v in q), max(v.x for v in q); y0, y1 = min(v.y for v in q), max(v.y for v in q)
cam.location = cam.matrix_world @ Vector(((x0 + x1) / 2, (y0 + y1) / 2, 0))
W, H = (x1 - x0) * 1.04, (y1 - y0) * 1.1
cam.data.ortho_scale = max(W, H)
sc.render.resolution_x = 2048
sc.render.resolution_y = int(2048 * H / W) if W >= H else 2048
sc.render.engine = "BLENDER_WORKBENCH"
sc.view_settings.view_transform = "Standard"   # Not Filmic / AgX: the colours stay punchy.
sh = sc.display.shading
sh.light = "FLAT"; sh.color_type = "MATERIAL"   # Flat, cartoon-style colour: the dark sides and outline give the depth.
sh.show_object_outline = True; sh.object_outline_color = (0.06, 0.03, 0.02)
sh.show_cavity = True; sh.cavity_type = "BOTH"; sh.cavity_ridge_factor = 1.6; sh.cavity_valley_factor = 1.6
sc.render.film_transparent = True
sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_mode = "RGBA"
sc.render.filepath = os.path.join(OUT, "Logo.png")
bpy.ops.render.render(write_still=True)
print("ART Logo.png", sc.render.resolution_x, sc.render.resolution_y)


# ---------------------------------------------------------------- vignette, fade, key cap (drawn)
def save(arr, name):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.pixels[:] = np.flipud(arr).astype(np.float32).ravel()
    img.filepath_raw = os.path.join(OUT, name + ".png"); img.file_format = "PNG"; img.save()
    print("ART", name + ".png")


N = 512
yy, xx = (np.mgrid[0:N, 0:N] + 0.5) / N * 2 - 1
r = np.sqrt((xx * 1.0) ** 2 + (yy * 1.15) ** 2)
v = np.clip((r - 0.55) / 0.85, 0, 1) ** 1.6
vig = np.ones((N, N, 4)); vig[..., 3] = v
save(vig, "Vignette")

g = np.linspace(0, 1, 256)[::-1]              # Row 0 (top) transparent -> bottom opaque.
fade = np.ones((256, 8, 4)); fade[..., 3] = (np.clip(1 - g, 0, 1) ** 1.8)[:, None]   # Row 0 = top: transparent.
save(fade, "Fade")

KW, KH, R = 256, 160, 30
ky, kx = np.mgrid[0:KH, 0:KW] + 0.5
def rounded(x0, y0, x1, y1, rad):
    dx = np.maximum(np.maximum(x0 + rad - kx, kx - (x1 - rad)), 0)
    dy = np.maximum(np.maximum(y0 + rad - ky, ky - (y1 - rad)), 0)
    return np.clip(rad - np.hypot(dx, dy) + 0.5, 0, 1)
base = rounded(4, 10, KW - 4, KH - 4, R)       # The key's body (its lower edge shows as the "side").
topf = rounded(10, 6, KW - 10, KH - 22, R - 6)  # The key top, raised.
key = np.zeros((KH, KW, 4))
key[..., :3] = (0.72 * base * (1 - topf) + 1.0 * topf)[..., None]
key[..., 3] = np.maximum(base, topf)
save(key, "KeyCap")
