#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using Whisper;
using Whisper.Utils;

namespace KurdiMart.Voice
{
    /// <summary>
    /// Windows voice input with whisper.cpp (whisper.unity, MIT), fully offline after a one-time
    /// download of the multilingual "base" model (8-bit, 78 MB) into the player's data folder.
    /// English and Arabic; Whisper has no Kurdish Sorani.
    /// </summary>
    public sealed class WhisperSpeech : ISpeechBackend
    {
        const string k_ModelFile = "ggml-base-q8_0.bin";
        const string k_ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + k_ModelFile;
        // SHA-256 from the Hugging Face API (lfs.oid), not the CDN ETag.
        const string k_ModelSha256 = "c577b9a86e7e048a0b7eada054f4dd79a56bbfa911fbdacf900ac5b567cbb7d9";
        const int k_SampleRate = 16000;
        const int k_MaxSeconds = 15;
        const float k_MinSeconds = 0.4f;
        const float k_SilenceLevel = 0.012f;
        const float k_StallSeconds = 30f;

        static readonly Regex s_Tags = new Regex(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*", RegexOptions.Compiled);
        static readonly Regex s_Spaces = new Regex(@"\s{2,}", RegexOptions.Compiled);

        readonly string m_ModelPath;
        SpeechState m_State;
        UnityWebRequest m_Download;
        float m_LastProgress;
        float m_LastProgressTime;
        Task<WhisperWrapper> m_Loading;
        WhisperWrapper m_Whisper;
        AudioClip m_Clip;
        string m_Microphone;
        string m_Language;
        float m_StartedAt;
        bool m_Disposed;

        public event Action<string> Recognized;
        public event Action<string> Failed;

        public SpeechState State => m_State;
        public float Progress { get; private set; }

        public WhisperSpeech()
        {
            LogUtils.Level = LogLevel.Warning;
            m_ModelPath = Path.Combine(Application.persistentDataPath, "speech", k_ModelFile);
            m_State = File.Exists(m_ModelPath) ? SpeechState.Idle : SpeechState.NeedsDownload;
        }

        public bool Supports(string language) => language == "en" || language == "ar";

        public void Download()
        {
            if (m_State != SpeechState.NeedsDownload)
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(m_ModelPath));
            var part = m_ModelPath + ".part";
            m_Download = new UnityWebRequest(k_ModelUrl, UnityWebRequest.kHttpVerbGET)
            {
                downloadHandler = new DownloadHandlerFile(part) { removeFileOnAbort = true }
            };
            m_Download.SendWebRequest();
            m_LastProgress = 0f;
            m_LastProgressTime = Time.realtimeSinceStartup;
            Progress = 0f;
            m_State = SpeechState.Downloading;
        }

        public void StartListening(string language)
        {
            if (m_State != SpeechState.Idle || !Supports(language))
                return;
            if (Microphone.devices.Length == 0)
            {
                Failed?.Invoke("chat.mic_no_mic");
                return;
            }
            // Load the model in the background while the player talks.
            if (m_Whisper == null && m_Loading == null)
                m_Loading = LoadModelAsync(m_ModelPath);

            m_Microphone = Microphone.devices[0];
            Microphone.GetDeviceCaps(m_Microphone, out var minFrequency, out var maxFrequency);
            var frequency = maxFrequency == 0 ? k_SampleRate : Mathf.Clamp(k_SampleRate, minFrequency, maxFrequency);
            m_Clip = Microphone.Start(m_Microphone, false, k_MaxSeconds, frequency);
            if (m_Clip == null)
            {
                Failed?.Invoke("chat.mic_no_mic");
                return;
            }
            m_Language = language;
            m_StartedAt = Time.realtimeSinceStartup;
            m_State = SpeechState.Listening;
        }

        public void StopListening()
        {
            if (m_State != SpeechState.Listening)
                return;
            var position = Microphone.GetPosition(m_Microphone);
            if (position <= 0 && !Microphone.IsRecording(m_Microphone))
                position = m_Clip.samples; // The clip filled up and recording stopped on its own.
            Microphone.End(m_Microphone);

            var clip = m_Clip;
            m_Clip = null;
            if (clip == null || position < clip.frequency * k_MinSeconds)
            {
                Finish(null, "chat.mic_not_heard");
                return;
            }

            var samples = new float[position * clip.channels];
            clip.GetData(samples, 0);
            var frequency = clip.frequency;
            var channels = clip.channels;
            UnityEngine.Object.Destroy(clip);

            var loudest = 0f;
            foreach (var sample in samples)
                loudest = Mathf.Max(loudest, Mathf.Abs(sample));
            if (loudest < k_SilenceLevel)
            {
                Finish(null, "chat.mic_not_heard");
                return;
            }

            m_State = SpeechState.Recognizing;
            _ = RecognizeAsync(samples, frequency, channels, m_Language);
        }

