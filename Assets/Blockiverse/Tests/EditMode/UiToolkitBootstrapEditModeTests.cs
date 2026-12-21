using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Editor;
using Blockiverse.UI;
using Blockiverse.UI.Toolkit;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Blockiverse.Tests.EditMode
{
    // What the UI Toolkit bootstrapper generates (ADR 0010 §6).
    //
    // The panel settings and the scene infrastructure build into a throwaway GameObject. The
    // screen panels are read from the committed Boot scene instead: EnsureUiToolkitMenus writes
    // assets and the localization table as it generates, so it cannot be pointed at a throwaway
    // root, and the scene is what ships.
    public sealed class UiToolkitBootstrapEditModeTests
    {
        readonly List<Object> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        GameObject CreateRoot(string name)
        {
            var root = new GameObject(name);
            objectsToDestroy.Add(root);
            return root;
        }

        PanelSettings CreateConfiguredPanelSettings()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            objectsToDestroy.Add(settings);
            BlockiverseProjectBootstrapper.ConfigureMenuWorldSpacePanelSettings(settings);
            return settings;
        }

        // ---- Panel settings -------------------------------------------------

        [Test]
        public void PanelSettingsRenderInWorldSpace()
        {
            Assert.That(CreateConfiguredPanelSettings().renderMode, Is.EqualTo(PanelRenderMode.WorldSpace));
        }

        // colliderUpdateMode and colliderIsTrigger have assembly-internal setters and the enum
        // itself is private, so they are written through SerializedObject and can only be read back
        // the same way. Asserted by serialized name because that is the only reachable surface.
        [Test]
        public void PanelSettingsKeepsTheColliderTheBootstrapperSized()
        {
            var serialized = new SerializedObject(CreateConfiguredPanelSettings());

            // ColliderUpdateMode.Keep == 1 ("Keep existing colliders (if any)").
            Assert.That(serialized.FindProperty("m_ColliderUpdateMode"), Is.Not.Null);
            Assert.That(serialized.FindProperty("m_ColliderUpdateMode").intValue, Is.EqualTo(1));
        }

        [Test]
        public void PanelSettingsColliderIsATrigger()
        {
            var serialized = new SerializedObject(CreateConfiguredPanelSettings());

            Assert.That(serialized.FindProperty("m_ColliderIsTrigger"), Is.Not.Null);
            Assert.That(serialized.FindProperty("m_ColliderIsTrigger").boolValue, Is.True);
        }

        // m_PixelsPerUnit is declared float32 on PanelSettings. Reading it through intValue (as an
        // earlier version of this test did) cannot work, and writing it through intValue does not
        // land — which would leave the panel the right physical size only by coincidence, because
        // the constant happens to equal the constructor default.
        [Test]
        public void PanelSettingsPixelsPerUnitMatchesTheSizingModel()
        {
            var serialized = new SerializedObject(CreateConfiguredPanelSettings());
            SerializedProperty property = serialized.FindProperty("m_PixelsPerUnit");

            Assert.That(property, Is.Not.Null);
            Assert.That(
                property.propertyType,
                Is.EqualTo(SerializedPropertyType.Float),
                "m_PixelsPerUnit changed type; the bootstrapper writes it with floatValue.");
            Assert.That(
                property.floatValue,
                Is.EqualTo(BlockiverseProjectBootstrapper.UiToolkitPixelsPerUnit).Within(0.001f));
        }

        [Test]
        public void PanelSettingsCapsTheDynamicAtlasForQuest()
        {
            Assert.That(
                CreateConfiguredPanelSettings().dynamicAtlasSettings.maxAtlasSize,
                Is.EqualTo(BlockiverseProjectBootstrapper.UiToolkitMaxAtlasSize));
        }

        // ---- Infrastructure -------------------------------------------------

        [Test]
        public void InfrastructureAddsTheToolkitManagerAndPanelInputConfiguration()
        {
            GameObject root = CreateRoot("UI Toolkit");
            BlockiverseProjectBootstrapper.EnsureUiToolkitInfrastructure(root);

            Assert.That(root.GetComponentInChildren<XRUIToolkitManager>(true), Is.Not.Null);
            Assert.That(root.GetComponentInChildren<PanelInputConfiguration>(true), Is.Not.Null);
        }

        // XRI: the EventSystem interferes with UI Toolkit input unless redirection is off. This is
        // the single setting most likely to be "fixed" by someone who does not know why it is set.
        [Test]
        public void PanelInputRedirectionIsNever()
        {
            GameObject root = CreateRoot("UI Toolkit");
            BlockiverseProjectBootstrapper.EnsureUiToolkitInfrastructure(root);

            PanelInputConfiguration configuration =
                root.GetComponentInChildren<PanelInputConfiguration>(true);

            Assert.That(
                configuration.panelInputRedirection,
                Is.EqualTo(PanelInputConfiguration.PanelInputRedirection.Never));
            Assert.That(configuration.processWorldSpaceInput, Is.True);
        }

        [Test]
        public void PanelPickingUsesTheInteractionRayMaskAndIgnoresThePlayer()
        {
            GameObject root = CreateRoot("UI Toolkit");
            BlockiverseProjectBootstrapper.EnsureUiToolkitInfrastructure(root);
            var configuration = root.GetComponentInChildren<PanelInputConfiguration>(true);
            Assert.That(configuration.interactionLayers.value,
                Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));
            Assert.That(configuration.interactionLayers.value & 1, Is.Zero, "Player rig on Default");
        }

        // Idempotency is the whole contract of the bootstrapper: it is re-run constantly, and a
        // generator that appends produces a scene with two managers, where disabling either turns
        // UI Toolkit support off globally.
        [Test]
        public void RunningInfrastructureTwiceDoesNotDuplicateComponents()
        {
            GameObject root = CreateRoot("UI Toolkit");
            BlockiverseProjectBootstrapper.EnsureUiToolkitInfrastructure(root);
            BlockiverseProjectBootstrapper.EnsureUiToolkitInfrastructure(root);

            Assert.That(root.GetComponentsInChildren<XRUIToolkitManager>(true).Length, Is.EqualTo(1));
            Assert.That(root.GetComponentsInChildren<PanelInputConfiguration>(true).Length, Is.EqualTo(1));
        }

        // ---- Generated screen panels ----------------------------------------

        static void WithBootScene(System.Action<Scene> assertions)
        {
            Scene scene = EditorSceneManager.OpenScene(
                BlockiverseProject.BootScenePath, OpenSceneMode.Single);

            try
            {
                assertions(scene);
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        static List<UiToolkitScreenController> GeneratedScreenPanels(Scene scene)
        {
            List<UiToolkitScreenController> panels = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<UiToolkitScreenController>(true))
                .ToList();

            Assert.That(panels, Is.Not.Empty,
                "No screen panels found in the Boot scene — positive control failed, so every " +
                "assertion over them would pass vacuously.");
            return panels;
        }

        static UiToolkitScreenAttribute DeclarationOf(UiToolkitScreenController panel)
        {
            var attribute = (UiToolkitScreenAttribute)System.Attribute.GetCustomAttribute(
                panel.GetType(), typeof(UiToolkitScreenAttribute));

            Assert.That(attribute, Is.Not.Null,
                panel.name + " carries a screen controller with no [UiToolkitScreen] declaration.");
            return attribute;
        }

        // Read from the PanelSettings the panel actually points at, NOT from the bootstrapper
        // constant. The physical size on device is decided by three values that live in two
        // places -- the document's size and the transform scale on the GameObject, and
        // pixels-per-unit on the asset -- and a test that divides by the constant consults only
        // one of them.
        //
        // That passed under a real defect: m_PixelsPerUnit is float32 and was being written
        // through SerializedProperty.intValue, so the write never landed. A test that agrees with
        // both the right and the wrong implementation is not testing anything.
        static float ShippedPixelsPerUnit(UIDocument document)
        {
            Assert.That(document.panelSettings, Is.Not.Null, document.name + " has no PanelSettings.");

            var serialized = new SerializedObject(document.panelSettings);
            float pixelsPerUnit = serialized.FindProperty("m_PixelsPerUnit").floatValue;

            Assert.That(
                pixelsPerUnit,
                Is.EqualTo(BlockiverseProjectBootstrapper.UiToolkitPixelsPerUnit).Within(0.001f),
                "PanelSettings disagrees with the bootstrapper constant; the two have drifted.");
            return pixelsPerUnit;
        }

        // The trap: the XRI sample puts its panels on Unity layer 5 (UI), but this project's rays
        // raycast against VrUiRaycastLayerMask only. A panel on the sample's layer renders and is
        // unhittable, with nothing in the editor to show for it.
        [Test]
        public void GeneratedScreenPanelsSitOnTheLayerTheRaysActuallyCastAgainst()
        {
            WithBootScene(scene =>
            {
                foreach (UiToolkitScreenController panel in GeneratedScreenPanels(scene))
                {
                    Assert.That(
                        panel.gameObject.layer,
                        Is.EqualTo(BlockiverseProject.InteractionLayerIndex),
                        panel.name);
                    Assert.That(
                        BlockiverseProject.VrUiRaycastLayerMask & (1 << panel.gameObject.layer),
                        Is.Not.Zero,
                        panel.name);
                }
            });
        }

        [Test]
        public void GeneratedScreenPanelDocumentsAreFixedSizeInWorldSpace()
        {
            WithBootScene(scene =>
            {
                foreach (UiToolkitScreenController panel in GeneratedScreenPanels(scene))
                {
                    Assert.That(
                        panel.GetComponent<UIDocument>().worldSpaceSizeMode,
                        Is.EqualTo(WorldSpaceSizeMode.Fixed),
                        panel.name);
                }
            });
        }

        // The physical size a player actually sees, computed the one documented way:
        //   metres = worldSpaceSize / pixelsPerUnit * transform.localScale
        // Pinned because it is the number the headset comfort pass will argue about, and because
        // copying the uGUI Canvas scale constant across would silently produce a different one.
        [Test]
        public void GeneratedScreenPanelsAreTheirDeclaredPhysicalSize()
        {
            WithBootScene(scene =>
            {
                foreach (UiToolkitScreenController panel in GeneratedScreenPanels(scene))
                {
                    UIDocument document = panel.GetComponent<UIDocument>();
                    UiToolkitScreenAttribute declaration = DeclarationOf(panel);
                    float pixelsPerUnit = ShippedPixelsPerUnit(document);

                    float metresWide =
                        document.worldSpaceSize.x / pixelsPerUnit * panel.transform.localScale.x;
                    float metresHigh =
                        document.worldSpaceSize.y / pixelsPerUnit * panel.transform.localScale.y;

                    // 100 ppu at 0.1 scale: a declared 1000 px is 1.00 m.
                    Assert.That(
                        metresWide, Is.EqualTo(declaration.WidthPixels / 1000f).Within(0.001f), panel.name);
                    Assert.That(
                        metresHigh, Is.EqualTo(declaration.HeightPixels / 1000f).Within(0.001f), panel.name);
                }
            });
        }

        // The collider is in local units and the transform scale is applied on top; getting this
        // wrong by the scale factor gives a 10 m hit box around a 1 m panel, which is invisible in
        // the editor and catches every ray in the room on device.
        [Test]
        public void GeneratedScreenPanelCollidersMatchTheirDocumentsInWorldUnits()
        {
            WithBootScene(scene =>
            {
                int collidersChecked = 0;

                foreach (UiToolkitScreenController panel in GeneratedScreenPanels(scene))
                {
                    var collider = panel.GetComponent<BoxCollider>();

                    // NonInteractive strips ship no collider by design;
                    // ScreenSceneBakeParityEditModeTests pins which panels those are.
                    if (collider == null)
                        continue;

                    collidersChecked++;
                    UIDocument document = panel.GetComponent<UIDocument>();
                    float pixelsPerUnit = ShippedPixelsPerUnit(document);

                    Assert.That(collider.isTrigger, Is.True, panel.name);

                    Vector3 worldSize = Vector3.Scale(collider.size, panel.transform.localScale);
                    float documentMetresWide =
                        document.worldSpaceSize.x / pixelsPerUnit * panel.transform.localScale.x;
                    float documentMetresHigh =
                        document.worldSpaceSize.y / pixelsPerUnit * panel.transform.localScale.y;

                    Assert.That(worldSize.x, Is.EqualTo(documentMetresWide).Within(0.001f), panel.name);
                    Assert.That(worldSize.y, Is.EqualTo(documentMetresHigh).Within(0.001f), panel.name);
                }

                Assert.That(collidersChecked, Is.GreaterThan(0),
                    "No generated panel carries a collider — positive control failed.");
            });
        }

        // The end-to-end claim: what the bootstrapper generates is what the validator accepts.
        // Without this the two could drift apart and each would keep passing its own tests.
        //
        // Interactive panels only. A NonInteractive strip ships without a collider on purpose
        // (see UiToolkitScreenAttribute.NonInteractive), and the validator's collider rule exempts
        // nothing, so feeding it one reports a finding that is the design rather than a defect.
        [Test]
        public void GeneratedConfigurationSatisfiesTheValidator()
        {
            WithBootScene(scene =>
            {
                GameObject[] roots = scene.GetRootGameObjects();
                int managerCount =
                    roots.Sum(root => root.GetComponentsInChildren<XRUIToolkitManager>(true).Length);
                PanelInputConfiguration[] configurations = roots
                    .SelectMany(root => root.GetComponentsInChildren<PanelInputConfiguration>(true))
                    .ToArray();

                Assert.That(configurations, Has.Length.EqualTo(1));

                List<UiToolkitScreenController> interactive = GeneratedScreenPanels(scene)
                    .Where(panel => !DeclarationOf(panel).NonInteractive)
                    .ToList();

                Assert.That(interactive, Is.Not.Empty,
                    "No interactive screen panels found — positive control failed.");

                XrUiToolkitSceneState StateWith(System.Func<UiToolkitScreenController, int> layerOf) =>
                    new XrUiToolkitSceneState(
                        managerCount,
                        configurations.Length,
                        configurations[0].panelInputRedirection ==
                            PanelInputConfiguration.PanelInputRedirection.Never,
                        configurations[0].processWorldSpaceInput,
                        true,
                        false,
                        hasUiRay: true,
                        BlockiverseProject.VrUiRaycastLayerMask,
                        interactive.Select(panel =>
                        {
                            UIDocument document = panel.GetComponent<UIDocument>();
                            var collider = panel.GetComponent<BoxCollider>();

                            // Routed screens ship hidden, so each is judged as a hidden panel: its
                            // collider must not be live until the controller shows it.
                            return new XrUiToolkitPanelState(
                                panel.gameObject.name,
                                false,
                                document.panelSettings != null,
                                document.panelSettings != null &&
                                    document.panelSettings.renderMode == PanelRenderMode.WorldSpace,
                                collider != null,
                                collider != null && collider.enabled &&
                                    collider.gameObject.activeInHierarchy,
                                layerOf(panel),
                                document.parentUI != null);
                        }).ToList());

                Assert.That(
                    XrUiToolkitConfigurationValidator.Validate(StateWith(panel => panel.gameObject.layer)),
                    Is.Empty);

                // Control: the same generated panels moved to the XRI sample's layer 5 MUST be
                // condemned. Without this, "Is.Empty" above would pass equally if the layer rule
                // had been deleted, and the layer is the single most likely thing to be wrong.
                Assert.That(
                    XrUiToolkitConfigurationValidator.Validate(StateWith(_ => 5))
                        .Select(f => f.Issue).ToList(),
                    Does.Contain(XrUiToolkitIssue.DocumentColliderNotRaycastable));
            });
        }
    }
}
