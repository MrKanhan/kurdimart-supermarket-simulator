using System.Collections.Generic;
using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.World
{
    /// <summary>
    /// A localized floating label in the world (store names, "Plot 3 - For sale").
    /// Drawn by the HUD's WorldLabelOverlay with UI Toolkit so Kurdish/Arabic text is shaped correctly.
    /// </summary>
    public sealed class WorldLabel : MonoBehaviour
    {
        [Tooltip("Key in the UI localization table.")]
        [SerializeField] string m_Key;
        [Tooltip("Inserted into {0} of the text when greater than 0.")]
        [SerializeField] int m_Number;
        [SerializeField] float m_MaxDistance = 45f;
        [Tooltip("Uses the highlighted (green) label style.")]
        [SerializeField] bool m_Highlight;
        [Tooltip("Hide the label when a wall is between it and the camera.")]
        [SerializeField] bool m_CheckOcclusion = true;
        [Tooltip("Extra USS class for the label (e.g. price-tag, name-tag, bubble).")]
        [SerializeField] string m_StyleClass;
        [Tooltip("Only show the label when the camera is in front of it (local +z), e.g. shelf price tags.")]
        [SerializeField] bool m_FrontOnly;

        string m_Text;

        static readonly List<WorldLabel> s_All = new List<WorldLabel>();

        public static IReadOnlyList<WorldLabel> All => s_All;

        /// <summary>Grows whenever a label is added or removed.</summary>
        public static int SetVersion { get; private set; }

        public float MaxDistance => m_MaxDistance;
        public bool Highlight => m_Highlight;
        public bool CheckOcclusion => m_CheckOcclusion;
        public string StyleClass => m_StyleClass;
        public bool FrontOnly => m_FrontOnly;

        /// <summary>Grows every time the text changes, so the overlay knows when to update the label.</summary>
        public int Version { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_All.Clear();
            SetVersion = 0;
        }

        void OnEnable()
        {
            s_All.Add(this);
            SetVersion++;
        }

        void OnDisable()
        {
            s_All.Remove(this);
            SetVersion++;
        }

        /// <summary>Shows this exact text instead of the localized key (null goes back to the key).</summary>
        public void SetText(string text)
        {
            if (m_Text == text)
                return;
            m_Text = text;
            Version++;
        }

        /// <summary>Changes the localized key (and number) of the label.</summary>
        public void SetKey(string key, int number = 0)
        {
            m_Text = null;
            m_Key = key;
            m_Number = number;
            Version++;
        }

        /// <summary>Grows when the style class changes.</summary>
        public int StyleVersion { get; private set; }

        public void SetStyleClass(string styleClass)
        {
            if (m_StyleClass == styleClass)
                return;
            m_StyleClass = styleClass;
            StyleVersion++;
        }

        public void Configure(float maxDistance, bool checkOcclusion, string styleClass)
        {
            m_MaxDistance = maxDistance;
            m_CheckOcclusion = checkOcclusion;
            m_StyleClass = styleClass;
        }

        public string GetText()
        {
            if (m_Text != null)
                return m_Text;
            if (string.IsNullOrEmpty(m_Key))
                return string.Empty;
            return m_Number > 0 ? Loc.Format(m_Key, m_Number) : Loc.Get(m_Key);
        }
    }
}
