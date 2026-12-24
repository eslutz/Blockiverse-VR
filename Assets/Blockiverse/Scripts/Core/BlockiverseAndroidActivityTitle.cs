using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Blockiverse.Core
{
    public static class BlockiverseAndroidActivityTitle
    {
        public const string Title = BlockiverseProject.DisplayName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyOnStartup()
        {
            TryApply();
        }

        public static bool TryApply()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                // Read Unity state on the player thread. The Android window belongs
                // to the UI thread and a resumed activity may replace the old one.
                string product = Application.productName;
                string title = string.IsNullOrWhiteSpace(product) ? Title : product;
                AndroidApplication.InvokeOnUIThread(() =>
                {
                    try
                    {
                        var activity = AndroidApplication.currentActivity;
                        if (activity == null) return;
                        activity.Call("setTitle", title);
                        using var task = new AndroidJavaObject("android.app.ActivityManager$TaskDescription", title);
                        activity.Call("setTaskDescription", task);
                    }
                    catch (AndroidJavaException ex)
                    {
                        Debug.LogWarning($"[BlockiverseAndroidActivityTitle] Android rejected the task title: {ex.Message}");
                    }
                });
                return true;
            }
            catch (AndroidJavaException ex)
            {
                Debug.LogWarning($"[BlockiverseAndroidActivityTitle] Failed to set Android activity title: {ex.Message}");
                return false;
            }
#else
            return false;
#endif
        }
    }
}
