using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Base class for every UI Toolkit screen controller (ADR 0010 §5: one UXML document and
    // one dedicated controller per screen; no generic shell). Encodes the lifecycle
    // discipline the Phase 1 proof panel established, which every production screen must
    // follow because each of its failure modes is silent:
    //
    //  - rootVisualElement is null until UIDocument builds its panel; Attach retries on the
    //    next OnEnable rather than failing loudly during domain reloads.
    //  - A screen hides by collapsing its root element and disabling its collider — NEVER by
    //    disabling the UIDocument, whose OnDisable nulls rootVisualElement and whose OnEnable
    //    rebuilds a brand-new tree behind this component's back.
    //  - Callbacks are unregistered from the previous elements before re-querying, and the
    //    registration balance can only ever read 0 or 1; double-binding fires every command
    //    twice with no exception and no warning.
    //  - Every named element is queried and IsBound asserted with a loud error, because a
    //    missing VisualTreeAsset still yields a root and presents as a healthy blank panel.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public abstract class UiToolkitScreenController : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Applied to the document root in order. Assigned by the bootstrapper; Tokens.uss " +
                 "must come before any sheet that reads its variables.")]
        List<StyleSheet> styleSheets = new();

        [SerializeField]
        [Tooltip("Disabled together with the panel so a hidden panel cannot intercept world rays.")]
        Collider panelCollider;

        UIDocument document;
        VisualElement screenRoot;
        VisualElement documentRoot;
        [SerializeField] UiToolkitMenuHost host;
        bool visible;
        bool acceptsInput;
        uint revokedClicks;
        bool darkJournal;
        JournalSlotNames slotNames;

        private protected JournalSlotNames SlotNames => slotNames ??= new JournalSlotNames();

        internal void ApplyJournalTheme(bool dark)
        {
            darkJournal = dark;
            screenRoot?.EnableInClassList("journal-dark", dark);
        }

        public const string ScreenRootElementName = "bv-screen-root";

        public abstract string ScreenId { get; }

        public bool IsVisible => visible;
        public bool AcceptsInput => acceptsInput;
        public bool IsBound { get; private set; }
        public int AttachCount { get; private set; }
        public int CallbackRegistrationBalance { get; private set; }
        public VisualElement Root => screenRoot;
        public UiToolkitMenuHost Host => host;

        // The routing/domain hub. Screen controllers use this for the public verbs the uGUI
        // panels reached through persistent listeners (OpenInventoryScreen, Close*Screen, …)
        // and DispatchAction for canonical action ids.
        protected BlockiverseMenuController MenuController => host != null ? host.MenuController : null;

        public void ConfigureHost(UiToolkitMenuHost menuHost) => host = menuHost;

        BlockiverseAudioCuePlayer audioCuePlayer;
        IBlockiverseInteractionHaptics interactionHaptics;
        BlockiverseMenuController feedbackOwner;
        bool explicitFeedback;

        public void ConfigureFeedback(BlockiverseAudioCuePlayer targetAudioCuePlayer,
            IBlockiverseInteractionHaptics targetInteractionHaptics)
        {
            audioCuePlayer = targetAudioCuePlayer;
            interactionHaptics = targetInteractionHaptics;
            explicitFeedback = targetAudioCuePlayer != null || targetInteractionHaptics != null;
        }

        JournalSliderFeedback sliderFeedback;

        protected void EnableSliderFeedback()
        {
            sliderFeedback ??= new JournalSliderFeedback();
            sliderFeedback.Bind(Root, PlaySliderFeedback);
        }

        void PlaySliderFeedback()
        {
            if (AcceptsInput)
                PlayUiFeedback(BlockiverseAudioCue.UiSetting);
        }

        protected void PlayUiFeedback(BlockiverseAudioCue cue)
        {
            var owner = FeedbackOwner();
            BlockiverseUiFeedback.Play(ref audioCuePlayer, ref interactionHaptics, cue, owner: owner);
        }

        Component FeedbackOwner()
        {
            var menu = MenuController;
            if (!ReferenceEquals(feedbackOwner, menu))
            {
                feedbackOwner = menu;
                if (!explicitFeedback)
                {
                    audioCuePlayer = null;
                    interactionHaptics = null;
                }
            }
            return menu != null ? menu : this;
        }

        // Child Awake can precede host Awake, and HUD panels move under the camera or wrist.
        // Keep a reference to the owner across both. Standalone panels have no generated host.
        protected T FindRigComponent<T>() where T : Component =>
            MenuController != null ? MenuController.GetComponentInChildren<T>(true)
                : BlockiverseSceneLookup.Find<T>(FindObjectsInactive.Include);

        protected T FindNetworkComponent<T>() where T : Component
        {
            var network = MenuController != null ? MenuController.BoundNetwork : null;
            return network != null ? network.GetComponent<T>()
                : BlockiverseSceneLookup.Find<T>(FindObjectsInactive.Include);
        }

        protected T FindWorldComponent<T>() where T : Component
        {
            var session = MenuController != null ? MenuController.GetComponent<BlockiverseWorldSessionController>() : null;
            var world = session != null ? session.BoundWorld : null;
            return world != null ? world.GetComponent<T>()
                : BlockiverseSceneLookup.Find<T>(FindObjectsInactive.Include);
        }

        protected void DispatchAction(string actionId)
        {
            BlockiverseMenuController controller = MenuController;
            if (controller != null)
                controller.DispatchAction(actionId);
        }

        void Awake()
        {
            document = GetComponent<UIDocument>();

            if (panelCollider == null)
                panelCollider = GetComponent<Collider>();

            OnAwake();
        }

        void OnEnable() => Attach();

        void OnDisable() => Detach();

        // The router gates the active document. A control can impose an additional
        // visibility requirement, such as a successful wrist gesture.
        protected virtual bool AcceptsInputNow => true;

        // Documents occupy one rectangular input plane. Full-page documents use
        // their generated bounds. Mixed layouts mark the active groups in UXML.
        // Fit the enclosing rectangle whenever layout changes, with no screen IDs,
        // duplicated pixel offsets, additional raycasts or per-frame tree queries.
        const string InputSurfaceClass = "bv-input-surface";
        readonly List<VisualElement> inputSurfaces = new();
        Vector3 defaultPanelSize, defaultPanelCenter;
        bool surfaceReady = true;
        IWorldPanelInput worldPanelInput;

        // A held world action remains ineligible until release. A free hand
        // can already be pointing at the document when it appears. Masking
        // that hit until the ray leaves would draw a world dot over the panel.
        // Let XRI resolve the same collider for hover, reticle and selection.
        protected void UpdateWorldPanelAccess(IWorldPanelInput input, bool left, bool right)
        {
            if (worldPanelInput != input) ResetPointerEntry();
            worldPanelInput = input;
            bool available = panelCollider != null && panelCollider.enabled;
            input.SetWorldPanelAccess(available && left, available && right, available ? panelCollider : null);
        }

        protected void ResetPointerEntry()
        {
            worldPanelInput?.SetWorldPanelAccess(false, false);
            worldPanelInput = null;
        }

        void BindInputSurfaces(VisualElement root)
        {
            if (panelCollider is not BoxCollider box) return;
            root.Query<VisualElement>(className: InputSurfaceClass).ToList(inputSurfaces);
            if (inputSurfaces.Count == 0) return;
            defaultPanelSize = box.size;
            defaultPanelCenter = box.center;
            foreach (var surface in inputSurfaces)
                surface.RegisterCallback<GeometryChangedEvent>(FitInputSurface);
            FitInputSurface(null);
        }

        void UnbindInputSurfaces()
        {
            if (inputSurfaces.Count == 0) return;
            foreach (var surface in inputSurfaces)
                surface.UnregisterCallback<GeometryChangedEvent>(FitInputSurface);
            inputSurfaces.Clear();
            surfaceReady = true;
            if (panelCollider is not BoxCollider box) return;
            box.enabled = false;
            box.size = defaultPanelSize;
            box.center = defaultPanelCenter;
        }

        void FitInputSurface(GeometryChangedEvent _)
        {
            if (panelCollider is not BoxCollider box) return;
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            foreach (var surface in inputSurfaces)
            {
                var bounds = surface.layout;
                if (!(bounds.width > 0 && bounds.height > 0) || !surface.visible ||
                    surface.resolvedStyle.display == DisplayStyle.None) continue;

                // Use the document's actual world-space mapping, including pivot and Y flip.
                var matrix = surface.worldTransform;
                for (int corner = 0; corner < 4; ++corner)
                {
                    var point = matrix.MultiplyPoint3x4(new Vector3(
                        (corner & 1) == 0 ? 0 : bounds.width, (corner & 2) == 0 ? 0 : bounds.height));
                    if (!float.IsFinite(point.x) || !float.IsFinite(point.y)) continue;
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
            }
            surfaceReady = min.x < max.x && min.y < max.y;
            if (surfaceReady)
            {
                var middle = (min + max) * .5f;
                box.center = new Vector3(middle.x, middle.y, defaultPanelCenter.z);
                box.size = new Vector3(max.x - min.x, max.y - min.y, defaultPanelSize.z);
            }
            RefreshInputCollider();
        }

        protected void RefreshInputCollider()
        {
            bool enabledNow = acceptsInput && AcceptsInputNow && surfaceReady;
            if (!enabledNow) ResetPointerEntry();
            if (panelCollider != null) panelCollider.enabled = enabledNow;
        }

        protected virtual void OnInputRevoked() { }

        void ReleaseCapturedPointers()
        {
            OnInputRevoked();
            if (documentRoot?.panel is not { } panel) return;
            // A panel can contain several UIDocuments. Only release pointers
            // which belong to this document, including ScrollView internals.
            for (int id = 0; id < PointerId.maxPointers; ++id)
            {
                if (panel.GetCapturingElement(id) is not VisualElement owner ||
                    owner != documentRoot && !documentRoot.Contains(owner)) continue;
#if UNITY_EDITOR || DEBUG
                PointerDiagnostics.Surface("revoke", ScreenId, id, owner);
#endif
                // Click can arrive later than CaptureOut, even on a reused
                // document. Only a new down on this pointer can rearm it.
                revokedClicks |= 1u << id;
                owner.ReleasePointer(id);
            }
        }

        public void SetVisible(bool value, bool acceptsInputNow)
        {
            bool wasVisible = visible;
            bool revoke = acceptsInput && !(acceptsInputNow && value);
            visible = value;
            acceptsInput = acceptsInputNow && value;
            if (revoke) ReleaseCapturedPointers();
            if (!acceptsInput)
            {
                if (MenuController != null) MenuController.Scroll.Clear(this);
                slotNames?.Clear();
                sliderFeedback?.Clear();
            }

            if (screenRoot != null)
                screenRoot.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;

            RefreshInputCollider();

            if (value && !wasVisible)
                OnShown();
            else if (!value && wasVisible)
            {
                // A hidden UIDocument stays on its panel, with its scheduler running.
                if (screenRoot != null)
                {
                    foreach (var field in screenRoot.Query<TextField>().Build())
                    {
                        ToolkitKeyboardField.CancelPending(field);
                        field.Blur();
                    }
                }
                OnHidden();
            }
        }

        // EditMode test seam: UIDocument never builds rootVisualElement outside Play mode, so
        // tests instantiate the VisualTreeAsset themselves and attach the controller to it.
        public void AttachForTest(VisualElement root)
        {
            // The editor fixture skips Awake. Use the actual BoxCollider when present.
            if (panelCollider == null) panelCollider = GetComponent<Collider>();
            AttachTo(root);
        }

        // How many pixels of content do not fit, i.e. how far the panel is from holding its
        // own content without scrolling. Positive means it scrolls.
        //
        // Measured rather than modelled: counting rows in the UXML gets this wrong, because a
        // row of buttons laid out horizontally looks like N rows to a parser and is one row on
        // screen. Only a real layout pass knows, so this is Play-mode only — outside it, and
        // before the first layout, it returns 0 and reports false.
        /// <summary>
        /// Signed vertical fit for this screen's content. Positive means content spills past what
        /// the panel shows; negative means unused space the panel could give back.
        /// </summary>
        /// <remarks>
        /// The value was always signed — <c>content - viewport</c> goes negative when content is
        /// short. What was missing was anyone acting on the negative half. The method was named for
        /// overflow, the sweep was run to hunt overflow, and slack printed in the report and went
        /// unread; several panels kept a third of their height as dead space through a pass
        /// described as sizing every screen to its content. Naming a measurement after one of its
        /// two directions is enough to make the other invisible.
        ///
        /// One genuine blind spot did exist and is fixed here. <c>.hs-action-list</c> scroll
        /// containers carry <c>flex-grow: 1</c> so a short action list centres rather than pooling
        /// dead space under the last button. A flex-grown container measures exactly its viewport
        /// by construction, so on those screens slack really was unrepresentable, not merely
        /// ignored. Sum the children's natural heights there instead of trusting the container.
        ///
        /// <paramref name="scrolls"/> matters to the caller because it decides the cost of being
        /// wrong: shrinking a scrolling screen makes the player scroll, shrinking a
        /// non-scrolling one silently clips content off the panel.
        /// </remarks>
        public bool TryMeasureContentFit(out float deltaPixels, out bool scrolls)
        {
            deltaPixels = 0f;
            scrolls = false;

            if (screenRoot == null || float.IsNaN(screenRoot.layout.height))
                return false;

            ScrollView scroll = screenRoot.Q<ScrollView>();

            if (scroll != null && scroll.resolvedStyle.display != DisplayStyle.None)
            {
                scrolls = true;
                float viewport = scroll.contentViewport.layout.height;
                float content = scroll.contentContainer.layout.height;

                if (float.IsNaN(content) || float.IsNaN(viewport))
                    return false;

                // A flex-grown container is pinned to the viewport, so its own height carries no
                // information. Ask the children what they actually need.
                if (scroll.contentContainer.resolvedStyle.flexGrow > 0f)
                {
                    float natural = 0f;
                    foreach (VisualElement child in scroll.contentContainer.Children())
                    {
                        if (float.IsNaN(child.layout.height))
                            continue;

                        natural += child.layout.height
                            + child.resolvedStyle.marginTop
                            + child.resolvedStyle.marginBottom;
                    }

                    if (natural > 0f)
                        content = natural;
                }

                deltaPixels = content - viewport;
                return true;
            }

            // No ScrollView: content cannot scroll, so a positive delta clips rather than scrolls
            // and a negative one is dead space with no way for the player to reclaim it.
            float needed = 0f;

            foreach (VisualElement child in screenRoot.Children())
            {
                if (child.resolvedStyle.position == Position.Absolute ||
                    child.resolvedStyle.display == DisplayStyle.None)
                    continue;
                if (!float.IsNaN(child.layout.height))
                    needed += child.layout.height + child.resolvedStyle.marginTop + child.resolvedStyle.marginBottom;
            }

            float available = screenRoot.layout.height
                - screenRoot.resolvedStyle.paddingTop
                - screenRoot.resolvedStyle.paddingBottom;
            deltaPixels = needed - available;
            return true;
        }

        void Attach()
        {
            if (document == null)
                document = GetComponent<UIDocument>();

            VisualElement root = document != null ? document.rootVisualElement : null;

            if (root == null)
                return;

            foreach (StyleSheet sheet in styleSheets)
            {
                if (sheet == null)
                    continue;

                if (!root.styleSheets.Contains(sheet))
                    root.styleSheets.Add(sheet);
            }

            AttachTo(root);

            // Re-apply the current visibility to the freshly built tree, or a panel hidden
            // before a rebuild comes back visible.
            SetVisible(visible, acceptsInput);
        }

        // UI Toolkit has no :focus-within. Bubble focus events from a text
        // input or slider thumb to the nearest field and outline its full target.
        static void OnFieldFocusIn(FocusInEvent evt) => SetFieldFocus(evt.target as VisualElement, true);
        static void OnFieldFocusOut(FocusOutEvent evt) => SetFieldFocus(evt.target as VisualElement, false);

        static void SetFieldFocus(VisualElement element, bool value)
        {
            for (; element != null; element = element.parent)
            {
                if (!element.ClassListContains("hs-field"))
                    continue;
                element.EnableInClassList("hs-field--focused", value);
                break;
            }
        }

        static void ClearPointerFocusAfterClick(ClickEvent evt)
        {
            // pointerId < 0 is a synthesized click (keyboard Return/Space on a focused control).
            // Blurring there would take focus away from a player navigating without a pointer.
            if (evt.pointerId < 0)
                return;

            if (evt.target is not VisualElement clicked)
                return;

            // Text fields are the exception that matters: a tap on one is the player asking for
            // the keyboard, and blurring it here would fight ToolkitKeyboardField and close the
            // keyboard the moment it opened.
            if (clicked is TextField || clicked.GetFirstAncestorOfType<TextField>() != null)
                return;

            clicked.focusController?.focusedElement?.Blur();
        }

        void OnListOver(PointerOverEvent evt)
        {
            if (acceptsInput && MenuController != null)
                MenuController.Scroll.Over(this, evt.pointerId, evt.target as VisualElement);
        }

        void OnListOut(PointerOutEvent evt)
        {
            if (MenuController != null) MenuController.Scroll.Out(this, evt.pointerId);
        }

        // Toolkit sends Enter/Leave to each crossed ancestor. Observe the
        // actual enabled control only, ignoring labels and decorative children.
        static bool IsControl(VisualElement target) => target is Button or Toggle or Slider or SliderInt or
            TextField or DropdownField or RepeatButton;

        void OnControlEnter(PointerEnterEvent evt) => Contact(evt.target as VisualElement, false, evt.localPosition);
        void OnControlLeave(PointerLeaveEvent evt) => Contact(evt.target as VisualElement, false, evt.localPosition);
        void RearmClick(PointerDownEvent evt)
        {
            if (acceptsInput && evt.pointerId >= 0) revokedClicks &= ~(1u << evt.pointerId);
        }

        void OnControlClick(ClickEvent evt)
        {
            if (evt.pointerId < 0) return;
            if ((revokedClicks & 1u << evt.pointerId) != 0)
            {
                evt.StopImmediatePropagation();
                return;
            }
            var target = evt.target as VisualElement;
            while (target != null && !IsControl(target)) target = target.parent;
            Contact(target, true, evt.localPosition);
        }

        void Contact(VisualElement control, bool activated, Vector3 local)
        {
            if (!acceptsInput || !AcceptsInputNow || !IsControl(control) || !control.enabledInHierarchy) return;
            QueueControlContact(control, activated, documentRoot.worldTransform.MultiplyPoint3x4(local));
        }

        protected virtual void QueueControlContact(VisualElement control, bool activated, Vector3 documentPosition)
            => QueueContact(activated);

        protected void QueueContact(bool activated, BlockiverseControllerRole? hand = null)
        {
            var owner = FeedbackOwner();
            BlockiverseUiFeedback.Resolve(ref audioCuePlayer, ref interactionHaptics, owner);
            interactionHaptics?.QueueUiContact(activated, hand);
        }

        protected bool TryReadPanelPoint(IEquipPointers pointers, BlockiverseControllerRole hand, out Vector3 point)
        {
            point = default;
            if (pointers == null || !pointers.TryReadPanelHit(hand, panelCollider, out Vector3 hit)) return false;
            point = transform.InverseTransformPoint(hit);
            return true;
        }

#if UNITY_EDITOR || DEBUG
        void TraceDown(PointerDownEvent evt) =>
            PointerDiagnostics.Surface("down", ScreenId, evt.pointerId, evt.target as VisualElement);
        void TraceClick(ClickEvent evt) =>
            PointerDiagnostics.Surface("click", ScreenId, evt.pointerId, evt.target as VisualElement);
#endif

        void AttachTo(VisualElement root)
        {
            UnregisterIfRegistered();

            documentRoot = root;
#if UNITY_EDITOR || DEBUG
            documentRoot.RegisterCallback<PointerDownEvent>(TraceDown, TrickleDown.TrickleDown);
            documentRoot.RegisterCallback<ClickEvent>(TraceClick, TrickleDown.TrickleDown);
#endif
            documentRoot.RegisterCallback<ClickEvent>(ClearPointerFocusAfterClick);
            documentRoot.RegisterCallback<PointerOverEvent>(OnListOver, TrickleDown.TrickleDown);
            documentRoot.RegisterCallback<PointerOutEvent>(OnListOut, TrickleDown.TrickleDown);
            documentRoot.RegisterCallback<PointerEnterEvent>(OnControlEnter, TrickleDown.TrickleDown);
            documentRoot.RegisterCallback<PointerLeaveEvent>(OnControlLeave, TrickleDown.TrickleDown);
            documentRoot.RegisterCallback<PointerDownEvent>(RearmClick, TrickleDown.TrickleDown);
            documentRoot.RegisterCallback<ClickEvent>(OnControlClick, TrickleDown.TrickleDown);
            documentRoot.RegisterCallback<FocusInEvent>(OnFieldFocusIn);
            documentRoot.RegisterCallback<FocusOutEvent>(OnFieldFocusOut);
            foreach (TextField field in documentRoot.Query<TextField>().Build())
                ToolkitKeyboardField.Attach(field);

            screenRoot = root.Q<VisualElement>(ScreenRootElementName) ?? root;
            BindInputSurfaces(screenRoot);
            ApplyJournalTheme(darkJournal);
            IsBound = OnAttach(root);
            AttachCount++;

            if (CallbackRegistrationBalance == 0)
            {
                OnRegisterCallbacks();
                CallbackRegistrationBalance++;
            }

            if (!IsBound)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.General,
                    $"{GetType().Name} attached but could not find its elements. " +
                    "The UXML did not load, or its element names have drifted.",
                    exception: null,
                    context: this);
            }
        }

        void Detach()
        {
            UnregisterIfRegistered();
            OnDetach();
            ResetPointerEntry();
            if (panelCollider != null) panelCollider.enabled = false;
            screenRoot = null;
            IsBound = false;
        }

        void UnregisterIfRegistered()
        {
            if (CallbackRegistrationBalance == 0)
                return;

            UnbindInputSurfaces();
            if (documentRoot != null)
            {
                ReleaseCapturedPointers();
                if (MenuController != null) MenuController.Scroll.Clear(this);
#if UNITY_EDITOR || DEBUG
                documentRoot.UnregisterCallback<PointerDownEvent>(TraceDown, TrickleDown.TrickleDown);
                documentRoot.UnregisterCallback<ClickEvent>(TraceClick, TrickleDown.TrickleDown);
#endif
                documentRoot.UnregisterCallback<PointerOverEvent>(OnListOver, TrickleDown.TrickleDown);
                documentRoot.UnregisterCallback<PointerOutEvent>(OnListOut, TrickleDown.TrickleDown);
                documentRoot.UnregisterCallback<PointerEnterEvent>(OnControlEnter, TrickleDown.TrickleDown);
                documentRoot.UnregisterCallback<PointerLeaveEvent>(OnControlLeave, TrickleDown.TrickleDown);
                documentRoot.UnregisterCallback<PointerDownEvent>(RearmClick, TrickleDown.TrickleDown);
                documentRoot.UnregisterCallback<ClickEvent>(OnControlClick, TrickleDown.TrickleDown);
                documentRoot.UnregisterCallback<ClickEvent>(ClearPointerFocusAfterClick);
                documentRoot.UnregisterCallback<FocusInEvent>(OnFieldFocusIn);
                documentRoot.UnregisterCallback<FocusOutEvent>(OnFieldFocusOut);
                foreach (TextField field in documentRoot.Query<TextField>().Build())
                    ToolkitKeyboardField.Detach(field);
                documentRoot = null;
            }
            sliderFeedback?.Unbind();
            slotNames?.Unbind();
            OnUnregisterCallbacks();
            CallbackRegistrationBalance--;
        }

        // Query helper: logs loudly on a missing element and reports the miss through the
        // return value so OnAttach can compute IsBound as a conjunction.
        protected T Require<T>(VisualElement root, string elementName, ref bool allFound) where T : VisualElement
        {
            T element = root.Q<T>(elementName);

            if (element == null)
            {
                allFound = false;
                BlockiverseLog.Error(
                    BlockiverseLogCategory.General,
                    $"{GetType().Name}: element '{elementName}' ({typeof(T).Name}) not found in its document.",
                    exception: null,
                    context: this);
            }

            return element;
        }

        protected virtual void OnAwake()
        {
        }

        // Query every element by stable name and register nothing here; return false if any
        // element is missing. Called on every attach with brand-new element instances.
        protected abstract bool OnAttach(VisualElement root);

        // Register value-changed/click callbacks on the elements captured in OnAttach. The
        // base class guarantees this is balanced with OnUnregisterCallbacks.
        protected abstract void OnRegisterCallbacks();

        protected abstract void OnUnregisterCallbacks();

        // Clear element references captured in OnAttach.
        protected abstract void OnDetach();

        // Routed-visibility transitions (screen became / stopped being the routed screen).
        // LAN discovery listening and similar visibility-keyed resources belong here, NOT in
        // OnEnable/OnDisable — screens hide by collapsing the root, so Unity lifecycle
        // callbacks fire once at scene load (matrix §4 item 7).
        protected virtual void OnShown()
        {
        }

        protected virtual void OnHidden()
        {
        }
    }
}
