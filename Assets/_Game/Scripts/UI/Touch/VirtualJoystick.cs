using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Touch
{
    /// <summary>
    /// On-screen movement stick (UI Toolkit). Value is -1..1 on both axes, y up.
    /// Works with touch and with the mouse; each instance follows one pointer.
    /// </summary>
    public sealed class VirtualJoystick : VisualElement
    {
        const float k_DeadZone = 0.08f;

        readonly VisualElement m_Knob;
        int m_PointerId = -1;

        public Vector2 Value { get; private set; }

        public VirtualJoystick()
        {
            AddToClassList("joystick");
            m_Knob = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Knob.AddToClassList("joystick__knob");
            Add(m_Knob);

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCancelEvent>(_ => Release());
            RegisterCallback<PointerCaptureOutEvent>(_ => Release());
        }

        void OnPointerDown(PointerDownEvent evt)
        {
            if (m_PointerId != -1)
                return;
            m_PointerId = evt.pointerId;
            this.CapturePointer(evt.pointerId);
            AddToClassList("joystick--active");
            UpdateValue(evt.localPosition);
            evt.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != m_PointerId)
                return;
            UpdateValue(evt.localPosition);
            evt.StopPropagation();
        }

        void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != m_PointerId)
                return;
            if (this.HasPointerCapture(evt.pointerId))
                this.ReleasePointer(evt.pointerId);
            Release();
            evt.StopPropagation();
        }

        void UpdateValue(Vector2 localPosition)
        {
            var size = layout.size;
            var radius = Mathf.Max(1f, Mathf.Min(size.x, size.y) * 0.5f);
            var offset = Vector2.ClampMagnitude(localPosition - size * 0.5f, radius);
            m_Knob.style.translate = new Translate(offset.x, offset.y);

            var value = new Vector2(offset.x, -offset.y) / radius;
            Value = value.magnitude < k_DeadZone ? Vector2.zero : value;
        }

        public void Release()
        {
            m_PointerId = -1;
            Value = Vector2.zero;
            RemoveFromClassList("joystick--active");
            m_Knob.style.translate = new Translate(0f, 0f);
        }
    }
}
