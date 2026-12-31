using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Dev check: renders a rigged character (Humanoid, the game's own controller) at several points of a clip,
    /// exactly as Unity retargets it, to PNGs. Batch:
    ///   Unity -batchmode -projectPath . -executeMethod DeliveryDriver.EditorTools.RigPreview.Run -quit
    /// Env: RIG_MODEL (asset path), RIG_CONTROLLER (asset path), RIG_STATES ("Idle,Run"), RIG_OUT (folder).
    /// </summary>
    public static class RigPreview
    {
        public static void Run()
        {
            string modelPath = Env("RIG_MODEL", "Assets/_Game/Art/Character/Character_Courier_Rigged.fbx");
            string ctrlPath = Env("RIG_CONTROLLER", "Assets/_Game/Art/Character/Animations/Courier.controller");
            string[] states = Env("RIG_STATES", "Idle,Run").Split(',');
            string outDir = Env("RIG_OUT", Path.GetFullPath("RigPreview"));
            Directory.CreateDirectory(outDir);

            if (Env("RIG_REIMPORT", "") == "1")   // Clips first need the courier's avatar: reimport model, then clips.
            {
                AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceUpdate);
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/_Game/Art/Character/Animations", "Assets/_Game/Art/People/Animations" }))
                    AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ctrlPath);
            if (model == null || ctrl == null) { Debug.LogError($"[RigPreview] missing {modelPath} or {ctrlPath}"); return; }
            var go = (GameObject)Object.Instantiate(model);
            var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            Debug.Log($"[RigPreview] avatar {(anim.avatar != null ? anim.avatar.name : "none")} valid {anim.avatar != null && anim.avatar.isValid} human {anim.isHuman}");

            // Textured: the PNG written beside the FBX by prepare_gear.py rig (the FBX material comes in bare).
            string png = Path.ChangeExtension(modelPath, null) + "_Material_0.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(png);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetFloat("_Cull", 0f);
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.updateWhenOffscreen = true;
            }

            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.transform.rotation = Quaternion.Euler(35f, 160f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.25f, 0.25f, 0.27f);
            cam.orthographic = true;
            var rt = new RenderTexture(420, 560, 24);
            cam.targetTexture = rt;

            foreach (var c in ctrl.animationClips)
                Debug.Log($"[RigPreview] controller clip {(c != null ? $"{c.name} {c.length:0.00}s human {c.isHumanMotion}" : "MISSING")}");
            string clipDir = Path.GetDirectoryName(ctrlPath).Replace('\\', '/');
            foreach (string state in states)
            {
                // The clip straight from its file (not via the controller), played by a PlayableGraph.
                AnimationClip clip = null;
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath($"{clipDir}/Anim_{state}.fbx"))
                    if (a is AnimationClip ac && !ac.name.StartsWith("__preview")) { clip = ac; break; }
                if (clip == null) { Debug.LogError($"[RigPreview] no clip in {clipDir}/Anim_{state}.fbx"); continue; }
                Debug.Log($"[RigPreview] {state}: {clip.name} {clip.length:0.00}s human {clip.isHumanMotion} curves {AnimationUtility.GetCurveBindings(clip).Length}");
                foreach (var bnd in AnimationUtility.GetCurveBindings(clip))
                    if ((bnd.path.EndsWith("mixamorig:LeftArm") || bnd.path.EndsWith("mixamorig:LeftUpLeg")) && bnd.propertyName.EndsWith(".x"))
                    {
                        var target = go.transform.Find(bnd.path);
                        Debug.Log($"[RigPreview] binding {bnd.propertyName} on '{bnd.path}' -> {(target != null ? "FOUND" : "NOT FOUND")}");
                    }
                foreach (var t in go.GetComponentsInChildren<Transform>())
                    if (t.name == "mixamorig:LeftArm" || t.name == "mixamorig:LeftUpLeg")
                    {
                        string p = AnimationUtility.CalculateTransformPath(t, go.transform);
                        string vals = "";
                        foreach (var comp in new[] { "x", "y", "z", "w" })
                        {
                            var curve = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(p, typeof(Transform), "m_LocalRotation." + comp));
                            vals += curve == null ? $"{comp}:none " : $"{comp}:[{curve.Evaluate(0f):0.00},{curve.Evaluate(clip.length * 0.3f):0.00},{curve.Evaluate(clip.length * 0.6f):0.00}] ";
                        }
                        Debug.Log($"[RigPreview] {t.name} rest {t.localRotation} | clip {vals}");
                    }
                var graph = UnityEngine.Playables.PlayableGraph.Create("preview");
                var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "out", anim);
                var playable = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
                output.SetSourcePlayable(playable);
                graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
                const int n = 8;
                for (int i = 0; i < n; i++)
                {
                    // Generic: sample the clip straight onto the bones (no Animator in the loop, so no evaluation quirks).
                    if (!clip.isHumanMotion) { anim.enabled = false; clip.SampleAnimation(go, clip.length * i / n); }
                    else { playable.SetTime(clip.length * i / n); graph.Evaluate(0f); graph.Evaluate(0f); }
                    // Batch-mode renders don't refresh skinning: draw the actually deformed mesh (BakeMesh) instead.
                    foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        var bakedGo = s.transform.Find("Baked")?.gameObject;
                        if (bakedGo == null)
                        {
                            bakedGo = new GameObject("Baked");
                            bakedGo.transform.SetParent(s.transform, false);
                            bakedGo.AddComponent<MeshFilter>().sharedMesh = new Mesh();
                            var mats = s.sharedMaterials;
                            string mode = System.Environment.GetEnvironmentVariable("RIG_SHADE");   // unlit | matte | (as is)
                            for (int k = 0; k < mats.Length && !string.IsNullOrEmpty(mode); k++)
                            {
                                var baseTex = mats[k].GetTexture("_BaseMap");
                                mats[k] = mode == "unlit" ? new Material(Shader.Find("Universal Render Pipeline/Unlit")) : new Material(mats[k]);
                                mats[k].SetTexture("_BaseMap", baseTex);
                                if (mode == "matte") { mats[k].SetFloat("_Smoothness", 0f); mats[k].SetFloat("_EnvironmentReflections", 0f); mats[k].EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); mats[k].SetFloat("_SpecularHighlights", 0f); mats[k].EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
                            }
                            bakedGo.AddComponent<MeshRenderer>().sharedMaterials = mats;
                        }
                        var mesh = bakedGo.GetComponent<MeshFilter>().sharedMesh;
                        s.BakeMesh(mesh, true);
                        mesh.RecalculateBounds();
                        s.enabled = false;
                    }
                    if (i < 3)
                    {
                        Transform la = null, lh = null;
                        foreach (var t in go.GetComponentsInChildren<Transform>()) { if (t.name == "mixamorig:LeftArm") la = t; if (t.name == "mixamorig:LeftHand") lh = t; }
                        // Where the skin actually puts the hand: the farthest-out skinned vertex on the left side.
                        var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
                        var baked = new Mesh(); smr.BakeMesh(baked, true);
                        float maxX = float.MinValue, minX = float.MaxValue;
                        foreach (var v in baked.vertices) { var w = smr.transform.TransformPoint(v); maxX = Mathf.Max(maxX, w.x); minX = Mathf.Min(minX, w.x); }
                        Debug.Log($"[RigPreview] eval {state} t{i}: LeftArm local {la.localRotation} | LeftHand bone {lh.position} | skinned mesh x {minX:0.00}..{maxX:0.00}");
                    }
                    var b = new Bounds(go.transform.position, Vector3.zero);
                    foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                    cam.orthographicSize = Mathf.Max(b.size.y, 1f) * 0.6f;
                    // Front (looking back at his face: models face +Z) and side.
                    foreach (var (tag, dir) in new[] { ("front", new Vector3(0.15f, 0.05f, 1f)), ("side", new Vector3(1f, 0.05f, 0.3f)) })
                    {
                        cam.transform.position = b.center + dir.normalized * 10f;
                        cam.transform.LookAt(b.center);
                        cam.Render();
                        RenderTexture.active = rt;
                        var img = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                        img.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        img.Apply();
                        File.WriteAllBytes(Path.Combine(outDir, $"{state}_{tag}_{i}.png"), img.EncodeToPNG());
                        Object.DestroyImmediate(img);
                    }
                }
                graph.Destroy();
            }
            RenderTexture.active = null;
            Debug.Log("[RigPreview] done -> " + outDir);
        }

        /// <summary>
        /// Control: copies a raw Mixamo FBX that has its dummy skinned (true T-pose bind) to Assets/RigTest as a
        /// Humanoid, then renders (A) that dummy playing its own clip and (B) the courier playing the same clip.
        /// Env RIG_RAW (absolute path of the raw FBX), RIG_OUT.
        /// </summary>
        public static void Control()
        {
            string raw = Env("RIG_RAW", "");
            const string dir = "Assets/RigTest";
            Directory.CreateDirectory(dir);
            string asset = $"{dir}/Raw.fbx";
            File.Copy(raw, asset, true);
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceUpdate);
            var mi = (ModelImporter)AssetImporter.GetAtPath(asset);
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.SaveAndReimport();
            AnimationClip clip = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(asset))
                if (a is AnimationClip ac && !ac.name.StartsWith("__preview")) { clip = ac; break; }
            Debug.Log($"[RigPreview] control clip {(clip != null ? clip.name + " human " + clip.isHumanMotion : "NONE")}");
            Render(asset, clip, "A_dummy");
            Render("Assets/_Game/Art/Character/Character_Courier_Rigged.fbx", clip, "B_courier");
        }

        private static void Render(string modelPath, AnimationClip clip, string tag)
        {
            string outDir = Env("RIG_OUT", Path.GetFullPath("RigPreview"));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
            var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            anim.applyRootMotion = false;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); mat.SetFloat("_Cull", 0f);
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var m = r.sharedMaterials; for (int i = 0; i < m.Length; i++) m[i] = mat; r.sharedMaterials = m; r.updateWhenOffscreen = true;
            }
            var light = new GameObject("Sun").AddComponent<Light>(); light.type = LightType.Directional; light.transform.rotation = Quaternion.Euler(35f, 160f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.25f, 0.25f, 0.27f); cam.orthographic = true;
            var rt = new RenderTexture(420, 560, 24); cam.targetTexture = rt;
            var graph = PlayableGraph.Create("control");
            var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "out", anim);
            var playable = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
            output.SetSourcePlayable(playable);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (var smr in smrs)
            {
                int armBones = 0;
                foreach (var bt in smr.bones) if (bt != null && bt.name.Contains("LeftForeArm")) armBones++;
                var mesh = smr.sharedMesh;
                var bw = mesh.GetAllBoneWeights();
                var perVert = mesh.GetBonesPerVertex();
                // Which bones carry weight at all (index -> total weight).
                var totals = new float[smr.bones.Length];
                foreach (var w in bw) if (w.boneIndex < totals.Length) totals[w.boneIndex] += w.weight;
                string top = "";
                for (int k = 0; k < smr.bones.Length; k++)
                    if (smr.bones[k] != null && (smr.bones[k].name.Contains("LeftArm") || smr.bones[k].name.Contains("LeftForeArm") || smr.bones[k].name.Contains("LeftHand") || smr.bones[k].name == "mixamorig:Hips"))
                        top += $"{smr.bones[k].name}={totals[k]:0} ";
                Debug.Log($"[RigPreview] {tag} smr {smr.name}: {smr.bones.Length} bones, LeftForeArm entries {armBones}, verts {mesh.vertexCount}, weights {bw.Length}, bindposes {mesh.bindposes.Length}, root {(smr.rootBone ? smr.rootBone.name : "-")} | {top}");
            }
            foreach (var hb in new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftUpperLeg })
            {
                var t = anim.GetBoneTransform(hb);
                if (t != null) Debug.Log($"[RigPreview] {tag} rest {hb} ({t.name}): local {t.localRotation.eulerAngles} world fwd {t.forward} up {t.up} right {t.right}");
            }
            var hand = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            for (int i = 0; i < 6; i++)
            {
                playable.SetTime(clip.length * i / 6f);
                graph.Evaluate(0f);
                if (i == 0 && hand != null)
                {
                    bool inSkin = false;
                    foreach (var smr in smrs) foreach (var bt in smr.bones) if (bt == hand) inSkin = true;
                    Debug.Log($"[RigPreview] {tag} posed: LeftHand bone at {hand.position} (hips {anim.GetBoneTransform(HumanBodyBones.Hips).position}), that transform is in the skin's bones: {inSkin}");
                }
                var b = new Bounds(go.transform.position, Vector3.zero);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                cam.orthographicSize = 1.2f;
                cam.transform.position = new Vector3(b.center.x, 0.95f, b.center.z) + new Vector3(0.15f, 0.05f, 1f).normalized * 10f;
                cam.transform.LookAt(new Vector3(b.center.x, 0.95f, b.center.z));
                cam.Render();
                RenderTexture.active = rt;
                var img = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                img.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); img.Apply();
                File.WriteAllBytes(Path.Combine(outDir, $"{tag}_{i}.png"), img.EncodeToPNG());
                Object.DestroyImmediate(img);
            }
            RenderTexture.active = null;
            graph.Destroy();
        }

        private static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
    }
}
