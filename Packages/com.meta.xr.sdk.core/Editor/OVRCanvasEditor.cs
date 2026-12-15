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

using System.Linq;
using Meta.XR.Telemetry;
using UnityEditor;
using UnityEngine;
using Meta.XR.Editor.UserInterface;
using static OVROverlayEditorHelper;

#if UNITY_TEXTMESHPRO
/// <summary>
/// Custom inspector for TextMeshPro components that adds an OVROverlayCanvas upgrade prompt.
/// Displays a dialog offering to convert world-space TMP text to use OVROverlayCanvas for improved visual clarity on Quest.
/// </summary>
[CustomEditor(typeof(TMPro.TextMeshPro))]
[CanEditMultipleObjects]
public class OVRTextEditor : TMPro.EditorUtilities.TMP_EditorPanel
{
    /// <summary>
    /// Draws the TMP inspector with an OVROverlayCanvas upgrade dialog prepended for world-space text.
    /// </summary>
    public override void OnInspectorGUI()
    {
        var upgradeableCanvases = targets.OfType<TMPro.TextMeshPro>().ToArray();
        OVRCanvasEditor.UpgradeDialog("text", upgradeableCanvases, c =>
        {
            OVRCanvasEditor.SetTextDefaults(c);
            Undo.AddComponent<OVROverlayCanvas_TMPChanged>(c.gameObject).TargetCanvas = c;
        }, null, nameof(TMPro.TextMeshPro));
        base.OnInspectorGUI();
    }
}
#endif

/// <summary>
/// Custom inspector for Canvas components that adds an OVROverlayCanvas upgrade prompt for world-space canvases.
/// Offers preset options for animated UI or static text when upgrading to OVROverlayCanvas for improved VR rendering clarity.
/// </summary>
/// <remarks>
/// Registering for Canvas displaces Unity's own Canvas inspector, so this one draws Unity's as a nested editor.
/// Falling back to the generic inspector instead would drop Canvas-specific UI.
/// </remarks>
[CustomEditor(typeof(Canvas))]
[CanEditMultipleObjects]
public class OVRCanvasEditor : Editor
{
    private const string BuiltInCanvasEditorTypeName = "UnityEditor.CanvasEditor";

    private int _presetSelection = 0;
    private GUIStyle _presetAreaStyle;
    private Editor _builtInCanvasEditor;

    private static System.Type _builtInCanvasEditorType;
    private static bool _builtInCanvasEditorTypeResolved;

    /// <summary>
    /// Unity's own Canvas inspector type, or null if this Unity version does not expose it.
    /// </summary>
    /// <remarks>
    /// The type is internal to Unity, so it is resolved by name instead of derived from. UnityEditor.CoreModule
    /// declares it and the UnityEditor facade forwards it; both are tried so a module reshuffle does not break us.
    /// </remarks>
    internal static System.Type BuiltInCanvasEditorType
    {
        get
        {
            if (!_builtInCanvasEditorTypeResolved)
            {
                _builtInCanvasEditorTypeResolved = true;
                _builtInCanvasEditorType = typeof(Editor).Assembly.GetType(BuiltInCanvasEditorTypeName)
                                           ?? System.Type.GetType(BuiltInCanvasEditorTypeName + ", UnityEditor");
            }

            return _builtInCanvasEditorType;
        }
    }

    /// <summary>
    /// The nested instance of Unity's Canvas inspector, or null if it could not be created.
    /// </summary>
    internal Editor BuiltInCanvasEditorInstance => _builtInCanvasEditor;

    void OnEnable()
    {
        _presetAreaStyle = new GUIStyle()
        {
            normal =
            {
                background = Styles.Colors.DarkGray.ToTexture(),
            }
        };

        // Passing the type explicitly bypasses CustomEditor resolution, so this cannot recurse into OVRCanvasEditor.
        if (BuiltInCanvasEditorType != null)
        {
            _builtInCanvasEditor = CreateEditor(targets, BuiltInCanvasEditorType);
        }
    }

    void OnDisable()
    {
        // A nested editor is not owned by the inspector window, so it has to be torn down by hand.
        if (_builtInCanvasEditor != null)
        {
            DestroyImmediate(_builtInCanvasEditor);
            _builtInCanvasEditor = null;
        }
    }

