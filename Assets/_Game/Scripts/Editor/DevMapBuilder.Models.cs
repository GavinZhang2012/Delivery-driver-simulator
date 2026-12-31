using System.Collections.Generic;
using DeliveryDriver.Track;
using UnityEditor;
using UnityEngine;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Real models over the greybox, prepared by Tools/prepare_gear.py (same facing rules as the props:
    /// forward = Unity +Z, oncoming things already turned to face the player). Every hook falls back to
    /// the greybox shapes when its model isn't in the project, and never touches a hit box: collision,
    /// row analysis and the bot see exactly what they saw before.
    ///
    ///   Art/Character/Character_Courier.glb   the driver (replaces the box body; the held package stays)
    ///   Art/Vehicles/Vehicle_*.glb            traffic: Car = sedans / SUV, OncomingVan = vans, HopCar = yellow taxi
    ///   Art/Hazards/Hazard_Drone.glb          Main Street's flying delivery drone
    ///   Art/Gear/Gear_*.glb                   the E gear (see GearModel)
    /// </summary>
    public static partial class DevMapBuilder
    {
        private const string CharacterGlb = Root + "/Art/Character/Character_Courier.glb";
        private const string DroneGlb = Root + "/Art/Hazards/Hazard_Drone.glb";
        private const string VehicleDir = Root + "/Art/Vehicles";

        private static readonly string[] CarModels = { "Sedan", "PoliceSedan", "Terra" };
        private static readonly string[] VanModels = { "Post_Van_Low", "RdServTruck" };
        private const string TaxiModel = "Liga";
        private static readonly Color TaxiYellow = new Color(1f, 0.82f, 0.15f);

        /// <summary>An unpacked instance of a model asset under parent (colliders / animators stripped), or null.</summary>
        private static GameObject ModelInstance(string path, Transform parent, string name, bool shadows = true)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = name;
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            foreach (var anim in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(anim);
            foreach (var anim in go.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(anim);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = parent.gameObject.layer;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, PropsFlipped ? 180f : 0f, 0f);   // Same axis check as the props.
            go.transform.localScale = Vector3.one;
            return go;
        }

        /// <summary>Bounds of everything a model renders, in `space`'s local coordinates.</summary>
        private static Bounds BoundsIn(GameObject go, Transform space)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            bool any = false;
            var b = new Bounds();
            foreach (var r in rs)
            {
                var rb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = space.InverseTransformPoint(rb.center + Vector3.Scale(rb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        // ---------------------------------------------------------------- the courier

        /// <summary>How tall the courier is drawn. Visual only: the hit capsule doesn't change.</summary>
        private const float CharacterHeight = 2.7f;   // Was 2.25: bigger on screen. The hit box (CharacterController 1.8 m) is unchanged.

        private const string RiggedCourierFbx = Root + "/Art/Character/Character_Courier_Rigged.fbx";
        private const string AnimDir = Root + "/Art/Character/Animations";

        /// <summary>
        /// Courier.controller states, one per Art/Character/Animations/Anim_&lt;state&gt;.fbx; must match
        /// PlayerAnimator.Pose. Run is required and the default; Idle is the menu / intro pose.
        /// </summary>
        private static readonly string[] CourierStates = { "Run", "Slide", "Jump", "Kick", "Board", "Idle", "Hang" };

        /// <summary>
        /// The courier standing on the VisualRoot's origin, facing forward: rigged and animated (Animator +
        /// PlayerAnimator) when the rig and clips are in the project, else the static model. False = boxes.
        /// </summary>
        private static bool CharacterModel(Transform visual) => RiggedCharacter(visual) != null || StaticCharacter(visual);

        /// <summary>
        /// The rigged courier (Tools/prepare_gear.py rig, imported Generic by CourierAnimImport) with a freshly
        /// built Courier.controller, scaled to CharacterHeight with his feet on the origin. Null if anything's missing.
        /// </summary>
        private static Animator RiggedCharacter(Transform visual)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RiggedCourierFbx);
            var controller = model != null ? BuildController(AnimDir, "Courier", CourierStates) : null;
            if (controller == null) return null;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Courier";
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = visual.gameObject.layer;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            FaceForward(go, visual);
            SolidMaterials(go);
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.updateWhenOffscreen = true;   // Bounds follow the pose (the bind-pose box is wrong mid-slide).
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            StandOnOrigin(go, visual, CharacterHeight);
            return anim;
        }

        /// <summary>The static courier model (no skeleton), if the rig isn't there: stands still, the body leans.</summary>
        private static bool StaticCharacter(Transform visual)
        {
            var go = ModelInstance(CharacterGlb, visual, "Courier");
            if (go == null) return false;
            StandOnOrigin(go, visual, CharacterHeight);
            return true;
        }

        /// <summary>A bone by name anywhere under root (the rigs are Generic: no Humanoid bone lookup).</summary>
        private static Transform FindBone(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>Turns a Mixamo-rigged model so its toes point along space's +Z (the FBX import can flip it).</summary>
        private static void FaceForward(GameObject go, Transform space)
        {
            var foot = FindBone(go.transform, "mixamorig:LeftFoot");
            var toe = FindBone(go.transform, "mixamorig:LeftToeBase");
            if (foot != null && toe != null && space.InverseTransformPoint(toe.position).z < space.InverseTransformPoint(foot.position).z)
                go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        /// <summary>Scales a model to `height` and puts it centred on space's origin, feet at y = 0.</summary>
        private static void StandOnOrigin(GameObject go, Transform space, float height)
        {
            var b = BoundsIn(go, space);
            go.transform.localScale *= height / Mathf.Max(b.size.y, 1e-4f);
            b = BoundsIn(go, space);
            go.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        }

        /// <summary>
        /// &lt;dir&gt;/&lt;name&gt;.controller with one state per Anim_&lt;state&gt;.fbx in dir (no transitions: scripts
        /// cross-fade / play by state name). The first state is the default and is required: null without it.
        /// </summary>
        private static RuntimeAnimatorController BuildController(string dir, string name, string[] states)
        {
            string path = $"{dir}/{name}.controller";
            if (AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
            UnityEditor.Animations.AnimatorController ctrl = null;
            foreach (var state in states)
            {
                AnimationClip clip = null;
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath($"{dir}/Anim_{state}.fbx"))
                    if (a is AnimationClip c && !c.name.StartsWith("__preview")) { clip = c; break; }
                if (clip == null)
                {
                    if (state == states[0]) return null;
                    continue;
                }
                if (ctrl == null) ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(path);
                var st = ctrl.layers[0].stateMachine.AddState(state);
                st.motion = clip;
                if (state == states[0]) ctrl.layers[0].stateMachine.defaultState = st;
            }
            return ctrl;
        }

        // ---------------------------------------------------------------- street people (Art/People)

        private const string PeopleDir = Root + "/Art/People";
        private static readonly string[] PeopleStates = { "Idle", "Talk", "Wave", "Walk" };
        private static RuntimeAnimatorController peopleController;
        private static bool peopleControllerBuilt;

        /// <summary>The shared People.controller (built once per Build Dev Map), or null if the clips are missing.</summary>
        private static RuntimeAnimatorController PeopleController()
        {
            if (!peopleControllerBuilt)
            {
                peopleController = BuildController(PeopleDir + "/Animations", "People", PeopleStates);
                peopleControllerBuilt = true;
            }
            return peopleController;
        }

        /// <summary>
        /// A rigged, animated person (Person_&lt;variant&gt;_Rigged.fbx) standing at pos, facing `yaw` in the prop
        /// convention (0 = +X, the road, from the LEFT sidewalk), doing `state`; walkers stroll ±walkRange m.
        /// Null if the rigged model or the clips are missing (the caller places the static prop instead).
        /// </summary>
        private static GameObject PlacePerson(Transform parent, string variant, Vector3 pos, float yaw, string state, float walkRange)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{PeopleDir}/Person_{variant}_Rigged.fbx");
            var controller = PeopleController();
            if (model == null || controller == null) return null;

            var holder = new GameObject("Person_" + variant);
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = pos;
            holder.transform.localRotation = Quaternion.Euler(0f, yaw + 90f, 0f);   // Model forward (+Z) -> prop yaw.
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, holder.transform);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "Model";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

            var anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            if (anim.avatar == null)
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath($"{PeopleDir}/Person_{variant}_Rigged.fbx"))
                    if (a is Avatar av) { anim.avatar = av; break; }
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullCompletely;   // Off screen: no animation cost.

            FaceForward(go, holder.transform);
            SolidMaterials(go);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            StandOnOrigin(go, holder.transform, variant.StartsWith("Woman") ? 1.65f : 1.78f);   // Feet on the sidewalk.
            foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;

            holder.AddComponent<StreetProp>();
            var ped = holder.AddComponent<Pedestrian>();
            Set(ped, "animator", anim);
            Set(ped, "state", state);
            Set(ped, "walkRange", walkRange);
            return holder;
        }

        // ---------------------------------------------------------------- traffic

        /// <summary>
        /// Dresses a vehicle hit box (a Box(): its scale IS the hit-box size) in a real vehicle, stretched to fill
        /// the box exactly so what you see is what you hit. The greybox mesh and its child bits (headlights,
        /// windscreen strips) go. False = the model isn't there; the box stays as it was.
        /// </summary>
        private static bool SkinVehicle(GameObject box, string model, Color? tint = null)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleDir}/Vehicle_{model}.glb") == null) return false;
            for (int i = box.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(box.transform.GetChild(i).gameObject);
            var go = ModelInstance($"{VehicleDir}/Vehicle_{model}.glb", box.transform, "Model_" + model);

            FitTo(go, box.transform, Vector3.zero, Vector3.one);   // Box-local units: 1 = the hit box.
            SolidMaterials(go, tint);
            Object.DestroyImmediate(box.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(box.GetComponent<MeshFilter>());
            return true;
        }

        private static readonly Dictionary<(Material, Color), Material> tinted = new Dictionary<(Material, Color), Material>();

        /// <summary>
        /// Swaps a model's imported materials for saved, two-sided URP Lit copies. The vehicle pack's textures carry
        /// an alpha channel, so the exporter marked every material see-through: the cars rendered hollow. Copies are
        /// opaque; only decals / light glass keep their cut-out edges (alpha clip, never blending). Optional tint
        /// multiplies the colour (the yellow taxi).
        /// </summary>
        private static void SolidMaterials(GameObject go, Color? tint = null)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, m => Solid(m, tint ?? Color.white));
        }

        private static Material Solid(Material m, Color tint)
        {
            if (m == null) return null;
            if (tinted.TryGetValue((m, tint), out var t) && t != null) return t;
            Texture tex = m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture")
                : m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") ? m.mainTexture : null;
            if (tex == null)   // Rigged FBX (prepare_gear.py rig): the texture sits beside it as <file>_<material>.png.
            {
                string src = AssetDatabase.GetAssetPath(m);
                string png = $"{System.IO.Path.GetDirectoryName(src)}/{System.IO.Path.GetFileNameWithoutExtension(src)}_{m.name}.png".Replace('\\', '/');
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(png);
            }
            Color col = m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor")
                : m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            col = new Color(col.r * tint.r, col.g * tint.g, col.b * tint.b, 1f);

            // Unique per source model: several vehicles share material names (CSPOptics), and one file each would overwrite.
            string source = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(m));
            string tag = tint == Color.white ? "" : $"_{ColorUtility.ToHtmlStringRGB(tint)}";
            t = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = $"DM_{source}_{m.name}{tag}" };
            t.SetTexture("_BaseMap", tex);
            t.SetColor("_BaseColor", col);
            t.SetFloat("_Smoothness", 0.3f);
            t.SetFloat("_Cull", 0f);   // Both sides: some panels in these packs face inward.
            string srcPath = AssetDatabase.GetAssetPath(m);
            if (srcPath.Contains("/Art/Character/") || srcPath.Contains("/Art/People/"))
            {
                // Photo scans: lighting is baked into the texture, and their faceted surface mirrored the pale sky
                // at grazing angles (the "peeled skin" patches). Fully matte, no reflections or highlights.
                t.SetFloat("_Smoothness", 0f);
                t.SetFloat("_EnvironmentReflections", 0f);
                t.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                t.SetFloat("_SpecularHighlights", 0f);
                t.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
            string lower = m.name.ToLowerInvariant();
            if (lower.Contains("decal") || lower.Contains("optic") || lower.Contains("glass"))
            {
                t.SetFloat("_AlphaClip", 1f);
                t.SetFloat("_Cutoff", 0.5f);
                t.EnableKeyword("_ALPHATEST_ON");
            }
            t.enableInstancing = true;
            string path = $"{Root}/Materials/{string.Join("_", t.name.Split(System.IO.Path.GetInvalidFileNameChars()))}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(t, path);
            return tinted[(m, tint)] = t;
        }

        // ---------------------------------------------------------------- barriers, slabs, fences

        private const string BarrierDir = Root + "/Art/Barriers";
        private static bool HasBarrier(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{BarrierDir}/Barrier_{name}.glb") != null;

        /// <summary>
        /// Takes a Box() (its scale is the hit-box size) off greybox: drops its own mesh and returns an unscaled
        /// holder at its centre, in metres, for real pieces to go in. The collider stays exactly as it was.
        /// </summary>
        private static Transform SkinHolder(GameObject box)
        {
            Object.DestroyImmediate(box.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(box.GetComponent<MeshFilter>());
            var holder = new GameObject("Look") { layer = box.layer }.transform;
            holder.SetParent(box.transform, false);
            var s = box.transform.localScale;
            holder.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            return holder;
        }

        /// <summary>
        /// One barrier model stretched to exactly `size` (metres, holder axes) around `centre`, turned `yaw`
        /// degrees (0 = long side across the road, its face toward the player). Null if the model is missing.
        /// </summary>
        private static GameObject PlaceBarrier(string name, Transform holder, Vector3 centre, Vector3 size, float yaw = 0f)
        {
            var go = ModelInstance($"{BarrierDir}/Barrier_{name}.glb", holder, "Barrier_" + name);
            if (go == null) return null;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.localRotation;
            FitTo(go, holder, centre, size);
            SolidMaterials(go);
            return go;
        }

        /// <summary>
        /// Stretches go (a child of `space`, turned by multiples of 90 degrees) so its rendered bounds are exactly
        /// `size` around `centre`, both in `space`'s local coordinates.
        /// </summary>
        private static void FitTo(GameObject go, Transform space, Vector3 centre, Vector3 size)
        {
            var b = BoundsIn(go, space);
            var f = new Vector3(size.x / Mathf.Max(b.size.x, 1e-4f), size.y / Mathf.Max(b.size.y, 1e-4f), size.z / Mathf.Max(b.size.z, 1e-4f));
            // Space axis j's factor goes to whichever local axis now points along j.
            var ls = go.transform.localScale;
            for (int i = 0; i < 3; i++)
            {
                Vector3 a = go.transform.localRotation * new Vector3(i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0);
                int j = Mathf.Abs(a.x) >= Mathf.Abs(a.y) && Mathf.Abs(a.x) >= Mathf.Abs(a.z) ? 0 : Mathf.Abs(a.y) >= Mathf.Abs(a.z) ? 1 : 2;
                ls[i] *= f[j];
            }
            go.transform.localScale = ls;
            go.transform.localPosition += centre - BoundsIn(go, space).center;
        }

        /// <summary>
        /// Red block / tall wall / squeeze-wall segment -> a road-works pen: fenced barriers on all four sides of the
        /// hit box, stretched to its height (2.2 m block, 4-4.5 m hoarding for the walls).
        /// </summary>
        private static void SkinBlock(GameObject box, int seed)
        {
            string[] fences = { "Wall3", "Wall4", "Wall5" };
            if (!HasBarrier(fences[0])) return;
            var size = box.transform.localScale;               // Hit box, metres.
            var h = SkinHolder(box);
            const float T = 0.3f;                               // Panel thickness.
            string F(int k) => fences[Mathf.Abs(seed + k) % fences.Length];
            PlaceBarrier(F(0), h, new Vector3(0f, 0f, -(size.z - T) * 0.5f), new Vector3(size.x, size.y, T));          // Facing you.
            PlaceBarrier(F(1), h, new Vector3(0f, 0f, (size.z - T) * 0.5f), new Vector3(size.x, size.y, T), 180f);     // Back.
            foreach (int side in new[] { -1, 1 })                                                                       // Sides.
                PlaceBarrier(F(2 + side), h, new Vector3(side * (size.x - T) * 0.5f, 0f, 0f), new Vector3(T, size.y, size.z - T * 2f), 90f * side);
        }

        /// <summary>Punch wall -> a row of tall concrete T-wall slabs across the whole road (they vanish when punched).</summary>
        private static void SkinPunchWall(GameObject box)
        {
            if (!HasBarrier("Wall2")) return;
            var size = box.transform.localScale;
            var h = SkinHolder(box);
            int n = Mathf.Max(1, Mathf.RoundToInt(size.x / 0.95f));
            float w = size.x / n;
            for (int i = 0; i < n; i++)
                PlaceBarrier("Wall2", h, new Vector3(-size.x * 0.5f + w * (i + 0.5f), 0f, 0f), new Vector3(w, size.y, size.z), i % 2 == 0 ? 0f : 180f);
        }

        /// <summary>
        /// Duck sign -> a height-limit gantry (Tools/prepare_gear.py heightbar): posts, crossbar and a hanging DUCK!
        /// sign built to the slide hit box's exact size, so it's placed as authored (no stretching), feet on the road.
        /// True = it brings its own posts.
        /// </summary>
        private static bool SkinDuckSign(GameObject box)
        {
            if (!HasBarrier("HeightBar")) return false;
            var h = SkinHolder(box);
            var go = ModelInstance($"{BarrierDir}/Barrier_HeightBar.glb", h, "Barrier_HeightBar");
            go.transform.localPosition = new Vector3(0f, -box.transform.localPosition.y, 0f);   // Holder sits at the sign's centre.
            return true;
        }

        /// <summary>Orange jump barrier -> two short concrete jersey barriers side by side (each ~1.3 x 0.9 m).</summary>
        private static void SkinLowBarrier(GameObject box)
        {
            if (!HasBarrier("Wall1")) return;
            var size = box.transform.localScale;
            var h = SkinHolder(box);
            foreach (int side in new[] { -1, 1 })
                PlaceBarrier("Wall1", h, new Vector3(side * size.x * 0.25f, 0f, 0f), new Vector3(size.x * 0.5f, size.y, size.z), side < 0 ? 0f : 180f);
        }

        // ---------------------------------------------------------------- packages and the mystery parcel

        private const string PackageGlb = Root + "/Art/Props/Prop_Package.glb";        // The user's parcel box.
        private const string MysteryGlb = Root + "/Art/Props/Pickup_Mystery.glb";       // prepare_gear.py mystery.
        private static bool HasModel(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;

        /// <summary>A model scaled UNIFORMLY so its longest side is `length`, centred on `at`, turned `yaw`. Null if missing.</summary>
        private static GameObject PlaceModel(string path, Transform parent, string name, Vector3 at, float length, float yaw = 0f)
        {
            var go = ModelInstance(path, parent, name);
            if (go == null) return null;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.localRotation;
            var b = BoundsIn(go, parent);
            go.transform.localScale *= length / Mathf.Max(b.size.x, b.size.y, b.size.z, 1e-4f);
            b = BoundsIn(go, parent);
            go.transform.localPosition += at - b.center;
            SolidMaterials(go);
            return go;
        }

        /// <summary>A parcel carried in front of the courier: the package model (long side across), else a box.</summary>
        private static GameObject HeldPackage(Transform visual, string name, Vector3 pos, Vector3 boxSize)
        {
            if (!HasModel(PackageGlb)) return Prim(PrimitiveType.Cube, name, visual, pos, boxSize, "Package");
            var holder = new GameObject(name) { layer = visual.gameObject.layer }.transform;
            holder.SetParent(visual, false);
            holder.localPosition = pos;
            PlaceModel(PackageGlb, holder, "Model", Vector3.zero, 0.62f, 90f);
            return holder.gameObject;
        }

        /// <summary>
        /// Art/Props/ThrownPackage.prefab: the package model 1 m long (DeliveryCarrier scales it by projectileSize),
        /// for the packages you throw onto porches. Null if the model is missing (it throws cubes).
        /// </summary>
        private static GameObject ThrownPackagePrefab()
        {
            if (!HasModel(PackageGlb)) return null;
            var temp = new GameObject("ThrownPackage");
            PlaceModel(PackageGlb, temp.transform, "Model", Vector3.zero, 1f, 90f);
            foreach (var r in temp.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(temp, Root + "/Art/Props/ThrownPackage.prefab");
            Object.DestroyImmediate(temp);
            return prefab;
        }

        // ---------------------------------------------------------------- track pieces (Tools/prepare_gear.py)

        private const string TrackArtDir = Root + "/Art/Track";
        private const string TrafficDrumGlb = Root + "/Art/Hazards/Hazard_TrafficDrum.glb";
        private const string PlaneGlb = Root + "/Art/Gear/Gear_Plane.glb";

        /// <summary>
        /// Covers a Wedge() with a model stretched to its exact shape (rising the same way): Prop_Stairs on the
        /// ramps up to / down from platforms, Prop_SkateRamp on launch pads and the train ramp. The wedge stays as
        /// the (now invisible) slope you actually run on. False = keep the greybox wedge.
        /// </summary>
        private static bool SkinWedge(GameObject wedge, string model)
        {
            string path = $"{TrackArtDir}/{model}.glb";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return false;
            var size = wedge.transform.localScale;   // Width, height, length (the unit wedge mesh is scaled).
            var holder = new GameObject(model + "_Look") { layer = wedge.layer }.transform;
            holder.SetParent(wedge.transform.parent, false);
            holder.localPosition = wedge.transform.localPosition;
            holder.localRotation = wedge.transform.localRotation;
            var go = ModelInstance(path, holder, model);
            FitTo(go, holder, new Vector3(0f, size.y * 0.5f, size.z * 0.5f), size);
            SolidMaterials(go);
            Object.DestroyImmediate(wedge.GetComponent<MeshRenderer>());
            return true;
        }

        /// <summary>Main Street rolling drum -> two orange traffic drums on their sides, rolling together.</summary>
        private static bool TrafficDrums(Transform spin, float width, float diameter)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(TrafficDrumGlb) == null) return false;
            foreach (int side in new[] { -1, 1 })
            {
                var go = ModelInstance(TrafficDrumGlb, spin, "TrafficDrum");
                FitTo(go, spin, new Vector3(side * width * 0.25f, 0f, 0f), new Vector3(width * 0.5f - 0.04f, diameter, diameter));
                SolidMaterials(go);
            }
            return true;
        }

        /// <summary>The platform deck: Metal063 tread plate (Art/Textures/Metal063), tiled ~2 m per repeat.</summary>
        private static void MetalDeck(GameObject platform)
        {
            var s = platform.transform.localScale;
            var key = $"DM_PlatformMetal_{Mathf.RoundToInt(s.x)}x{Mathf.RoundToInt(s.z)}";
            string path = $"{Root}/Materials/{key}.mat";
            if (!metalDecks.TryGetValue(key, out var m) || m == null)
            {
                const string dir = Root + "/Art/Textures/Metal063";
                var col = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/Metal063_Color.jpg");
                if (col == null) return;   // Textures missing: keep the greybox platform colour.
                var nrm = NormalMapAt($"{dir}/Metal063_NormalGL.jpg");
                var met = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/Metal063_Metalness.jpg");
                m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = key };
                m.SetTexture("_BaseMap", col);
                m.SetColor("_BaseColor", Color.white);
                if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
                if (met != null) { m.SetTexture("_MetallicGlossMap", met); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
                m.SetFloat("_Smoothness", 0.45f);
                var tile = new Vector2(Mathf.Max(1f, s.x / 2f), Mathf.Max(1f, s.z / 2f));
                m.SetTextureScale("_BaseMap", tile);
                m.mainTextureScale = tile;
                m.enableInstancing = true;
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(m, path);
                metalDecks[key] = m;
            }
            platform.GetComponent<Renderer>().sharedMaterial = m;
        }

        private static readonly Dictionary<string, Material> metalDecks = new Dictionary<string, Material>();

        /// <summary>Loads a texture, first marking it a normal map in its importer (jpgs import as colour).</summary>
        private static Texture2D NormalMapAt(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static readonly string[] ParkedModels = { "Sedan", "Cubara", "Liga" };

        /// <summary>
        /// The run-up parked car -> a real car over its ramp + roof (which stay as the walkable colliders, now
        /// invisible). Bonnet toward the player, so the hood reads as the slope you run up. False = keep the boxes.
        /// </summary>
        private static bool ParkedCarModel(Chunk c, float x, float z, float length, float roof, float width)
        {
            string model = Pick(ParkedModels, new Vector3(x, 0f, z));
            if (AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleDir}/Vehicle_{model}.glb") == null) return false;
            var holder = new GameObject("ParkedCar_Model").transform;
            holder.SetParent(c.Geometry, false);
            holder.localPosition = new Vector3(x, 0f, z + length * 0.5f);
            var go = ModelInstance($"{VehicleDir}/Vehicle_{model}.glb", holder, "Model_" + model);
            FitTo(go, holder, new Vector3(0f, roof * 0.5f, 0f), new Vector3(width, roof, length));
            SolidMaterials(go);
            return true;
        }

        /// <summary>A model car driving sideways in an unscaled mover root, stretched to its hit box. False = no model.</summary>
        private static bool CarModelAvailable(string model) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"{VehicleDir}/Vehicle_{model}.glb") != null;

        private static bool CrossingCarModel(MovingHazard crosser, string model, int side)
        {
            var path = $"{VehicleDir}/Vehicle_{model}.glb";
            var go = ModelInstance(path, crosser.transform, "Model_" + model);
            if (go == null) return false;
            // Vehicles face the player (-Z); this one drives along -side X, so turn it that way.
            go.transform.localRotation = Quaternion.Euler(0f, 90f * side, 0f) * go.transform.localRotation;
            var col = crosser.GetComponent<BoxCollider>();
            FitTo(go, crosser.transform, col.center, col.size);
            SolidMaterials(go);
            return true;
        }

        /// <summary>Same lane + spot = same model on every rebuild; neighbours usually differ.</summary>
        private static string Pick(string[] options, Vector3 pos) =>
            options[Mathf.Abs(Mathf.RoundToInt(pos.x * 7f + pos.z * 13f)) % options.Length];

        // ---------------------------------------------------------------- the drone flyer

        /// <summary>
        /// The delivery drone under a Flyer root (unscaled; its BoxCollider is the hit box). Hangs from the hit
        /// box's underside, which is what you slide under; the hit box is made as deep as the drone. False = no model.
        /// </summary>
        private static bool DroneModel(MovingHazard flyer, float width)
        {
            var go = ModelInstance(DroneGlb, flyer.transform, "Model_Drone");
            if (go == null) return false;
            var b = BoundsIn(go, flyer.transform);
            go.transform.localScale *= width / Mathf.Max(b.size.x, 1e-4f);
            var col = flyer.GetComponent<BoxCollider>();
            b = BoundsIn(go, flyer.transform);
            go.transform.localPosition -= new Vector3(b.center.x, b.min.y - (col.center.y - col.size.y * 0.5f), b.center.z);
            col.size = new Vector3(col.size.x, col.size.y, Mathf.Max(col.size.z, b.size.z));
            return true;
        }
    }
}
