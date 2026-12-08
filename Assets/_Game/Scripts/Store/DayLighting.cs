using KurdiMart.Economy;
using UnityEngine;

namespace KurdiMart.Store
{
    /// <summary>
    /// Moves the sun with the store clock (08:00 morning to 22:00 night) and crossfades the HDRI sky,
    /// reflections, ambient light and fog from day to sunset to night. Runs on every device from the
    /// synced time.
    /// </summary>
    public sealed class DayLighting : MonoBehaviour
    {
        [SerializeField] Light m_Sun;
        [SerializeField] Gradient m_SunColor;
        [SerializeField] AnimationCurve m_SunIntensity = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        [SerializeField] float m_MaxIntensity = 1.35f;
        [SerializeField] float m_SunYaw = -35f;
        [Tooltip("Lights that switch on in the evening (street lamps, shop sign).")]
        [SerializeField] Light[] m_NightLights;

        [Header("Sky (material with the KurdiMart/SkyBlend shader)")]
        [SerializeField] Material m_Sky;
        [SerializeField] Cubemap m_DaySky;
        [SerializeField] Cubemap m_SunsetSky;
        [SerializeField] Cubemap m_NightSky;
        [SerializeField] float m_DayExposure = 1f;
        [SerializeField] float m_SunsetExposure = 1f;
        [SerializeField] float m_NightExposure = 0.6f;

        [Header("Ambient (sky, equator, ground) and fog per phase")]
        [SerializeField] Color[] m_DayAmbient = { new Color(0.72f, 0.80f, 0.92f), new Color(0.62f, 0.64f, 0.62f), new Color(0.38f, 0.36f, 0.32f) };
        [SerializeField] Color[] m_SunsetAmbient = { new Color(0.62f, 0.52f, 0.52f), new Color(0.58f, 0.44f, 0.36f), new Color(0.28f, 0.22f, 0.20f) };
        [SerializeField] Color[] m_NightAmbient = { new Color(0.10f, 0.13f, 0.22f), new Color(0.08f, 0.09f, 0.13f), new Color(0.05f, 0.05f, 0.06f) };
        [SerializeField] Color m_DayFog = new Color(0.80f, 0.87f, 0.95f);
        [SerializeField] Color m_SunsetFog = new Color(0.80f, 0.62f, 0.50f);
        [SerializeField] Color m_NightFog = new Color(0.05f, 0.07f, 0.12f);

        static readonly int s_TexA = Shader.PropertyToID("_TexA");
        static readonly int s_TexB = Shader.PropertyToID("_TexB");
        static readonly int s_Blend = Shader.PropertyToID("_Blend");
        static readonly int s_Exposure = Shader.PropertyToID("_Exposure");

        int m_LastMinute = -1;
        Material m_SkyInstance;
        Texture m_Reflection;

        void Awake()
        {
            if (m_Sky != null)
            {
                // Work on a copy so Play mode never changes the saved material.
                m_SkyInstance = new Material(m_Sky);
                RenderSettings.skybox = m_SkyInstance;
            }
        }

        void OnDestroy()
        {
            if (m_SkyInstance != null)
                Destroy(m_SkyInstance);
        }

        void Update()
        {
            var state = StoreState.Instance;
            var minute = state != null ? state.Minute : StoreState.OpenMinute;
            if (minute == m_LastMinute || m_Sun == null)
                return;
            m_LastMinute = minute;
            Apply(minute / 60f);
        }

