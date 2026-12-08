using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.Dialogue
{
    /// <summary>
    /// A kind of NPC: how they talk (sent to the AI) and how they behave in the store.
    /// Generated from ScriptableObjects/Source/npc_personalities.tsv by KurdiMart > Build NPC Personalities.
    /// </summary>
    [CreateAssetMenu(menuName = "KurdiMart/NPC Personality", fileName = "NpcPersonality")]
    public sealed class NpcPersonality : ScriptableObject
    {
        [SerializeField] string m_Id;
        [Tooltip("Who they are, in English (goes into the AI prompt).")]
        [SerializeField, TextArea] string m_Description;
        [Tooltip("How they joke, in English (goes into the AI prompt).")]
        [SerializeField, TextArea] string m_HumorStyle;
        [SerializeField] string m_LabelEn;
        [SerializeField] string m_LabelAr;
        [SerializeField] string m_LabelCkb;
        [Tooltip("0 = calm, 1 = explodes at the smallest thing. Shortens patience and makes complaints likelier.")]
        [SerializeField, Range(0f, 1f)] float m_Temper = 0.5f;
        [Tooltip("Multiplies the customer's patience in the queue.")]
        [SerializeField, Range(0.3f, 2f)] float m_PatienceMultiplier = 1f;
        [Tooltip("Chance to leave a tip after good service (pre-written mode; the AI decides itself).")]
        [SerializeField, Range(0f, 1f)] float m_TipChance = 0.1f;
        [SerializeField] Vector2Int m_AgeRange = new Vector2Int(20, 60);

        public string Id => m_Id;
        public string Description => m_Description;
        public string HumorStyle => m_HumorStyle;
        public float Temper => m_Temper;
        public float PatienceMultiplier => m_PatienceMultiplier;
        public float TipChance => m_TipChance;
        public Vector2Int AgeRange => m_AgeRange;

        public string DisplayLabel
        {
            get
            {
                switch (Loc.CurrentCode)
                {
                    case "ar": return string.IsNullOrEmpty(m_LabelAr) ? m_LabelEn : m_LabelAr;
                    case "ckb": return string.IsNullOrEmpty(m_LabelCkb) ? m_LabelEn : m_LabelCkb;
                    default: return m_LabelEn;
                }
            }
        }

#if UNITY_EDITOR
        public void EditorSet(string id, string description, string humor, string en, string ar, string ckb,
            float temper, float patience, float tip, Vector2Int ages)
        {
            m_Id = id;
            m_Description = description;
            m_HumorStyle = humor;
            m_LabelEn = en;
            m_LabelAr = ar;
            m_LabelCkb = ckb;
            m_Temper = temper;
            m_PatienceMultiplier = patience;
            m_TipChance = tip;
            m_AgeRange = ages;
        }
#endif
    }
}
