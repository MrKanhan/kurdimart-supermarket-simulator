using UnityEngine;

namespace KurdiMart.Customers
{
    /// <summary>
    /// The customer's body. With a CharacterLibrary it shows a realistic Rocketbox avatar chosen from
    /// the seed (matching the profile's gender) with idle/walk/talk/emotion animations, a talking jaw
    /// (face blendshapes) and blinking. Without one it falls back to the simple placeholder body
    /// (random skin, clothes, Kurdish sash or jamana head wrap, swinging limbs).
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
        [Header("Realistic avatar")]
        [SerializeField] CharacterLibrary m_Library;
        [SerializeField] Transform m_AvatarRoot;
        [Tooltip("The placeholder body, hidden when a realistic avatar is shown.")]
        [SerializeField] GameObject m_PlaceholderBody;

        static readonly int s_Speed = Animator.StringToHash("Speed");
        static readonly int s_EmotionParam = Animator.StringToHash("Emotion");
        static readonly int s_Talking = Animator.StringToHash("Talking");
        static readonly int s_Waiting = Animator.StringToHash("Waiting");
        static readonly int s_Take = Animator.StringToHash("Take");
        static readonly int s_MoveScale = Animator.StringToHash("MoveScale");

        // Speed (m/s) at which the Rocketbox walk clips move their feet, measured from their root motion.
        const float k_MaleWalkSpeed = 1.0f;
        const float k_FemaleWalkSpeed = 1.16f;