        /// <summary>Sets the light for a clock time (hours, e.g. 13.5 = 13:30).</summary>
        public void Apply(float hour)
        {
            // Sunrise 6:00, noon 13:00, sunset 20:00.
            var day01 = Mathf.InverseLerp(6f, 20f, hour);
            var elevation = Mathf.Sin(day01 * Mathf.PI) * 62f;
            m_Sun.transform.rotation = Quaternion.Euler(Mathf.Max(-8f, elevation), m_SunYaw + (day01 - 0.5f) * 140f, 0f);

            var light01 = Mathf.Clamp01(Mathf.Sin(day01 * Mathf.PI) * 1.6f);
            m_Sun.intensity = m_MaxIntensity * m_SunIntensity.Evaluate(light01);
            if (m_SunColor != null)
                m_Sun.color = m_SunColor.Evaluate(1f - light01);

            // Phase pair (a -> b) and blend: day until 17:00, sunset at 19:00, night from 21:00 to 5:00.
            Phase a, b;
            float t;
            if (hour >= 21f || hour < 5f) { a = Phase.Night; b = Phase.Night; t = 0f; }
            else if (hour < 6.5f) { a = Phase.Night; b = Phase.Sunset; t = Mathf.InverseLerp(5f, 6.5f, hour); }
            else if (hour < 8f) { a = Phase.Sunset; b = Phase.Day; t = Mathf.InverseLerp(6.5f, 8f, hour); }
            else if (hour < 17f) { a = Phase.Day; b = Phase.Day; t = 0f; }
            else if (hour < 19f) { a = Phase.Day; b = Phase.Sunset; t = Mathf.InverseLerp(17f, 19f, hour); }
            else { a = Phase.Sunset; b = Phase.Night; t = Mathf.InverseLerp(19f, 21f, hour); }
            t = Mathf.SmoothStep(0f, 1f, t);

            ApplySky(a, b, t);
            RenderSettings.ambientSkyColor = Color.Lerp(Ambient(a)[0], Ambient(b)[0], t);
            RenderSettings.ambientEquatorColor = Color.Lerp(Ambient(a)[1], Ambient(b)[1], t);
            RenderSettings.ambientGroundColor = Color.Lerp(Ambient(a)[2], Ambient(b)[2], t);
            RenderSettings.fogColor = Color.Lerp(Fog(a), Fog(b), t);

            var night = hour >= 19.5f || hour < 6f;
            if (m_NightLights != null)
            {
                foreach (var light in m_NightLights)
                {
                    if (light != null)
                        light.enabled = night;
                }
            }
        }

        enum Phase { Day, Sunset, Night }

        void ApplySky(Phase a, Phase b, float t)
        {
            if (m_SkyInstance == null)
                return;
            var skyA = Sky(a);
            var skyB = Sky(b);
            m_SkyInstance.SetTexture(s_TexA, skyA);
            m_SkyInstance.SetTexture(s_TexB, skyB);
            m_SkyInstance.SetFloat(s_Blend, t);
            m_SkyInstance.SetFloat(s_Exposure, Mathf.Lerp(Exposure(a), Exposure(b), t));

            // Reflections follow the sky that is more visible.
            var reflection = t < 0.5f ? skyA : skyB;
            if (reflection != null && reflection != m_Reflection)
            {
                m_Reflection = reflection;
                RenderSettings.customReflectionTexture = reflection;
                RenderSettings.reflectionIntensity = (t < 0.5f ? a : b) == Phase.Night ? 0.35f : 1f;
            }
        }

        Cubemap Sky(Phase phase) => phase switch
        {
            Phase.Sunset => m_SunsetSky != null ? m_SunsetSky : m_DaySky,
            Phase.Night => m_NightSky != null ? m_NightSky : m_DaySky,
            _ => m_DaySky
        };

        float Exposure(Phase phase) => phase switch
        {
            Phase.Sunset => m_SunsetExposure,
            Phase.Night => m_NightExposure,
            _ => m_DayExposure
        };

        Color[] Ambient(Phase phase) => phase switch
        {
            Phase.Sunset => m_SunsetAmbient,
            Phase.Night => m_NightAmbient,
            _ => m_DayAmbient
        };

        Color Fog(Phase phase) => phase switch
        {
            Phase.Sunset => m_SunsetFog,
            Phase.Night => m_NightFog,
            _ => m_DayFog
        };
    }
}
