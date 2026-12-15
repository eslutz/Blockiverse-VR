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

using System;
using Meta.XR.Editor.Id;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Meta.XR.Editor.UserInterface.RLDS
{
    /// <summary>
    /// An RLDS button that copies text to the clipboard and briefly shows a check mark.
    /// </summary>
    /// <remarks>
    /// Click telemetry carries the button id, the label "Copy" and the origin of the enclosing
    /// telemetry scope, never the copied text or a visible label that may contain it.
    /// </remarks>
    internal class CopyButton : IUserInterfaceItem
    {
        private const string CopyText = "Copy";
        private const string CopiedTooltip = "Copied!";
        private const long CopiedResetMs = 1500;

        public bool Hide { get; set; }

        private readonly string _id;
        private readonly Func<string> _getText;
        private readonly string _label;
        private readonly string _tooltip;
        private readonly RLDSConstants.ButtonVariant _variant;
        private readonly RLDSConstants.ButtonSize _size;
        private readonly Action _onCopied;
        private UnityEngine.UIElements.Button _button;
        private IVisualElementScheduledItem _resetItem;

        /// <summary>Creates a copy button.</summary>
        /// <param name="id">Stable telemetry id for this copy action.</param>
        /// <param name="getText">Returns the text to copy; called on each click.</param>
        /// <param name="label">Visible label. The button is icon-only when null.</param>
        /// <param name="tooltip">Hover text; "Copy" when null.</param>
        /// <param name="variant">RLDS button variant.</param>
        /// <param name="size">RLDS button size.</param>
        /// <param name="onCopied">Optional callback invoked after each copy.</param>
        public CopyButton(
            string id,
            Func<string> getText,
            string label = null,
            string tooltip = null,
            RLDSConstants.ButtonVariant variant = RLDSConstants.ButtonVariant.Secondary,
            RLDSConstants.ButtonSize size = RLDSConstants.ButtonSize.XSmall,
            Action onCopied = null)
        {
            _id = id;
            _getText = getText ?? throw new ArgumentNullException(nameof(getText));
            _label = label;
            _tooltip = tooltip ?? CopyText;
            _variant = variant;
            _size = size;
            _onCopied = onCopied;
        }

        public void Draw()
        {
            // UIToolkit-only component; IMGUI rendering is not supported.
        }

        public VisualElement Build()
        {
            if (_button != null)
            {
                return _button;
            }

            var action = new ActionLinkDescription
            {
                Id = _id,
                Content = new GUIContent(_label ?? string.Empty),
                Origin = Origins.Unknown,
                Action = Copy,
            };
            _button = (UnityEngine.UIElements.Button)new Button(action, _variant, _size)
            {
                LeftIcon = UIStyles.Contents.CopyIcon,
                TelemetryLabel = CopyText,
            }.Build();
            _button.AddToClassList(RLDSConstants.CopyButton.Root);
            _button.EnableInClassList(RLDSConstants.CopyButton.IconOnly, _label == null);
            _button.tooltip = _tooltip;
            _button.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _resetItem?.Pause();
                ShowCopied(false);
            });
            return _button;
        }

        private void Copy()
        {
            EditorGUIUtility.systemCopyBuffer = _getText() ?? string.Empty;
            _onCopied?.Invoke();
            ShowCopied(true);
            _resetItem?.Pause();
            _resetItem = _button.schedule
                .Execute(() =>
                {
                    if (_button.panel != null)
                    {
                        ShowCopied(false);
                    }
                })
                .StartingIn(CopiedResetMs);
        }

        private void ShowCopied(bool copied)
        {
            _button.tooltip = copied ? CopiedTooltip : _tooltip;
            _button.EnableInClassList(RLDSConstants.CopyButton.Copied, copied);

            var iconElement = _button.Q(className: RLDSConstants.Button.IconLeft);
            if (iconElement == null)
            {
                return;
            }
            var icon = copied ? UserInterface.Styles.Contents.CheckMaskIcon : UIStyles.Contents.CopyIcon;
            icon.RegisterToImageLoaded(tex => iconElement.style.backgroundImage = tex as Texture2D);
        }
    }
}
