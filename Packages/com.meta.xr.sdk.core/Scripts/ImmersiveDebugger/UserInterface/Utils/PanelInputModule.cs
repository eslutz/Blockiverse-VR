/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#if USING_XR_MANAGEMENT && (USING_XR_SDK_OCULUS || USING_XR_SDK_OPENXR)
#define USING_XR_SDK
#endif

using System.Collections.Generic;
using Meta.XR.ImmersiveDebugger.UserInterface.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
#if USE_INPUT_SYSTEM_PACKAGE
using UnityEngine.InputSystem;
#endif
using Cursor = Meta.XR.ImmersiveDebugger.UserInterface.Generic.Cursor;

namespace Meta.XR.ImmersiveDebugger.UserInterface
{
    /// <summary>
    /// Override of <see cref="OVRInputModule"/> which handles the case if there are more than one BaseInputModule on the same game object,
    /// It'll force process this input module for Immersive Debugger.
    /// For more info about Immersive Debugger, check out the [official doc](https://developer.oculus.com/documentation/unity/immersivedebugger-overview)
    /// </summary>
    internal class PanelInputModule : OVRInputModule
    {
        /// <summary>
        /// An internal stateful static flag that lets the PointerHandler knows events come from
        /// this input module.
        /// </summary>
        /// <remarks>This is a workaround to avoid disrupting existing event systems and input modules.</remarks>
        internal static bool Processing;

        private Interface _debugInterface;

        private OVRInput.Controller _controller;

        private static OVRPlugin.HandState _handState = new();

        // Tracks previous pinch state for detecting press/release transitions
        // when using direct hand pinch detection (see ComputeHandPinchState).
        private static bool _wasPinching;

        private readonly EyeGazePointer _eyeGazePointer = new();
        private bool _wasGazePinching;
        private bool _ignoreGazePinchUntilRelease;

        private readonly MicrogestureScroller _microgestureScroller = new();
        private readonly GazeHoverStickiness _gazeHoverStickiness = new();

        private static bool IsEditorPlayMode => Application.isEditor && Application.isPlaying
#if USING_XR_SDK
                                                && OVRManager.GetCurrentDisplaySubsystem() == null
#endif
        ;

        // Registering of raycasters will be static, as PanelInputModule may not exists in the same scene and
        // at the same time than raycasters.
        private static readonly List<PanelRaycaster> _raycasters = new();

        public static void RegisterRaycaster(PanelRaycaster raycaster)
        {
            if (_raycasters.Contains(raycaster)) return;

            _raycasters.Add(raycaster);
        }

        public static void UnregisterRaycaster(PanelRaycaster raycaster)
        {
            if (!_raycasters.Contains(raycaster)) return;

            _raycasters.Remove(raycaster);
        }

        internal void SetDebugInterface(Interface debugInterface)
        {
            _debugInterface = debugInterface;
        }

        protected override void Awake()
        {
            // We are not calling the base as to avoid using the singleton pattern of OVRInputModule
            var gameObjectForRay = new GameObject("rayHelper");
            rayTransform = gameObjectForRay.transform;
            rayTransform.SetParent(transform);
        }

        /// <summary>
        /// Overriding ShouldActivateModule from <see cref="PointerInputModule"/> as always false.
        /// We don't want the EventSystem to call this input module on its own.
        /// </summary>
        /// <returns>Always false</returns>
        public override bool ShouldActivateModule()
        {
            // We want this input module to be always off.
            // This way it will never disrupt any of the possibly already existing input modules from the user.
            return false;
        }

        /// <summary>
        /// Overriding IsModuleSupported from <see cref="PointerInputModule"/> as always false.
        /// We don't want the EventSystem to call this input module on its own.
        /// </summary>
        /// <returns>Always false</returns>
        public override bool IsModuleSupported()
        {
            // We want this input module to be always off.
            // This way it will never disrupt any of the possibly already existing input modules from the user.
            return false;
        }

        /// <summary>
        /// Prevent external systems (such as InputSystemUIInputModule) from disabling
        /// this module. The PanelInputModule processes input independently and must
        /// remain enabled to function.
        /// </summary>
        protected override void OnDisable()
        {
            // Do not call base.OnDisable() as it would unregister us from the EventSystem.
            // If something tries to disable us, we re-enable ourselves so that Update()
            // continues to be called. The module is designed to be passive and never
            // interfere with other input modules.
            if (gameObject.activeInHierarchy)
            {
                enabled = true;
            }
        }

