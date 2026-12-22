using System;
using Blockiverse.Core;

namespace Blockiverse.MetaPlatform
{
    // Quest stores this locally. No account initialization, entitlement call,
    // online service or hand-tracking permission is needed.
    public sealed class MetaControllerHandPreference : IControllerHandPreference
    {
        public static readonly MetaControllerHandPreference Instance = new();
        MetaControllerHandPreference() { }

        public BlockiverseControllerRole? Read()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                return OVRInput.GetDominantHand() switch
                {
                    OVRInput.Handedness.LeftHanded => BlockiverseControllerRole.Left,
                    OVRInput.Handedness.RightHanded => BlockiverseControllerRole.Right,
                    _ => null
                };
            }
            catch (Exception error) when (error.GetBaseException() is DllNotFoundException
                or EntryPointNotFoundException or BadImageFormatException)
            {
                // The resolver reports unavailability once and keeps the existing configuration.
                return null;
            }
#else
            return null;
#endif
        }
    }
}
