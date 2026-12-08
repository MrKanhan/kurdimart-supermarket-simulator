using System;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Touch
{
    /// <summary>
    /// Round on-screen action button. Unlike a UI Toolkit Button it reports press and release
    /// separately, so it can be held down (hold "Place" to keep filling a shelf).
    /// </summary>
    public sealed class TouchButton : VisualElement
    {
        public const string DownClass = "touch-button--down";
        public const string DisabledClass = "touch-button--disabled";
        public const string ToggledClass = "touch-button--on";

        int m_PointerId = -1;

        public Label Label { get; }
        public bool IsDown => m_PointerId != -1;

        public event Action Pressed;
        public event Action Released;

        /// <param name="text">Label text; use "#key" to have the screen localize it.</param>
        public TouchButton(string text, string modifierClass)
        {
            AddToClassList("touch-button");
            if (!string.IsNullOrEmpty(modifierClass))
                AddToClassList(modifierClass);

            Label = new Label(text) { pickingMode = PickingMode.Ignore };
            Label.AddToClassList("touch-button__label");
            Label.AddToClassList(UIFontSettings.BoldClass);
            Add(Label);

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCancelEvent>(_ => End());
            RegisterCallback<PointerCaptureOutEvent>(_ => End());
        }

        public bool Interactable
        {
            get => !ClassListContains(DisabledClass);
            set => EnableInClassList(DisabledClass, !value);
        }

        public bool Toggled
        {
            get => ClassListContains(ToggledClass);
            set => EnableInClassList(ToggledClass, value);
        }

        void OnPointerDown(PointerDownEvent evt)
        {
            evt.StopPropagation();
            if (m_PointerId != -1)
                return;
            m_PointerId = evt.pointerId;
            this.CapturePointer(evt.pointerId);
            AddToClassList(DownClass);
            Pressed?.Invoke();
        }

        void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != m_PointerId)
                return;
            evt.StopPropagation();
            if (this.HasPointerCapture(evt.pointerId))
                this.ReleasePointer(evt.pointerId);
            End();
        }

        void End()
        {
            if (m_PointerId == -1)
                return;
            m_PointerId = -1;
            RemoveFromClassList(DownClass);
            Released?.Invoke();
        }
    }
}
