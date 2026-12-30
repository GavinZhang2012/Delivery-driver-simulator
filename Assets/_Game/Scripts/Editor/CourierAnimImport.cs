using System.IO;
using UnityEditor;

namespace DeliveryDriver.EditorTools
{
    /// <summary>
    /// Import settings for the courier and his Mixamo clips (Assets/_Game/Art/Character):
    ///   Character_Courier_Rigged.fbx   Humanoid, avatar from its own T-pose (Tools/prepare_gear.py rig)
    ///   Animations/Anim_*.fbx          Humanoid clips, retargeted onto him: Run, Slide, Jump, Punch, Board.
    /// Run and Board loop. Every clip keeps its body height and turn in the pose (feet stay planted) but never
    /// its forward travel: the slide and the flying knee move ~4-7 m in Mixamo, the PlayerController moves us.
    /// </summary>
    public class CourierAnimImport : AssetPostprocessor
    {
        private const string Dir = "Assets/_Game/Art/Character/";

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Dir) || !assetPath.EndsWith(".fbx")) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            bool clip = assetPath.Contains("/Animations/");
            mi.importAnimation = clip;
            mi.importCameras = mi.importLights = false;
            if (clip) mi.materialImportMode = ModelImporterMaterialImportMode.None;   // Only the motion is used.
        }

        private void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Dir + "Animations/")) return;
            var mi = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath).Replace("Anim_", "");
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = name;
                c.loopTime = name == "Run" || name == "Board";
                c.loopPose = c.loopTime;
                c.lockRootRotation = true;        // Bake turn into the pose: never spins the player.
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = true;         // Bake height: crouches and leaps show, feet land where authored.
                c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = false;     // Travel is extracted as root motion, and root motion is off.
            }
            mi.clipAnimations = clips;
        }
    }
}
