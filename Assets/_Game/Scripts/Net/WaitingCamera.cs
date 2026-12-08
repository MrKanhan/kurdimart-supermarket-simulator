using UnityEngine;

namespace KurdiMart.Net
{
    /// <summary>
    /// Scene camera that shows the store while this device has no player yet (starting, joining,
    /// reconnecting). It switches itself off as soon as the local player's own camera takes over.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class WaitingCamera : MonoBehaviour
    {
        Camera m_Camera;
        AudioListener m_Listener;

        void Awake()
        {
            m_Camera = GetComponent<Camera>();
            m_Listener = GetComponent<AudioListener>();
        }

        void OnEnable()
        {
            NetworkPlayer.LocalChanged += OnLocalChanged;
            OnLocalChanged(NetworkPlayer.Local);
        }

        void OnDisable() => NetworkPlayer.LocalChanged -= OnLocalChanged;

        void OnLocalChanged(NetworkPlayer player)
        {
            var show = player == null;
            m_Camera.enabled = show;
            if (m_Listener != null)
                m_Listener.enabled = show;
        }
    }
}
