using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using OWML.Common;
using OWML.ModHelper;
using UnityEngine;
using Valve.VR;

namespace NomaiVRLyingDown
{
    [DefaultExecutionOrder(-50)]
    public sealed class LyingDownMod : ModBehaviour
    {
        private const float TapDuration = 0.22f;
        private const float DoubleTapGap = 0.35f;
        private const float DragThreshold = 2f;
        private const float ResetSpeed = 240f;
        private static readonly uint DigitalDataSize = (uint)Marshal.SizeOf(typeof(InputDigitalActionData_t));
        private static readonly MethodInfo SetManifest = AccessTools.Method(typeof(CVRInput), nameof(CVRInput.SetActionManifestPath));

        private static string originalManifest;
        private static string streamingManifest;
        private static string extendedManifest;
        private Harmony harmony;
        private ulong leftTouchHandle;
        private ulong rightTouchHandle;

        private Transform offset;
        private Transform head;
        private Vector3 pivot;
        private Quaternion rotationAxes = Quaternion.identity;
        private Quaternion viewRotation = Quaternion.identity;
        private Vector3 rotationDirection = Vector3.one;
        private bool resetting;

        private bool releaseRequired = true;
        private bool chordHeld;
        private bool dragging;
        private float pressedAt;
        private float tapExpires = float.NegativeInfinity;
        private Vector3 pendingRotation;
        private Quaternion lastHandRotation;

        public override void Configure(IModConfig config)
        {
            rotationDirection = new Vector3(
                config.GetSettingsValue<bool>("Invert Pitch") ? -1f : 1f,
                config.GetSettingsValue<bool>("Invert Yaw") ? -1f : 1f,
                config.GetSettingsValue<bool>("Invert Roll") ? -1f : 1f);

            if (harmony != null) return;

            try
            {
                var nomai = ModHelper.Interaction.TryGetMod("Raicuparta.NomaiVR");
                if (nomai == null) return;
                var nomaiDirectory = nomai.ModHelper.Manifest.ModFolderPath;
                originalManifest = Path.GetFullPath(Path.Combine(nomaiDirectory, "bindings", "actions.json"));
                streamingManifest = Path.GetFullPath(Path.Combine(ModHelper.OwmlConfig.DataPath, "StreamingAssets", "SteamVR", "actions.json"));
                extendedManifest = TouchBindings.CreateManifest(originalManifest,
                    Path.Combine(ModHelper.Manifest.ModFolderPath, "steamvr"));

                // OWML calls Configure before either mod's Start, where NomaiVR registers its manifest.
                var prefix = AccessTools.Method(typeof(LyingDownMod), nameof(UseExtendedManifest));
                var patcher = new Harmony(ModHelper.Manifest.UniqueName);
                patcher.Patch(SetManifest, prefix: new HarmonyMethod(prefix));
                harmony = patcher;
            }
            catch (Exception error)
            {
                ModHelper.Console.WriteLine($"Could not register the thumb-rest bindings. {error.Message}", MessageType.Warning);
            }
        }

        private static void UseExtendedManifest(ref string __0)
        {
            if (string.IsNullOrEmpty(__0)) return;
            var path = Path.GetFullPath(__0);
            if (string.Equals(path, originalManifest, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, streamingManifest, StringComparison.OrdinalIgnoreCase))
            {
                __0 = extendedManifest;
            }
        }

        private void Update()
        {
            if (harmony == null || !EnsureRig()) return;

            if (resetting)
            {
                var step = ResetSpeed * Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                resetting = Quaternion.Angle(viewRotation, Quaternion.identity) > step;
                SetRotation(resetting ? Quaternion.RotateTowards(viewRotation, Quaternion.identity, step) : Quaternion.identity);
            }

            if (!TryReadInput(out var leftTouched, out var rightTouched, out var handRotation))
            {
                CancelGesture();
                return;
            }

            UpdateGesture(leftTouched, rightTouched, handRotation);
        }

        private bool TryReadInput(out bool leftTouched, out bool rightTouched, out Quaternion handRotation)
        {
            leftTouched = rightTouched = false;
            handRotation = Quaternion.identity;
            if (!SteamVR_Input.initialized || OpenVR.System?.IsInputAvailable() != true) return false;

            var input = OpenVR.Input;
            if (input == null) return false;
            if (leftTouchHandle == 0 && input.GetActionHandle(TouchBindings.LeftAction, ref leftTouchHandle) != EVRInputError.None) return false;
            if (rightTouchHandle == 0 && input.GetActionHandle(TouchBindings.RightAction, ref rightTouchHandle) != EVRInputError.None) return false;
            if (!TryReadTouch(input, leftTouchHandle, out leftTouched) ||
                !TryReadTouch(input, rightTouchHandle, out rightTouched)) return false;

            if (!leftTouched || !rightTouched) return true;
            var pose = SteamVR_Actions.default_LeftHand;
            var source = SteamVR_Input_Sources.Any; // NomaiVR's left-hand action only has a left-hand pose binding.
            if (pose == null || !pose.GetActive(source) || !pose.GetPoseIsValid(source) ||
                !pose.GetDeviceIsConnected(source)) return false;

            // This pose is in tracking space, before the rig's added rotation.
            handRotation = pose.GetLocalRotation(source);
            return true;
        }

        private static bool TryReadTouch(CVRInput input, ulong handle, out bool touched)
        {
            var data = new InputDigitalActionData_t();
            var result = input.GetDigitalActionData(handle, ref data, DigitalDataSize, OpenVR.k_ulInvalidInputValueHandle);
            touched = data.bState;
            return result == EVRInputError.None && data.bActive;
        }

