using System;
using UnityEngine;

namespace KurdiMart.Voice
{
    /// <summary>
    /// The player's voice input for NPC chat: Whisper (offline) on Windows, the phone's speech
    /// recognizer on Android. English and Arabic only; Kurdish Sorani players type.
    /// The mic button calls Toggle: start, stop and recognize, or start the one-time download.
    /// </summary>
    public sealed class SpeechInput : MonoBehaviour
    {
        static SpeechInput s_Instance;

        ISpeechBackend m_Backend;

        public static SpeechInput Instance => s_Instance;

        /// <summary>The recognized words, ready to send to the NPC.</summary>
        public static event Action<string> Recognized;

        /// <summary>A localization key that explains why voice input failed.</summary>
        public static event Action<string> Failed;

        public static SpeechState State =>
            s_Instance != null && s_Instance.m_Backend != null ? s_Instance.m_Backend.State : SpeechState.Unavailable;

        public static float Progress => s_Instance?.m_Backend?.Progress ?? 0f;

        public static bool Supports(string language) =>
            s_Instance != null && s_Instance.m_Backend != null && s_Instance.m_Backend.Supports(language);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Instance != null)
                return;
            var go = new GameObject("SpeechInput");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<SpeechInput>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Recognized = null;
            Failed = null;
        }

        void Awake()
        {
            try
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                m_Backend = new WhisperSpeech();
#elif UNITY_ANDROID && !UNITY_EDITOR
                m_Backend = new AndroidSpeech();
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] Voice input is not available: " + e.Message);
                m_Backend = null;
            }
            if (m_Backend == null)
                return;
            m_Backend.Recognized += text => Recognized?.Invoke(text);
            m_Backend.Failed += key => Failed?.Invoke(key);
        }

        void Update() => m_Backend?.Update();

        void OnDestroy()
        {
            m_Backend?.Dispose();
            m_Backend = null;
            if (s_Instance == this)
                s_Instance = null;
        }

        /// <summary>The mic button: start listening, or stop and recognize, or start the download.</summary>
        public static void Toggle(string language)
        {
            var backend = s_Instance?.m_Backend;
            if (backend == null)
                return;
            switch (backend.State)
            {
                case SpeechState.NeedsDownload:
                    backend.Download();
                    break;
                case SpeechState.Idle:
                    backend.StartListening(language);
                    break;
                case SpeechState.Listening:
                    backend.StopListening();
                    break;
            }
        }

        /// <summary>Stops listening without sending anything (the chat closed).</summary>
        public static void Cancel() => s_Instance?.m_Backend?.Cancel();
    }
}
