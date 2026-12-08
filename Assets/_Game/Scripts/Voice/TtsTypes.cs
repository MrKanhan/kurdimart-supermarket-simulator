using System;
using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.Voice
{
    public enum VoiceGender
    {
        Unknown,
        Female,
        Male
    }

    /// <summary>One text-to-speech voice installed on this device.</summary>
    public sealed class TtsVoice
    {
        public string Id;
        public string Name;
        /// <summary>Game language code: "en" or "ar" (Sorani is text-only for now).</summary>
        public string Language;
        public VoiceGender Gender;
        /// <summary>Set when the voice failed once, so it is not picked again this session.</summary>
        public bool Broken;
    }

    /// <summary>One line to speak.</summary>
    public struct TtsRequest
    {
        public ulong SpeakerId;
        public string Text;
        public string Language;
        public TtsVoice Voice;
        /// <summary>1 = normal. About 0.75 (deep) to 1.3 (high).</summary>
        public float Pitch;
        /// <summary>1 = normal speed.</summary>
        public float Rate;
        /// <summary>Where the voice plays (3D) on backends that render audio clips.</summary>
        public AudioSource Source;
    }

    /// <summary>A platform text-to-speech engine (Windows SAPI, Android TextToSpeech).</summary>
    public interface ITtsBackend : IDisposable
    {
        /// <summary>False until the engine has started (Android starts asynchronously).</summary>
        bool Ready { get; }

        IReadOnlyList<TtsVoice> Voices { get; }

        bool Supports(string language);

        void Speak(TtsRequest request);

        bool IsSpeaking(ulong speakerId);

        void Stop(ulong speakerId);

        /// <summary>Main-thread tick: hands finished audio to the game.</summary>
        void Update();
    }
}
