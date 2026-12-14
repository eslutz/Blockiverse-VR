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
    /// Turns hand-tracking thumb swipe microgestures into smooth vertical scroll deltas for the hovered panel.
    /// </summary>
    /// <remarks>
    /// The runtime only reports microgestures while <see cref="OVRPlugin.SendMicrogestureHint"/> is sent every frame,
    /// so the hint is sent only while this scroller is updated.
    /// </remarks>
    internal class MicrogestureScroller
    {
        internal const float StepPixels = 120f;
        internal const float EaseTimeSeconds = 0.08f;

        private static OVRPlugin.HandTrackingState _handTrackingState;

        private OVRPlugin.MicrogestureType _previousLeft = OVRPlugin.MicrogestureType.NoGesture;
        private OVRPlugin.MicrogestureType _previousRight = OVRPlugin.MicrogestureType.NoGesture;
        private float _pendingPixels;

        /// <summary>
        /// Samples both hands' microgestures and returns this frame's vertical scroll delta.
        /// </summary>
        internal float Update(float deltaTime)
        {
            OVRPlugin.SendMicrogestureHint();
            AddGesture(Sample(OVRPlugin.Hand.HandLeft, ref _previousLeft));
            AddGesture(Sample(OVRPlugin.Hand.HandRight, ref _previousRight));
            return Consume(deltaTime);
        }

        internal void Reset()
        {
            _pendingPixels = 0f;
            _previousLeft = OVRPlugin.MicrogestureType.NoGesture;
            _previousRight = OVRPlugin.MicrogestureType.NoGesture;
        }

        /// <remarks>
        /// Positive scroll deltas move toward the top of the content, matching the thumbstick and mouse wheel,
        /// so a forward swipe (revealing content further down) is negative.
        /// </remarks>
        internal void AddGesture(OVRPlugin.MicrogestureType gesture)
        {
            _pendingPixels += gesture switch
            {
                OVRPlugin.MicrogestureType.SwipeForward => -StepPixels,
                OVRPlugin.MicrogestureType.SwipeBackward => StepPixels,
                _ => 0f
            };
        }

        internal float Consume(float deltaTime)
        {
            var t = 1f - Mathf.Exp(-Mathf.Max(deltaTime, 0f) / EaseTimeSeconds);
            var amount = _pendingPixels * t;
            if (Mathf.Abs(_pendingPixels - amount) < 0.5f)
            {
                amount = _pendingPixels;
            }

            _pendingPixels -= amount;
            return amount;
        }

        private static OVRPlugin.MicrogestureType Sample(OVRPlugin.Hand hand, ref OVRPlugin.MicrogestureType previous)
        {
            var gesture = OVRPlugin.GetHandTrackingState(OVRPlugin.Step.Render, hand, ref _handTrackingState)
                ? _handTrackingState.Microgesture
                : OVRPlugin.MicrogestureType.NoGesture;
            var isNew = gesture != previous;
            previous = gesture;
            return isNew ? gesture : OVRPlugin.MicrogestureType.NoGesture;
        }
    }
}
