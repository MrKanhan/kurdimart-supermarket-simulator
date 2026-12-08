#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using UnityEngine;
using UnityEngine.Android;

namespace KurdiMart.Voice
{
    /// <summary>
    /// Android voice input with the phone's own recognizer (android.speech.SpeechRecognizer,
    /// usually Google). English and Arabic (Iraqi Arabic first, then plain Arabic); it has no
    /// Kurdish Sorani. Android calls back on its UI thread, so every callback is queued and
    /// handled in Update on Unity's main thread.
    /// </summary>
    public sealed class AndroidSpeech : ISpeechBackend
    {
        const string k_Intent = "android.speech.action.RECOGNIZE_SPEECH";
        const int k_ErrorNetworkTimeout = 1;
        const int k_ErrorNetwork = 2;
        const int k_ErrorNoMatch = 7;
        const int k_ErrorSpeechTimeout = 6;
        const int k_ErrorPermissions = 9;
        const int k_ErrorLanguageNotSupported = 12;
        const int k_ErrorLanguageUnavailable = 13;

        readonly AndroidJavaObject m_Activity;
        readonly ConcurrentQueue<Action> m_MainThread = new ConcurrentQueue<Action>();
        readonly bool m_Available;
        AndroidJavaObject m_Recognizer;
        SpeechState m_State;
        string m_Language;
        bool m_TriedFallbackLocale;
        bool m_GotResult;

        public event Action<string> Recognized;
        public event Action<string> Failed;

        public SpeechState State => m_State;
        public float Progress => 0f;

        public AndroidSpeech()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                m_Activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using (var recognizer = new AndroidJavaClass("android.speech.SpeechRecognizer"))
                m_Available = recognizer.CallStatic<bool>("isRecognitionAvailable", m_Activity);
            m_State = m_Available ? SpeechState.Idle : SpeechState.Unavailable;
        }

        public bool Supports(string language) => m_Available && (language == "en" || language == "ar");

        public void Download()
        {
        }

