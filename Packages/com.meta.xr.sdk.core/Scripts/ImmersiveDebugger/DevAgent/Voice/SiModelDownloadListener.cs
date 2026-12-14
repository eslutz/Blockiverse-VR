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

#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Threading;
using UnityEngine;

namespace Meta.XR.ImmersiveDebugger.DevAgent
{
    /// <summary>
    /// C# implementation of the Android <c>android.speech.ModelDownloadListener</c> interface (API 34+),
    /// reporting the on-device speech model download triggered by <see cref="SiDictationController"/>.
    /// Callbacks arrive on the executor's thread and are marshalled onto the Unity main thread.
    /// </summary>
    internal class SiModelDownloadListener : AndroidJavaProxy
    {
        private readonly SynchronizationContext _unityContext;

        internal event Action OnSuccess;
        internal event Action<int> OnError;

        internal SiModelDownloadListener(SynchronizationContext unityContext)
            : base("android.speech.ModelDownloadListener")
        {
            _unityContext = unityContext;
        }

        public override AndroidJavaObject Invoke(string methodName, AndroidJavaObject[] javaArgs)
        {
            switch (methodName)
            {
                case "onSuccess":
                    Post(() => OnSuccess?.Invoke());
                    break;
                case "onError":
                    int error = javaArgs != null && javaArgs.Length > 0 && javaArgs[0] != null
                        ? javaArgs[0].Call<int>("intValue")
                        : -1;
                    Post(() => OnError?.Invoke(error));
                    break;
                // onProgress / onScheduled: the panel already shows the preparing state.
            }

            return null;
        }

        private void Post(Action action)
        {
            if (_unityContext == null)
            {
                Debug.LogWarning("[SiAsr] No Unity SynchronizationContext captured; dropping model download callback.");
                return;
            }
            _unityContext.Post(_ => action(), null);
        }
    }
}
#endif