        private void Update()
        {
            if (_debugInterface && !_debugInterface.Visibility)
            {
                return; // not process the input module if the debug interface is not visible
            }

            Process(); // The Process is controlled internally by this module, and not by the event system.
        }

        private static IComparer<RaycastResult> _comparer = new RaycastComparer();

        // Implement the IComparer interface
        public class RaycastComparer : IComparer<RaycastResult>
        {
            public int Compare(RaycastResult lhs, RaycastResult rhs)
            {
                var lhsPanelRaycaster = lhs.module as PanelRaycaster;
                var rhsPanelRaycaster = rhs.module as PanelRaycaster;
                if (lhsPanelRaycaster != null &&
                    rhsPanelRaycaster != null &&
                    lhsPanelRaycaster.sortOrder != rhsPanelRaycaster.sortOrder)
                {
                    return rhsPanelRaycaster.sortOrder.CompareTo(lhsPanelRaycaster.sortOrder);
                }

                if (lhs.depth != rhs.depth && lhs.module.rootRaycaster == rhs.module.rootRaycaster)
                    return rhs.depth.CompareTo(lhs.depth);

                if (lhs.distance != rhs.distance)
                    return lhs.distance.CompareTo(rhs.distance);

                return lhs.index.CompareTo(rhs.index);
            }
        }

        private bool Raycast(PointerEventData data, out RaycastResult raycast)
        {
            foreach (var raycaster in _raycasters)
            {
                if (!raycaster.IsValid) continue;
                raycaster.RaycastOnRaycastableGraphics(data, m_RaycastResultCache);
            }

            m_RaycastResultCache.Sort(_comparer);

            raycast = FindFirstRaycast(m_RaycastResultCache);
            data.pointerCurrentRaycast = raycast;
            m_RaycastResultCache.Clear();

            return raycast.isValid;
        }

        private MouseState GetMouseStateFromRaycast(OVRInput.Controller controller, Transform rayOrigin)
        {
            if (m_Cursor) m_Cursor.SetCursorRay(rayOrigin);

            // Get the OVRRayPointerEventData reference
            GetPointerData(kMouseLeftId, out var leftData, true);
            leftData.Reset();

            leftData.scrollDelta = GetExtraScrollDelta() + new Vector2(0f, GetMicrogestureScrollDelta(controller));
            leftData.button = PointerEventData.InputButton.Left;
            leftData.useDragThreshold = true;

            var usingGaze = TryRaycastWithGaze(controller, leftData, out var raycast);
            if (!usingGaze)
            {
                leftData.worldSpaceRay = new Ray(rayOrigin.position, rayOrigin.forward);
                Raycast(leftData, out raycast);
            }

            if (raycast.isValid)
            {
                var raycaster = raycast.module as PanelRaycaster;
                // We're only interested in intersections from panel raycasters
                if (raycaster)
                {
                    // The Unity UI system expects event data to have a screen position
                    // so even though this raycast came from a world space ray we must get a screen
                    // space position for the camera attached to this raycaster for compatability
                    leftData.position = raycaster.GetScreenPosition(raycast);

                    // And we're only interested in intersections on RectTransforms
                    if (m_Cursor && !usingGaze && raycast.gameObject.TryGetComponent(out RectTransform graphicRect))
                    {
                        // Set gaze indicator with this world position and normal
                        if (TryGetOverlayCanvas(graphicRect, out var overlayCanvas))
                        {
                            overlayCanvas.GetWorldIntersectionFromCanvas(raycast.worldPosition, out var worldPos,
                                out var worldNormal);
                            Vector3 canvasPos = raycast.worldPosition;
                            Vector3 canvasNormal = GetRectTransformNormal(graphicRect);
                            m_Cursor.SetCanvasCursorStartDest(rayOrigin.position, worldPos, worldNormal, canvasPos, canvasNormal);
                        }
                        else
                        {
                            Vector3 worldPos = raycast.worldPosition;
                            Vector3 normal = GetRectTransformNormal(graphicRect);
                            m_Cursor.SetCursorStartDest(rayOrigin.position, worldPos, normal);
                        }
                    }
                }
            }

            GetPointerData(kMouseRightId, out var rightData, true);
            CopyFromTo(leftData, rightData);
            rightData.button = PointerEventData.InputButton.Right;

            GetPointerData(kMouseMiddleId, out var middleData, true);
            CopyFromTo(leftData, middleData);
            middleData.button = PointerEventData.InputButton.Middle;

            var controllerState = usingGaze ? ComputeGazePinchState() : ComputeControllerState(controller);
            if (m_Cursor is Cursor cursor)
            {
                cursor.SetClickState(controllerState);
            }

            m_MouseState.SetButtonState(PointerEventData.InputButton.Left,
                controllerState, leftData);
            m_MouseState.SetButtonState(PointerEventData.InputButton.Right,
                PointerEventData.FramePressState.NotChanged, rightData);
            m_MouseState.SetButtonState(PointerEventData.InputButton.Middle,
                PointerEventData.FramePressState.NotChanged, middleData);

            return m_MouseState;
        }

