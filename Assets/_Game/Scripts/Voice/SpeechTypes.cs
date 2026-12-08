using System;

namespace KurdiMart.Voice
{
    /// <summary>Where voice input is right now. The chat panel shows a hint for each state.</summary>
    public enum SpeechState
    {
        /// <summary>This device cannot do voice input at all.</summary>
        Unavailable,
        /// <summary>Windows: the speech model has not been downloaded yet.</summary>
        NeedsDownload,
        Downloading,
        Idle,
        Listening,
        /// <summary>Recording is done and the words are being worked out.</summary>
        Recognizing
    }

    /// <summary>One speech-to-text engine (Whisper on Windows, the phone's recognizer on Android).</summary>
    public interface ISpeechBackend : IDisposable
    {
        SpeechState State { get; }

        /// <summary>Download progress, 0..1, while State is Downloading.</summary>
        float Progress { get; }

        /// <summary>Can this engine understand speech in this language ("en", "ar", "ckb")?</summary>
        bool Supports(string language);

        /// <summary>Starts the one-time model download (Windows only).</summary>
        void Download();

        void StartListening(string language);

        /// <summary>Stops recording and turns what was said into text.</summary>
        void StopListening();

        void Cancel();

        /// <summary>Called every frame on the main thread.</summary>
        void Update();

        /// <summary>The recognized text (main thread).</summary>
        event Action<string> Recognized;

        /// <summary>A localization key that explains why it failed (main thread).</summary>
        event Action<string> Failed;
    }
}