        public void Cancel()
        {
            if (m_State == SpeechState.Listening)
            {
                Microphone.End(m_Microphone);
                if (m_Clip != null)
                    UnityEngine.Object.Destroy(m_Clip);
                m_Clip = null;
                m_State = SpeechState.Idle;
            }
        }

        public void Update()
        {
            if (m_State == SpeechState.Downloading)
                UpdateDownload();
            else if (m_State == SpeechState.Listening && Time.realtimeSinceStartup - m_StartedAt >= k_MaxSeconds - 0.1f)
                StopListening();
        }

        void UpdateDownload()
        {
            if (m_Download == null)
                return;
            if (!m_Download.isDone)
            {
                Progress = m_Download.downloadProgress;
                if (Progress > m_LastProgress)
                {
                    m_LastProgress = Progress;
                    m_LastProgressTime = Time.realtimeSinceStartup;
                }
                else if (Time.realtimeSinceStartup - m_LastProgressTime > k_StallSeconds)
                {
                    m_Download.Abort();
                }
                return;
            }

            var ok = m_Download.result == UnityWebRequest.Result.Success;
            if (!ok)
                Debug.LogWarning("[Voice] Speech model download failed: " + m_Download.error);
            m_Download.Dispose();
            m_Download = null;
            if (!ok)
            {
                m_State = SpeechState.NeedsDownload;
                Failed?.Invoke("chat.mic_download_failed");
                return;
            }
            Progress = 1f;
            _ = VerifyAsync();
        }

        async Task VerifyAsync()
        {
            var part = m_ModelPath + ".part";
            var valid = await Task.Run(() => Sha256(part) == k_ModelSha256);
            if (m_Disposed)
                return;
            if (!valid)
            {
                Debug.LogWarning("[Voice] Speech model checksum does not match, deleting it.");
                TryDelete(part);
                m_State = SpeechState.NeedsDownload;
                Failed?.Invoke("chat.mic_download_failed");
                return;
            }
            TryDelete(m_ModelPath);
            File.Move(part, m_ModelPath);
            m_State = SpeechState.Idle;
        }

        static string Sha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        static async Task<WhisperWrapper> LoadModelAsync(string path)
        {
            var parameters = WhisperContextParams.GetDefaultParams();
            // CPU only: the base model is fast enough and this avoids GPU driver trouble.
            parameters.UseGpu = false;
            return await WhisperWrapper.InitFromFileAsync(path, parameters);
        }

        async Task RecognizeAsync(float[] samples, int frequency, int channels, string language)
        {
            string text = null;
            string error = null;
            try
            {
                if (m_Whisper == null)
                {
                    m_Loading ??= LoadModelAsync(m_ModelPath);
                    m_Whisper = await m_Loading;
                    m_Loading = null;
                }
                if (m_Whisper == null)
                {
                    // A broken model file: download it again next time.
                    TryDelete(m_ModelPath);
                    Finish(null, "chat.mic_download_failed", SpeechState.NeedsDownload);
                    return;
                }

                var parameters = WhisperParams.GetDefaultParams();
                parameters.Language = language;
                parameters.Translate = false;
                parameters.NoContext = true;
                parameters.SingleSegment = true;
                parameters.ThreadsCount = Mathf.Clamp(SystemInfo.processorCount - 1, 2, 8);
                var result = await m_Whisper.GetTextAsync(samples, frequency, channels, parameters);
                text = result != null ? CleanTranscript(result.Result) : null;
                if (string.IsNullOrEmpty(text))
                    error = "chat.mic_not_heard";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] Speech recognition failed: " + e.Message);
                error = "chat.mic_failed";
            }
            if (!m_Disposed)
                Finish(text, error);
        }

        /// <summary>Removes Whisper's sound tags such as [BLANK_AUDIO] or (music).</summary>
        public static string CleanTranscript(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;
            return s_Spaces.Replace(s_Tags.Replace(text, " "), " ").Trim();
        }

        void Finish(string text, string error, SpeechState next = SpeechState.Idle)
        {
            m_State = next;
            if (!string.IsNullOrEmpty(text))
                Recognized?.Invoke(text);
            else if (!string.IsNullOrEmpty(error))
                Failed?.Invoke(error);
        }

        static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception)
            {
                // A locked file is retried on the next download.
            }
        }

        public void Dispose()
        {
            m_Disposed = true;
            Cancel();
            m_Download?.Abort();
            m_Download?.Dispose();
            m_Download = null;
            m_Whisper = null;
        }
    }
}
#endif
