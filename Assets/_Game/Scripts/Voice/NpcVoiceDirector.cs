using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using KurdiMart.Core;
using KurdiMart.Customers;
using KurdiMart.Dialogue;
using UnityEngine;

namespace KurdiMart.Voice
{
    /// <summary>
    /// Reads NPC lines aloud with the device's free system voices (Windows SAPI, Android TTS).
    /// English and Arabic only: Kurdish Sorani stays text-only until a free voice exists.
    /// Every NPC gets its own voice (matching gender when the device has one), pitch and speed
    /// from its profile seed, age, mood and emotion. Only NPCs near this player's camera speak.
    /// Runs on every device: NPC lines reach all players through RPCs and the chat log.
    /// </summary>
    public sealed class NpcVoiceDirector : MonoBehaviour
    {
        const float k_HearDistance = 14f;
        const int k_MaxTextLength = 320;

        static NpcVoiceDirector s_Instance;

        ITtsBackend m_Backend;
        readonly Dictionary<ulong, TtsRequest> m_Waiting = new Dictionary<ulong, TtsRequest>();
        readonly List<ulong> m_Ready = new List<ulong>();

        static readonly Regex s_Bold = new Regex(@"\*\*([^*]+)\*\*", RegexOptions.Compiled);
        static readonly Regex s_Actions = new Regex(@"\*[^*]{1,60}\*", RegexOptions.Compiled);
        static readonly Regex s_SpaceBeforePunctuation = new Regex(@"\s+([?!.,;:؟،؛])", RegexOptions.Compiled);
        static readonly Regex s_Spaces = new Regex(@"\s{2,}", RegexOptions.Compiled);

        public static NpcVoiceDirector Instance => s_Instance;

