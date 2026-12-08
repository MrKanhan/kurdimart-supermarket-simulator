using System.Collections;
using KurdiMart.Localization;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// Base class for a UI Toolkit screen: applies the game font, localizes every "#key" text
    /// and refreshes when the language changes.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public abstract class UIScreen : MonoBehaviour
    {
        [SerializeField] protected UIFontSettings m_Fonts;

        protected readonly UILocalizer Localizer = new UILocalizer();
        protected VisualElement Root { get; private set; }

        /// <summary>True once the localization tables are loaded and texts were applied.</summary>
        protected bool TextsReady { get; private set; }

        protected virtual void OnEnable()
        {
            TextsReady = false;
            Root = GetComponent<UIDocument>().rootVisualElement;
            // Hidden until the texts are localized, so "#key" placeholders never flash on screen.
            Root.style.opacity = 0f;
            Localizer.Clear();
            Bind(Root);
            ApplyFonts(Root);
            Localizer.Collect(Root);
            Loc.Subscribe(OnLanguageChanged);
            StartCoroutine(WaitForLocalization());
        }

        protected virtual void OnDisable()
        {
            Loc.Unsubscribe(OnLanguageChanged);
        }

        IEnumerator WaitForLocalization()
        {
            yield return LocalizationSettings.InitializationOperation;
            TextsReady = true;
            OnLanguageChanged();
            Root.style.opacity = 1f;
        }

        void OnLanguageChanged()
        {
            if (!TextsReady)
                return;
            Localizer.Apply();
            RefreshTexts();
        }

        /// <summary>Finds a named element and logs an error when the UXML does not contain it.</summary>
        protected T Require<T>(string name) where T : VisualElement
        {
            var element = Root.Q<T>(name);
            if (element == null)
                Debug.LogError($"[{GetType().Name}] UXML element '{name}' ({typeof(T).Name}) not found.", this);
            return element;
        }

        /// <summary>Applies the game font to elements created in code.</summary>
        protected void ApplyFonts(VisualElement element)
        {
            if (m_Fonts != null)
                m_Fonts.Apply(element);
        }

        /// <summary>
        /// Find elements, create elements in code and register callbacks here. Text set to "#key"
        /// here is localized automatically. Do not call Loc here: tables may still be loading.
        /// </summary>
        protected abstract void Bind(VisualElement root);

        /// <summary>Update texts built in code (called after the language changes).</summary>
        protected virtual void RefreshTexts()
        {
        }
    }
}