        private void UpdateGesture(bool leftTouched, bool rightTouched, Quaternion handRotation)
        {
            if (releaseRequired)
            {
                if (!rightTouched) releaseRequired = false;
                return;
            }

            var now = Time.unscaledTime;
            if (!leftTouched)
            {
                chordHeld = false;
                tapExpires = float.NegativeInfinity;
                return;
            }

            if (!rightTouched)
            {
                if (chordHeld && !dragging && now - pressedAt <= TapDuration)
                    tapExpires = now + DoubleTapGap;
                chordHeld = false;
                return;
            }

            if (!chordHeld)
            {
                if (now <= tapExpires)
                {
                    CancelGesture();
                    resetting = true;
                    return;
                }

                chordHeld = true;
                dragging = false;
                pressedAt = now;
                lastHandRotation = handRotation;
                pendingRotation = Vector3.zero;
                resetting = false;
                if (viewRotation.Equals(Quaternion.identity)) CapturePivotAndAxes();
                return;
            }

            var difference = handRotation * Quaternion.Inverse(lastHandRotation);
            if (Time.unscaledDeltaTime > 0.15f || Mathf.Abs(difference.w) < 0.866f)
            {
                CancelGesture();
                return;
            }

            lastHandRotation = handRotation;
            var axis = new Vector3(difference.x, difference.y, difference.z);
            var axisLength = axis.magnitude;
            if (axisLength == 0f) return;

            // Use the shortest frame-to-frame rotation, with the view moving opposite to the controller.
            var angle = 2f * Mathf.Atan2(axisLength, Mathf.Abs(difference.w)) * Mathf.Rad2Deg;
            var direction = difference.w < 0f ? 1f : -1f;
            var delta = Quaternion.Inverse(rotationAxes) * axis * (direction * angle / axisLength);
            if (!dragging)
            {
                pendingRotation += delta;
                var distance = pendingRotation.magnitude;
                if (distance <= DragThreshold) return;
                dragging = true;
                delta = pendingRotation * (1f - DragThreshold / distance);
            }

            delta = Vector3.Scale(delta, rotationDirection);
            // Compose directly so yaw and roll stay independent even after a 90-degree pitch.
            var adjustment = Quaternion.AngleAxis(delta.magnitude, rotationAxes * delta.normalized);
            SetRotation((adjustment * viewRotation).normalized);
        }

        private void CancelGesture()
        {
            releaseRequired = true;
            chordHeld = false;
            tapExpires = float.NegativeInfinity;
        }

        private bool EnsureRig()
        {
            if (offset && head && head.parent == offset) return true;
            RestoreRig();

            if (LoadManager.GetCurrentScene() == OWScene.TitleScreen)
                return TryAttachTitleRig();

            var playerCamera = Locator.GetPlayerCamera();
            if (!playerCamera) return false;
            var camera = playerCamera.transform;
            var parent = camera.parent;
            if (!parent || parent.name != "VrCameraParent" || !parent.parent || parent.parent.name != "VrPlayArea") return false;
            var hands = parent.Find("VrGameStage");
            if (!hands) return false;

            AttachRig(camera, hands);
            return true;
        }

        private bool TryAttachTitleRig()
        {
            var camera = Camera.main;
            if (!camera || camera.name != "VrTitleStage" || !camera.transform.parent) return false;
            var parent = camera.transform.parent;
            var left = parent.Find("VrLeftHand");
            var right = parent.Find("VrRightHand");
            if (!left || !right) return false;

            Transform leftPose = null;
            Transform rightPose = null;
            foreach (var pose in parent.GetComponentsInChildren<SteamVR_Behaviour_Pose>())
            {
                if (pose.transform.parent != parent) continue;
                if (pose.poseAction == SteamVR_Actions.default_LeftHand) leftPose = pose.transform;
                if (pose.poseAction == SteamVR_Actions.default_RightHand) rightPose = pose.transform;
            }
            if (!leftPose || !rightPose || leftPose == rightPose) return false;

            AttachRig(camera.transform, left, right, leftPose, rightPose);
            return true;
        }

        private void AttachRig(Transform camera, params Transform[] trackedObjects)
        {
            offset = new GameObject("NomaiVR Lying Down Tracking Offset").transform;
            offset.SetParent(camera.parent, false);
            camera.SetParent(offset, false);
            foreach (var trackedObject in trackedObjects)
                trackedObject.SetParent(offset, false);

            head = camera;
            pivot = head.localPosition;
            SetRotation(viewRotation);
            CancelGesture();
        }

        private void CapturePivotAndAxes()
        {
            pivot = head.localPosition;
            var right = Vector3.ProjectOnPlane(head.localRotation * Vector3.right, Vector3.up);
            if (right.sqrMagnitude < 0.01f)
                right = Vector3.Cross(Vector3.up, head.localRotation * Vector3.forward);
            rotationAxes = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up));
        }

        private void SetRotation(Quaternion rotation)
        {
            viewRotation = rotation;
            // Fix the tracked head position captured when the offset started and keep all later poses rigid.
            offset.localRotation = rotation;
            offset.localPosition = pivot - rotation * pivot;
        }

        private void RestoreRig()
        {
            if (!offset) return;
            var parent = offset.parent;
            if (parent)
            {
                while (offset.childCount > 0)
                    offset.GetChild(0).SetParent(parent, false);
            }
            Destroy(offset.gameObject);
            offset = null;
            head = null;
        }

        private void OnDisable() => RestoreRig();

        private void OnDestroy()
        {
            if (harmony != null) harmony.Unpatch(SetManifest, HarmonyPatchType.Prefix, harmony.Id);
        }
    }
}