        /// <summary>The engine of this device, or null when the platform has none.</summary>
        public ITtsBackend Backend => m_Backend;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Instance != null)
                return;
            var go = new GameObject("NpcVoice");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<NpcVoiceDirector>();
        }

        /// <summary>Can this device read lines in this language aloud? ("ckb" is always false.)</summary>
        public static bool CanSpeak(string language) =>
            s_Instance != null && s_Instance.m_Backend != null && language != "ckb" && s_Instance.m_Backend.Supports(language);

        void Awake()
        {
            try
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                m_Backend = new WindowsSapiTts();
#elif UNITY_ANDROID && !UNITY_EDITOR
                m_Backend = new AndroidTts();
#endif
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Voice] Text-to-speech is not available, NPCs are text-only: " + e.Message);
                m_Backend = null;
            }
        }

        void OnEnable() => NpcChatLog.LineAdded += OnLine;

        void OnDisable() => NpcChatLog.LineAdded -= OnLine;

        void OnDestroy()
        {
            m_Backend?.Dispose();
            m_Backend = null;
            if (s_Instance == this)
                s_Instance = null;
        }

        void Update()
        {
            if (m_Backend == null)
                return;
            m_Backend.Update();
            if (m_Waiting.Count == 0)
                return;
            m_Ready.Clear();
            foreach (var pair in m_Waiting)
            {
                if (!m_Backend.IsSpeaking(pair.Key))
                    m_Ready.Add(pair.Key);
            }
            foreach (var speaker in m_Ready)
            {
                var request = m_Waiting[speaker];
                m_Waiting.Remove(speaker);
                if (request.Source != null)
                    m_Backend.Speak(request);
            }
        }

        void OnLine(ChatLine line)
        {
            if (!line.FromNpc || m_Backend == null || !GameSettings.NpcVoices)
                return;
            var language = line.Language;
            if (string.IsNullOrEmpty(language) || language == "ckb" || !m_Backend.Supports(language))
                return;
            var customer = FindCustomer(line.NpcId);
            if (customer == null || !CanHear(customer.transform.position))
                return;

            var text = Clean(line.Text);
            if (text.Length == 0)
                return;
            var request = BuildRequest(customer, line, language, text);
            if (request.Voice == null)
                return;

            // One line at a time per NPC: a newer line replaces one that is still waiting.
            if (m_Backend.IsSpeaking(line.NpcId))
                m_Waiting[line.NpcId] = request;
            else
                m_Backend.Speak(request);
        }

        static Customer FindCustomer(ulong id)
        {
            foreach (var customer in Customer.All)
            {
                if (customer != null && customer.NetworkObjectId == id)
                    return customer;
            }
            return null;
        }

        static bool CanHear(Vector3 position)
        {
            var camera = Camera.main;
            return camera == null || (camera.transform.position - position).sqrMagnitude <= k_HearDistance * k_HearDistance;
        }

        TtsRequest BuildRequest(Customer customer, ChatLine line, string language, string text)
        {
            var profile = customer.Profile;
            var seed = profile.Seed & 0x7FFFFFFF;
            var wanted = profile.Female ? VoiceGender.Female : VoiceGender.Male;
            var voice = PickVoice(language, wanted, seed);

            // A small personal pitch offset, then make up for a voice of the other gender.
            var pitch = 1f + ((seed / 7) % 9 - 4) * 0.015f;
            if (voice != null && voice.Gender != wanted)
                pitch *= voice.Gender == VoiceGender.Unknown ? (profile.Female ? 1.15f : 0.88f) : (profile.Female ? 1.22f : 0.8f);

            var rate = 1f;
            if (profile.Age >= 60)
            {
                rate *= 0.9f;
                pitch *= 0.96f;
            }
            else if (profile.Age < 25)
            {
                pitch *= 1.04f;
            }
            switch (profile.MoodId)
            {
                case "in_a_hurry": rate *= 1.15f; break;
                case "excited": rate *= 1.08f; pitch *= 1.02f; break;
                case "tired": rate *= 0.9f; break;
            }
            if (line.Emotion == CustomerEmotion.Angry)
            {
                rate *= 1.08f;
                pitch *= 1.03f;
            }

            return new TtsRequest
            {
                SpeakerId = line.NpcId,
                Text = text,
                Language = language,
                Voice = voice,
                Pitch = pitch,
                Rate = rate,
                Source = VoiceSource(customer)
            };
        }

        TtsVoice PickVoice(string language, VoiceGender wanted, int seed)
        {
            var matching = new List<TtsVoice>();
            var any = new List<TtsVoice>();
            foreach (var voice in m_Backend.Voices)
            {
                if (voice.Language != language || voice.Broken)
                    continue;
                any.Add(voice);
                if (voice.Gender == wanted)
                    matching.Add(voice);
            }
            var pool = matching.Count > 0 ? matching : any;
            return pool.Count > 0 ? pool[seed % pool.Count] : null;
        }

        static AudioSource VoiceSource(Customer customer)
        {
            var source = customer.GetComponent<AudioSource>();
            if (source != null)
                return source;
            source = customer.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0.75f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 22f;
            source.dopplerLevel = 0f;
            return source;
        }

        /// <summary>Removes *actions*, emoji and symbols the voice would read out or stumble on.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            text = s_Bold.Replace(text, "$1");
            text = s_Actions.Replace(text, " ");
            var builder = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (char.IsSurrogate(c))
                    continue;
                var category = char.GetUnicodeCategory(c);
                if (category == System.Globalization.UnicodeCategory.OtherSymbol ||
                    category == System.Globalization.UnicodeCategory.ModifierSymbol ||
                    c == '*' || c == '#' || c == '_' || c == '~' || c == '‍' || c == '️')
                    continue;
                builder.Append(c);
            }
            var clean = s_SpaceBeforePunctuation.Replace(s_Spaces.Replace(builder.ToString(), " "), "$1").Trim();
            return clean.Length > k_MaxTextLength ? clean.Substring(0, k_MaxTextLength) : clean;
        }
    }
}