        /// <summary>
        /// Process this InputModule. It has a much simpler process than the original OVRInputModule
        /// As it only cares about the chosen rayTransform, proposed by the Interface itself.
        /// </summary>
        public override void Process()
        {
            // Because we are bypassing the event system in this process
            // We cannot fully rely on the event data sent throughout this processing.
            // So we'll use this additional stateful static variable to test if this comes from our
            // processing.
            Processing = true;

            // Update controller choice
            _controller = ChooseBestController(previousController: _controller);

            // Update our internal ray logic
            UpdateRayTransform(rayTransform, _controller);

            // Process it
            ProcessMouseEvent(GetMouseStateFromRaycast(_controller, rayTransform));

            // We still need to clear the list of objects hit
            _objectsHitThisFrame.Clear();

            Processing = false;
        }

        private static PointerEventData.FramePressState ComputeControllerState(OVRInput.Controller controller)
        {
            // Use mouse input in Editor Play mode
            if (IsEditorPlayMode)
            {
#if USE_INPUT_SYSTEM_PACKAGE && ENABLE_INPUT_SYSTEM
                var mouse = Mouse.current;
                var pressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
                var released = mouse != null && mouse.leftButton.wasReleasedThisFrame;
#else
                var pressed = Input.GetMouseButtonDown(0);
                var released = Input.GetMouseButtonUp(0);
#endif

                if (pressed && released)
                    return PointerEventData.FramePressState.PressedAndReleased;
                if (pressed)
                    return PointerEventData.FramePressState.Pressed;
                if (released)
                    return PointerEventData.FramePressState.Released;
                return PointerEventData.FramePressState.NotChanged;
            }

            if (controller is OVRInput.Controller.LHand or OVRInput.Controller.RHand)
            {
                return ComputeHandPinchState();
            }

            // VR controller logic
            var button = RuntimeSettings.Instance.ClickButton;

            var pressed_vr = OVRInput.GetDown(button, controller);
            var released_vr = OVRInput.GetUp(button, controller);

            if (pressed_vr && released_vr)
                return PointerEventData.FramePressState.PressedAndReleased;

            if (pressed_vr)
                return PointerEventData.FramePressState.Pressed;

            if (released_vr)
                return PointerEventData.FramePressState.Released;

            return PointerEventData.FramePressState.NotChanged;
        }

        /// <summary>
        /// Uses the app's eye gaze as the pointer when hands are the active input and the gaze lands on a panel,
        /// with an index pinch on either hand to select.
        /// </summary>
        /// <remarks>
        /// The gaze cursor stays hidden: hover feedback marks the target, and a cursor that follows the eyes gets chased.
        /// </remarks>
        private bool TryRaycastWithGaze(OVRInput.Controller controller, OVRPointerEventData data, out RaycastResult raycast)
        {
            raycast = default;
            var camera = _debugInterface ? _debugInterface.Camera : null;
            if (IsEditorPlayMode || !RuntimeSettings.Instance.UseEyeGazePointing || _wasPinching ||
                controller is not (OVRInput.Controller.LHand or OVRInput.Controller.RHand) ||
                !_eyeGazePointer.TryGetRay(camera, Time.unscaledDeltaTime, out var ray))
            {
                _eyeGazePointer.Reset();
                _gazeHoverStickiness.Reset();
                _wasGazePinching = false;
                _ignoreGazePinchUntilRelease = false;
                return false;
            }

            data.worldSpaceRay = ray;
            var hitPanel = Raycast(data, out raycast) && raycast.module is PanelRaycaster;
            if (hitPanel && !_eyeGazePointer.IsLocked)
            {
                raycast = _gazeHoverStickiness.Apply(ray, raycast);
                data.pointerCurrentRaycast = raycast;
            }
            if (!hitPanel && !_eyeGazePointer.IsLocked && !_wasGazePinching)
            {
                // A pinch that starts away from the panels must not click once the gaze reaches them.
                _ignoreGazePinchUntilRelease = _eyeGazePointer.IsPinching;
                _gazeHoverStickiness.Reset();
                return false;
            }

            if (_ignoreGazePinchUntilRelease)
            {
                if (_eyeGazePointer.IsPinching)
                {
                    return true;
                }

                _ignoreGazePinchUntilRelease = false;
            }

            if (hitPanel && _eyeGazePointer.IsPinching && !_wasGazePinching)
            {
                // For curved overlay canvases worldPosition lies on the flat canvas plane, so lock the gaze ray itself
                // (at the hit distance) rather than re-aiming at that point, which would land elsewhere on the curve.
                _eyeGazePointer.Lock(ray, ray.GetPoint(Vector3.Distance(ray.origin, raycast.worldPosition)));
            }

            return true;
        }

