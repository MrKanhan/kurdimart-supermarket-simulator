using System.Collections;
using KurdiMart.Localization;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// A localized word or line drawn in the 3D world by a world-space UI Toolkit panel (signs,
    /// boards). Unlike legacy TextMesh it is depth-tested, shapes Kurdish/Arabic text and follows the
    /// language setting. Size the panel with the UIDocument's world-space size and the transform scale.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class WorldText : MonoBehaviour
    {
        [SerializeField] UIFontSettings m_Fonts;
        [Tooltip("Key in the UI string table.")]
        [SerializeField] string m_Key;
        [SerializeField] Color m_Color = Color.white;
        [SerializeField] float m_FontSize = 64f;
        [SerializeField] bool m_Bold = true;

        Label m_Label;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            if (root == null)
                return;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;
            m_Label = new Label { pickingMode = PickingMode.Ignore };
            if (m_Bold)
                m_Label.AddToClassList(UIFontSettings.BoldClass);
            m_Label.style.flexGrow = 1f;
            m_Label.style.color = m_Color;
            m_Label.style.fontSize = m_FontSize;
            m_Label.style.unityTextAlign = TextAnchor.MiddleCenter;
            m_Label.style.whiteSpace = WhiteSpace.NoWrap;
            root.Add(m_Label);
            if (m_Fonts != null)
                m_Fonts.Apply(m_Label);

            Loc.Subscribe(Refresh);
            StartCoroutine(RefreshWhenReady());
        }

        void OnDisable() => Loc.Unsubscribe(Refresh);

        IEnumerator RefreshWhenReady()
        {
            yield return LocalizationSettings.InitializationOperation;
            Refresh();
        }

        void Refresh()
        {
            if (m_Label != null)
                m_Label.text = Loc.Get(m_Key);
        }
    }
}