    /// <summary>
    /// Draws the Canvas inspector with an OVROverlayCanvas upgrade dialog prepended for world-space canvases.
    /// </summary>
    public override void OnInspectorGUI()
    {
        var upgradeableCanvases = targets.OfType<Canvas>().
            Where(c => GetRenderMode(c) == RenderMode.WorldSpace).
            ToArray();
        UpgradeDialog("canvas", upgradeableCanvases, c =>
        {
            if (_presetSelection == 1)
            {
                SetTextDefaults(c);
            }
        }, () =>
        {
            using var verticalScope = new EditorGUILayout.VerticalScope(_presetAreaStyle, GUILayout.Width(120));
            GUILayout.Label("Preset", Styles.GUIStyles.BoldLabel);
            _presetSelection = GUILayout.SelectionGrid(_presetSelection, new[] { " Animated UI", " Static Text" }, 1, EditorStyles.radioButton);
        },
        $"{nameof(Canvas)}/{(_presetSelection == 0 ? "UI" : "Text")}");
        DrawCanvasInspector();
    }

    // The generic inspector can only render the named members of AdditionalCanvasShaderChannels, so it silently
    // drops channels Unity's own inspector exposes by index, such as the one Application SpaceWarp needs.
    private void DrawCanvasInspector()
    {
        if (_builtInCanvasEditor != null)
        {
            _builtInCanvasEditor.OnInspectorGUI();
        }
        else
        {
            base.OnInspectorGUI();
        }
    }

    private static RenderMode GetRenderMode(Canvas canvas)
    {
        // canvas.renderMode returns ScreenSpaceOverlay when editing as a prefab,
        // even when it's actually set to WorldSpace.
        var serializedObject = new SerializedObject(canvas);
        serializedObject.Update();
        return (RenderMode)serializedObject.FindProperty("m_RenderMode").intValue;
    }

    internal static void UpgradeDialog(string noun, Component[] components, System.Action<OVROverlayCanvas> onUpgrade, System.Action onPresetArea, string telemetryParam)
    {
        if (components.Length == 0)
            return;

        if (!components.All(c => c.GetComponent<OVROverlayCanvas>() != null))
        {
            using (var verticalScope = new EditorGUILayout.VerticalScope(Styles.GUIStyles.DialogBox))
            {
                using (var horizontalScope = new EditorGUILayout.HorizontalScope())
                {
                    using (var disabledScope = new EditorGUI.DisabledGroupScope(!HiddenCanvasLayerSelected))
                    {
                        if (GUILayout.Button(
                            new GUIContent($" Upgrade {(components.Length == 1 ? "" : "all ")}to OVROverlayCanvas", Styles.Contents.MetaWhiteIcon.Image, ""),
                            GUILayout.MaxHeight(40),
                            GUILayout.ExpandWidth(true),
                            GUILayout.ExpandHeight(true)))
                        {
                            foreach (var canvas in components)
                            {
                                if (canvas.GetComponent<OVROverlayCanvas>() != null)
                                    continue;
                                var overlay = Undo.AddComponent<OVROverlayCanvas>(canvas.gameObject);
                                overlay.SetCanvasLayer(HiddenCanvasLayer, false);
                                onUpgrade?.Invoke(overlay);
                                EditorUtility.SetDirty(overlay);
                                Debug.Log($"Added {nameof(OVROverlayCanvas)} to {canvas.gameObject}", overlay);
                                var evt = new UnifiedEventData("canvas_upgrade_clicked");
                                evt.SetMetadata("component_type", telemetryParam);
                                evt.Send();
                            }
                        }

                        onPresetArea?.Invoke();
                    }

                    if (GUILayout.Button(Styles.Contents.InfoIcon, Styles.GUIStyles.MiniButton))
                    {
                        Application.OpenURL("https://developers.meta.com/vr/documentation/unity/unity-ovroverlay/");
                    }
                }

                GUILayout.Label("Using OVROverlayCanvas will improve the visual clarity of this UI.", Styles.GUIStyles.DialogTextStyle);
                GUILayout.Label("It will also improve the readability of any text.", Styles.GUIStyles.DialogTextStyle);
                GUILayout.FlexibleSpace();

                CanvasLayerSelectionUI(HiddenCanvasLayer, _ => { }, _ => { });
            }
        }
        else
        {
            DisplayMessage(DisplayMessageType.Check, $"This {noun} is rendered using OVROverlayCanvas.");
        }
    }

    internal static void SetTextDefaults(OVROverlayCanvas c)
    {
        c.compositionMode = OVROverlayCanvas.CompositionMode.DepthTested;
        c.opacity = OVROverlayCanvas.DrawMode.OpaqueWithClip;
        c.manualRedraw = true;
        c._dynamicResolution = false;
        c._mipmapMode = OVROverlayCanvas.MipMapMode.Autogenerated;
    }
}
