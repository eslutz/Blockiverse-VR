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
using UnityEngine.EventSystems;

namespace Meta.XR.ImmersiveDebugger.UserInterface
{
    /// <summary>
    /// Keeps the gaze hover on the current target until the gaze leaves it by a margin, so eye-tracking jitter
    /// near the edge of a row or button doesn't flicker between neighbors.
    /// </summary>
    internal class GazeHoverStickiness
    {
        internal const float MarginPixels = 12f;

        private RaycastResult _current;

        internal RaycastResult Apply(Ray ray, RaycastResult raycast)
        {
            var previous = _current.gameObject;
            var previousTarget = previous != null ? ExecuteEvents.GetEventHandler<IPointerEnterHandler>(previous) : null;
            var newTarget = raycast.gameObject != null ? ExecuteEvents.GetEventHandler<IPointerEnterHandler>(raycast.gameObject) : null;
            // Entering a child of the hovered element (e.g. a button inside a panel) must never be blocked.
            if (previousTarget != null && previousTarget != newTarget && previousTarget.activeInHierarchy &&
                (newTarget == null || !newTarget.transform.IsChildOf(previousTarget.transform)) &&
                previousTarget.TryGetComponent(out RectTransform rectTransform) &&
                TryGetExpandedHit(rectTransform, ray, MarginPixels, out var worldPosition, out var distance))
            {
                _current.worldPosition = worldPosition;
                _current.distance = distance;
                return _current;
            }

            _current = raycast;
            return raycast;
        }

        internal void Reset()
        {
            _current = default;
        }

        /// <summary>
        /// Intersects the ray with the rect's plane and tests the hit against the rect grown by a margin in its local units.
        /// </summary>
        internal static bool TryGetExpandedHit(RectTransform rectTransform, Ray ray, float margin, out Vector3 worldPosition, out float distance)
        {
            worldPosition = default;
            var plane = new Plane(rectTransform.forward, rectTransform.position);
            if (!plane.Raycast(ray, out distance) || distance <= 0f)
            {
                return false;
            }

            worldPosition = ray.GetPoint(distance);
            Vector2 local = rectTransform.InverseTransformPoint(worldPosition);
            var rect = rectTransform.rect;
            return local.x >= rect.xMin - margin && local.x <= rect.xMax + margin &&
                   local.y >= rect.yMin - margin && local.y <= rect.yMax + margin;
        }
    }
}
