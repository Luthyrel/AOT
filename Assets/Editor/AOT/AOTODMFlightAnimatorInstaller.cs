#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AOT.Editor
{
    [InitializeOnLoad]
    public static class AOTODMFlightAnimatorInstaller
    {
        private const string ControllerPath = "Assets/ErenAnimator.controller";
        private const string AnimFolder = "Assets/Eren/aotwa-eren-yeager/Animations Eren";
        private const string SourceAvatarGuid = "c19e6858897cf7742b086cc309e3d9f3";
        private const string StraightFbx = AnimFolder + "/ODMFlightStraight.fbx";
        private const string RightFbx = AnimFolder + "/ODMFlightRight.fbx";
        private const string LeftFbx = AnimFolder + "/ODMFlightLeft.fbx";
        private const string FlightStateName = "ODMFlight";
        private const string ParamIsFlying = "IsFlying";
        private const string ParamFlightLateral = "FlightLateral";
        private const string SessionKey = "AOT_ODMFlightAnimatorInstalled_v3";

        static AOTODMFlightAnimatorInstaller()
        {
            EditorApplication.delayCall += RunOnceIfNeeded;
        }

        [MenuItem("Tools/AOT/Setup ODM Flight Animations")]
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
            Avatar sourceAvatar = LoadSourceAvatar();
            if (sourceAvatar == null)
            {
                Debug.LogWarning("[AOTODMFlight] Kaynak Humanoid Avatar bulunamadı (GUID: " + SourceAvatarGuid + ").");
                return;
            }

            bool reimportedAny = false;
            reimportedAny |= ConfigureHumanoidLoopingFbx(StraightFbx, sourceAvatar, force);
            reimportedAny |= ConfigureHumanoidLoopingFbx(RightFbx, sourceAvatar, force);
            reimportedAny |= ConfigureHumanoidLoopingFbx(LeftFbx, sourceAvatar, force);

            AnimationClip straightClip = LoadFirstClip(StraightFbx);
            AnimationClip rightClip = LoadFirstClip(RightFbx);
            AnimationClip leftClip = LoadFirstClip(LeftFbx);

            if (straightClip == null || rightClip == null || leftClip == null)
            {
                Debug.LogWarning("[AOTODMFlight] Uçuş FBX kliplerinden biri yüklenemedi. Unity import tamamlandıktan sonra Tools/AOT/Setup ODM Flight Animations çalıştırın.");
                return;
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                Debug.LogWarning("[AOTODMFlight] ErenAnimator.controller bulunamadı: " + ControllerPath);
                return;
            }

            bool changed = reimportedAny;
            changed |= EnsureParameter(controller, ParamIsFlying, AnimatorControllerParameterType.Bool);
            changed |= EnsureParameter(controller, ParamFlightLateral, AnimatorControllerParameterType.Float);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idleState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Idle");
            AnimatorState flightState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == FlightStateName);

            bool needsBlendSetup = force || flightState == null || !(flightState.motion is BlendTree);
            if (flightState == null)
            {
                flightState = sm.AddState(FlightStateName, new Vector3(520f, 240f, 0f));
                flightState.writeDefaultValues = true;
                changed = true;
            }

            if (needsBlendSetup)
            {
                BlendTree blendTree;
                if (flightState.motion is BlendTree existingTree)
                {
                    blendTree = existingTree;
                }
                else
                {
                    blendTree = new BlendTree
                    {
                        name = "ODMFlightBlend",
                        blendType = BlendTreeType.Simple1D,
                        blendParameter = ParamFlightLateral,
                        useAutomaticThresholds = false
                    };
                    AssetDatabase.AddObjectToAsset(blendTree, controller);
                    flightState.motion = blendTree;
                }

                blendTree.blendType = BlendTreeType.Simple1D;
                blendTree.blendParameter = ParamFlightLateral;
                blendTree.useAutomaticThresholds = false;
                blendTree.children = new[]
                {
                    new ChildMotion { motion = leftClip, threshold = -1f, timeScale = 1f },
                    new ChildMotion { motion = straightClip, threshold = 0f, timeScale = 1f },
                    new ChildMotion { motion = rightClip, threshold = 1f, timeScale = 1f }
                };
                EditorUtility.SetDirty(blendTree);
                changed = true;
            }

            // Ensure AnyState -> ODMFlight transition
            AnimatorStateTransition toFlight = sm.anyStateTransitions.FirstOrDefault(t => t.destinationState == flightState);
            if (toFlight == null)
            {
                toFlight = sm.AddAnyStateTransition(flightState);
                toFlight.hasExitTime = false;
                toFlight.duration = 0.35f;
                toFlight.hasFixedDuration = true;
                toFlight.interruptionSource = TransitionInterruptionSource.Destination;
                toFlight.canTransitionToSelf = false;
                toFlight.AddCondition(AnimatorConditionMode.If, 0f, ParamIsFlying);
                changed = true;
            }
            else if (!Mathf.Approximately(toFlight.duration, 0.35f) || toFlight.interruptionSource != TransitionInterruptionSource.Destination)
            {
                toFlight.duration = 0.35f;
                toFlight.interruptionSource = TransitionInterruptionSource.Destination;
                changed = true;
            }

            // Ensure ODMFlight -> Idle transition
            if (idleState != null)
            {
                AnimatorStateTransition toIdle = flightState.transitions.FirstOrDefault(t => t.destinationState == idleState);
                if (toIdle == null)
                {
                    toIdle = flightState.AddTransition(idleState);
                    toIdle.hasExitTime = false;
                    toIdle.duration = 0.35f;
                    toIdle.hasFixedDuration = true;
                    toIdle.interruptionSource = TransitionInterruptionSource.Destination;
                    toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, ParamIsFlying);
                    changed = true;
                }
                else if (!Mathf.Approximately(toIdle.duration, 0.35f) || toIdle.interruptionSource != TransitionInterruptionSource.Destination)
                {
                    toIdle.duration = 0.35f;
                    toIdle.interruptionSource = TransitionInterruptionSource.Destination;
                    changed = true;
                }
            }

            if (changed)
            {
                EditorUtility.SetDirty(flightState);
                EditorUtility.SetDirty(sm);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                Debug.Log("[AOTODMFlight] ODMFlight BlendTree (Left / Straight / Right) ErenAnimator.controller içine başarıyla bağlandı.");
            }
        }

        private static Avatar LoadSourceAvatar()
        {
            string sourcePath = AssetDatabase.GUIDToAssetPath(SourceAvatarGuid);
            if (string.IsNullOrEmpty(sourcePath))
                return null;

            return AssetDatabase.LoadAllAssetsAtPath(sourcePath).OfType<Avatar>().FirstOrDefault();
        }

        private static bool ConfigureHumanoidLoopingFbx(string assetPath, Avatar sourceAvatar, bool force)
        {
            if (!File.Exists(assetPath))
            {
                Debug.LogWarning("[AOTODMFlight] FBX bulunamadı: " + assetPath);
                return false;
            }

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
            {
                clips = importer.defaultClipAnimations;
                if (clips != null && clips.Length > 0)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        clips[i].loopTime = true;
                        clips[i].lockRootRotation = true;
                        clips[i].lockRootHeightY = true;
                        clips[i].lockRootPositionXZ = true;
                        clips[i].keepOriginalOrientation = false;
                        clips[i].keepOriginalPositionY = false;
                        clips[i].keepOriginalPositionXZ = false;
                        clips[i].heightFromFeet = false;
                    }
                    importer.clipAnimations = clips;
                    dirty = true;
                }
            }
            else
            {
                bool clipChanged = false;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (!clips[i].loopTime || !clips[i].lockRootRotation || !clips[i].lockRootHeightY || !clips[i].lockRootPositionXZ ||
                        clips[i].keepOriginalOrientation || clips[i].keepOriginalPositionY || clips[i].keepOriginalPositionXZ)
                    {
                        clips[i].loopTime = true;
                        clips[i].lockRootRotation = true;
                        clips[i].lockRootHeightY = true;
                        clips[i].lockRootPositionXZ = true;
                        clips[i].keepOriginalOrientation = false;
                        clips[i].keepOriginalPositionY = false;
                        clips[i].keepOriginalPositionXZ = false;
                        clips[i].heightFromFeet = false;
                        clipChanged = true;
                    }
                }
                if (clipChanged)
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

        private static AnimationClip LoadFirstClip(string assetPath)
        {
            return AssetDatabase.LoadAllAssetsAtPath(assetPath)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
        }

        private static bool EnsureParameter(AnimatorController controller, string name, AnimatorControllerParameterType type)
        {
            if (controller.parameters.Any(p => p.name == name && p.type == type))
                return false;

            controller.AddParameter(name, type);
            return true;
        }
    }
}
#endif
