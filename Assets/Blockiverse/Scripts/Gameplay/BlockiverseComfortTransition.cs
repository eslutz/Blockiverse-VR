using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Blockiverse.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseComfortTransition : MonoBehaviour
    {
        public const float DefaultFadeSeconds = 0.12f;
        public const float DefaultHoldSeconds = 0.04f;

        [SerializeField] CanvasGroup fadeGroup;
        [SerializeField] float fadeSeconds = DefaultFadeSeconds;
        [SerializeField] float holdSeconds = DefaultHoldSeconds;

        Coroutine transitionRoutine;
        GameObject ownedOverlay;

        public bool IsTransitioning => transitionRoutine != null;
        public CanvasGroup FadeGroup => fadeGroup;

        public void Configure(CanvasGroup targetFadeGroup, float targetFadeSeconds = DefaultFadeSeconds, float targetHoldSeconds = DefaultHoldSeconds)
        {
            CancelTransition();
            if (fadeGroup != targetFadeGroup)
                ReleaseOwnedOverlay();
            fadeGroup = targetFadeGroup;
            fadeSeconds = Mathf.Max(0.0f, targetFadeSeconds);
            holdSeconds = Mathf.Max(0.0f, targetHoldSeconds);
        }

        public static bool TryMoveRigWithComfort(Transform rig, Vector3 position, float yawDegrees)
        {
            if (rig == null || !Application.isPlaying)
                return false;

            var transition = rig.GetComponent<BlockiverseComfortTransition>();
            if (transition == null || !transition.isActiveAndEnabled)
                return false;

            transition.MoveRig(rig, position, yawDegrees);
            return true;
        }

        void OnDisable() => CancelTransition();

        void OnDestroy() => ReleaseOwnedOverlay();

        void CancelTransition()
        {
            if (transitionRoutine == null)
                return;
            StopCoroutine(transitionRoutine);
            transitionRoutine = null;
            HideOverlay(fadeGroup);
        }

        void HideOverlay(CanvasGroup group)
        {
            if (group == null)
                return;
            group.alpha = 0f;
            if (group.gameObject != gameObject)
                group.gameObject.SetActive(false);
        }

        void ReleaseOwnedOverlay()
        {
            if (ownedOverlay == null)
                return;
            if (Application.isPlaying)
                Destroy(ownedOverlay);
            else
                DestroyImmediate(ownedOverlay);
            ownedOverlay = null;
        }

        public void MoveRig(Transform rig, Vector3 position, float yawDegrees)
        {
            if (rig == null)
                return;

            if (!Application.isPlaying || !isActiveAndEnabled)
            {
                ApplyRigMove(rig, position, yawDegrees);
                return;
            }

            if (transitionRoutine != null)
                StopCoroutine(transitionRoutine);

            transitionRoutine = StartCoroutine(MoveRigRoutine(rig, position, yawDegrees));
        }

        IEnumerator MoveRigRoutine(Transform rig, Vector3 position, float yawDegrees)
        {
            CanvasGroup group = EnsureFadeGroup(rig);
            group.gameObject.SetActive(true);
            yield return FadeTo(group, 1.0f);
            if (rig != null)
                ApplyRigMove(rig, position, yawDegrees);

            if (group != null && holdSeconds > 0.0f)
                yield return new WaitForSecondsRealtime(holdSeconds);

            yield return FadeTo(group, 0.0f);
            HideOverlay(group);
            transitionRoutine = null;
        }

        IEnumerator FadeTo(CanvasGroup group, float targetAlpha)
        {
            if (group == null)
                yield break;
            float startAlpha = group.alpha;
            if (fadeSeconds <= 0.0f)
            {
                group.alpha = targetAlpha;
                yield break;
            }

            float elapsed = 0.0f;
            while (group != null && elapsed < fadeSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(elapsed / fadeSeconds));
                yield return null;
            }

            if (group != null)
                group.alpha = targetAlpha;
        }

        CanvasGroup EnsureFadeGroup(Transform rig)
        {
            if (fadeGroup != null && ownedOverlay == null)
                return fadeGroup;

            // A camera can be replaced while the rig persists. Rebind on each transition.
            var targetCamera = BlockiverseRigPlacement.ResolveHeadCamera(rig);
            if (ownedOverlay == null)
            {
                ownedOverlay = new GameObject("Comfort Fade Overlay", typeof(Canvas));
                ownedOverlay.transform.SetParent(transform, false);
            }

            Canvas canvas = ownedOverlay.GetComponent<Canvas>();
            if (targetCamera != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = targetCamera;
                float near = targetCamera.nearClipPlane;
                canvas.planeDistance = near + Mathf.Min(0.01f, (targetCamera.farClipPlane - near) * 0.5f);
            }
            else
            {
                canvas.worldCamera = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }

            if (fadeGroup != null)
                return fadeGroup;
            canvas.sortingOrder = short.MaxValue;

            CanvasGroup group = ownedOverlay.AddComponent<CanvasGroup>();
            group.alpha = 0.0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            GameObject imageObject = new("Fade");
            imageObject.transform.SetParent(ownedOverlay.transform, false);
            RectTransform imageRect = imageObject.AddComponent<RectTransform>();
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;
            Image image = imageObject.AddComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;

            ownedOverlay.SetActive(false);
            fadeGroup = group;
            return fadeGroup;
        }

        static void ApplyRigMove(Transform rig, Vector3 position, float yawDegrees)
        {
            rig.SetPositionAndRotation(position, Quaternion.Euler(0.0f, yawDegrees, 0.0f));
            BlockiverseRigPlacement.NotifyRelocation(rig);
        }
    }
}
