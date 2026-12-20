#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AOT.Editor
{
    [InitializeOnLoad]
    public static class AOTSideFlipAnimatorInstaller
    {
        private const string ControllerPath = "Assets/ErenAnimator.controller";
        private const string AnimFolder = "Assets/Eren/aotwa-eren-yeager/Animations Eren";
        private const string LeftFbxPath = AnimFolder + "/AOTRSideFlipLeft.fbx";
        private const string RightFbxPath = AnimFolder + "/AOTRSideFlipRight.fbx";
        private const string SourceAvatarGuid = "c19e6858897cf7742b086cc309e3d9f3";
        private const string LeftStateName = "AOTRSideFlipLeft";
        private const string RightStateName = "AOTRSideFlipRight";
        private const string ParamIsSideFlipping = "IsSideFlipping";
        private const string SessionKey = "AOT_SideFlipAnimatorInstalled_v2";

        static AOTSideFlipAnimatorInstaller()
        {
            EditorApplication.delayCall += RunOnceIfNeeded;
        }

        [MenuItem("Tools/AOT/Setup AOTR Side Flip Animations")]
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
            string sourcePath = AssetDatabase.GUIDToAssetPath(SourceAvatarGuid);
            Avatar sourceAvatar = string.IsNullOrEmpty(sourcePath)
                ? null
                : AssetDatabase.LoadAllAssetsAtPath(sourcePath).OfType<Avatar>().FirstOrDefault();

            if (sourceAvatar == null)
            {
                Debug.LogWarning("[AOTSideFlip] Kaynak Humanoid Avatar bulunamadı.");
                return;
            }

            bool changed = false;
            changed |= ConfigureHumanoidFlipFbx(LeftFbxPath, sourceAvatar, force);
            changed |= ConfigureHumanoidFlipFbx(RightFbxPath, sourceAvatar, force);

            AnimationClip leftClip = LoadFirstClip(LeftFbxPath);
            AnimationClip rightClip = LoadFirstClip(RightFbxPath);
            if (leftClip == null || rightClip == null)
            {
                Debug.LogWarning("[AOTSideFlip] AOTRSideFlip FBX klipleri henüz yüklenemedi. Tools/AOT/Setup AOTR Side Flip Animations çalıştırın.");
                return;
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                return;

            if (!controller.parameters.Any(p => p.name == ParamIsSideFlipping))
            {
                controller.AddParameter(ParamIsSideFlipping, AnimatorControllerParameterType.Bool);
                changed = true;
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idleState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Idle");
            AnimatorState flightState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "ODMFlight");

            // Prevent AnyState -> ODMFlight from interrupting A/D side flips mid-spin.
            if (flightState != null)
            {
                AnimatorStateTransition toFlightAny = sm.anyStateTransitions.FirstOrDefault(t => t.destinationState == flightState);
                if (toFlightAny != null && !toFlightAny.conditions.Any(c => c.parameter == ParamIsSideFlipping))
                {
                    toFlightAny.AddCondition(AnimatorConditionMode.IfNot, 0f, ParamIsSideFlipping);
                    changed = true;
                }
            }

            changed |= EnsureFlipState(sm, LeftStateName, leftClip, new Vector3(520f, 340f, 0f), flightState, idleState);
            changed |= EnsureFlipState(sm, RightStateName, rightClip, new Vector3(520f, 410f, 0f), flightState, idleState);

            if (changed)
            {
                EditorUtility.SetDirty(sm);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                Debug.Log("[AOTSideFlip] AOTRSideFlipLeft / AOTRSideFlipRight (IsSideFlipping korumalı) bağlandı.");
            }
        }

        private static bool EnsureFlipState(AnimatorStateMachine sm, string stateName, AnimationClip clip,
            Vector3 pos, AnimatorState flightState, AnimatorState idleState)
        {
            bool changed = false;
            AnimatorState state = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == stateName);
            if (state == null)
            {
                state = sm.AddState(stateName, pos);
                state.writeDefaultValues = true;
                changed = true;
            }

            if (state.motion != clip)
            {
                state.motion = clip;
                changed = true;
            }

            if (!Mathf.Approximately(state.speed, 1.25f))
            {
                state.speed = 1.25f;
                changed = true;
            }

            if (flightState != null)
            {
                AnimatorStateTransition toFlight = state.transitions.FirstOrDefault(t => t.destinationState == flightState);
                if (toFlight == null)
                {
                    toFlight = state.AddTransition(flightState);
                    toFlight.hasExitTime = true;
                    toFlight.hasFixedDuration = true;
                    toFlight.interruptionSource = TransitionInterruptionSource.Destination;
                    toFlight.AddCondition(AnimatorConditionMode.If, 0f, "IsFlying");
                    changed = true;
                }
                if (!Mathf.Approximately(toFlight.exitTime, 0.92f) || !Mathf.Approximately(toFlight.duration, 0.08f))
                {
                    toFlight.exitTime = 0.92f;
                    toFlight.duration = 0.08f;
                    changed = true;
                }
            }

            if (idleState != null)
            {
                AnimatorStateTransition toIdle = state.transitions.FirstOrDefault(t => t.destinationState == idleState);
                if (toIdle == null)
                {
                    toIdle = state.AddTransition(idleState);
                    toIdle.hasExitTime = true;
                    toIdle.hasFixedDuration = true;
                    toIdle.interruptionSource = TransitionInterruptionSource.Destination;
                    toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsFlying");
                    changed = true;
                }
                if (!Mathf.Approximately(toIdle.exitTime, 0.92f) || !Mathf.Approximately(toIdle.duration, 0.1f))
                {
                    toIdle.exitTime = 0.92f;
                    toIdle.duration = 0.1f;
                    changed = true;
                }
            }

            return changed;
        }

        private static AnimationClip LoadFirstClip(string path)
        {
            if (!File.Exists(path)) return null;
            return AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        private static bool ConfigureHumanoidFlipFbx(string assetPath, Avatar sourceAvatar, bool force)
        {
            if (!File.Exists(assetPath)) return false;
            ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null) return false;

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
                    if (clips[i].loopTime ||
                        !clips[i].lockRootRotation ||
                        !clips[i].lockRootHeightY ||
                        !clips[i].lockRootPositionXZ ||
                        clips[i].keepOriginalOrientation ||
                        clips[i].keepOriginalPositionY ||
                        clips[i].keepOriginalPositionXZ ||
                        clips[i].heightFromFeet)
                    {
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
