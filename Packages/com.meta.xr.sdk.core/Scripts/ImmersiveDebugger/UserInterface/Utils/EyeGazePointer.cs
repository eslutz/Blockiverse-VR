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

using UnityEngine;

namespace Meta.XR.ImmersiveDebugger.UserInterface
{
    /// <summary>
    /// Provides a gaze-and-pinch pointer ray from the app's eye tracking, without starting eye tracking itself.
    /// </summary>
    /// <remarks>
    /// While an index pinch is held after targeting, the ray is locked to the pinch-start point so eye saccades during
    /// the pinch don't move the click. A held pinch then drags with whichever moves first: the pinching hand, or (after a
    /// short delay and beyond a small dead zone) the gaze while the hand stays still.
    /// </remarks>
    internal class EyeGazePointer
    {
        internal const float MinConfidence = 0.5f;
        internal const float SmoothingTimeSeconds = 0.06f;
        internal const float DragGain = 2f;
        internal const float HandDragThresholdMeters = 0.02f;
        internal const float GazeDragDelaySeconds = 0.3f;
        internal const float GazeDragAngleDegrees = 3f;

        internal enum DragSource
        {
            Locked,
            Hand,
            Gaze
        }

        private static OVRPlugin.EyeGazesState _eyeGazes;
        private static OVRPlugin.EyeGazeInteractionState _eyeGazeInteraction;
        private static OVRPlugin.HandState _handState;

        private bool _hasDirection;
        private Vector3 _smoothedDirection;

        private bool _locked;
        private OVRPlugin.Hand _lockedHand;
        private Vector3 _lockedOrigin;
        private Vector3 _lockedPoint;
        private Vector3 _lockedHandPosition;
        private Vector3 _pinchingHandPosition;
        private Vector3 _lockedDirection;
        private float _lockedSeconds;
        private DragSource _dragSource;

        internal bool IsPinching { get; private set; }
        internal bool IsLocked => _locked;

        /// <summary>
        /// Samples gaze and hand pinch for this frame and returns the pointer ray in world space.
        /// </summary>
        internal bool TryGetRay(Camera camera, float deltaTime, out Ray ray)
        {
            ray = default;
            if (_locked)
            {
                IsPinching = IsHandPinching(camera, _lockedHand, out var handPosition);
                if (IsPinching)
                {
                    _pinchingHandPosition = handPosition;
                }
                else
                {
                    _locked = false;
                }

                _lockedSeconds += Mathf.Max(deltaTime, 0f);
                var gazeOrigin = Vector3.zero;
                var gazeDirection = Vector3.forward;
                var hasGaze = camera != null && TryGetGazePose(camera, out gazeOrigin, out gazeDirection);
                if (hasGaze)
                {
                    _smoothedDirection = _hasDirection ? Smooth(_smoothedDirection, gazeDirection, deltaTime) : gazeDirection;
                    _hasDirection = true;
                }

                var previousSource = _dragSource;
                _dragSource = ResolveDragSource(_dragSource,
                    Vector3.Distance(_pinchingHandPosition, _lockedHandPosition),
                    hasGaze ? Vector3.Angle(_lockedDirection, _smoothedDirection) : 0f,
                    _lockedSeconds);
                if (previousSource == DragSource.Locked && _dragSource == DragSource.Hand)
                {
                    // Measure the hand drag from here so taking over doesn't jump the point by the threshold distance.
                    _lockedHandPosition = _pinchingHandPosition;
                }

                ray = GetHeldRay(_dragSource, _lockedOrigin, _lockedPoint, _lockedHandPosition, _pinchingHandPosition,
                    hasGaze ? new Ray(gazeOrigin, _smoothedDirection) : (Ray?)null);
                return true;
            }

            IsPinching = TryGetPinchingHand(camera, out _lockedHand, out _pinchingHandPosition);
            if (camera == null || !TryGetGazePose(camera, out var origin, out var direction))
            {
                _hasDirection = false;
                return false;
            }

            _smoothedDirection = _hasDirection ? Smooth(_smoothedDirection, direction, deltaTime) : direction;
            _hasDirection = true;
            ray = new Ray(origin, _smoothedDirection);
            return true;
        }

        /// <summary>
        /// Locks the ray to the targeted point when a pinch starts on a gaze target.
        /// </summary>
        internal void Lock(Ray ray, Vector3 hitPoint)
        {
            if (!IsPinching)
            {
                return;
            }

            _locked = true;
            _lockedOrigin = ray.origin;
            _lockedPoint = hitPoint;
            _lockedHandPosition = _pinchingHandPosition;
            _lockedDirection = ray.direction;
            _lockedSeconds = 0f;
            _dragSource = DragSource.Locked;
        }

        internal void Reset()
        {
            _locked = false;
            _hasDirection = false;
            IsPinching = false;
        }

        internal static Vector3 Smooth(Vector3 previous, Vector3 target, float deltaTime)
        {
            var t = 1f - Mathf.Exp(-Mathf.Max(deltaTime, 0f) / SmoothingTimeSeconds);
            return Vector3.Slerp(previous, target, t).normalized;
        }

