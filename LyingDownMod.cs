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
        private const float MinimumHandSeparation = 0.08f;
        private const float MinimumFrameRotationDot = 0.866f; // About 60 degrees between samples.
        private const float ResetSpeed = 240f;
        private static readonly uint DigitalDataSize = (uint)Marshal.SizeOf(typeof(InputDigitalActionData_t));
        private static readonly MethodInfo SetManifest = AccessTools.Method(typeof(CVRInput), nameof(CVRInput.SetActionManifestPath));

        private static string originalManifest;
        private static string streamingManifest;
        private static string extendedManifest;
        private Harmony harmony;
        private ulong leftTouchHandle;
        private ulong rightTouchHandle;
        private readonly TrackedDevicePose_t[] headsetPoses = new TrackedDevicePose_t[OpenVR.k_unTrackedDeviceIndex_Hmd + 1];

        private Transform offset;
        private Transform head;
        private Transform mapOffset;
        private Transform projectionCameraParent;
        private Vector3 projectionBasePosition;
        private Quaternion projectionBaseRotation;
        private Vector3 pivot;
        private Quaternion trackingAxes = Quaternion.identity;
        private Quaternion rigAxes = Quaternion.identity;
        private Quaternion viewRotation = Quaternion.identity;
        private Vector3 rotationDirection = Vector3.one;
        private float rotationSpeed = 1f;
        private float rotationSmoothing = 0.08f;
        private bool resetting;

        private bool releaseRequired = true;
        private bool chordHeld;
        private bool dragging;
        private float pressedAt;
        private float tapExpires = float.NegativeInfinity;
        private Vector3 pendingRotation;
        private Vector3 rotationVelocity;
        private WheelPose lastWheelPose;

        private readonly struct WheelPose
        {
            internal readonly Vector3 Axle;
            internal readonly Quaternion LeftRotation;
            internal readonly Quaternion RightRotation;

            internal WheelPose(Vector3 axle, Quaternion leftRotation, Quaternion rightRotation)
            {
                Axle = axle;
                LeftRotation = leftRotation;
                RightRotation = rightRotation;
            }
        }

        public override void Configure(IModConfig config)
        {
            rotationDirection = new Vector3(
                config.GetSettingsValue<bool>("Invert Pitch") ? -1f : 1f,
                config.GetSettingsValue<bool>("Invert Yaw") ? -1f : 1f,
                config.GetSettingsValue<bool>("Invert Roll") ? -1f : 1f);
            rotationSpeed = Mathf.Clamp(config.GetSettingsValue<float>("Rotation Speed"), 25f, 300f) * 0.01f;
            rotationSmoothing = Mathf.Clamp(config.GetSettingsValue<float>("Rotation Smoothing"), 0f, 250f) * 0.001f;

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
            EnsureMapRig();

            if (resetting)
            {
                var step = ResetSpeed * Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                resetting = Quaternion.Angle(viewRotation, Quaternion.identity) > step;
                SetRotation(resetting ? Quaternion.RotateTowards(viewRotation, Quaternion.identity, step) : Quaternion.identity);
            }

            if (!TryReadInput(out var leftTouched, out var rightTouched, out var wheelPose))
            {
                CancelGesture();
                return;
            }

            UpdateGesture(leftTouched, rightTouched, wheelPose);
        }

        private void LateUpdate()
        {
            if (!offset) return;

            var activeCamera = Locator.GetActiveCamera();
            var parent = activeCamera && activeCamera.transform != head ? activeCamera.transform.parent : null;
            if (projectionCameraParent != parent) RestoreProjectionCamera();
            if (!projectionCameraParent)
            {
                if (!parent || parent.name != "VrProjectionStoneCameraParent") return;
                projectionCameraParent = parent;
                projectionBasePosition = parent.localPosition;
                projectionBaseRotation = parent.localRotation;
            }

            // The projection renders from its own tracked camera. Apply the offset to its tracking parent.
            var displacement = Vector3.Scale(projectionCameraParent.localScale, offset.localPosition);
            projectionCameraParent.localPosition = projectionBasePosition + projectionBaseRotation * displacement;
            projectionCameraParent.localRotation = projectionBaseRotation * viewRotation;
        }

        private bool TryReadInput(out bool leftTouched, out bool rightTouched, out WheelPose wheelPose)
        {
            leftTouched = rightTouched = false;
            wheelPose = default;
            if (!SteamVR_Input.initialized || OpenVR.System?.IsInputAvailable() != true) return false;

            var input = OpenVR.Input;
            if (input == null) return false;
            if (leftTouchHandle == 0 && input.GetActionHandle(TouchBindings.LeftAction, ref leftTouchHandle) != EVRInputError.None) return false;
            if (rightTouchHandle == 0 && input.GetActionHandle(TouchBindings.RightAction, ref rightTouchHandle) != EVRInputError.None) return false;
            if (!TryReadTouch(input, leftTouchHandle, out leftTouched) ||
                !TryReadTouch(input, rightTouchHandle, out rightTouched)) return false;

            if (!leftTouched || !rightTouched) return true;
            var leftPose = SteamVR_Actions.default_LeftHand;
            var rightPose = SteamVR_Actions.default_RightHand;
            const SteamVR_Input_Sources source = SteamVR_Input_Sources.Any;
            if (!IsTracked(leftPose, source) || !IsTracked(rightPose, source)) return false;

            // Use raw tracking-space poses so applying the view offset cannot feed back into the gesture.
            var handSpan = rightPose.GetLocalPosition(source) - leftPose.GetLocalPosition(source);
            if (handSpan.sqrMagnitude < MinimumHandSeparation * MinimumHandSeparation) return false;

            wheelPose = new WheelPose(handSpan.normalized, leftPose.GetLocalRotation(source), rightPose.GetLocalRotation(source));
            return true;
        }

        private static bool IsTracked(SteamVR_Action_Pose pose, SteamVR_Input_Sources source) =>
            pose != null && pose.GetActive(source) && pose.GetPoseIsValid(source) && pose.GetDeviceIsConnected(source);

        private static bool TryReadTouch(CVRInput input, ulong handle, out bool touched)
        {
            var data = new InputDigitalActionData_t();
            var result = input.GetDigitalActionData(handle, ref data, DigitalDataSize, OpenVR.k_ulInvalidInputValueHandle);
            touched = data.bState;
            return result == EVRInputError.None && data.bActive;
        }

        private void UpdateGesture(bool leftTouched, bool rightTouched, WheelPose wheelPose)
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

                OpenVR.System.GetDeviceToAbsoluteTrackingPose(SteamVR_Settings.instance.trackingSpace, 0f, headsetPoses);
                var headsetPose = headsetPoses[OpenVR.k_unTrackedDeviceIndex_Hmd];
                if (!headsetPose.bPoseIsValid)
                {
                    CancelGesture();
                    return;
                }

                chordHeld = true;
                dragging = false;
                pressedAt = now;
                lastWheelPose = wheelPose;
                pendingRotation = rotationVelocity = Vector3.zero;
                resetting = false;
                if (viewRotation.Equals(Quaternion.identity)) pivot = head.localPosition;
                // Match the raw controller axes to the camera's local axes for this drag.
                trackingAxes = headsetPose.mDeviceToAbsoluteTracking.GetRotation();
                var activeCamera = Locator.GetActiveCamera();
                rigAxes = mapOffset && activeCamera && activeCamera.transform.parent == mapOffset
                    ? activeCamera.transform.localRotation
                    : head.localRotation;
                return;
            }

            var deltaTime = Time.unscaledDeltaTime;
            if (deltaTime > 0.15f || !TryGetWheelRotation(lastWheelPose, wheelPose, out var difference))
            {
                CancelGesture();
                return;
            }

            if (deltaTime <= 0f) return;
            lastWheelPose = wheelPose;
            var axis = new Vector3(difference.x, difference.y, difference.z);
            var axisLength = axis.magnitude;
            var delta = Vector3.zero;
            if (axisLength > 0f)
            {
                var angle = 2f * Mathf.Atan2(axisLength, Mathf.Abs(difference.w)) * Mathf.Rad2Deg;
                var direction = difference.w < 0f ? -1f : 1f;
                delta = Quaternion.Inverse(trackingAxes) * axis * (direction * angle / axisLength);
            }

            if (!dragging)
            {
                pendingRotation += delta;
                var distance = pendingRotation.magnitude;
                if (distance <= DragThreshold) return;
                dragging = true;
                delta = pendingRotation * (1f - DragThreshold / distance);
            }

            delta = Vector3.Scale(delta, rotationDirection) * rotationSpeed;
            var blend = rotationSmoothing > 0f ? 1f - Mathf.Exp(-deltaTime / rotationSmoothing) : 1f;
            rotationVelocity = Vector3.Lerp(rotationVelocity, delta / deltaTime, blend);
            delta = rotationVelocity * deltaTime;
            if (delta == Vector3.zero) return;

            var adjustment = Quaternion.AngleAxis(delta.magnitude, rigAxes * delta.normalized);
            // Apply the drag inside the current offset so the visible axes follow the rotated view.
            SetRotation((viewRotation * adjustment).normalized);
        }

        private static bool TryGetWheelRotation(WheelPose previous, WheelPose current, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            var left = current.LeftRotation * Quaternion.Inverse(previous.LeftRotation);
            var right = current.RightRotation * Quaternion.Inverse(previous.RightRotation);
            if (Vector3.Dot(previous.Axle, current.Axle) < 0.5f ||
                Mathf.Abs(left.w) < MinimumFrameRotationDot || Mathf.Abs(right.w) < MinimumFrameRotationDot)
                return false;

            // The hand positions steer the wheel. Wrist motion supplies the tilt about the line between them.
            var swing = Quaternion.FromToRotation(previous.Axle, current.Axle);
            var inverseSwing = Quaternion.Inverse(swing);
            var tilt = (GetSignedTwist(left * inverseSwing, current.Axle) +
                        GetSignedTwist(right * inverseSwing, current.Axle)) * 0.5f;
            rotation = Quaternion.AngleAxis(tilt, current.Axle) * swing;
            return true;
        }

        private static float GetSignedTwist(Quaternion rotation, Vector3 axis)
        {
            var projection = Vector3.Dot(new Vector3(rotation.x, rotation.y, rotation.z), axis);
            var sign = rotation.w < 0f ? -1f : 1f;
            return 2f * Mathf.Atan2(sign * projection, Mathf.Abs(rotation.w)) * Mathf.Rad2Deg;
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

        private void EnsureMapRig()
        {
            if (mapOffset || LoadManager.GetCurrentScene() != OWScene.SolarSystem) return;

            var root = Locator.GetRootTransform();
            var camera = root ? root.Find("MapCamera/VrMapCamera") : null;
            if (!camera) return;

            // MapController owns the orbit and zoom on the parent. Offset only NomaiVR's tracked camera.
            mapOffset = new GameObject("NomaiVR Lying Down Map Offset").transform;
            mapOffset.SetParent(camera.parent, false);
            camera.SetParent(mapOffset, false);
            SetRotation(viewRotation);
        }

        private void SetRotation(Quaternion rotation)
        {
            viewRotation = rotation;
            // Fix the tracked head position captured when the offset started and keep all later poses rigid.
            var position = pivot - rotation * pivot;
            offset.localRotation = rotation;
            offset.localPosition = position;
            if (mapOffset)
            {
                mapOffset.localRotation = rotation;
                mapOffset.localPosition = position;
            }
        }

        private void RestoreRig()
        {
            RestoreProjectionCamera();
            RestoreTrackingOffset(ref mapOffset);
            RestoreTrackingOffset(ref offset);
            head = null;
        }

        private static void RestoreTrackingOffset(ref Transform trackingOffset)
        {
            if (!trackingOffset) return;
            var parent = trackingOffset.parent;
            if (parent)
            {
                while (trackingOffset.childCount > 0)
                    trackingOffset.GetChild(0).SetParent(parent, false);
            }
            Destroy(trackingOffset.gameObject);
            trackingOffset = null;
        }

        private void RestoreProjectionCamera()
        {
            if (projectionCameraParent)
            {
                projectionCameraParent.localPosition = projectionBasePosition;
                projectionCameraParent.localRotation = projectionBaseRotation;
            }
            projectionCameraParent = null;
        }

        private void OnDisable() => RestoreRig();

        private void OnDestroy()
        {
            if (harmony != null) harmony.Unpatch(SetManifest, HarmonyPatchType.Prefix, harmony.Id);
        }
    }
}
