#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AOT.Editor
{
    [InitializeOnLoad]
    public static class AOTJumpAnimatorInstaller
    {
        private const string ControllerPath = "Assets/ErenAnimator.controller";
        private const string JumpFbxPath = "Assets/Eren/aotwa-eren-yeager/Animations Eren/Jumping.fbx";
        private const string SourceAvatarGuid = "c19e6858897cf7742b086cc309e3d9f3";
        private const string JumpStateName = "Jumping";
        private const float JumpStartFrame = 28f;
        private const float JumpEndFrame = 82f;
        private const float JumpStateSpeed = 1.15f;
        private const string SessionKey = "AOT_JumpAnimatorInstalled_v5";

        static AOTJumpAnimatorInstaller()
        {
            EditorApplication.delayCall += RunOnceIfNeeded;
        }

        [MenuItem("Tools/AOT/Setup Eren Jump Animation")]
        public static void SetupMenuItem()
        {
            SessionState.EraseBool(SessionKey);
            Setup(force: true);
        }

        private static void RunOnceIfNeeded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (SessionState.GetBool(SessionKey, false))
                return;

            SessionState.SetBool(SessionKey, true);
            Setup(force: false);
        }

        public static void Setup(bool force)
        {
            if (!File.Exists(JumpFbxPath))
            {
                Debug.LogWarning("[AOTJump] Jumping.fbx bulunamadı: " + JumpFbxPath);
                return;
            }

            string sourcePath = AssetDatabase.GUIDToAssetPath(SourceAvatarGuid);
            Avatar sourceAvatar = string.IsNullOrEmpty(sourcePath)
                ? null
                : AssetDatabase.LoadAllAssetsAtPath(sourcePath).OfType<Avatar>().FirstOrDefault();

            if (sourceAvatar == null)
            {
                Debug.LogWarning("[AOTJump] Kaynak Humanoid Avatar bulunamadı (GUID: " + SourceAvatarGuid + ").");
                return;
            }

            bool reimported = ConfigureTrimmedMixamoJumpFbx(JumpFbxPath, sourceAvatar, force);
            AnimationClip jumpClip = AssetDatabase.LoadAllAssetsAtPath(JumpFbxPath)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

            if (jumpClip == null)
            {
                Debug.LogWarning("[AOTJump] Jumping.fbx klibi yüklenemedi. Tools/AOT/Setup Eren Jump Animation çalıştırın.");
                return;
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                Debug.LogWarning("[AOTJump] ErenAnimator.controller bulunamadı: " + ControllerPath);
                return;
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState jumpState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == JumpStateName);
            if (jumpState == null)
            {
                Debug.LogWarning("[AOTJump] ErenAnimator.controller içinde 'Jumping' state bulunamadı.");
                return;
            }

            bool changed = reimported;
            if (jumpState.motion != jumpClip)
            {
                jumpState.motion = jumpClip;
                changed = true;
            }
            if (!Mathf.Approximately(jumpState.speed, JumpStateSpeed))
            {
                jumpState.speed = JumpStateSpeed;
                changed = true;
            }

            AnimatorStateTransition exitTransition = jumpState.transitions.FirstOrDefault();
            if (exitTransition != null)
            {
                if (!Mathf.Approximately(exitTransition.duration, 0.18f) ||
                    !Mathf.Approximately(exitTransition.exitTime, 0.85f) ||
                    exitTransition.interruptionSource != TransitionInterruptionSource.Destination)
                {
                    exitTransition.duration = 0.18f;
                    exitTransition.exitTime = 0.85f;
                    exitTransition.hasExitTime = true;
                    exitTransition.hasFixedDuration = true;
                    exitTransition.interruptionSource = TransitionInterruptionSource.Destination;
                    changed = true;
                }
            }

            if (changed)
            {
                EditorUtility.SetDirty(jumpState);
                EditorUtility.SetDirty(sm);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                Debug.Log("[AOTJump] Kırpılmış Mixamo Jumping animasyonu (kare 28-82) bağlandı.");
            }
        }

        private static bool ConfigureTrimmedMixamoJumpFbx(string assetPath, Avatar sourceAvatar, bool force)
        {
            ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null)
                return false;

            bool dirty = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                dirty = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CopyFromOther)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                dirty = true;
            }
            if (importer.sourceAvatar != sourceAvatar)
            {
                importer.sourceAvatar = sourceAvatar;
                dirty = true;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = importer.defaultClipAnimations;

            if (clips != null && clips.Length > 0)
            {
                bool clipDirty = false;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (!Mathf.Approximately(clips[i].firstFrame, JumpStartFrame) ||
                        !Mathf.Approximately(clips[i].lastFrame, JumpEndFrame) ||
                        clips[i].loopTime ||
                        !clips[i].lockRootRotation ||
                        !clips[i].lockRootHeightY ||
                        !clips[i].lockRootPositionXZ ||
                        clips[i].keepOriginalOrientation ||
                        clips[i].keepOriginalPositionY ||
                        clips[i].keepOriginalPositionXZ ||
                        clips[i].heightFromFeet)
                    {
                        clips[i].firstFrame = JumpStartFrame;
                        clips[i].lastFrame = JumpEndFrame;
                        clips[i].loopTime = false;
                        clips[i].lockRootRotation = true;
                        clips[i].lockRootHeightY = true;
                        clips[i].lockRootPositionXZ = true;
                        clips[i].keepOriginalOrientation = false;
                        clips[i].keepOriginalPositionY = false;
                        clips[i].keepOriginalPositionXZ = false;
                        clips[i].heightFromFeet = false;
                        clipDirty = true;
                    }
                }
                if (clipDirty || importer.clipAnimations == null || importer.clipAnimations.Length == 0)
                {
                    importer.clipAnimations = clips;
                    dirty = true;
                }
            }

            if (dirty || force)
            {
                importer.SaveAndReimport();
                return true;
            }
            return false;
        }
    }
}
#endif
