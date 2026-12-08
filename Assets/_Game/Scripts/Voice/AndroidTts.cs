#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.Voice
{
    /// <summary>
    /// Android text-to-speech through the phone's own engine (android.speech.tts.TextToSpeech,
    /// usually "Speech Services by Google", free and offline once the language data is installed).
    /// The engine speaks directly; NPCs sound different through pitch and speed. Lines queue up so
    /// two NPCs never talk over each other.
    /// Android 11+ needs the TTS_SERVICE &lt;queries&gt; entry, added by KMAndroidManifestPatch.
    /// </summary>
    sealed class AndroidTts : ITtsBackend
    {
        const int k_Success = 0;
        const int k_QueueAdd = 1;

        sealed class InitListener : AndroidJavaProxy
        {
            readonly AndroidTts m_Owner;

            public InitListener(AndroidTts owner) : base("android.speech.tts.TextToSpeech$OnInitListener") => m_Owner = owner;

            // Called on the Android UI thread.
            public void onInit(int status) => m_Owner.m_Status = status == k_Success ? 1 : -1;
        }

        readonly AndroidJavaObject m_Tts;
        readonly List<TtsVoice> m_Voices = new List<TtsVoice>();
        readonly Dictionary<string, bool> m_Supported = new Dictionary<string, bool>();
        volatile int m_Status;
        ulong m_LastSpeaker;
        string m_CurrentLanguage;
        bool m_Logged;

        public AndroidTts()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                m_Tts = new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, new InitListener(this));
            }
        }

        public bool Ready => m_Status == 1;

        public IReadOnlyList<TtsVoice> Voices => m_Voices;

        public bool Supports(string language)
        {
            if (!Ready || language == "ckb")
                return false;
            if (m_Supported.TryGetValue(language, out var supported))
                return supported;
            try
            {
                using (var locale = new AndroidJavaObject("java.util.Locale", language))
                {
                    // LANG_AVAILABLE (0) and better are >= 0; MISSING_DATA / NOT_SUPPORTED are negative.
                    supported = m_Tts.Call<int>("isLanguageAvailable", locale) >= 0;
                }
            }
            catch (AndroidJavaException e)
            {
                Debug.LogWarning("[Voice] Android TTS language check failed: " + e.Message);
                supported = false;
            }
            m_Supported[language] = supported;
            if (supported)
                m_Voices.Add(new TtsVoice { Id = "android-" + language, Name = "Android " + language, Language = language, Gender = VoiceGender.Unknown });
            return supported;
        }

        public void Speak(TtsRequest request)
        {
            if (!Ready || string.IsNullOrWhiteSpace(request.Text))
                return;
            try
            {
                if (request.Language != m_CurrentLanguage)
                {
                    // setLanguage can load a voice, so only call it when the language changes.
                    using (var locale = new AndroidJavaObject("java.util.Locale", request.Language))
                        m_Tts.Call<int>("setLanguage", locale);
                    m_CurrentLanguage = request.Language;
                }
                using (var bundle = new AndroidJavaObject("android.os.Bundle"))
                {
                    m_Tts.Call<int>("setPitch", Mathf.Clamp(request.Pitch, 0.5f, 2f));
                    m_Tts.Call<int>("setSpeechRate", Mathf.Clamp(request.Rate, 0.5f, 2f));
                    m_Tts.Call<int>("speak", request.Text, k_QueueAdd, bundle, "npc" + request.SpeakerId);
                }
                m_LastSpeaker = request.SpeakerId;
            }
            catch (AndroidJavaException e)
            {
                if (!m_Logged)
                    Debug.LogWarning("[Voice] Android TTS failed: " + e.Message);
                m_Logged = true;
            }
        }

        public bool IsSpeaking(ulong speakerId) => Ready && m_LastSpeaker == speakerId && m_Tts.Call<bool>("isSpeaking");

        public void Stop(ulong speakerId)
        {
            if (Ready && m_LastSpeaker == speakerId)
                m_Tts.Call<int>("stop");
        }

        public void Update()
        {
        }

        public void Dispose()
        {
            try
            {
                m_Tts?.Call("shutdown");
            }
            catch (AndroidJavaException)
            {
            }
            m_Tts?.Dispose();
        }
    }
}
#endif