        GameObject m_Avatar;
        GameObject m_AvatarPrefab;
        Animator m_Animator;
        SkinnedMeshRenderer m_Face;
        int m_JawShape = -1;
        int m_BlinkLeft = -1;
        int m_BlinkRight = -1;
        float m_TalkUntil;
        float m_NextBlink;
        float m_BlinkTime = -1f;
        float m_NoiseSeed;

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
        float m_WalkSpeed = k_MaleWalkSpeed;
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
            /// <summary>Gender of the NPC (realistic avatar, name and voice all follow it).</summary>
            public bool Female;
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
            // Drawn last so the earlier rolls (and old saves' looks) stay the same.
            roll.Female = roll.Headwear == k_Scarf || random.NextDouble() < 0.4;
            return roll;
        }

        public void Apply(int seed) => Apply(seed, false);

        void Apply(int seed, bool staff)
        {
            var roll = RollFor(seed);
            if (ShowAvatar(roll, seed, staff))
                return;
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
            Apply(seed, true);
            if (m_Avatar != null)
                return;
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

        /// <summary>The NPC is saying something for this long (talk gestures and a moving jaw).</summary>
        public void Talk(float seconds) => m_TalkUntil = Time.time + Mathf.Min(seconds, 6f);

        /// <summary>Plays the "take something" arm motion (picking an item, handing over money).</summary>
        public void PlayTake()
        {
            if (m_Animator != null)
                m_Animator.SetTrigger(s_Take);
        }

        /// <summary>Standing in a queue: a bored waiting pose instead of the plain idle.</summary>
        public void SetWaiting(bool waiting)
        {
            if (m_Animator != null)
                m_Animator.SetBool(s_Waiting, waiting);
        }

        bool ShowAvatar(Roll roll, int seed, bool staff)
        {
            var prefab = m_Library != null ? m_Library.Pick(roll.Female, staff, seed) : null;
            m_WalkSpeed = roll.Female ? k_FemaleWalkSpeed : k_MaleWalkSpeed;
            if (prefab == null || m_AvatarRoot == null)
                return false;
            if (m_AvatarPrefab != prefab)
            {
                if (m_Avatar != null)
                    Destroy(m_Avatar);
                m_Avatar = Instantiate(prefab, m_AvatarRoot);
                m_Avatar.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                m_AvatarPrefab = prefab;
                m_Animator = m_Avatar.GetComponentInChildren<Animator>();
                FindFace();
            }
            if (m_PlaceholderBody != null)
                m_PlaceholderBody.SetActive(false);
            // A little height variety (+/- 4 %).
            var scale = 0.96f + (roll.Height - 0.92f) / 0.16f * 0.08f;
            m_Avatar.transform.localScale = Vector3.one * scale;
            transform.localScale = Vector3.one;
            m_LastPosition = transform.position;
            m_NextBlink = Time.time + Random.Range(1f, 4f);
            m_NoiseSeed = (seed & 1023) * 0.37f;
            return true;
        }

        void FindFace()
        {
            m_Face = null;
            m_JawShape = m_BlinkLeft = m_BlinkRight = -1;
            foreach (var skinned in m_Avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skinned.sharedMesh;
                if (mesh == null || mesh.blendShapeCount == 0)
                    continue;
                for (var i = 0; i < mesh.blendShapeCount; i++)
                {
                    var name = mesh.GetBlendShapeName(i);
                    if (m_JawShape < 0 && name.Contains("JawOpen"))
                        m_JawShape = i;
                    else if (m_BlinkLeft < 0 && name.Contains("EyeBlink") && (name.Contains("Left") || name.EndsWith("_L")))
                        m_BlinkLeft = i;
                    else if (m_BlinkRight < 0 && name.Contains("EyeBlink") && (name.Contains("Right") || name.EndsWith("_R")))
                        m_BlinkRight = i;
                }
                if (m_JawShape >= 0)
                {
                    m_Face = skinned;
                    return;
                }
            }
        }

        void AnimateAvatar(bool talking)
        {
            if (m_Animator != null)
            {
                m_Animator.SetFloat(s_Speed, m_Speed);
                // Match the step rate to the real speed so the feet don't slide.
                m_Animator.SetFloat(s_MoveScale, m_Speed > 0.25f ? Mathf.Clamp(m_Speed / m_WalkSpeed, 0.6f, 1.8f) : 1f);
                m_Animator.SetInteger(s_EmotionParam, (int)m_Emotion);
                m_Animator.SetBool(s_Talking, talking);
            }
            if (m_Face == null)
                return;

            // Jaw: a syllable-like open/close while talking.
            var jaw = talking ? Mathf.Clamp01(Mathf.PerlinNoise(Time.time * 9f, m_NoiseSeed) * 1.6f - 0.25f) * 55f : 0f;
            if (m_Emotion == CustomerEmotion.Laughing && talking)
                jaw = Mathf.Max(jaw, 35f + Mathf.Sin(Time.time * 16f) * 15f);
            m_Face.SetBlendShapeWeight(m_JawShape, Mathf.Lerp(m_Face.GetBlendShapeWeight(m_JawShape), jaw, Time.deltaTime * 18f));

            // Blink every few seconds (0.15 s).
            if (m_BlinkLeft >= 0)
            {
                if (m_BlinkTime < 0f && Time.time >= m_NextBlink)
                    m_BlinkTime = 0f;
                var blink = 0f;
                if (m_BlinkTime >= 0f)
                {
                    m_BlinkTime += Time.deltaTime;
                    blink = Mathf.Sin(Mathf.Clamp01(m_BlinkTime / 0.15f) * Mathf.PI) * 100f;
                    if (m_BlinkTime >= 0.15f)
                    {
                        m_BlinkTime = -1f;
                        m_NextBlink = Time.time + Random.Range(2.5f, 5.5f);
                    }
                }
                m_Face.SetBlendShapeWeight(m_BlinkLeft, blink);
                if (m_BlinkRight >= 0)
                    m_Face.SetBlendShapeWeight(m_BlinkRight, blink);
            }
        }

        void LateUpdate()
        {
            var position = transform.position;
            var delta = position - m_LastPosition;
            delta.y = 0f;
            m_LastPosition = position;
            var speed = Time.deltaTime > 0f ? delta.magnitude / Time.deltaTime : 0f;
            m_Speed = Mathf.Lerp(m_Speed, speed, Time.deltaTime * 8f);

            if (m_Avatar != null)
            {
                AnimateAvatar(Time.time < m_TalkUntil);
                if (m_Bubble != null)
                    m_Bubble.SetStyleClass(s_EmotionClasses[(int)m_Emotion]);
                return;
            }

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
