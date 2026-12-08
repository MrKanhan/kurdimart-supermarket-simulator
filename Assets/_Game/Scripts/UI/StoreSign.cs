using KurdiMart.Core;
using KurdiMart.Economy;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// The store's front sign: the owner's logo and market name, drawn by a world-space UI Toolkit
    /// panel so Kurdish and Arabic names are shaped like everywhere else in the game. It follows the
    /// networked store name and logo, so every player in the store sees the host's brand.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class StoreSign : MonoBehaviour
    {
        [SerializeField] UIFontSettings m_Fonts;
        [SerializeField] Color m_TextColor = new Color(0.08f, 0.36f, 0.2f);
        [SerializeField] float m_LogoSize = 104f;
        [SerializeField] float m_FontSize = 80f;

        StoreLogoElement m_Logo;
        Label m_Name;
        string m_ShownName;
        int m_ShownLogo;
        float m_NextCheck;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            if (root == null)
                return;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;

            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.flexGrow = 1f;
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.Center;
            row.style.paddingLeft = 24f;
            row.style.paddingRight = 24f;

            m_Logo = new StoreLogoElement { pickingMode = PickingMode.Ignore };
            m_Logo.style.width = m_LogoSize;
            m_Logo.style.height = m_LogoSize;
            m_Logo.style.flexShrink = 0f;
            m_Logo.style.marginRight = 26f;

            m_Name = new Label { pickingMode = PickingMode.Ignore };
            m_Name.AddToClassList(UIFontSettings.BoldClass);
            m_Name.style.color = m_TextColor;
            m_Name.style.unityTextAlign = TextAnchor.MiddleCenter;
            m_Name.style.whiteSpace = WhiteSpace.NoWrap;
            m_Name.style.flexShrink = 1f;
            m_Name.style.overflow = Overflow.Hidden;
            m_Name.style.textOverflow = TextOverflow.Ellipsis;

            row.Add(m_Logo);
            row.Add(m_Name);
            root.Add(row);

            m_ShownName = null;
            m_NextCheck = 0f;
            Refresh();
        }

        void Update()
        {
            if (Time.unscaledTime < m_NextCheck)
                return;
            m_NextCheck = Time.unscaledTime + 0.5f;
            Refresh();
        }

        void Refresh()
        {
            if (m_Name == null)
                return;
            var store = StoreState.Instance;
            var spawned = store != null && store.IsSpawned;
            var storeName = spawned ? store.StoreName : PlayerProfile.StoreName;
            if (string.IsNullOrWhiteSpace(storeName))
                storeName = "KurdiMart";
            var logo = spawned ? store.Logo : PlayerProfile.Logo;
            var packed = logo.Pack();
            if (storeName == m_ShownName && packed == m_ShownLogo)
                return;

            m_ShownName = storeName;
            m_ShownLogo = packed;
            m_Logo.Logo = logo;
            m_Name.text = storeName;
            // Long names get a smaller font so they still fit on the board.
            var length = storeName.Length;
            m_Name.style.fontSize = length > 18 ? m_FontSize * 0.62f : length > 12 ? m_FontSize * 0.8f : m_FontSize;
            if (m_Fonts != null)
                m_Fonts.Apply(m_Name);
        }
    }
}