        public void StartListening(string language)
        {
            if (m_State != SpeechState.Idle || !Supports(language))
                return;
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => m_MainThread.Enqueue(() => StartListening(language));
                callbacks.PermissionDenied += _ => m_MainThread.Enqueue(() => Failed?.Invoke("chat.mic_no_permission"));
                Permission.RequestUserPermission(Permission.Microphone, callbacks);
                return;
            }
            m_Language = language;
            m_TriedFallbackLocale = false;
            m_GotResult = false;
            m_State = SpeechState.Listening;
            Listen(LocaleFor(language, false));
        }

        static string LocaleFor(string language, bool fallback) =>
            language == "ar" ? (fallback ? "ar" : "ar-IQ") : "en-US";

        void Listen(string locale)
        {
            RunOnUiThread(() =>
            {
                if (m_Recognizer == null)
                {
                    using (var recognizer = new AndroidJavaClass("android.speech.SpeechRecognizer"))
                        m_Recognizer = recognizer.CallStatic<AndroidJavaObject>("createSpeechRecognizer", m_Activity);
                    m_Recognizer.Call("setRecognitionListener", new Listener(this));
                }
                using (var intent = new AndroidJavaObject("android.content.Intent", k_Intent))
                {
                    intent.Call<AndroidJavaObject>("putExtra", "android.speech.extra.LANGUAGE_MODEL", "free_form").Dispose();
                    intent.Call<AndroidJavaObject>("putExtra", "android.speech.extra.LANGUAGE", locale).Dispose();
                    intent.Call<AndroidJavaObject>("putExtra", "android.speech.extra.LANGUAGE_PREFERENCE", locale).Dispose();
                    intent.Call<AndroidJavaObject>("putExtra", "android.speech.extra.MAX_RESULTS", 1).Dispose();
                    intent.Call<AndroidJavaObject>("putExtra", "android.speech.extra.PARTIAL_RESULTS", false).Dispose();
                    m_Recognizer.Call("startListening", intent);
                }
            });
        }

        public void StopListening()
        {
            if (m_State != SpeechState.Listening)
                return;
            m_State = SpeechState.Recognizing;
            RunOnUiThread(() => m_Recognizer?.Call("stopListening"));
        }

        public void Cancel()
        {
            if (m_State != SpeechState.Listening && m_State != SpeechState.Recognizing)
                return;
            m_State = SpeechState.Idle;
            RunOnUiThread(() => m_Recognizer?.Call("cancel"));
        }

        public void Update()
        {
            while (m_MainThread.TryDequeue(out var action))
                action();
        }

        void RunOnUiThread(Action action)
        {
            m_Activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    m_MainThread.Enqueue(() => OnError(-1, e.Message));
                }
            }));
        }

        void OnResults(string text)
        {
            if (m_State != SpeechState.Listening && m_State != SpeechState.Recognizing)
                return;
            m_GotResult = true;
            m_State = SpeechState.Idle;
            if (string.IsNullOrWhiteSpace(text))
                Failed?.Invoke("chat.mic_not_heard");
            else
                Recognized?.Invoke(text.Trim());
        }

        void OnError(int code, string detail = null)
        {
            if (m_GotResult || (m_State != SpeechState.Listening && m_State != SpeechState.Recognizing))
                return;
            if ((code == k_ErrorLanguageNotSupported || code == k_ErrorLanguageUnavailable) && m_Language == "ar" && !m_TriedFallbackLocale)
            {
                // No Iraqi Arabic on this phone: try plain Arabic once.
                m_TriedFallbackLocale = true;
                Listen(LocaleFor(m_Language, true));
                return;
            }
            if (detail != null)
                Debug.LogWarning("[Voice] Speech recognizer failed: " + detail);
            m_State = SpeechState.Idle;
            Failed?.Invoke(code switch
            {
                k_ErrorNoMatch => "chat.mic_not_heard",
                k_ErrorSpeechTimeout => "chat.mic_not_heard",
                k_ErrorPermissions => "chat.mic_no_permission",
                k_ErrorNetwork => "chat.mic_offline",
                k_ErrorNetworkTimeout => "chat.mic_offline",
                k_ErrorLanguageNotSupported => "chat.mic_unavailable",
                k_ErrorLanguageUnavailable => "chat.mic_unavailable",
                _ => "chat.mic_failed"
            });
        }

        public void Dispose()
        {
            var recognizer = m_Recognizer;
            m_Recognizer = null;
            if (recognizer != null)
            {
                RunOnUiThread(() =>
                {
                    recognizer.Call("destroy");
                    recognizer.Dispose();
                });
            }
        }

        /// <summary>android.speech.RecognitionListener; runs on Android's UI thread.</summary>
        sealed class Listener : AndroidJavaProxy
        {
            readonly AndroidSpeech m_Owner;

            public Listener(AndroidSpeech owner) : base("android.speech.RecognitionListener") => m_Owner = owner;

            public void onReadyForSpeech(AndroidJavaObject parameters) { }
            public void onBeginningOfSpeech() { }
            public void onRmsChanged(float rms) { }
            public void onBufferReceived(byte[] buffer) { }
            public void onEndOfSpeech() { }
            public void onPartialResults(AndroidJavaObject results) { }
            public void onEvent(int type, AndroidJavaObject parameters) { }

            public void onError(int error) => m_Owner.m_MainThread.Enqueue(() => m_Owner.OnError(error));

            public void onResults(AndroidJavaObject results)
            {
                string text = null;
                using (var list = results?.Call<AndroidJavaObject>("getStringArrayList", "results_recognition"))
                {
                    if (list != null && list.Call<int>("size") > 0)
                    {
                        // ArrayList.get returns Object: read it as an object, then as text.
                        using (var first = list.Call<AndroidJavaObject>("get", 0))
                            text = first?.Call<string>("toString");
                    }
                }
                m_Owner.m_MainThread.Enqueue(() => m_Owner.OnResults(text));
            }
        }
    }
}
#endif
