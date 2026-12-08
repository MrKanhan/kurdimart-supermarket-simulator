using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// The game font (IBM Plex Sans Arabic: Latin + Arabic + every Sorani letter).
    /// UI Toolkit's Advanced Text Generator shapes and joins Arabic-script text from it.
    /// Elements with the USS class "km-bold" (or inside one) get the bold weight.
    /// </summary>
    [CreateAssetMenu(menuName = "KurdiMart/UI/Font Settings", fileName = "UIFontSettings")]
    public sealed class UIFontSettings : ScriptableObject
    {
        public const string BoldClass = "km-bold";

        [SerializeField] Font m_Regular;
        [SerializeField] Font m_Bold;

        public void Apply(VisualElement root)
        {
            if (root == null || m_Regular == null)
                return;

            var regular = new StyleFontDefinition(FontDefinition.FromFont(m_Regular));
            var bold = m_Bold != null ? new StyleFontDefinition(FontDefinition.FromFont(m_Bold)) : regular;

            root.style.unityFontDefinition = regular;
            root.Query<TextElement>().ForEach(element =>
                element.style.unityFontDefinition = IsBold(element) ? bold : regular);
        }

        static bool IsBold(VisualElement element)
        {
            for (var e = element; e != null; e = e.parent)
            {
                if (e.ClassListContains(BoldClass))
                    return true;
            }
            return false;
        }
    }
}
