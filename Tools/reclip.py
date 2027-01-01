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
import bpy, sys, os, math
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]
RIG, OUT, CLIPS = args[0], args[1], args[2:]
HIPS = os.environ.get("RECLIP_HIPS", "y")
# Arm clearance: Mixamo's arms are animated for a slim mannequin; on the courier's bulky riding suit the swinging
# hand sank into his chest / hips. RECLIP_CLEAR=0 turns the fix off.
CLEAR = os.environ.get("RECLIP_CLEAR", "1") != "0"
NO_CLEAR = {"Hang"}
LOOPED = {"Run", "Board", "Idle"}   # Matches CourierAnimImport: their corrections wrap round the loop.
os.makedirs(OUT, exist_ok=True)

ARMISH = ("Shoulder", "Arm", "Hand", "Thumb", "Index", "Middle", "Ring", "Pinky")   # "Arm" covers ForeArm.


def body_verts(mesh_obj):
    """Vertices that are NOT arm / hand (dominant weight elsewhere): what the hands mustn't sink into."""
    names = {g.index: g.name for g in mesh_obj.vertex_groups}
    out = []
    for v in mesh_obj.data.vertices:
        if not v.groups: continue
        n = names.get(max(v.groups, key=lambda g: g.weight).group, "")
        if not any(k in n for k in ARMISH): out.append(v.index)
    return out


