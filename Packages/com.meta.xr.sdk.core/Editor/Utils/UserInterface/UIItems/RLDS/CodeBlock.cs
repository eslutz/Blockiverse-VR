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
using UnityEngine.UIElements;

namespace Meta.XR.Editor.UserInterface.RLDS
{
    /// <summary>
    /// A read-only, scrollable code/command display rendered in the RLDS code
    /// typography, with an optional language label and an icon-only copy-to-clipboard button.
    /// The text is also user-selectable for manual copy.
    /// </summary>
    internal class CodeBlock : IUserInterfaceItem
    {
        public bool Hide { get; set; }

        private readonly string _code;
        private readonly string _language;
        private readonly bool _showCopyButton;
        private readonly string _copyId;
        private readonly Action _onCopied;
        private VisualElement _root;

        /// <summary>Creates a code block.</summary>
        /// <param name="code">The code/command text to display and copy.</param>
        /// <param name="language">Optional language/label shown above the code.</param>
        /// <param name="showCopyButton">Whether to render the copy-to-clipboard button.</param>
        /// <param name="copyId">Telemetry id for the copy button.</param>
        /// <param name="onCopied">Optional callback invoked after a successful copy.</param>
        public CodeBlock(
            string code,
            string language = null,
            bool showCopyButton = true,
            string copyId = null,
            Action onCopied = null)
        {
            _code = code ?? string.Empty;
            _language = language;
            _showCopyButton = showCopyButton;
            _copyId = copyId;
            _onCopied = onCopied;
        }

        public void Draw()
        {
            // UIToolkit-only component; IMGUI rendering is not supported.
        }

        public VisualElement Build()
        {
            if (_root != null)
            {
                return _root;
            }

            _root = new VisualElement();
            _root.AddToClassList(RLDSConstants.CodeBlockView.Container);

            VisualElement header = null;
            if (!string.IsNullOrEmpty(_language))
            {
                header = new VisualElement();
                header.AddToClassList(RLDSConstants.CodeBlockView.Header);

                var languageLabel = new UnityEngine.UIElements.Label(_language);
                languageLabel.AddToClassList(RLDSConstants.CodeBlockView.Language);
                languageLabel.AddToClassList(RLDSConstants.Typography.Meta);
                header.Add(languageLabel);

                _root.Add(header);
            }

            var body = new VisualElement();
            body.AddToClassList(RLDSConstants.CodeBlockView.Body);

            // A read-only multiline TextField (not a Label) so the text stays
            // user-selectable/copyable; wrapped in a ScrollView because TextField
            // exposes no scroll API of its own.
            var scroll = new UnityEngine.UIElements.ScrollView(UnityEngine.UIElements.ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = UnityEngine.UIElements.ScrollerVisibility.Hidden,
                verticalScrollerVisibility = UnityEngine.UIElements.ScrollerVisibility.Auto,
            };
            scroll.AddToClassList(RLDSConstants.CodeBlockView.Scroll);

            var codeField = new UnityEngine.UIElements.TextField
            {
                multiline = true,
                isReadOnly = true,
                value = _code,
            };
            codeField.AddToClassList(RLDSConstants.CodeBlockView.Code);
            codeField.AddToClassList(RLDSConstants.Typography.BodyCode);
            scroll.Add(codeField);
            body.Add(scroll);

            _root.Add(body);

            // Top-right corner: the language row if there is one, otherwise beside the code, so the
            // button never takes a row of its own or overlaps the code or its scrollbar.
            if (_showCopyButton)
            {
                (header ?? body).Add(BuildCopyButton());
            }

            return _root;
        }

        private VisualElement BuildCopyButton()
        {
            var copyButton = new CopyButton(_copyId, () => _code, onCopied: _onCopied).Build();
            copyButton.AddToClassList(RLDSConstants.CodeBlockView.Copy);
            return copyButton;
        }
    }
}
