using UnityEngine;

namespace Blockiverse.Core
{
    public enum MovePace { Slow, Normal, Fast }
    public enum TurnAmount { Small, Medium, Large }
    public enum ComfortShading { Off, Light, Strong }

    public sealed class BlockiverseComfortSettings : MonoBehaviour
    {
        public const float MinUiScale = .85f;
        public const float MaxUiScale = 1.35f;
        [SerializeField] BlockiverseLocomotionMode locomotionMode = BlockiverseLocomotionMode.Teleport;
        [SerializeField] MovePace pace = MovePace.Normal;
        [SerializeField] TurnAmount snapAmount = TurnAmount.Medium;
        [SerializeField] TurnAmount smoothAmount = TurnAmount.Medium;
        [SerializeField] ComfortShading shading = ComfortShading.Light;
        [SerializeField] bool smoothTurnEnabled;
        [SerializeField] float uiScale = 1f;
        [SerializeField] bool darkJournal;
        [SerializeField] bool swapSticks;
        [SerializeField] bool singleControllerEnabled;
        [SerializeField] BlockiverseControllerRole singleControllerHand = BlockiverseControllerRole.Right;
        [SerializeField] bool swingEnabled = true;
        [SerializeField] bool realPlayerHeightEnabled;
        [SerializeField] bool debugOverlayEnabled;

        // Development Build and the selected managed code variant are independent.
        // A release player must ignore preferences left by a development install.
        public static bool DebugOverlayAvailable => Debug.isDebugBuild;
        public bool DebugOverlayEnabled
        {
            get => debugOverlayEnabled && DebugOverlayAvailable;
            set => debugOverlayEnabled = value && DebugOverlayAvailable;
        }

        public BlockiverseLocomotionMode LocomotionMode
        {
            get => locomotionMode;
            set => locomotionMode = value == BlockiverseLocomotionMode.Glide ? value : BlockiverseLocomotionMode.Teleport;
        }

        public MovePace Pace
        {
            get => pace;
            set => pace = (uint)value <= 2 ? value : MovePace.Normal;
        }

        public float ContinuousMoveSpeed => pace switch { MovePace.Slow => 1.4f, MovePace.Fast => 2.4f, _ => 1.8f };
        public static float RunSpeed(float walk) => walk < 1.6f ? 2.8f : walk > 2.1f ? 4.8f : 3.96f;

        public bool SmoothTurnEnabled { get => smoothTurnEnabled; set => smoothTurnEnabled = value; }
        public TurnAmount SmoothAmount
        {
            get => smoothAmount;
            set => smoothAmount = (uint)value <= 2 ? value : TurnAmount.Medium;
        }
        public TurnAmount SnapAmount
        {
            get => snapAmount;
            set => snapAmount = (uint)value <= 2 ? value : TurnAmount.Medium;
        }

        public float ContinuousTurnSpeed => smoothAmount switch
        {
            TurnAmount.Small => 45f, TurnAmount.Large => 120f, _ => 60f
        };

        public float SnapTurnDegrees => snapAmount switch
        {
            TurnAmount.Small => 30f, TurnAmount.Large => 90f, _ => 45f
        };

        public ComfortShading Shading
        {
            get => shading;
            set => shading = (uint)value <= 2 ? value : ComfortShading.Light;
        }
        public bool VignetteEnabled => shading != ComfortShading.Off;
        public float VignetteAperture => shading switch
        {
            ComfortShading.Off => 1f, ComfortShading.Strong => .70f, _ => .88f
        };

        /// <summary>
        /// Eye height used by the fixed-size player model. This is a game constant, not a user
        /// setting: players choose between the fixed size and their real height
        /// (<see cref="RealPlayerHeightEnabled"/>) rather than dialing in an eye height, which
        /// previously let the view drift away from the collision capsule.
        /// </summary>
        public const float FixedStandingEyeHeight = 1.7f;

        // Local accessibility preference. Lighting, host time and save data never change it.
        public event System.Action<bool> JournalThemeChanged;
        public event System.Action ControllerLayoutChanged;

        public bool DarkJournal
        {
            get => darkJournal;
            set
            {
                if (darkJournal == value)
                    return;
                darkJournal = value;
                JournalThemeChanged?.Invoke(value);
            }
        }

        public float UiScale
        {
            get => uiScale;
            set => uiScale = float.IsFinite(value) ? Mathf.Clamp(value, MinUiScale, MaxUiScale) : 1f;
        }

        public bool SwapSticks
        {
            get => swapSticks;
            set
            {
                if (swapSticks == value) return;
                swapSticks = value;
                if (!singleControllerEnabled)
                    ControllerLayoutChanged?.Invoke();
            }
        }

        // Keep the two-controller preference intact when switching modes.
        public bool SingleControllerEnabled
        {
            get => singleControllerEnabled;
            set
            {
                if (singleControllerEnabled == value)
                    return;
                singleControllerEnabled = value;
                ControllerLayoutChanged?.Invoke();
            }
        }

        public BlockiverseControllerRole SingleControllerHand
        {
            get => singleControllerHand;
            set
            {
                var hand = value == BlockiverseControllerRole.Left
                    ? BlockiverseControllerRole.Left
                    : BlockiverseControllerRole.Right;
                if (singleControllerHand == hand)
                    return;
                singleControllerHand = hand;
                if (singleControllerEnabled)
                    ControllerLayoutChanged?.Invoke();
            }
        }

        public bool SwingEnabled
        {
            get => swingEnabled;
            set => swingEnabled = value;
        }

        /// <summary>
        /// When false (default) the player has a fixed in-game size: two blocks standing, one
        /// crouched, identical for everyone. When true, collision and view height follow the
        /// player's real tracked height.
        /// </summary>
        public bool RealPlayerHeightEnabled
        {
            get => realPlayerHeightEnabled;
            set => realPlayerHeightEnabled = value;
        }

        void OnValidate()
        {
            UiScale = uiScale;
            Pace = pace;
            SmoothAmount = smoothAmount;
            SnapAmount = snapAmount;
            Shading = shading;
            LocomotionMode = locomotionMode;
        }
    }
}