def arm_clearance(arm, body, f0, f1, loop=False):
    """
    Per frame and side: probes along the forearm and hand are tested against the rest of the body (inside = behind
    the surface of the nearest body vertices, by their normals). If any sinks in more than a sliver, the upper arm
    swings outward (about the body's forward axis, through the shoulder) in 3 degree steps until clear. The angles
    are held over neighbouring frames and smoothed, so the arm eases out before contact instead of popping.
    """
    from mathutils.bvhtree import BVHTree
    sc = bpy.context.scene
    dg = bpy.context.evaluated_depsgraph_get()
    idx = body_verts(body)
    zs = [v.co.z for v in body.data.vertices]
    H = (max(zs) - min(zs)) * body.matrix_world.to_scale().z
    tol = 0.004 * H                                    # Allowed sinking: cloth touching.
    fwd = Vector((0, -1, 0))   # World: he faces -Y (the FBX armature object carries its own 90 degree turn, so not its axes).
    side_axis = fwd.cross(Vector((0, 0, 1))).normalized()
    inv = arm.matrix_world.inverted()
    SIDES = ("Left", "Right")

    def P(name, tail=False):
        pb = arm.pose.bones[f"mixamorig:{name}"]
        return arm.matrix_world @ (pb.tail if tail else pb.head)

    def probes(s):
        e, w, h = P(f"{s}ForeArm"), P(f"{s}Hand"), P(f"{s}Hand", tail=True)
        return [e.lerp(w, 0.5), e.lerp(w, 0.8), w, w.lerp(h, 0.5), h]

    def sink(s, *_):
        """
        How deep the worst probe is inside the body: behind the nearest body face (by its normal). The body is
        re-read every time: swinging the arm moves the shoulder skin with it.
        """
        tree = body_tree()[0]
        worst = 0.0
        for p in probes(s):
            hit = tree.find_nearest(p)
            if hit[0] is None: continue
            loc, n, _, dist = hit
            if (p - loc).dot(n) < 0 and dist < 0.2 * H: worst = max(worst, dist)
        return worst

    def swing(s, ang, flex=0.0):
        """Rotate the upper arm about its shoulder joint: `ang` about the forward axis (out / in), `flex` about the
        side axis (forward / back)."""
        pb = arm.pose.bones[f"mixamorig:{s}Arm"]
        head = pb.head.copy()
        R3 = inv.to_3x3()
        rot = Matrix.Rotation(ang, 4, (R3 @ fwd).normalized()) @ Matrix.Rotation(flex, 4, (R3 @ side_axis).normalized())
        pb.matrix = Matrix.Translation(head) @ rot @ Matrix.Translation(-head) @ pb.matrix

    frames = list(range(f0, f1 + 1))

    keep = set(idx)
    polys = [list(pl.vertices) for pl in body.data.polygons if all(v in keep for v in pl.vertices)]

    def body_tree():
        """BVH of the body (non-arm) faces at the current frame, in world space."""
        ev = body.evaluated_get(dg); me = ev.data; M = ev.matrix_world
        return BVHTree.FromPolygons([M @ v.co for v in me.vertices], polys), None

    def out_sign(s):
        """
        The rotation direction (about the forward axis) that carries this hand AWAY from the body: the hand's
        motion for a positive turn is fwd x (hand - shoulder); outward is this side of the body's centre line.
        """
        sh, hand, hips = P(f"{s}Arm"), P(f"{s}Hand"), P("Hips")
        out_dir = side_axis * (1.0 if (sh - hips).dot(side_axis) > 0 else -1.0)
        return 1.0 if fwd.cross(hand - sh).dot(out_dir) > 0 else -1.0

    def window(vals, i, r):
        """vals[i-r..i+r]: wrapping round for a looping clip (no pop at the loop), clamped otherwise."""
        n = len(vals)
        if loop: return [vals[(i + k) % n] for k in range(-r, r + 1)]
        return vals[max(0, i - r):i + r + 1]

    def ease(vals):
        held = [max(window(vals, i, 3), key=abs) for i in range(len(vals))]
        return [sum(window(held, i, 2)) / len(window(held, i, 2)) for i in range(len(held))]

    # Candidate corrections (out/in degrees, forward/back degrees), cheapest first: outward swings are preferred,
    # inward and forward/back cost more. Up to 45 degrees out, only 9 in (a big inward swing
    # can push the hand right through the body and out the far side, which reads as "clear"), 60 forward/back.
    cands = sorted(((a3, b6) for a3 in range(-3, 16) for b6 in range(-10, 11) if a3 or b6),
                   key=lambda c: abs(c[0]) * 3 * (1.0 if c[0] > 0 else 1.8) + abs(c[1]) * 6 * 1.5)

    # 1. Each frame's own cheapest clear correction (raw). 2. Eased over neighbours, so the arm moves out ahead of
    # contact instead of popping. 3. Wherever the eased pose sinks in again, blend back toward that frame's raw
    # (which is clear) just enough to clear it.
    raw = {s: ([0.0] * len(frames), [0.0] * len(frames)) for s in SIDES}
    before = 0.0
    trees = {}
    for i, f in enumerate(frames):
        sc.frame_set(f)
        trees[i] = body_tree()
        kd, nrm = trees[i]
        for s in SIDES:
            sc.frame_set(f)
            d0 = sink(s, kd, None, nrm)
            before = max(before, d0)
            if d0 <= tol: continue
            sign = out_sign(s)
            best, best_d = None, d0
            for a3, b6 in cands:
                # Tested with the little extra air it will get (2 degrees further out / in).
                da = math.radians(3 * a3 + (2 if a3 > 0 else -2 if a3 < 0 else 0)) * sign
                db = math.radians(6 * b6)
                sc.frame_set(f)
                swing(s, da, db); bpy.context.view_layer.update()
                d = sink(s, kd, None, nrm)
                if d < best_d: best, best_d = (da, db), d
                if d <= tol: break
            if best:
                da, db = best
                raw[s][0][i], raw[s][1][i] = da, db
                if os.environ.get("RECLIP_DEBUG"):
                    sc.frame_set(f); swing(s, da, db); bpy.context.view_layer.update()
                    print(f"RECLIP raw f{f} {s}: {d0 / H * 100:.1f}% -> best {best_d / H * 100:.1f}% at {math.degrees(da):.0f}/{math.degrees(db):.0f}, "
                          f"recheck {sink(s) / H * 100:.1f}%, q {[round(x, 3) for x in arm.pose.bones[f'mixamorig:{s}Arm'].rotation_quaternion]}")
        sc.frame_set(f)

    def ease_signed(vals):
        """Hold each frame's need over +-3 frames (largest magnitude), then average over +-2."""
        held = [max(window(vals, i, 3), key=abs) for i in range(len(vals))]
        return [sum(window(held, i, 2)) / len(window(held, i, 2)) for i in range(len(held))]

    base = {s: (ease_signed(raw[s][0]), ease_signed(raw[s][1])) for s in SIDES}
    for i, f in enumerate(frames):
        kd, nrm = trees[i]
        for s in SIDES:
            A, Fx = base[s]
            ea, ef, ra, rf = A[i], Fx[i], raw[s][0][i], raw[s][1][i]
            for t in (0.0, 0.25, 0.5, 0.75, 1.0):
                ca, cf = ea + (ra - ea) * t, ef + (rf - ef) * t
                sc.frame_set(f)
                if ca or cf: swing(s, ca, cf)
                bpy.context.view_layer.update()
                if sink(s, kd, None, nrm) <= tol or t == 1.0:
                    A[i], Fx[i] = ca, cf
                    break
        sc.frame_set(f)

    # Every frame's corrected arm rotation, read from the untouched curves first; then all keys written at once
    # (keying as we go would change what the next frame reads: the source keys can sit between frames, 30 fps
    # clips in a 24 fps scene). Both arms keyed on every frame, so nothing interpolates between old and new.
    touched = 0
    after = 0.0
    poses = []
    for i, f in enumerate(frames):
        sc.frame_set(f)
        for s in SIDES:
            if abs(base[s][0][i]) + abs(base[s][1][i]) >= 1e-4: swing(s, base[s][0][i], base[s][1][i]); touched += 1
        bpy.context.view_layer.update()
        poses.append({s: arm.pose.bones[f"mixamorig:{s}Arm"].rotation_quaternion.copy() for s in SIDES})
    for f, pose in zip(frames, poses):
        for s in SIDES:
            pb = arm.pose.bones[f"mixamorig:{s}Arm"]
            pb.rotation_quaternion = pose[s]
            pb.keyframe_insert("rotation_quaternion", frame=f)
    for owner, fc in curves(arm.animation_data.action):   # The old in-between keys go: only the frame keys stay.
        if fc.data_path.endswith('Arm"].rotation_quaternion') and ('LeftArm' in fc.data_path or 'RightArm' in fc.data_path):
            for k in [k for k in fc.keyframe_points if abs(k.co.x - round(k.co.x)) > 1e-3][::-1]:
                fc.keyframe_points.remove(k)
    for f in frames:                                    # What will actually be exported.
        sc.frame_set(f)
        kd, nrm = body_tree()
        ds = [sink(s, kd, None, nrm) for s in SIDES]
        after = max([after] + ds)
        if os.environ.get("RECLIP_DEBUG") and max(ds) > tol:
            i = f - f0
            print(f"RECLIP debug f{f}: sink L {ds[0] / H * 100:.1f}% R {ds[1] / H * 100:.1f}%, out/fwd L {math.degrees(base['Left'][0][i]):.0f}/{math.degrees(base['Left'][1][i]):.0f} R {math.degrees(base['Right'][0][i]):.0f}/{math.degrees(base['Right'][1][i]):.0f}, keyed L {[round(x, 3) for x in arm.pose.bones['mixamorig:LeftArm'].rotation_quaternion]}")
    peak = {s: (round(math.degrees(max(map(abs, v[0]), default=0))), round(math.degrees(max(map(abs, v[1]), default=0)))) for s, v in base.items()}
    print(f"RECLIP arms: worst sink {before / H * 100:.1f}% of height -> {after / H * 100:.1f}%, {touched} arm-frames moved, peak out/fwd degrees {peak}")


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
    name = act.name.replace("Anim_", "")
    # Hang: the reaching hand only brushes the helmet; swinging that arm out would miss the drone.
    if CLEAR and meshes and "mixamorig:LeftForeArm" in arm.pose.bones and name not in NO_CLEAR:
        arm_clearance(arm, max(meshes, key=lambda m: len(m.data.vertices)), f0, f1, loop=name in LOOPED)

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
