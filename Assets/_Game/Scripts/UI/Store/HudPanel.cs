using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>A full-screen HUD panel (overlay) that pauses gameplay input while it is open.</summary>
    public abstract class HudPanel
    {
        protected const string Hidden = "hidden";

        protected readonly VisualElement Root;
        protected readonly Action<VisualElement> ApplyFonts;

        public event Action Closed;

        public bool IsOpen => Root != null && !Root.ClassListContains(Hidden);

        protected HudPanel(VisualElement root, Action<VisualElement> applyFonts)
        {
            Root = root;
            ApplyFonts = applyFonts;
            if (root == null)
                Debug.LogWarning($"[{GetType().Name}] Panel root not found in the HUD UXML.");
        }

        protected T Q<T>(string name) where T : VisualElement
        {
            var element = Root?.Q<T>(name);
            if (element == null && Root != null)
                Debug.LogError($"[{GetType().Name}] UXML element '{name}' ({typeof(T).Name}) not found.");
            return element;
        }

        protected void Show()
        {
            Root?.RemoveFromClassList(Hidden);
        }

        public void Close()
        {
            if (!IsOpen)
                return;
            Root.AddToClassList(Hidden);
            OnClosed();
            Closed?.Invoke();
        }

        protected virtual void OnClosed()
        {
        }

        /// <summary>Called every frame while open (refresh live values).</summary>
        public virtual void Tick()
        {
        }

        /// <summary>Called after the language changes.</summary>
        public virtual void RefreshTexts()
        {
        }
    }
}
