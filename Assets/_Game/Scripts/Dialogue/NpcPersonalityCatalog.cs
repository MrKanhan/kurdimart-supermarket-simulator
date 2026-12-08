using System;
using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.Dialogue
{
    /// <summary>All NPC personalities plus the name pools (en / ar / ckb spelling) for generated profiles.</summary>
    [CreateAssetMenu(menuName = "KurdiMart/NPC Personality Catalog", fileName = "NpcPersonalities")]
    public sealed class NpcPersonalityCatalog : ScriptableObject
    {
        [Serializable]
        public struct NpcName
        {
            public bool Female;
            public string En;
            public string Ar;
            public string Ckb;

            public string Display
            {
                get
                {
                    switch (Loc.CurrentCode)
                    {
                        case "ar": return string.IsNullOrEmpty(Ar) ? En : Ar;
                        case "ckb": return string.IsNullOrEmpty(Ckb) ? En : Ckb;
                        default: return En;
                    }
                }
            }
        }

        [SerializeField] NpcPersonality[] m_Personalities;
        [SerializeField] NpcName[] m_Names;

        public NpcPersonality[] Personalities => m_Personalities;
        public NpcName[] Names => m_Names;

        static NpcPersonalityCatalog s_Current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Current = null;

        public static NpcPersonalityCatalog Current => s_Current;

        public static void Register(NpcPersonalityCatalog catalog)
        {
            if (catalog != null)
                s_Current = catalog;
        }

#if UNITY_EDITOR
        public void EditorSet(NpcPersonality[] personalities, NpcName[] names)
        {
            m_Personalities = personalities;
            m_Names = names;
        }
#endif
    }
}