        private float GetMicrogestureScrollDelta(OVRInput.Controller controller)
        {
            if (IsEditorPlayMode || !RuntimeSettings.Instance.UseMicrogestureScrolling ||
                controller is not (OVRInput.Controller.LHand or OVRInput.Controller.RHand))
            {
                _microgestureScroller.Reset();
                return 0f;
            }

            return _microgestureScroller.Update(Time.unscaledDeltaTime);
        }

        private PointerEventData.FramePressState ComputeGazePinchState()
        {
            var isPinching = _eyeGazePointer.IsPinching && !_ignoreGazePinchUntilRelease;
            var pressed = isPinching && !_wasGazePinching;
            var released = !isPinching && _wasGazePinching;
            _wasGazePinching = isPinching;

            if (pressed)
                return PointerEventData.FramePressState.Pressed;
            if (released)
                return PointerEventData.FramePressState.Released;
            return PointerEventData.FramePressState.NotChanged;
        }

        /// <summary>
        /// Detects index finger pinch press/release from the hand tracking state.
        /// The legacy OVRInput.GetDown(Button.One) path for hands is deprecated
        /// (see OVR_DISABLE_HAND_PINCH_BUTTON_MAPPING). The recommended replacement is
        /// OVRHand.GetFingerIsPinching(), but the Immersive Debugger is scene-independent
        /// and cannot rely on an OVRHand MonoBehaviour existing. Instead we read
        /// HandState.Pinches directly (same underlying data).
        /// The _handState is populated by UpdateRayTransform() before this is called.
        /// </summary>
        private static PointerEventData.FramePressState ComputeHandPinchState()
        {
            var isTracked = (_handState.Status & OVRPlugin.HandStatus.HandTracked) != 0;
            var isPinching = isTracked
                && (_handState.Pinches & OVRPlugin.HandFingerPinch.Index) != 0;

            var pressed = isPinching && !_wasPinching;
            var released = !isPinching && _wasPinching;
            _wasPinching = isPinching;

            if (pressed && released)
                return PointerEventData.FramePressState.PressedAndReleased;
            if (pressed)
                return PointerEventData.FramePressState.Pressed;
            if (released)
                return PointerEventData.FramePressState.Released;
            return PointerEventData.FramePressState.NotChanged;
        }

        private static OVRInput.Controller ChooseBestController(OVRInput.Controller previousController)
        {
            var controller = previousController;

            // Decide which controller to use
            var leftController = OVRInput.GetActiveControllerForHand(OVRInput.Handedness.LeftHanded);
            var rightController = OVRInput.GetActiveControllerForHand(OVRInput.Handedness.RightHanded);

            if (controller == OVRInput.Controller.None ||
                (controller != leftController && controller != rightController))
            {
                // If the last controller was neither, we need at list to pick one
                if (rightController == OVRInput.Controller.None)
                {
                    // If only left exists, no choice
                    controller = leftController;
                }
                else if (leftController == OVRInput.Controller.None)
                {
                    // If only right exists, no choice
                    controller = rightController;
                }
                else
                {
                    // Both being valid, we choose by handedness
                    controller = OVRInput.GetDominantHand() == OVRInput.Handedness.LeftHanded
                        ? leftController
                        : rightController;
                }
            }

            // In case of pressing down any button, this controller will take priority
            if (controller != leftController && OVRInput.Get(OVRInput.Button.Any, leftController))
            {
                controller = leftController;
            }

            if (controller != rightController && OVRInput.Get(OVRInput.Button.Any, rightController))
            {
                controller = rightController;
            }

            if (controller == OVRInput.Controller.None)
            {
                // Last minute fallback, in case none are considered active
                // This was the previously existing behaviour
                controller = OVRInput.Controller.RTouch;
            }

            return controller;
        }

