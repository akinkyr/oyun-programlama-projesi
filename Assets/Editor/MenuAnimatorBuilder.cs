#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace BombTag.Editor
{
    /// <summary>
    /// Builds the character-select animator controllers (Assets/Resources/Menu/&lt;Id&gt;_Menu.controller) from the
    /// idle FBXs in Assets/ninja-idles and Assets/Ortiz-idles. Tools ▸ Bomb Tag ▸ Rebuild Menu Animators.
    /// Parameters used by MenuFighter: Confirmed (bool), Variant (trigger), VariantIndex (int), VariantCount (int).
    /// Re-running overwrites the controllers; afterwards tweak blend times freely in the Animator window.
    /// </summary>
    public static class MenuAnimatorBuilder
    {
        const string OutDir = "Assets/Resources/Menu/";
        const string NinjaDir = "Assets/ninja-idles/";
        const string OrtizDir = "Assets/Ortiz-idles/";
        const string Ninja = "Kachujin G Rosales@";
        const string Ortiz = "Ch43_nonPBR@";

        [MenuItem("Tools/Bomb Tag/Rebuild Menu Animators")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(OutDir.TrimEnd('/')))
                AssetDatabase.CreateFolder("Assets/Resources", "Menu");

            // Humanoid clips retargeted onto each character's own avatar (the in-game models are Humanoid).
            // Looping idles; variants and the stance transitions play once.
            const string ghastFbx = "Assets/Characters/Ghast/Ghast.fbx";
            const string whelmFbx = "Assets/Characters/Whelm/Whelm.fbx";
            Configure(NinjaDir + Ninja + "Ninja Idle.fbx", true, ghastFbx);
            for (int i = 2; i <= 4; i++) Configure(NinjaDir + Ninja + "Ninja Idle-" + i + ".fbx", false, ghastFbx);
            Configure(OrtizDir + Ortiz + "Standing Idle.fbx", true, whelmFbx);
            Configure(OrtizDir + Ortiz + "Fight Idle.fbx", true, whelmFbx);
            Configure(OrtizDir + Ortiz + "Standing Idle To Fight Idle.fbx", false, whelmFbx);
            Configure(OrtizDir + Ortiz + "Fight Idle To Standing Idle.fbx", false, whelmFbx);

            BuildGhast();
            BuildWhelm();
            AssetDatabase.SaveAssets();
            Debug.Log("[MenuAnimatorBuilder] Menu animators rebuilt.");
        }

        static void Configure(string path, bool loop, string avatarFbx)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (importer == null) { Debug.LogError("[MenuAnimatorBuilder] Missing " + path); return; }
            var avatar = AssetDatabase.LoadAllAssetsAtPath(avatarFbx).OfType<Avatar>().FirstOrDefault();
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
            importer.importAnimation = true;
            importer.SaveAndReimport();   // re-read the clip list with the humanoid setup

            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.loopTime = loop;
                c.loopPose = loop;
                // In place on the pedestal: bake root rotation / height / XZ into the pose, feet on the ground.
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = true;
                c.heightFromFeet = true;
                c.keepOriginalPositionY = false;
                c.lockRootPositionXZ = true;
                c.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        static AnimationClip Clip(string fbxPath) =>
            AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));

        static AnimatorController NewController(string id, out AnimatorStateMachine sm)
        {
            string path = OutDir + id + "_Menu.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Confirmed", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Variant", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("VariantIndex", AnimatorControllerParameterType.Int);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "VariantCount", type = AnimatorControllerParameterType.Int });
            sm = ctrl.layers[0].stateMachine;
            return ctrl;
        }

        static AnimatorStateTransition Go(AnimatorState from, AnimatorState to, float blend, bool? confirmed = null)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = blend;
            t.interruptionSource = TransitionInterruptionSource.Destination;
            if (confirmed.HasValue)
                t.AddCondition(confirmed.Value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "Confirmed");
            return t;
        }

        /// <summary>Plays out the clip, blending into the next state over its last `blend` seconds.</summary>
        static void AtEnd(AnimatorState from, AnimatorState to, float blend)
        {
            var clip = (AnimationClip)from.motion;
            var t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = Mathf.Clamp01(1f - blend / Mathf.Max(0.01f, clip.length));
            t.hasFixedDuration = true;
            t.duration = blend;
        }

        // Ghast: in-game idle while browsing → crouching Ninja Idle when confirmed, with one-shot variants.
        static void BuildGhast()
        {
            var ctrl = NewController("Ghast", out var sm);
            var idle = sm.AddState("Idle", new Vector3(300, 0));
            idle.motion = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Characters/Ghast/Animations/Idle.anim");
            var ninja = sm.AddState("NinjaIdle", new Vector3(300, 160));
            ninja.motion = Clip(NinjaDir + Ninja + "Ninja Idle.fbx");
            sm.defaultState = idle;

            Go(idle, ninja, 0.4f, true);
            Go(ninja, idle, 0.4f, false);
            for (int i = 2; i <= 4; i++)
            {
                var v = sm.AddState("Variant" + i, new Vector3(80 + (i - 2) * 220, 320));
                v.motion = Clip(NinjaDir + Ninja + "Ninja Idle-" + i + ".fbx");
                var enter = Go(ninja, v, 0.35f);
                enter.AddCondition(AnimatorConditionMode.If, 0f, "Variant");
                enter.AddCondition(AnimatorConditionMode.Equals, i - 1, "VariantIndex");
                AtEnd(v, ninja, 0.4f);
                Go(v, idle, 0.4f, false);
            }
            SetDefaultInt(ctrl, "VariantCount", 3);
            EditorUtility.SetDirty(ctrl);
        }

        // Whelm: standing idle while browsing → raises his guard into Fight Idle when confirmed, and back.
        static void BuildWhelm()
        {
            var ctrl = NewController("Whelm", out var sm);
            var standing = sm.AddState("Standing", new Vector3(300, 0));
            standing.motion = Clip(OrtizDir + Ortiz + "Standing Idle.fbx");
            var toFight = sm.AddState("ToFight", new Vector3(80, 160));
            toFight.motion = Clip(OrtizDir + Ortiz + "Standing Idle To Fight Idle.fbx");
            var fight = sm.AddState("Fight", new Vector3(300, 320));
            fight.motion = Clip(OrtizDir + Ortiz + "Fight Idle.fbx");
            var toStanding = sm.AddState("ToStanding", new Vector3(520, 160));
            toStanding.motion = Clip(OrtizDir + Ortiz + "Fight Idle To Standing Idle.fbx");
            sm.defaultState = standing;

            Go(standing, toFight, 0.2f, true);
            AtEnd(toFight, fight, 0.2f);
            Go(fight, toStanding, 0.2f, false);
            AtEnd(toStanding, standing, 0.25f);
            // Quick re-toggles mid-transition.
            Go(toFight, toStanding, 0.2f, false);
            Go(toStanding, toFight, 0.2f, true);
            SetDefaultInt(ctrl, "VariantCount", 0);
            EditorUtility.SetDirty(ctrl);
        }

        static void SetDefaultInt(AnimatorController ctrl, string name, int value)
        {
            var ps = ctrl.parameters;
            foreach (var p in ps) if (p.name == name) p.defaultInt = value;
            ctrl.parameters = ps;
        }
    }
}
#endif
