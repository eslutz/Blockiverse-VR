using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Both options are full Button targets for XR rays and keyboard navigation.
    [UxmlElement]
    public partial class JournalChoice : BaseField<bool>
    {
        readonly Button first;
        readonly Button second;
        bool firstValue;

        public JournalChoice() : this(new VisualElement()) { }

        JournalChoice(VisualElement visualInput) : base(null, visualInput)
        {
            focusable = false;
            visualInput.focusable = false;
            first = new Button(() => value = firstValue) { name = "first" };
            second = new Button(() => value = !firstValue) { name = "second" };
            first.AddToClassList("hs-button");
            second.AddToClassList("hs-button");
            visualInput.AddToClassList("journal-pair");
            visualInput.Add(first);
            visualInput.Add(second);
        }

        public void Configure(string heading, string firstText, string secondText, bool activeOnLeft = false)
        {
            label = heading;
            first.text = firstText;
            second.text = secondText;
            firstValue = activeOnLeft;
            UpdateSelection();
        }

        public override void SetValueWithoutNotify(bool newValue)
        {
            base.SetValueWithoutNotify(newValue);
            UpdateSelection();
        }

        void UpdateSelection()
        {
            first?.EnableInClassList("hs-button--selected", value == firstValue);
            second?.EnableInClassList("hs-button--selected", value != firstValue);
        }
    }
}
