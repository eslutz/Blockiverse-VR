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

using Meta.XR.AI.AgentBridge;
using Meta.XR.Editor.Id;
using Meta.XR.Editor.RemoteContent;
using Meta.XR.Editor.Settings;
using Meta.XR.Editor.Tags;
using UnityEditor;
using UnityEngine;
using static Meta.XR.Editor.UserInterface.Styles;
using static Meta.XR.Editor.UserInterface.Utils;
using AgentBridgeStyles = Meta.XR.AI.AgentBridge.Styles;
using AgentBridgeUtils = Meta.XR.AI.AgentBridge.Utils;
using AIToolsSetupModel = Meta.XR.Editor.AIToolsSetupModel;
using AIToolsSetupStrings = Meta.XR.Editor.AIToolsSetupStrings;

namespace Meta.XR.ImmersiveDebugger.DevAgent.Editor
{
    /// <summary>
    /// Settings UI for ImmersiveDebugger.DevAgent, rendered as "AI Assistant" section
    /// within Immersive Debugger's Project Settings panel.
    /// </summary>
    [InitializeOnLoad]
    internal static class Settings
    {
        private const string RampUpKey = "immersive_debugger_ai_assistant";

        static Settings()
        {
            ImmersiveDebugger.Editor.Utils.ToolDescriptor.OnProjectSettingsGUI += OnGUI;
            AIToolsSetupModel.AgentBridgeReverseChanged += SettingsService.RepaintAllSettingsWindow;

            // Auto-sync client settings from server on editor load to avoid
            // "Token Mismatch" and stale server address when the settings panel is first opened.
            Meta.XR.Editor.Callbacks.InitializeOnLoad.Register(SyncSettingsIfNeeded);
        }

        private static void DrawAdbReverseStatus(AIToolsSetupModel.DeviceAction adbReverse)
        {
            switch (adbReverse.State)
            {
                case AIToolsSetupModel.StepState.Processing:
                    EditorGUILayout.HelpBox(AIToolsSetupStrings.Device.Reversing + "...", MessageType.None);
                    break;
                case AIToolsSetupModel.StepState.Complete:
                    EditorGUILayout.HelpBox(adbReverse.Detail ?? AIToolsSetupStrings.Device.ReverseButton,
                        MessageType.Info);
                    break;
                case AIToolsSetupModel.StepState.Error:
                    EditorGUILayout.HelpBox(adbReverse.Error ?? AIToolsSetupStrings.Device.NoDeviceDetected,
                        MessageType.Warning);
                    break;
            }
        }

        private static void SyncSettingsIfNeeded()
        {
            // A clean import or disabled assistant must not persist desktop credentials.
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess() ||
                !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BLOCKIVERSE_ENVIRONMENT_REVIEW")) ||
                RuntimeSettings.Instance == null || !RuntimeSettings.Instance.Enabled)
                return;

            var dirty = false;

            // Auto-sync token
            if (string.IsNullOrEmpty(RuntimeSettings.Instance.AccessToken))
            {
                var serverToken = RemoteAgentSettings.EnsureToken();
                RuntimeSettings.Instance.SetAccessToken(serverToken);
                dirty = true;
            }

            // Auto-detect server address on first creation only (empty default).
            // After that, the user can click "Detect IP" to update manually.
            if (string.IsNullOrEmpty(RuntimeSettings.Instance.ServerAddress))
            {
                RuntimeSettings.Instance.ServerAddress = NetworkUtilities.GetLocalNetworkAddress();
                dirty = true;
            }

            if (dirty)
            {
                EditorUtility.SetDirty(RuntimeSettings.Instance);
                AssetDatabase.SaveAssetIfDirty(RuntimeSettings.Instance);
            }
        }

        #region Setting Definitions

