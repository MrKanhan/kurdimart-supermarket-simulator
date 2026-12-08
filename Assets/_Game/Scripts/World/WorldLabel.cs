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

        static readonly List<WorldLabel> s_All = new List<WorldLabel>();

        public static IReadOnlyList<WorldLabel> All => s_All;

        public float MaxDistance => m_MaxDistance;
        public bool Highlight => m_Highlight;
        public bool CheckOcclusion => m_CheckOcclusion;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        void OnEnable() => s_All.Add(this);

        void OnDisable() => s_All.Remove(this);

        public string GetText() => m_Number > 0 ? Loc.Format(m_Key, m_Number) : Loc.Get(m_Key);
    }
}
