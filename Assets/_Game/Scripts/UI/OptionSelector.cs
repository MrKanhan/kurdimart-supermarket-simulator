using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// "&lt;  value  &gt;" picker used in Settings. Expects a container with children
    /// named "prev" (Button), "value" (Label) and "next" (Button).
    /// </summary>
    public sealed class OptionSelector
    {
        readonly Label m_Value;
        readonly Func<int> m_Count;
        readonly Func<int, string> m_LabelFor;
        readonly Func<int> m_GetIndex;
        readonly Action<int> m_SetIndex;

        public OptionSelector(VisualElement container, Func<int> count, Func<int, string> labelFor, Func<int> getIndex, Action<int> setIndex)
        {
            m_Count = count;
            m_LabelFor = labelFor;
            m_GetIndex = getIndex;
            m_SetIndex = setIndex;

            if (container == null)
            {
                Debug.LogWarning("[OptionSelector] Missing selector container in the UXML.");
                return;
            }

            m_Value = container.Q<Label>("value");
            var prev = container.Q<Button>("prev");
            var next = container.Q<Button>("next");
            if (prev != null)
                prev.clicked += () => Step(-1);
            if (next != null)
                next.clicked += () => Step(1);
        }

        void Step(int direction)
        {
            var count = m_Count();
            if (count <= 0)
                return;
            var index = ((m_GetIndex() + direction) % count + count) % count;
            m_SetIndex(index);
            Refresh();
        }

        public void Refresh()
        {
            var count = m_Count();
            if (m_Value == null || count <= 0)
                return;
            m_Value.text = m_LabelFor(Mathf.Clamp(m_GetIndex(), 0, count - 1));
        }
    }
}
