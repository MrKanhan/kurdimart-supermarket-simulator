using UnityEngine;

namespace KurdiMart.Customers
{
    /// <summary>
    /// Placeholder customer body until the realistic characters (Phase 7 / art pass): random skin,
    /// clothes and headwear (including Kurdish clothing such as the shal-u-shapik sash and the
    /// jamana head wrap), a simple walk swing and an emotion color on the bubble.
    /// </summary>
    public sealed class CustomerLook : MonoBehaviour
    {
        [SerializeField] Renderer[] m_Skin;
        [SerializeField] Renderer[] m_Top;
        [SerializeField] Renderer[] m_Bottom;
        [SerializeField] Renderer[] m_Hair;
        [SerializeField] GameObject[] m_Headwear;
        [SerializeField] GameObject m_Sash;
        [SerializeField] Transform m_LeftLeg;
        [SerializeField] Transform m_RightLeg;
        [SerializeField] Transform m_LeftArm;
        [SerializeField] Transform m_RightArm;
        [SerializeField] Transform m_Body;
        [SerializeField] World.WorldLabel m_Bubble;

        static readonly Color[] s_SkinTones =
        {
            new Color(0.96f, 0.80f, 0.69f), new Color(0.89f, 0.70f, 0.55f), new Color(0.80f, 0.60f, 0.45f),
            new Color(0.67f, 0.48f, 0.34f), new Color(0.52f, 0.36f, 0.25f)
        };

        static readonly Color[] s_Clothes =
        {
            new Color(0.20f, 0.24f, 0.30f), new Color(0.55f, 0.47f, 0.36f), new Color(0.12f, 0.33f, 0.52f), new Color(0.48f, 0.12f, 0.15f),
            new Color(0.85f, 0.85f, 0.82f), new Color(0.25f, 0.40f, 0.25f), new Color(0.62f, 0.55f, 0.45f), new Color(0.15f, 0.15f, 0.16f),
            new Color(0.70f, 0.30f, 0.45f), new Color(0.35f, 0.55f, 0.70f)
        };

        static readonly Color[] s_HairColors =
        {
            new Color(0.08f, 0.06f, 0.05f), new Color(0.18f, 0.12f, 0.08f), new Color(0.35f, 0.24f, 0.15f), new Color(0.55f, 0.55f, 0.55f)
        };

        static readonly string[] s_EmotionClasses = { "bubble--neutral", "bubble--happy", "bubble--angry", "bubble--confused", "bubble--laughing" };

        Vector3 m_LastPosition;
        float m_Phase;
        float m_Speed;
        CustomerEmotion m_Emotion;

        /// <summary>Headwear slots built by KMSceneBuilder: cap, jamana, scarf.</summary>
        public const int HeadwearCount = 3;
        const int k_Scarf = 2;

        /// <summary>The random look for a seed. Shared with NpcProfile so a name fits the body.</summary>
        public struct Roll
        {
            public Color Skin;
            public bool Traditional;
            public Color Top;
            public Color Bottom;
            public Color Hair;
            public int Headwear;
            public float Height;

            /// <summary>Placeholder bodies are unisex; a headscarf marks a woman until the Phase 7 characters.</summary>
            public bool Female => Headwear == k_Scarf;
        }

        public static Roll RollFor(int seed)
        {
            var random = new System.Random(seed);
            var roll = new Roll();
            roll.Skin = s_SkinTones[random.Next(s_SkinTones.Length)];
            roll.Traditional = random.NextDouble() < 0.3;
            roll.Top = s_Clothes[random.Next(s_Clothes.Length)];
            // Kurdish suits (shal u shapik) use the same color for jacket and wide trousers.
            roll.Bottom = roll.Traditional ? roll.Top : s_Clothes[random.Next(s_Clothes.Length)];
            roll.Hair = s_HairColors[random.Next(s_HairColors.Length)];
            roll.Headwear = random.Next(-1, HeadwearCount);
            roll.Height = 0.92f + (float)random.NextDouble() * 0.16f;
            return roll;
        }

        public void Apply(int seed)
        {
            var roll = RollFor(seed);
            Tint(m_Skin, roll.Skin);
            Tint(m_Top, roll.Top);
            Tint(m_Bottom, roll.Bottom);
            Tint(m_Hair, roll.Hair);
            if (m_Sash != null)
                m_Sash.SetActive(roll.Traditional);

            if (m_Headwear != null)
            {
                for (var i = 0; i < m_Headwear.Length; i++)
                {
                    if (m_Headwear[i] != null)
                        m_Headwear[i].SetActive(i == roll.Headwear);
                }
            }

            transform.localScale = new Vector3(1f, roll.Height, 1f);
            m_LastPosition = transform.position;
        }

        /// <summary>A staff member: the seed's face, hair and headwear, in the store uniform.</summary>
        public void ApplyUniform(int seed, Color top, Color bottom)
        {
            Apply(seed);
            Tint(m_Top, top);
            Tint(m_Bottom, bottom);
            if (m_Sash != null)
                m_Sash.SetActive(false);
            // Caps and head wraps do not go with the uniform; a headscarf does.
            var roll = RollFor(seed);
            if (m_Headwear != null)
            {
                for (var i = 0; i < m_Headwear.Length; i++)
                {
                    if (m_Headwear[i] != null)
                        m_Headwear[i].SetActive(roll.Female && i == k_Scarf);
                }
            }
        }

        public void SetEmotion(CustomerEmotion emotion) => m_Emotion = emotion;

        void LateUpdate()
        {
            var position = transform.position;
            var delta = position - m_LastPosition;
            delta.y = 0f;
            m_LastPosition = position;
            var speed = Time.deltaTime > 0f ? delta.magnitude / Time.deltaTime : 0f;
            m_Speed = Mathf.Lerp(m_Speed, speed, Time.deltaTime * 8f);

            var walking = Mathf.Clamp01(m_Speed / 1.2f);
            m_Phase += Time.deltaTime * (3f + m_Speed * 3f);
            var swing = Mathf.Sin(m_Phase) * 32f * walking;
            Rotate(m_LeftLeg, swing);
            Rotate(m_RightLeg, -swing);
            Rotate(m_LeftArm, -swing * 0.7f);
            Rotate(m_RightArm, swing * 0.7f);

            if (m_Body != null)
            {
                var bob = Mathf.Abs(Mathf.Sin(m_Phase)) * 0.03f * walking;
                // Angry customers shake a little, laughing ones bounce.
                var mood = m_Emotion == CustomerEmotion.Laughing ? Mathf.Abs(Mathf.Sin(Time.time * 14f)) * 0.03f : 0f;
                m_Body.localPosition = new Vector3(m_Emotion == CustomerEmotion.Angry ? Mathf.Sin(Time.time * 30f) * 0.008f : 0f, bob + mood, 0f);
            }

            if (m_Bubble != null)
                m_Bubble.SetStyleClass(s_EmotionClasses[(int)m_Emotion]);
        }

        static void Rotate(Transform limb, float angle)
        {
            if (limb != null)
                limb.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }

        static void Tint(Renderer[] renderers, Color color)
        {
            if (renderers == null)
                return;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            foreach (var renderer in renderers)
            {
                if (renderer != null)
                    renderer.SetPropertyBlock(block);
            }
        }
    }
}