        /// <summary>
        /// Decides what drives a held gaze pinch; once the hand or the gaze takes over it stays in charge until release.
        /// </summary>
        internal static DragSource ResolveDragSource(DragSource current, float handMovedMeters, float gazeMovedDegrees,
            float heldSeconds)
        {
            if (current != DragSource.Locked)
            {
                return current;
            }

            if (handMovedMeters >= HandDragThresholdMeters)
            {
                return DragSource.Hand;
            }

            return heldSeconds >= GazeDragDelaySeconds && gazeMovedDegrees >= GazeDragAngleDegrees
                ? DragSource.Gaze
                : DragSource.Locked;
        }

        /// <summary>
        /// Ray for a held gaze pinch: frozen on the pinch point until the hand or the gaze takes over, so small hand
        /// drift during a pinch can't move the pointer past the drag threshold and cancel the click.
        /// </summary>
        internal static Ray GetHeldRay(DragSource source, Vector3 lockedOrigin, Vector3 lockedPoint,
            Vector3 dragStartHandPosition, Vector3 handPosition, Ray? gazeRay)
        {
            switch (source)
            {
                case DragSource.Hand:
                    return GetLockedRay(lockedOrigin, lockedPoint, dragStartHandPosition, handPosition);
                case DragSource.Gaze when gazeRay.HasValue:
                    return gazeRay.Value;
                default:
                    return new Ray(lockedOrigin, (lockedPoint - lockedOrigin).normalized);
            }
        }

        internal static Ray GetLockedRay(Vector3 origin, Vector3 lockedPoint, Vector3 lockedHandPosition, Vector3 handPosition)
        {
            var point = lockedPoint + (handPosition - lockedHandPosition) * DragGain;
            return new Ray(origin, (point - origin).normalized);
        }

        private static bool TryGetGazePose(Camera camera, out Vector3 origin, out Vector3 direction)
        {
            return TryGetEyeTrackingGazePose(camera, out origin, out direction) ||
                   TryGetEyeGazeInteractionPose(camera, out origin, out direction);
        }

        /// <remarks>
        /// <see cref="OVRPlugin.GetEyeGazeInteractionState"/> logs a warning on every failure, so it is only queried
        /// once the app has enabled eye gaze interactions.
        /// </remarks>
        private static bool TryGetEyeGazeInteractionPose(Camera camera, out Vector3 origin, out Vector3 direction)
        {
            origin = default;
            direction = default;
            if (!OVRPlugin.eyeGazeInteractionsEnabled ||
                !OVRPlugin.GetEyeGazeInteractionState(OVRPlugin.Step.Render, -1, ref _eyeGazeInteraction) ||
                !_eyeGazeInteraction.IsValid)
            {
                return false;
            }

            var pose = _eyeGazeInteraction.Pose.ToOVRPose().ToWorldSpacePose(camera);
            origin = pose.position;
            direction = pose.orientation * Vector3.forward;
            return true;
        }

        private static bool TryGetEyeTrackingGazePose(Camera camera, out Vector3 origin, out Vector3 direction)
        {
            origin = default;
            direction = default;
            if (!OVRPlugin.eyeTrackingEnabled ||
                !OVRPlugin.GetEyeGazesState(OVRPlugin.Step.Render, -1, ref _eyeGazes))
            {
                return false;
            }

            var count = 0;
            foreach (var eyeGaze in _eyeGazes.EyeGazes)
            {
                if (!eyeGaze.IsValid || eyeGaze.Confidence < MinConfidence)
                {
                    continue;
                }

                var pose = eyeGaze.Pose.ToOVRPose().ToWorldSpacePose(camera);
                origin += pose.position;
                direction += pose.orientation * Vector3.forward;
                count++;
            }

            if (count == 0 || direction.sqrMagnitude < 1e-6f)
            {
                return false;
            }

            origin /= count;
            direction.Normalize();
            return true;
        }

        private static bool TryGetPinchingHand(Camera camera, out OVRPlugin.Hand hand, out Vector3 position)
        {
            hand = OVRPlugin.Hand.HandRight;
            if (IsHandPinching(camera, hand, out position))
            {
                return true;
            }

            hand = OVRPlugin.Hand.HandLeft;
            return IsHandPinching(camera, hand, out position);
        }

        private static bool IsHandPinching(Camera camera, OVRPlugin.Hand hand, out Vector3 position)
        {
            position = default;
            if (!OVRPlugin.GetHandState(OVRPlugin.Step.Render, hand, ref _handState) ||
                (_handState.Status & OVRPlugin.HandStatus.HandTracked) == 0 ||
                (_handState.Pinches & OVRPlugin.HandFingerPinch.Index) == 0)
            {
                return false;
            }

            var pose = new OVRPose { position = _handState.PointerPose.Position.FromFlippedZVector3f(), orientation = Quaternion.identity };
            position = camera != null ? pose.ToWorldSpacePose(camera).position : pose.position;
            return true;
        }
    }
}
