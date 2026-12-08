using KurdiMart.Economy;
using UnityEngine;

namespace KurdiMart.Store
{
    /// <summary>
    /// Moves the sun and dims the sky with the store clock (08:00 morning to 22:00 night).
    /// Runs on every device from the synced time.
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

        Color m_AmbientSky;
        Color m_AmbientEquator;
        Color m_AmbientGround;
        int m_LastMinute = -1;

        void Awake()
        {
            m_AmbientSky = RenderSettings.ambientSkyColor;
            m_AmbientEquator = RenderSettings.ambientEquatorColor;
            m_AmbientGround = RenderSettings.ambientGroundColor;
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

        void Apply(float hour)
        {
            // Sunrise 6:00, noon 13:00, sunset 20:00.
            var day01 = Mathf.InverseLerp(6f, 20f, hour);
            var elevation = Mathf.Sin(day01 * Mathf.PI) * 62f;
            m_Sun.transform.rotation = Quaternion.Euler(Mathf.Max(-8f, elevation), m_SunYaw + (day01 - 0.5f) * 140f, 0f);

            var light01 = Mathf.Clamp01(Mathf.Sin(day01 * Mathf.PI) * 1.6f);
            m_Sun.intensity = m_MaxIntensity * m_SunIntensity.Evaluate(light01);
            if (m_SunColor != null)
                m_Sun.color = m_SunColor.Evaluate(1f - light01);

            var ambient = Mathf.Lerp(0.18f, 1f, light01);
            RenderSettings.ambientSkyColor = m_AmbientSky * ambient;
            RenderSettings.ambientEquatorColor = m_AmbientEquator * ambient;
            RenderSettings.ambientGroundColor = m_AmbientGround * ambient;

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
    }
}
