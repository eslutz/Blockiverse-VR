using Blockiverse.Core;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseXrUiInputConfiguratorEditModeTests
    {
        GameObject eventSystemObject;
        GameObject buttonObject;
        InputActionAsset actions;

        [SetUp]
        public void SetUp()
        {
            actions = ScriptableObject.CreateInstance<InputActionAsset>();
            InputActionMap rightHand = actions.AddActionMap(BlockiverseInputActionNames.RightHandMap);
            rightHand.AddAction(BlockiverseInputActionNames.UiPress, InputActionType.Button, "<XRController>{RightHand}/triggerPressed");
            rightHand.AddAction(BlockiverseInputActionNames.UiScroll, InputActionType.Value, "<XRController>{RightHand}/thumbstick");
            InputActionMap leftHand = actions.AddActionMap(BlockiverseInputActionNames.LeftHandMap);
            leftHand.AddAction(BlockiverseInputActionNames.UiPress, InputActionType.Button, "<XRController>{LeftHand}/triggerPressed");
            leftHand.AddAction(BlockiverseInputActionNames.UiScroll, InputActionType.Value, "<XRController>{LeftHand}/thumbstick");

            eventSystemObject = new GameObject("Test EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        }

        [TearDown]
        public void TearDown()
        {
            if (buttonObject != null)
                Object.DestroyImmediate(buttonObject);
            if (eventSystemObject != null)
                Object.DestroyImmediate(eventSystemObject);
            if (actions != null)
                Object.DestroyImmediate(actions);
        }

        [Test]
        public void ConfigureClearsLegacySinglePointerBindingsAndKeepsXrEvents()
        {
            XRUIInputModule module = eventSystemObject.GetComponent<XRUIInputModule>();
            InputActionReference press = InputActionReference.Create(
                actions.FindActionMap(BlockiverseInputActionNames.RightHandMap).FindAction(BlockiverseInputActionNames.UiPress));
            InputActionReference scroll = InputActionReference.Create(
                actions.FindActionMap(BlockiverseInputActionNames.RightHandMap).FindAction(BlockiverseInputActionNames.UiScroll));

            try
            {
                module.leftClickAction = module.submitAction = press;
                module.scrollWheelAction = module.navigateAction = scroll;
                BlockiverseXrUiInputConfigurator.Configure(module);
                Assert.That(module.enableXRInput, Is.True);
                Assert.That(module.enableMouseInput || module.enableTouchInput ||
                    module.enableGamepadInput || module.enableJoystickInput, Is.False);
                Assert.That(module.leftClickAction, Is.Null);
                Assert.That(module.scrollWheelAction, Is.Null);
                Assert.That(module.submitAction, Is.Null);
                Assert.That(module.navigateAction, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(press);
                Object.DestroyImmediate(scroll);
            }
        }

        [Test]
        public void SubmitOnSelectedButtonInvokesOnClickWhichIsWhyItMustStayUnbound()
        {
            // Documents the uGUI behavior behind the guard above: a Button that became the
            // EventSystem selection on pointer-down runs onClick from OnSubmit as well as
            // from OnPointerClick, so any Submit dispatch doubles every ray click.
            //
            // Kept on the uGUI Button after the menu cutover because that is where the bug was
            // actually observed and where it can still be demonstrated in EditMode — UI Toolkit
            // needs a live panel to dispatch a navigation event. The uGUI package remains in the
            // project (CreativeHotbar, the subtitle toast, the system keyboard field), so this
            // is a real mechanism, not a museum piece.
            EventSystem eventSystem = eventSystemObject.GetComponent<EventSystem>();
            buttonObject = new GameObject("Next", typeof(RectTransform), typeof(Button));
            Button button = buttonObject.GetComponent<Button>();
            int clicks = 0;
            button.onClick.AddListener(() => clicks++);

            eventSystem.SetSelectedGameObject(buttonObject);
            ExecuteEvents.Execute(buttonObject, new BaseEventData(eventSystem), ExecuteEvents.submitHandler);

            Assert.That(clicks, Is.EqualTo(1),
                "uGUI Button.OnSubmit invokes onClick; the input module must therefore never route UI Press to Submit.");
        }
    }
}