        private static bool IsValidScreenPosition(Vector3 screenPosition, Camera camera)
        {
            if (float.IsNaN(screenPosition.x) || float.IsNaN(screenPosition.y) ||
                float.IsInfinity(screenPosition.x) || float.IsInfinity(screenPosition.y))
            {
                return false;
            }

            var pixelRect = camera.pixelRect;
            if (screenPosition.x < pixelRect.xMin || screenPosition.x > pixelRect.xMax ||
                screenPosition.y < pixelRect.yMin || screenPosition.y > pixelRect.yMax)
            {
                return false;
            }

            return true;
        }

        private void UpdateRayTransform(Transform rayTransform, OVRInput.Controller controller)
        {
            // Use mouse position to create ray in Editor Play mode
            if (IsEditorPlayMode)
            {
#if USE_INPUT_SYSTEM_PACKAGE && ENABLE_INPUT_SYSTEM
                var mousePosition = Mouse.current?.position.ReadValue() ?? Vector2.zero;
#else
                var mousePosition = Input.mousePosition;
#endif
                var camera = _debugInterface?.Camera ?? Camera.main;

                if (camera != null && IsValidScreenPosition(mousePosition, camera))
                {
                    var ray = camera.ScreenPointToRay(mousePosition);
                    rayTransform.position = ray.origin;
                    rayTransform.rotation = Quaternion.LookRotation(ray.direction);
                }
                return;
            }

            // Original VR controller logic
            var handToFetch = controller switch
            {
                OVRInput.Controller.LHand => OVRPlugin.Hand.HandLeft,
                OVRInput.Controller.RHand => OVRPlugin.Hand.HandRight,
                _ => OVRPlugin.Hand.None
            };

            if (handToFetch != OVRPlugin.Hand.None)
            {
                OVRPlugin.GetHandState(OVRPlugin.Step.Render, handToFetch, ref _handState);
            }

            var localPosition = controller switch
            {
                OVRInput.Controller.RHand => _handState.PointerPose.Position.FromFlippedZVector3f(),
                OVRInput.Controller.LHand => _handState.PointerPose.Position.FromFlippedZVector3f(),
                _ => OVRInput.GetLocalControllerPosition(controller)
            };

            var localRotation = controller switch
            {
                OVRInput.Controller.RHand => _handState.PointerPose.Orientation.FromFlippedZQuatf(),
                OVRInput.Controller.LHand => _handState.PointerPose.Orientation.FromFlippedZQuatf(),
                _ => OVRInput.GetLocalControllerRotation(controller)
            };

            // Guard against invalid quaternion from untracked controllers.
            // When XR Sim is active but no controller is tracked, the native layer may return
            // an uninitialized quaternion (all zeros), which causes "Quaternion To Matrix
            // conversion failed" in Matrix4x4.TRS(). Skip the frame and keep previous ray transform.
            // NOTE: `localRotation == default` does NOT catch the all-zero quaternion — Unity's
            // Quaternion == is a dot-product compare and dot({0,0,0,0},{0,0,0,0}) == 0, so it
            // reports "not equal". Test the magnitude instead: a valid rotation is ~unit length,
            // the uninitialized one is zero.
            float rotationSqrMagnitude = localRotation.x * localRotation.x +
                localRotation.y * localRotation.y + localRotation.z * localRotation.z +
                localRotation.w * localRotation.w;
            if (rotationSqrMagnitude < 1e-6f || !OVRInput.GetControllerOrientationValid(controller))
            {
                return;
            }

            var ovrPose = new OVRPose() { position = localPosition, orientation = localRotation };

            // The Pose we get from OVR is in the tracking space,
            // We'll need to convert to it to world space.
            if (_debugInterface.Camera)
            {
                ovrPose = ovrPose.ToWorldSpacePose(_debugInterface.Camera);
            }

            rayTransform.SetPositionAndRotation(ovrPose.position, ovrPose.orientation);
        }
    }
}
