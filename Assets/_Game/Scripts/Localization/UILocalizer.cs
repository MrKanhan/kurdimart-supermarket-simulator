using System.Collections.Generic;
using UnityEngine.UIElements;

namespace KurdiMart.Localization
{
    /// <summary>
    /// Localizes UI Toolkit text. In UXML, write text="#key" (for example text="#menu.play");
    /// Collect() remembers every element whose text starts with '#', and Apply() replaces it
    /// with the string from the "UI" table in the current language.
    /// </summary>
    public sealed class UILocalizer
    {
        readonly List<KeyValuePair<TextElement, string>> m_Entries = new List<KeyValuePair<TextElement, string>>();

        public void Clear() => m_Entries.Clear();

        public void Collect(VisualElement root)
        {
            root?.Query<TextElement>().ForEach(Register);
        }

        void Register(TextElement element)
        {
            var text = element.text;
            if (!string.IsNullOrEmpty(text) && text.Length > 1 && text[0] == '#')
                m_Entries.Add(new KeyValuePair<TextElement, string>(element, text.Substring(1)));
        }

        /// <summary>Binds an element created in code to a localization key.</summary>
        public void Bind(TextElement element, string key)
        {
            if (element == null)
                return;
            m_Entries.Add(new KeyValuePair<TextElement, string>(element, key));
            element.text = Loc.Get(key);
        }

        public void Apply()
        {
            foreach (var entry in m_Entries)
                entry.Key.text = Loc.Get(entry.Value);
        }
    }
}