        private static readonly Setting Enabled = new CustomBool
        {
            Uid = nameof(Enabled),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null && RuntimeSettings.Instance.Enabled,
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.Enabled = val; },
            Label = "Enable AI Assistant",
            Tooltip = "Enable the AI Assistant panel in Immersive Debugger. When disabled, the panel won't be registered at runtime.",
            SendTelemetry = true
        };

        private static readonly Setting ServerAddress = new CustomString
        {
            Uid = nameof(ServerAddress),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null ? RuntimeSettings.Instance.ServerAddress : NetworkUtilities.GetLocalNetworkAddress(),
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.ServerAddress = val; },
            Label = "Server Address",
            Tooltip = "Fallback IP address of the Unity Editor running AgentBridge. " +
                "Auto-detected from this machine's local network. " +
                "Runtime clients try ADB reverse first, then this address.",
            SendTelemetry = true
        };

        private static readonly Setting ServerPort = new CustomInt
        {
            Uid = nameof(ServerPort),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null ? RuntimeSettings.Instance.ServerPort : 48735,
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.ServerPort = val; },
            Label = "Server Port",
            Tooltip = "Port number for the AgentBridge Remote Server.",
            SendTelemetry = true
        };

        private static readonly Setting AccessToken = new CustomString
        {
            Uid = nameof(AccessToken),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null ? RuntimeSettings.Instance.AccessToken : "",
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.SetAccessToken(val); },
            Label = "Access Token",
            Tooltip = "The access token for authenticating with the Remote Agent Server.",
            SendTelemetry = false
        };

        private static readonly Setting PushToTalkButton = new CustomFlags<OVRInput.Button>
        {
            Uid = nameof(PushToTalkButton),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null ? RuntimeSettings.Instance.PushToTalkButton : OVRInput.Button.One,
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.PushToTalkButton = val; },
            Label = "Controller Button",
            Tooltip = "Controller button used for push-to-talk voice input when using controllers.",
            SendTelemetry = true
        };

        private static readonly Setting HandPushToTalkGesture = new CustomEnum<HandPinchGesture>
        {
            Uid = nameof(HandPushToTalkGesture),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null ? RuntimeSettings.Instance.HandPushToTalkGesture : HandPinchGesture.MiddleFingerPinch,
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.HandPushToTalkGesture = val; },
            Label = "Hand Gesture",
            Tooltip = "Hand pinch gesture used for push-to-talk when using hand tracking. " +
                "Middle Finger Pinch is recommended to avoid conflict with the index pinch used for UI interaction.",
            SendTelemetry = true
        };

        private static readonly Setting EnableDelayedRelease = new CustomBool
        {
            Uid = nameof(EnableDelayedRelease),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null ? RuntimeSettings.Instance.EnableDelayedRelease : true,
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.EnableDelayedRelease = val; },
            Label = "Enable Delayed Release",
            Tooltip = "Enable delayed release for better dictation timing.",
            SendTelemetry = true
        };

        private static readonly Setting ReleaseDelay = new CustomFloat
        {
            Uid = nameof(ReleaseDelay),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null ? RuntimeSettings.Instance.ReleaseDelay : 0.8f,
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.ReleaseDelay = val; },
            Label = "Release Delay",
            Tooltip = "Delay in seconds before releasing push-to-talk.",
            SendTelemetry = true
        };

        private static readonly Setting UseVoiceSdk = new CustomBool
        {
            Uid = nameof(UseVoiceSdk),
            Owner = ImmersiveDebugger.Editor.Utils.ToolDescriptor,
            Get = () => RuntimeSettings.Instance != null && RuntimeSettings.Instance.UseVoiceSdkForInput,
            Set = val => { if (RuntimeSettings.Instance != null) RuntimeSettings.Instance.UseVoiceSdkForInput = val; },
            Label = "Use Voice SDK for input",
            Tooltip = "Use the Meta Voice SDK (Wit.ai) instead of on-device System speech recognition. " +
                "Off by default. Requires the com.meta.xr.sdk.voice package.",
            SendTelemetry = true
        };

        #endregion

        #region UI Drawing

        private const string Description =
            "The <b>AI Assistant</b> allows you to interact with an AI agent directly from your VR headset using voice commands. " +
            "It connects to the <b>AgentBridge</b> service running in the Unity Editor and enables natural language debugging, " +
            "scene manipulation, and code assistance while immersed in your application.";

        private static void Draw(this Setting setting, Origins origin)
        {
            setting.DrawForGUI(origin, ImmersiveDebugger.Editor.Utils.ToolDescriptor, SetDirty);
        }

        private static void SetDirty()
        {
            if (RuntimeSettings.Instance != null)
            {
                EditorUtility.SetDirty(RuntimeSettings.Instance);
            }
        }

        public static void OnGUI(Origins origin, string searchContext)
        {
            if (!FeatureRampUpManager.GetRemoteKeysResult(RampUpKey, false))
                return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("AI Assistant", GUIStyles.BoldLabel);

            // Experimental notice
            EditorGUILayout.BeginHorizontal(GUIStyles.ExperimentalNoticeBox);
            var experimentalTag = new Tag("Experimental");
            experimentalTag.Draw();
            EditorGUILayout.LabelField(
                "<b>AI Assistant</b> is currently an experimental feature.",
                GUIStyles.ExperimentalNoticeTextStyle);
            EditorGUILayout.EndHorizontal();

            // Description notice
            DrawDescriptionNotice();

            Enabled.Draw(origin);

            // Auto-sync token if empty (before status check to avoid false "Token Mismatch")
            if (RuntimeSettings.Instance != null && RuntimeSettings.Instance.Enabled &&
                string.IsNullOrEmpty(RuntimeSettings.Instance.AccessToken))
            {
                RuntimeSettings.Instance.SetAccessToken(RemoteAgentSettings.EnsureToken());
                SetDirty();
            }

            EditorGUILayout.Space();

            // AgentBridge status
            DrawAgentBridgeStatus();

            EditorGUILayout.Space();

            if (Foldout("AgentBridge Remote Server", "AgentBridge Remote Server"))
            {
                using (new IndentScope(EditorGUI.indentLevel + 1))
                {
                    // Server address with "Detect IP" button
                    EditorGUILayout.BeginHorizontal();
                    ServerAddress.Draw(origin);
                    if (GUILayout.Button("Detect IP", GUILayout.Width(80)))
                    {
                        var detectedIp = NetworkUtilities.GetLocalNetworkAddress();
                        if (RuntimeSettings.Instance != null)
                        {
                            RuntimeSettings.Instance.ServerAddress = detectedIp;
                            SetDirty();
                        }
                    }
                    EditorGUILayout.EndHorizontal();

                    EditorGUILayout.HelpBox(
                        "Quest builds try ADB reverse on 127.0.0.1 first. When the Remote Agent Server starts, " +
                        "the SDK configures adb reverse automatically when an authorized device is connected over USB. " +
                        "If that is unavailable, the build falls back to this auto-detected local network address.\n\n" +
                        "If you are running in XR Simulator or Play Mode locally, 127.0.0.1 is used by the same first attempt.",
                        MessageType.Info);

                    var adbReverse = AIToolsSetupModel.AgentBridgeReverse;
                    using (new EditorGUI.DisabledScope(adbReverse.State == AIToolsSetupModel.StepState.Processing))
                    {
                        if (GUILayout.Button(new GUIContent(AIToolsSetupStrings.Device.ReverseButton,
                            "Run adb reverse for the Remote Agent Server port on connected authorized devices, so an " +
                            "on-device build reaches this editor at 127.0.0.1. This also runs automatically when the server starts.")))
                        {
                            _ = AIToolsSetupModel.RunAgentBridgeReverseAsync();
                        }
                    }

                    DrawAdbReverseStatus(adbReverse);

                    ServerPort.Draw(origin);

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Authentication", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(
                        "Authentication prevents unauthorized devices on the same network from sending AI requests to the server. " +
                        "The token is generated by AgentBridge and must match between client and server.",
                        EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.Space();

                    // Token field with "Use Project Token" button
                    EditorGUILayout.BeginHorizontal();
                    AccessToken.Draw(origin);
                    if (GUILayout.Button("Use Project Token", GUILayout.Width(130)))
                    {
                        RuntimeSettings.Instance.SetAccessToken(RemoteAgentSettings.AccessToken.Value);
                        SetDirty();
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }

            if (Foldout("Voice Input", "Voice Input"))
            {
                using (new IndentScope(EditorGUI.indentLevel + 1))
                {
                    EditorGUILayout.LabelField(
                        "Voice input uses on-device System speech recognition by default (Quest 3/3S). " +
                        "It is not supported over PC Link or in Play Mode: run the build on-device, or enable " +
                        "'Use Voice SDK for input' instead. You can also tap the keyboard button in the panel to type.",
                        EditorStyles.wordWrappedMiniLabel);

                    // Push-to-talk settings apply to whichever voice backend is active.
                    PushToTalkButton.Draw(origin);
                    HandPushToTalkGesture.Draw(origin);
                    EnableDelayedRelease.Draw(origin);
                    ReleaseDelay.Draw(origin);

                    EditorGUILayout.Space(4);
#if HAS_META_VOICE_SDK
                    // Opt in to the Voice SDK (Wit.ai) backend; its settings stay disabled until then.
                    UseVoiceSdk.Draw(origin);
                    using (new EditorGUI.DisabledScope(
                        RuntimeSettings.Instance == null || !RuntimeSettings.Instance.UseVoiceSdkForInput))
                    {
                        DrawWitConfigurationField();
                    }
#else
                    // Voice SDK isn't installed — show the option disabled so its role is clear.
                    using (new EditorGUI.DisabledScope(true))
                    {
                        EditorGUILayout.Toggle(
                            "Use Voice SDK for input",
                            RuntimeSettings.Instance != null && RuntimeSettings.Instance.UseVoiceSdkForInput);
                    }
                    EditorGUILayout.LabelField(
                        "Install the Meta XR Voice SDK (com.meta.xr.sdk.voice) to enable the Voice SDK " +
                        "backend on Quest 2 / Quest Pro. System speech is used by default on Quest 3/3S.",
                        EditorStyles.wordWrappedMiniLabel);
#endif
                }
            }
        }

        /// <summary>
        /// Draw the description notice box explaining what AI Assistant is.
        /// </summary>
        private static void DrawDescriptionNotice()
        {
            var descriptionBoxStyle = new GUIStyle(GUIStyles.DialogBox)
            {
                padding = new RectOffset(
                    Constants.Margin + Constants.Padding,
                    Constants.Margin,
                    Constants.Margin,
                    Constants.Margin)
            };

            EditorGUILayout.BeginHorizontal(descriptionBoxStyle);
            using (new ColorScope(ColorScope.Scope.Content, Colors.AI))
            {
                GUILayout.Label(AgentBridgeStyles.Contents.MainIcon, GUIStyles.DialogIconStyle);
            }
            EditorGUILayout.BeginVertical();
            EditorGUILayout.LabelField(Description, GUIStyles.DialogTextStyle);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>
        /// Draw the AgentBridge status section showing validation state and settings button.
        /// </summary>
        private static void DrawAgentBridgeStatus()
        {
            // Get the current AgentBridge service and its validation status
            var service = AgentBridgeManager.GetCurrentService();
            var validationService = service as IServiceValidation;
            var isRemoteServerRunning = RemoteAgentServer.IsRunning;
            var selectedServiceId = AI.AgentBridge.Settings.SelectedServiceId.Value;

            // Check token validity - must match server's token
            var serverToken = RemoteAgentSettings.AccessToken.Value;
            var clientToken = RuntimeSettings.Instance?.AccessToken ?? "";
            var tokenValid = !string.IsNullOrEmpty(clientToken) && clientToken == serverToken;

            var statusBoxStyle = new GUIStyle(GUIStyles.DialogBox)
            {
                padding = new RectOffset(
                    Constants.Margin + Constants.Padding,
                    Constants.Margin,
                    Constants.Margin,
                    Constants.Margin)
            };

            EditorGUILayout.BeginHorizontal(statusBoxStyle);

            // Determine overall status based on both AI service and Remote Server
            GUIContent statusIcon;
            Color statusColor;
            string statusTitle;
            string statusMessage;

            // Build service info string
            var serviceName = service?.ServiceName ?? selectedServiceId ?? "None";

            // Token validation takes priority
            if (!AI.AgentBridge.Settings.Enabled)
            {
                statusIcon = Contents.ErrorIcon;
                statusColor = Colors.WarningColor;
                statusTitle = "AI Agent Bridge Disabled";
                statusMessage = $"AI Agent Bridge is not enabled, this is required for any AI capabilities within Meta XR SDK Tools.";
            }
            else if (!tokenValid)
            {
                statusIcon = Contents.ErrorIcon;
                statusColor = Colors.WarningColor;
                statusTitle = "Token Mismatch";
                statusMessage = "Access token doesn't match the server. Click 'Use Project Token' to sync.";
            }
            else if (RuntimeSettings.Instance != null && !RuntimeSettings.Instance.HasValidConnectionSettings)
            {
                statusIcon = Contents.ErrorIcon;
                statusColor = Colors.WarningColor;
                statusTitle = "Invalid Connection Settings";
                var port = RuntimeSettings.Instance.ServerPort;
                statusMessage = $"Server Port is {port}. Set a valid port number (e.g. 48735) for AgentBridge connectivity.";
            }
            else if (validationService != null)
            {
                var result = validationService.CurrentValidationResult;

                if (result.Status == ValidationStatus.Valid && isRemoteServerRunning)
                {
                    statusIcon = Contents.CheckIcon;
                    statusColor = Colors.AI;
                    statusTitle = "AI Assistant Ready";
                    statusMessage = $"Service: {serviceName} • Remote Server: Running (port {RemoteAgentSettings.Port.Value})";
                }
                else if (result.Status == ValidationStatus.Valid && !isRemoteServerRunning)
                {
                    statusIcon = Contents.InfoIcon;
                    statusColor = Colors.LightGray;
                    statusTitle = "Remote Server Not Running";
                    statusMessage = $"Service: {serviceName} is ready, but the Remote Server must be started for Quest connectivity.";
                }
                else if (result.Status == ValidationStatus.Validating)
                {
                    statusIcon = Contents.InfoIcon;
                    statusColor = Colors.LightGray;
                    statusTitle = "Validating AgentBridge...";
                    statusMessage = $"Service: {serviceName} • Checking configuration...";
                }
                else
                {
                    (statusIcon, statusColor) = GetValidationStatusVisuals(result.Status);
                    statusTitle = GetValidationStatusTitle(result.Status);
                    statusMessage = $"Service: {serviceName} • {result.Message}";
                }
            }
            else if (service != null)
            {
                if (isRemoteServerRunning)
                {
                    statusIcon = Contents.CheckIcon;
                    statusColor = Colors.AI;
                    statusTitle = "AI Assistant Ready";
                    statusMessage = $"Service: {serviceName} • Remote Server: Running (port {RemoteAgentSettings.Port.Value})";
                }
                else
                {
                    statusIcon = Contents.InfoIcon;
                    statusColor = Colors.LightGray;
                    statusTitle = "Remote Server Not Running";
                    statusMessage = $"Service: {serviceName} is ready, but the Remote Server must be started for Quest connectivity.";
                }
            }
            else
            {
                // No service initialized
                statusIcon = Contents.InfoIcon;
                statusColor = Colors.LightGray;
                statusTitle = "AgentBridge Not Initialized";
                statusMessage = $"Selected Service: {serviceName} • Open AgentBridge preferences to configure and start the Remote Server.";
            }

            using (new ColorScope(ColorScope.Scope.Content, statusColor))
            {
                GUILayout.Label(statusIcon, GUIStyles.DialogIconStyle);
            }

            // Title and message
            EditorGUILayout.BeginVertical();
            var titleStyle = new GUIStyle(GUIStyles.BoldLabel)
            {
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0)
            };
            var subtextStyle = new GUIStyle(GUIStyles.DialogTextStyle)
            {
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(Constants.Padding, 0, 0, 0)
            };
            EditorGUILayout.LabelField(statusTitle, titleStyle);
            if (!string.IsNullOrEmpty(statusMessage))
            {
                EditorGUILayout.LabelField(statusMessage, subtextStyle);
            }
            EditorGUILayout.EndVertical();

            GUILayout.FlexibleSpace();

            // Open AgentBridge Settings button
            if (GUILayout.Button("Open AI Tools Setup"))
            {
                AgentBridgeUtils.ToolDescriptor.OnClickDelegate(Origins.ProjectSettings);
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.HelpBox(
                "The in-headset AI Assistant's debugging tools are provided by Meta XR Operator. " +
                "Open AI Tools Setup to install and activate it, and to configure ADB reverse for your headset.",
                MessageType.Info);
        }

        /// <summary>
        /// Draw the Wit.ai configuration field with explanation of demo vs custom config.
        /// </summary>
#if HAS_META_VOICE_SDK
        private static void DrawWitConfigurationField()
        {
            var settings = RuntimeSettings.Instance;
            if (settings == null) return;

            // Client Access Token — the simplest way to use your own Wit app for dictation.
            EditorGUI.BeginChangeCheck();
            var newToken = DrawTextFieldWithPlaceholder(
                new GUIContent("Wit Client Access Token",
                    "Paste your Wit.ai app's Client Access Token to use your own app for dictation, with a higher " +
                    "request quota than the shared demo token. Leave empty to use the built-in demo token."),
                settings.WitClientAccessToken ?? "",
                "Leave empty to use the built-in demo token");
            if (EditorGUI.EndChangeCheck())
            {
                settings.WitClientAccessToken = newToken;
                SetDirty();
            }

            // Hint with a clickable wit.ai link. Drawn in a single indented rect (rather than a GUILayout
            // row) so it lines up under the field labels above. The link copies the prefix's font size,
            // alignment and vertical padding so the two share one baseline — linkLabel's own metrics
            // otherwise rendered "wit.ai" lower than the prefix text — while its horizontal padding is
            // zeroed so it stays flush against the prefix.
            var hintStyle = EditorStyles.miniLabel;
            var hintLinkStyle = new GUIStyle(EditorStyles.linkLabel)
            {
                fontSize = hintStyle.fontSize,
                alignment = hintStyle.alignment,
                padding = new RectOffset(0, 0, hintStyle.padding.top, hintStyle.padding.bottom),
                margin = new RectOffset(0, 0, 0, 0)
            };
            var hintPrefix = new GUIContent("Get a free Client Access Token at ");
            var hintLink = new GUIContent("wit.ai");
            var prefixSize = hintStyle.CalcSize(hintPrefix);
            var linkSize = hintLinkStyle.CalcSize(hintLink);
            var lineHeight = Mathf.Max(prefixSize.y, linkSize.y);
            var hintRect = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect(false, lineHeight));
            var prefixRect = new Rect(hintRect.x, hintRect.y, prefixSize.x, lineHeight);
            var linkRect = new Rect(prefixRect.xMax, hintRect.y, linkSize.x, lineHeight);
            GUI.Label(prefixRect, hintPrefix, hintStyle);
            EditorGUIUtility.AddCursorRect(linkRect, MouseCursor.Link);
            if (GUI.Button(linkRect, hintLink, hintLinkStyle))
            {
                Application.OpenURL("https://wit.ai");
            }

            EditorGUILayout.Space();

            // Advanced: a full WitConfiguration asset (custom intents/entities). Takes precedence over the
            // token above; not required for dictation.
            EditorGUI.BeginChangeCheck();
            var current = settings.WitConfiguration as Meta.WitAi.Data.Configuration.WitConfiguration;
            var newConfig = EditorGUILayout.ObjectField(
                new GUIContent("Wit Configuration (advanced)",
                    "Optional: assign a full WitConfiguration asset for custom Wit.ai app settings " +
                    "(intents/entities). Takes precedence over the token above. Not needed for dictation."),
                current,
                typeof(Meta.WitAi.Data.Configuration.WitConfiguration),
                false) as Meta.WitAi.Data.Configuration.WitConfiguration;
            if (EditorGUI.EndChangeCheck())
            {
                settings.WitConfiguration = newConfig;
                SetDirty();
            }

            // Demo-app explanation, appended at the bottom while relying on the built-in demo token.
            if (current == null && string.IsNullOrWhiteSpace(settings.WitClientAccessToken))
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(
                    "Using built-in demo Wit.ai app (speech-to-text only).\n" +
                    "• Limited request quota shared across all demo users\n" +
                    "• No custom intents, entities, or trained models\n\n" +
                    "For more heavy and customized usage, create a free Wit.ai app at https://wit.ai, " +
                    "then paste its Client Access Token above (your app > Management > Settings > Client Access Token), " +
                    "or assign a WitConfiguration asset (Assets > Create > Wit > Configuration) for higher rate limits " +
                    "and custom voice commands.",
                    MessageType.Info);
            }

            EditorGUILayout.Space();
        }

        /// <summary>
        /// Draws a text field that shows grayed italic placeholder text while the value is empty.
        /// </summary>
        private static string DrawTextFieldWithPlaceholder(GUIContent label, string value, string placeholder)
        {
            var rect = EditorGUILayout.GetControlRect();
            var result = EditorGUI.TextField(rect, label, value);

            if (string.IsNullOrEmpty(value) && Event.current.type == EventType.Repaint)
            {
                var placeholderStyle = new GUIStyle(EditorStyles.label)
                {
                    fontStyle = FontStyle.Italic,
                    normal = { textColor = Color.gray }
                };
                var fieldRect = new Rect(
                    rect.x + EditorGUIUtility.labelWidth + 2f,
                    rect.y,
                    rect.width - EditorGUIUtility.labelWidth - 2f,
                    rect.height);
                // GUI.Label (not EditorGUI.LabelField) so the placeholder isn't shifted right by the
                // active EditorGUI.indentLevel — that extra indent was the visible gap inside the field.
                GUI.Label(fieldRect, placeholder, placeholderStyle);
            }

            return result;
        }
#endif

        /// <summary>
        /// Get the visual representation for a validation status.
        /// </summary>
        private static (GUIContent icon, Color color) GetValidationStatusVisuals(ValidationStatus status)
        {
            return status switch
            {
                ValidationStatus.Valid => (Contents.CheckIcon, Colors.AI),
                ValidationStatus.Invalid => (Contents.ErrorIcon, Colors.ErrorColor),
                ValidationStatus.Error => (Contents.ErrorIcon, Colors.ErrorColor),
                ValidationStatus.Validating => (Contents.InfoIcon, Colors.LightGray),
                _ => (Contents.InfoIcon, Colors.LightGray)
            };
        }

        /// <summary>
        /// Get the title text for a validation status.
        /// </summary>
        private static string GetValidationStatusTitle(ValidationStatus status)
        {
            return status switch
            {
                ValidationStatus.Valid => "AgentBridge Ready",
                ValidationStatus.Invalid => "AgentBridge Configuration Invalid",
                ValidationStatus.Error => "AgentBridge Validation Error",
                ValidationStatus.Validating => "Validating AgentBridge...",
                _ => "AgentBridge Validation Required"
            };
        }

        #endregion
    }
}
