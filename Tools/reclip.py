"""
Re-exports Mixamo clips on the rigged courier's own skeleton and skin, so Unity reads them right.

Raw Mixamo downloads made "without skin" have no bind pose: Unity builds their Humanoid avatar from the
file's resting pose, which is the clip's FIRST FRAME, not a T-pose, and every frame is then read relative to
that (arms down in the clip came out straight out on the courier). Here each clip plays directly on the
courier's armature (same mixamorig bone names, true T-pose rest: rotations carry over 1:1, as the Blender
previews showed), and is exported WITH his skinned mesh, so the file has a real T-pose bind pose.

    blender -b --factory-startup --python Tools/reclip.py -- <Character_Courier_Rigged.fbx> <out dir> <clip.fbx> [<clip.fbx> ...]

Each output keeps the clip's file name. Unity imports them as GENERIC clips (CourierAnimImport): each bone's
rotation is played straight onto the same-named bone, exactly like Blender, with no Humanoid retargeting (which
left the scanned courier's arms stuck out in a T). The hips' height is kept (crouches, leaps), rescaled to the
courier; its forward travel and every other bone's location are dropped. RECLIP_HIPS=none drops the hips'
height too (the street people, who are shorter than the courier).
"""
import bpy, sys, os

args = sys.argv[sys.argv.index("--") + 1:]
RIG, OUT, CLIPS = args[0], args[1], args[2:]
HIPS = os.environ.get("RECLIP_HIPS", "y")
os.makedirs(OUT, exist_ok=True)


def curves(act):
    """(owner, fcurve) pairs; Blender 5 keeps an action's curves in layered channelbags."""
    if hasattr(act, "layers") and act.layers:
        return [(cb, fc) for l in act.layers for s in l.strips for cb in s.channelbags for fc in list(cb.fcurves)]
    return [(act, fc) for fc in list(act.fcurves)]


def hips_height(arm):
    """World height of the hips joint at rest."""
    return (arm.matrix_world @ arm.data.bones["mixamorig:Hips"].head_local).z


for clip in CLIPS:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=RIG)
    arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=clip)
    new = [o for o in bpy.context.scene.objects if o not in before]
    src = next(o for o in new if o.type == "ARMATURE")
    act = src.animation_data.action
    act.name = os.path.splitext(os.path.basename(clip))[0]

    # Hips location: clip units -> courier metres (pose-space location is in armature units).
    f = hips_height(arm) / max(hips_height(src), 1e-6) * src.matrix_world.to_scale().z / arm.matrix_world.to_scale().z
    kept = dropped = 0
    for owner, fc in curves(act):
        if fc.data_path.endswith("location"):
            # Only the hips' height (bone-local Y: the hips bone points up) survives, never its travel, and none at
            # all with RECLIP_HIPS=none (the street people: other heights, feet stay at their own rest).
            if fc.data_path == 'pose.bones["mixamorig:Hips"].location' and fc.array_index == 1 and HIPS != "none":
                for k in fc.keyframe_points:
                    k.co.y *= f; k.handle_left.y *= f; k.handle_right.y *= f
                kept += 1
            else:
                owner.fcurves.remove(fc); dropped += 1

    for o in new:
        if o is not src: bpy.data.objects.remove(o, do_unlink=True)
    arm.animation_data_create()
    arm.animation_data.action = act
    try: arm.animation_data.action_slot = act.slots[0]
    except Exception: pass
    for pb in arm.pose.bones: pb.rotation_mode = "QUATERNION"
    f0, f1 = [int(x) for x in act.frame_range]
    sc = bpy.context.scene
    sc.frame_start, sc.frame_end = f0, f1
    bpy.data.objects.remove(src, do_unlink=True)

    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    for m in meshes: m.select_set(True)
    bpy.context.view_layer.objects.active = arm
    path = os.path.join(OUT, os.path.basename(clip))
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                             path_mode="STRIP", apply_scale_options="FBX_SCALE_ALL")
    print(f"RECLIP {os.path.basename(clip)}: frames {f0}-{f1}, hips location x{f:.4f} ({kept} kept, {dropped} other location curves dropped)")
