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
    /// Detects a finger pinch held on either tracked hand for a minimum duration, firing once per hold.
    /// Reads OVRPlugin hand state directly because the Immersive Debugger cannot rely on an OVRHand in the scene.
    /// </summary>
    internal class HandPinchHoldDetector
    {
        internal const float HoldDurationSeconds = 1f;
        internal const float PressStrength = 0.8f;
        internal const float ReleaseStrength = 0.5f;

        private static OVRPlugin.HandState _handState;

        private float _pinchStartTime = -1f;
        private bool _fired;
        private bool _leftHeld;
        private bool _rightHeld;

        internal bool Update(RuntimeSettings.HandToggleGesture gesture)
        {
            if (!TryGetFinger(gesture, out var finger, out var pinch))
            {
                _leftHeld = _rightHeld = false;
                return Update(false, Time.unscaledTime);
            }

            _leftHeld = IsHeld(OVRPlugin.Hand.HandLeft, finger, pinch, _leftHeld);
            _rightHeld = IsHeld(OVRPlugin.Hand.HandRight, finger, pinch, _rightHeld);
            return Update(_leftHeld || _rightHeld, Time.unscaledTime);
        }

        internal bool Update(bool isPinching, float time)
        {
            if (!isPinching)
            {
                _pinchStartTime = -1f;
                _fired = false;
                return false;
            }

            if (_pinchStartTime < 0f)
            {
                _pinchStartTime = time;
            }

            if (_fired || time - _pinchStartTime < HoldDurationSeconds)
            {
                return false;
            }

            _fired = true;
            return true;
        }

        /// <summary>
        /// Hysteresis on pinch strength: the runtime's pinch flag for middle, ring and pinky only sets near full
        /// strength and flickers off during a steady hold, which would keep restarting the hold timer.
        /// </summary>
        internal static bool IsHeld(bool wasHeld, bool pinchFlag, float strength, bool indexPinching)
        {
            if (indexPinching)
            {
                return false;
            }

            return wasHeld ? strength >= ReleaseStrength || pinchFlag : strength >= PressStrength || pinchFlag;
        }

        private static bool TryGetFinger(RuntimeSettings.HandToggleGesture gesture, out OVRPlugin.HandFinger finger,
            out OVRPlugin.HandFingerPinch pinch)
        {
            switch (gesture)
            {
                case RuntimeSettings.HandToggleGesture.MiddleFingerPinch:
                    finger = OVRPlugin.HandFinger.Middle;
                    pinch = OVRPlugin.HandFingerPinch.Middle;
                    return true;
                case RuntimeSettings.HandToggleGesture.RingFingerPinch:
                    finger = OVRPlugin.HandFinger.Ring;
                    pinch = OVRPlugin.HandFingerPinch.Ring;
                    return true;
                case RuntimeSettings.HandToggleGesture.PinkyFingerPinch:
                    finger = OVRPlugin.HandFinger.Pinky;
                    pinch = OVRPlugin.HandFingerPinch.Pinky;
                    return true;
                default:
                    finger = default;
                    pinch = default;
                    return false;
            }
        }

        private static bool IsHeld(OVRPlugin.Hand hand, OVRPlugin.HandFinger finger, OVRPlugin.HandFingerPinch pinch,
            bool wasHeld)
        {
            if (!OVRPlugin.GetHandState(OVRPlugin.Step.Render, hand, ref _handState)
                || (_handState.Status & OVRPlugin.HandStatus.HandTracked) == 0
                || (_handState.Status & OVRPlugin.HandStatus.SystemGestureInProgress) != 0)
            {
                return false;
            }

            return IsHeld(wasHeld, (_handState.Pinches & pinch) != 0, _handState.PinchStrength[(int)finger],
                (_handState.Pinches & OVRPlugin.HandFingerPinch.Index) != 0);
        }
    }
}
