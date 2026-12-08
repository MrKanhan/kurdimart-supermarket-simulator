using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Touch
{
    /// <summary>
    /// Invisible area that turns a finger drag into camera look. Sits behind the joystick and
    /// buttons, so any touch that misses them rotates the view. Follows one pointer at a time.
    /// </summary>
    public sealed class TouchLookArea : VisualElement
    {
        int m_PointerId = -1;
        Vector2 m_LastPosition;

        /// <summary>Drag delta in panel pixels (y grows downwards).</summary>
        public event Action<Vector2> Dragged;

        public TouchLookArea()
        {
            AddToClassList("look-area");
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCancelEvent>(_ => m_PointerId = -1);
            RegisterCallback<PointerCaptureOutEvent>(_ => m_PointerId = -1);
        }

        void OnPointerDown(PointerDownEvent evt)
        {
            if (m_PointerId != -1)
                return;
            m_PointerId = evt.pointerId;
            m_LastPosition = evt.position;
            this.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != m_PointerId)
                return;
            Vector2 position = evt.position;
            var delta = position - m_LastPosition;
            m_LastPosition = position;
            if (delta.sqrMagnitude > 0f)
                Dragged?.Invoke(delta);
            evt.StopPropagation();
        }

        void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != m_PointerId)
                return;
            if (this.HasPointerCapture(evt.pointerId))
                this.ReleasePointer(evt.pointerId);
            m_PointerId = -1;
            evt.StopPropagation();
        }
    }
}
