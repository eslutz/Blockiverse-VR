using UnityEngine;

namespace Blockiverse.Core
{
    // Centralized fallback lookup for generated-scene references. Prefer explicit Configure(...)
    // wiring; use this only at runtime boundaries where generated objects may initialize in either
    // order and a serialized reference has not been supplied yet.
    public static class BlockiverseSceneLookup
    {
        public static T Find<T>() where T : Object =>
            Object.FindAnyObjectByType<T>();

        public static T Find<T>(FindObjectsInactive inactive) where T : Object =>
            Object.FindAnyObjectByType<T>(inactive);

        public static T[] FindAll<T>() where T : Object =>
            Object.FindObjectsByType<T>();

        public static T[] FindAll<T>(FindObjectsInactive inactive) where T : Object =>
            Object.FindObjectsByType<T>(inactive);

        // Serialized references can intentionally cross scene boundaries (e.g. a network
        // session that moves to DontDestroyOnLoad). Unwired fixtures get a narrower fallback.
        public static T FindInScene<T>(Component owner, FindObjectsInactive inactive = FindObjectsInactive.Exclude)
            where T : Component
        {
            T local = owner.GetComponentInParent<T>(inactive == FindObjectsInactive.Include);
            if (local != null)
                return local;

            var scene = owner.gameObject.scene;
            T match = null;
            foreach (var candidate in FindAll<T>(inactive))
            {
                if (candidate.gameObject.scene != scene)
                    continue;
                if (match != null)
                    return null; // ambiguous, require explicit wiring
                match = candidate;
            }
            return match;
        }

        public static GameObject FindGameObject(string name) => GameObject.Find(name);
    }

    // Track a serialized field separately from its Unity null check. A destroyed owner is
    // not an invitation to take over a different world's session. Explicit wiring always wins.
    public struct SceneBinding<T> where T : Component
    {
        float retryAt;
        public bool HasBound { get; private set; }

        public void Assign(ref T field, T value)
        {
            field = value;
            HasBound = true;
        }

        public void Resolve(Component owner, ref T field, FindObjectsInactive inactive = FindObjectsInactive.Exclude)
        {
            if (HasBound)
                return;
            if (field != null)
            {
                HasBound = true;
                return;
            }
            if (!Application.isPlaying)
            {
                // Registration and preview can run before Start. Components on
                // the same object are unambiguous even outside a running scene.
                if (owner != null && owner.TryGetComponent(out T local))
                    Assign(ref field, local);
                return;
            }
            if (Time.unscaledTime < retryAt)
                return;
            retryAt = Time.unscaledTime + 1f;
            T match = BlockiverseSceneLookup.FindInScene<T>(owner, inactive);
            if (match != null)
                Assign(ref field, match);
        }
    }
}
