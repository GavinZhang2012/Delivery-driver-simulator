using System.IO;
using UnityEditor;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Import settings for the Mixamo-rigged characters and their clips, all GENERIC:
    ///   Art/Character/Character_Courier_Rigged.fbx, Art/People/Person_*_Rigged.fbx   (Tools/prepare_gear.py rig)
    ///   Art/Character/Animations/Anim_*.fbx   the courier: Run, Slide, Jump, Kick, Board, Idle, Hang
    ///   Art/People/Animations/Anim_*.fbx      the street people: Idle, Talk, Wave, Walk
    ///
    /// Every clip is re-exported by Tools/reclip.py on the courier's exact skeleton (same "Armature/mixamorig:..."
    /// hierarchy as every rigged character), so a Generic clip plays each bone's rotation straight onto the
    /// same-named bone, exactly as Blender shows it. Humanoid retargeting is NOT used: on the scanned courier it
    /// left the arms stuck out in a T whatever the clip did. The clips carry no forward travel (reclip.py drops it)
    /// and root motion is off: the game moves the characters itself. Run, Board, Idle and the street clips loop.
    /// </summary>
    public class CourierAnimImport : AssetPostprocessor
    {
        private static readonly string[] Dirs = { "Assets/_Game/Art/Character/", "Assets/_Game/Art/People/" };

        private bool Ours => System.Array.Exists(Dirs, d => assetPath.StartsWith(d)) && assetPath.EndsWith(".fbx");
        private bool IsClip => assetPath.Contains("/Animations/");

        /// <summary>Bumped when these settings change, so Unity reimports the models and clips with them.</summary>
        public override uint GetVersion() => 6;

        private void OnPreprocessModel()
        {
            if (!Ours) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.motionNodeName = "";              // No root motion node: clips just pose the bones.
            mi.optimizeGameObjects = false;      // Keep the bone transforms (clips bind to them by path).
            // The scan's exported normals come out flipped in patches (pale "peeled" spots): rebuild them.
            mi.importNormals = ModelImporterNormals.Calculate;
            mi.normalCalculationMode = ModelImporterNormalCalculationMode.AngleWeighted;
            mi.normalSmoothingAngle = 80f;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.importAnimation = IsClip;
            mi.importCameras = mi.importLights = false;
            if (IsClip) mi.materialImportMode = ModelImporterMaterialImportMode.None;   // Only the motion is used.
        }

        private void OnPreprocessAnimation()
        {
            if (!Ours || !IsClip) return;
            var mi = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath).Replace("Anim_", "");
            bool street = assetPath.Contains("/People/");
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = name;
                c.loopTime = street || name == "Run" || name == "Board" || name == "Idle";
                c.loopPose = false;   // Generic: the clips are authored to loop; blending the ends would smear them.
            }
            mi.clipAnimations = clips;
        }
    }
}
