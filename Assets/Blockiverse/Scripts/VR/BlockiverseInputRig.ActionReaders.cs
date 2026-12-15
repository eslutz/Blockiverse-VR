using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseInputRig
    {
        // Hand changes replace entire XRI readers. A discarded reader can leave
        // an InputActionReference alive as a native ScriptableObject. Share only
        // our runtime references and never take ownership of authored assets.
        readonly Dictionary<InputAction, InputActionReference> actionReferences = new();

        internal InputActionReference ReferenceFor(InputAction action)
        {
            if (!actionReferences.TryGetValue(action, out var reference) || reference == null)
            {
                reference = InputActionReference.Create(action);
                actionReferences[action] = reference;
            }
            return reference;
        }

        void ReleaseActionReferences()
        {
            foreach (var reference in actionReferences.Values)
            {
                if (reference == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(reference);
                else
                    DestroyImmediate(reference);
            }
            actionReferences.Clear();
        }

        XRInputValueReader<Vector2> CreateVector2ActionReader(
            XRInputValueReader<Vector2> currentReader,
            string name,
            InputAction action)
        {
            if (ReaderAlreadyTargetsAction(currentReader, action))
                return currentReader;

            if (action == null)
                return ReaderAlreadyUnused(currentReader) ? currentReader : CreateUnusedVector2Reader(name);

            // Reference the action rather than owning it (InputAction mode): the rig enables/disables
            // the whole InputActionAsset, so a reader must not toggle the action's lifecycle. Snap and
            // continuous turn both read the same Turn action, and disabling the inactive provider must
            // not disable that shared action for the active one.
            return new XRInputValueReader<Vector2>(name, XRInputValueReader.InputSourceMode.InputActionReference)
            {
                inputActionReference = ReferenceFor(action)
            };
        }

        static XRInputValueReader<Vector2> CreateUnusedVector2Reader(string name)
        {
            return new XRInputValueReader<Vector2>(name, XRInputValueReader.InputSourceMode.Unused);
        }

        XRInputButtonReader CreateButtonActionReader(XRInputButtonReader currentReader, string name, InputAction action)
        {
            if (ReaderAlreadyTargetsAction(currentReader, action))
                return currentReader;

            if (action == null)
            {
                return ReaderAlreadyUnused(currentReader)
                    ? currentReader
                    : new XRInputButtonReader(name, inputSourceMode: XRInputButtonReader.InputSourceMode.Unused);
            }

            // Reference the live action instead of embedding it (see CreateVector2ActionReader): a direct
            // InputAction serialized into the prefab loses its map-owned bindings, so the press never reads.
            return new XRInputButtonReader(name, inputSourceMode: XRInputButtonReader.InputSourceMode.InputActionReference)
            {
                inputActionReferencePerformed = ReferenceFor(action)
            };
        }

        static bool ReaderAlreadyTargetsAction(XRInputValueReader<Vector2> reader, InputAction action)
        {
            return action != null &&
                   reader != null &&
                   reader.inputSourceMode == XRInputValueReader.InputSourceMode.InputActionReference &&
                   reader.inputActionReference != null &&
                   reader.inputActionReference.action == action;
        }

        static bool ReaderAlreadyTargetsAction(XRInputButtonReader reader, InputAction action)
        {
            return action != null &&
                   reader != null &&
                   reader.inputSourceMode == XRInputButtonReader.InputSourceMode.InputActionReference &&
                   reader.inputActionReferencePerformed != null &&
                   reader.inputActionReferencePerformed.action == action;
        }

        static bool ReaderAlreadyUnused(XRInputValueReader<Vector2> reader)
        {
            return reader != null &&
                   reader.inputSourceMode == XRInputValueReader.InputSourceMode.Unused;
        }

        static bool ReaderAlreadyUnused(XRInputButtonReader reader)
        {
            return reader != null &&
                   reader.inputSourceMode == XRInputButtonReader.InputSourceMode.Unused;
        }
    }
}
