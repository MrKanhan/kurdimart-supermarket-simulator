#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

namespace KurdiMart.Voice
{
    /// <summary>
    /// Windows text-to-speech through SAPI 5 (sapi.dll, part of Windows, free). Uses the newer
    /// OneCore voices (Windows Settings > Time &amp; language > Speech > Add voices) and the classic
    /// "Desktop" voices. Each line is rendered to a WAV file on a worker thread and played as a 3D
    /// AudioClip on the NPC, so different NPCs can have their own pitch.
    /// The .NET Standard profile has no System.Speech or Registry, so SAPI and the registry are
    /// called directly (COM + advapi32).
    /// </summary>
    sealed class WindowsSapiTts : ITtsBackend
    {
        const int k_SampleRate = 22050;
        const uint SPF_IS_NOT_XML = 0x10;
        const int SPFM_CREATE_ALWAYS = 3;

        static readonly string[] k_VoiceRoots =
        {
            @"SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens",
            @"SOFTWARE\Microsoft\Speech\Voices\Tokens"
        };

        static readonly Guid CLSID_SpVoice = new Guid("96749377-3391-11D2-9EE3-00C04F797396");
        static readonly Guid CLSID_SpStream = new Guid("715D9C59-4442-11D2-9605-00C04F8EE628");
        static readonly Guid CLSID_SpObjectToken = new Guid("EF411752-3736-4CB4-9C8C-8EF4CCB58EFE");
        static readonly Guid SPDFID_WaveFormatEx = new Guid("C31ADBAE-527F-4FF5-A230-F62BB61FF70C");
        static readonly Guid IID_IUnknown = new Guid("00000000-0000-0000-C000-000000000046");

        struct Job
        {
            public int Id;
            public string Text;
            public string VoiceId;
            public int Rate;
            public string Path;
        }

        struct Result
        {
            public int Id;
            public float[] Samples;
            public int SampleRate;
            public string Error;
        }

        sealed class Pending
        {
            public ulong Speaker;
            public int Serial;
            public AudioSource Source;
            public float Pitch;
            public TtsVoice Voice;
        }

        readonly List<TtsVoice> m_Voices = new List<TtsVoice>();
        readonly BlockingCollection<Job> m_Jobs = new BlockingCollection<Job>();
        readonly ConcurrentQueue<Result> m_Results = new ConcurrentQueue<Result>();
        readonly Dictionary<int, Pending> m_Pending = new Dictionary<int, Pending>();
        readonly Dictionary<ulong, int> m_Serial = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, AudioSource> m_Sources = new Dictionary<ulong, AudioSource>();
        readonly Dictionary<AudioSource, AudioClip> m_Clips = new Dictionary<AudioSource, AudioClip>();
        readonly List<AudioSource> m_DeadSources = new List<AudioSource>();
        readonly string m_TempDir;
        readonly Thread m_Thread;
        int m_NextJob;
        volatile string m_FatalError;

        public WindowsSapiTts()
        {
            foreach (var root in k_VoiceRoots)
                ReadVoices(root, m_Voices);
            m_TempDir = Path.Combine(Application.temporaryCachePath, "tts");
            Directory.CreateDirectory(m_TempDir);
            m_Thread = new Thread(Worker) { IsBackground = true, Name = "KurdiMart TTS" };
            m_Thread.Start();
        }

        public bool Ready => m_FatalError == null;

        public IReadOnlyList<TtsVoice> Voices => m_Voices;

        public bool Supports(string language)
        {
            if (!Ready)
                return false;
            foreach (var voice in m_Voices)
            {
                if (voice.Language == language && !voice.Broken)
                    return true;
            }
            return false;
        }

        public void Speak(TtsRequest request)
        {
            if (!Ready || request.Voice == null || string.IsNullOrWhiteSpace(request.Text))
                return;
            var id = ++m_NextJob;
            m_Serial.TryGetValue(request.SpeakerId, out var serial);
            m_Pending[id] = new Pending
            {
                Speaker = request.SpeakerId,
                Serial = serial,
                Source = request.Source,
                Pitch = request.Pitch,
                Voice = request.Voice
            };
            if (request.Source != null)
                m_Sources[request.SpeakerId] = request.Source;
            m_Jobs.Add(new Job
            {
                Id = id,
                Text = request.Text,
                VoiceId = request.Voice.Id,
                // SAPI rate is -10..10, where +10 is 3x and -10 is 1/3 of the normal speed.
                Rate = Mathf.Clamp(Mathf.RoundToInt(10f * Mathf.Log(Mathf.Max(0.1f, request.Rate), 3f)), -10, 10),
                Path = Path.Combine(m_TempDir, "line_" + id + ".wav")
            });
        }

        public bool IsSpeaking(ulong speakerId)
        {
            foreach (var pending in m_Pending.Values)
            {
                if (pending.Speaker == speakerId)
                    return true;
            }
            return m_Sources.TryGetValue(speakerId, out var source) && source != null && source.isPlaying;
        }

        public void Stop(ulong speakerId)
        {
            m_Serial.TryGetValue(speakerId, out var serial);
            m_Serial[speakerId] = serial + 1;
            if (m_Sources.TryGetValue(speakerId, out var source) && source != null)
                source.Stop();
        }

        public void Update()
        {
            if (m_FatalError != null)
            {
                Debug.LogWarning("[Voice] Windows speech stopped, NPCs are text-only: " + m_FatalError);
                m_FatalError = string.Empty;
            }

            while (m_Results.TryDequeue(out var result))
            {
                if (!m_Pending.TryGetValue(result.Id, out var pending))
                    continue;
                m_Pending.Remove(result.Id);
                if (result.Error != null)
                {
                    pending.Voice.Broken = true;
                    Debug.LogWarning($"[Voice] Voice '{pending.Voice.Name}' failed and is skipped: {result.Error}");
                    continue;
                }
                m_Serial.TryGetValue(pending.Speaker, out var serial);
                if (serial != pending.Serial || pending.Source == null || result.Samples == null || result.Samples.Length == 0)
                    continue;
                Play(pending, result);
            }

            // Free clips of NPCs that left the store.
            m_DeadSources.Clear();
            foreach (var pair in m_Clips)
            {
                if (pair.Key == null)
                    m_DeadSources.Add(pair.Key);
            }
            foreach (var source in m_DeadSources)
            {
                if (m_Clips.TryGetValue(source, out var clip))
                    UnityEngine.Object.Destroy(clip);
                m_Clips.Remove(source);
            }
        }

        void Play(Pending pending, Result result)
        {
            var clip = AudioClip.Create("NpcVoice", result.Samples.Length, 1, result.SampleRate, false);
            clip.SetData(result.Samples, 0);
            var source = pending.Source;
            source.Stop();
            if (m_Clips.TryGetValue(source, out var old) && old != null)
                UnityEngine.Object.Destroy(old);
            m_Clips[source] = clip;
            source.clip = clip;
            source.pitch = Mathf.Clamp(pending.Pitch, 0.6f, 1.6f);
            source.Play();
        }

        public void Dispose()
        {
            m_Jobs.CompleteAdding();
            m_Thread.Join(500);
            foreach (var clip in m_Clips.Values)
            {
                if (clip != null)
                    UnityEngine.Object.Destroy(clip);
            }
            m_Clips.Clear();
        }

        // ---------- worker thread: all COM objects live here ----------

        void Worker()
        {
            var comInit = CoInitializeEx(IntPtr.Zero, 0);
            ISpVoice voice = null;
            var tokens = new Dictionary<string, ISpObjectToken>();
            try
            {
                voice = (ISpVoice)Create(CLSID_SpVoice);
                foreach (var job in m_Jobs.GetConsumingEnumerable())
                    m_Results.Enqueue(Render(voice, tokens, job));
            }
            catch (Exception e)
            {
                m_FatalError = e.Message;
            }
            finally
            {
                foreach (var token in tokens.Values)
                    Marshal.ReleaseComObject(token);
                if (voice != null)
                    Marshal.ReleaseComObject(voice);
                if (comInit >= 0)
                    CoUninitialize();
            }
        }

        static Result Render(ISpVoice voice, Dictionary<string, ISpObjectToken> tokens, Job job)
        {
            var result = new Result { Id = job.Id, SampleRate = k_SampleRate };
            ISpStream stream = null;
            try
            {
                if (!tokens.TryGetValue(job.VoiceId, out var token))
                {
                    token = (ISpObjectToken)Create(CLSID_SpObjectToken);
                    var hr = token.SetId(null, job.VoiceId, 0);
                    if (hr < 0)
                    {
                        Marshal.ReleaseComObject(token);
                        Check(hr, "SetId");
                    }
                    tokens[job.VoiceId] = token;
                }
                Check(voice.SetVoice(token), "SetVoice");
                Check(voice.SetRate(job.Rate), "SetRate");

                stream = (ISpStream)Create(CLSID_SpStream);
                var format = SPDFID_WaveFormatEx;
                var wave = WaveFormatEx.Pcm16Mono(k_SampleRate);
                Check(stream.BindToFile(job.Path, SPFM_CREATE_ALWAYS, ref format, ref wave, 0), "BindToFile");
                Check(voice.SetOutput(stream, 0), "SetOutput");
                Check(voice.Speak(job.Text, SPF_IS_NOT_XML, out _), "Speak");
                stream.Close();
                Marshal.ReleaseComObject(stream);
                stream = null;
                result.Samples = ReadWav(job.Path, out result.SampleRate);
            }
            catch (Exception e)
            {
                result.Error = e.Message;
            }
            finally
            {
                // Close the file even when Speak failed, so it can be deleted.
                if (stream != null)
                {
                    stream.Close();
                    Marshal.ReleaseComObject(stream);
                }
                try
                {
                    File.Delete(job.Path);
                }
                catch (Exception)
                {
                    // A locked temp file (antivirus) must never stop the voice thread.
                }
            }
            return result;
        }

        static void Check(int hr, string what)
        {
            if (hr < 0)
                throw new InvalidOperationException($"{what} failed (0x{hr:X8})");
        }

        static object Create(Guid clsid)
        {
            var iid = IID_IUnknown;
            var hr = CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out var instance);
            Check(hr, "CoCreateInstance " + clsid);
            return instance;
        }

        /// <summary>16-bit PCM WAV (as written by SAPI) to float samples.</summary>
        static float[] ReadWav(string path, out int sampleRate)
        {
            var bytes = File.ReadAllBytes(path);
            sampleRate = k_SampleRate;
            if (bytes.Length < 12 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF")
                throw new InvalidDataException("not a WAV file");
            var bits = 16;
            var channels = 1;
            var position = 12;
            while (position + 8 <= bytes.Length)
            {
                var id = Encoding.ASCII.GetString(bytes, position, 4);
                var size = BitConverter.ToInt32(bytes, position + 4);
                var body = position + 8;
                // An unfinished header can hold 0xFFFFFFFF: read what is there.
                if (size < 0 || size > bytes.Length - body)
                    size = bytes.Length - body;
                if (id == "fmt ")
                {
                    channels = BitConverter.ToInt16(bytes, body + 2);
                    sampleRate = BitConverter.ToInt32(bytes, body + 4);
                    bits = BitConverter.ToInt16(bytes, body + 14);
                }
                else if (id == "data")
                {
                    if (bits != 16)
                        throw new InvalidDataException("unexpected sample size " + bits);
                    var length = Math.Min(size, bytes.Length - body);
                    var frames = length / (2 * Math.Max(1, channels));
                    var samples = new float[frames];
                    for (var i = 0; i < frames; i++)
                        samples[i] = BitConverter.ToInt16(bytes, body + i * 2 * channels) / 32768f;
                    return samples;
                }
                position = body + size + (size & 1);
            }
            throw new InvalidDataException("no audio data");
        }

        // ---------- voices from the registry ----------

        static void ReadVoices(string root, List<TtsVoice> voices)
        {
            if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, root, 0, KEY_READ | KEY_WOW64_64KEY, out var rootKey) != 0)
                return;
            try
            {
                var name = new StringBuilder(256);
                for (uint index = 0;; index++)
                {
                    name.Clear();
                    var length = (uint)name.Capacity;
                    if (RegEnumKeyExW(rootKey, index, name, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0)
                        break;
                    var tokenName = name.ToString();
                    if (RegOpenKeyExW(rootKey, tokenName + @"\Attributes", 0, KEY_READ | KEY_WOW64_64KEY, out var attributes) != 0)
                        continue;
                    try
                    {
                        var language = LanguageFromLcid(ReadString(attributes, "Language"));
                        if (language == null)
                            continue;
                        var display = (ReadString(attributes, "Name") ?? tokenName).Replace(" Desktop", string.Empty);
                        // The same voice can be listed twice (OneCore and Desktop): keep the first (OneCore).
                        if (voices.Exists(v => v.Name == display))
                            continue;
                        var gender = ReadString(attributes, "Gender");
                        voices.Add(new TtsVoice
                        {
                            Id = @"HKEY_LOCAL_MACHINE\" + root + @"\" + tokenName,
                            Name = display,
                            Language = language,
                            Gender = gender == "Female" ? VoiceGender.Female : gender == "Male" ? VoiceGender.Male : VoiceGender.Unknown
                        });
                    }
                    finally
                    {
                        RegCloseKey(attributes);
                    }
                }
            }
            finally
            {
                RegCloseKey(rootKey);
            }
        }

        static string LanguageFromLcid(string value)
        {
            if (string.IsNullOrEmpty(value))
                return null;
            var first = value.Split(';')[0].Trim();
            if (!int.TryParse(first, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var lcid))
                return null;
            switch (lcid & 0x3FF)
            {
                case 0x09: return "en";
                case 0x01: return "ar";
                default: return null;
            }
        }

        static string ReadString(IntPtr key, string valueName)
        {
            uint length = 0;
            if (RegQueryValueExW(key, valueName, IntPtr.Zero, out _, null, ref length) != 0 || length == 0)
                return null;
            var data = new byte[length];
            if (RegQueryValueExW(key, valueName, IntPtr.Zero, out _, data, ref length) != 0)
                return null;
            return Encoding.Unicode.GetString(data, 0, (int)length).TrimEnd('\0');
        }

        // ---------- native declarations ----------

        static readonly IntPtr HKEY_LOCAL_MACHINE = new IntPtr(unchecked((int)0x80000002));
        const int KEY_READ = 0x20019;
        const int KEY_WOW64_64KEY = 0x0100;

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegOpenKeyExW(IntPtr key, string subKey, uint options, int access, out IntPtr result);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegEnumKeyExW(IntPtr key, uint index, StringBuilder name, ref uint nameLength, IntPtr reserved, IntPtr className, IntPtr classLength, IntPtr lastWrite);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegQueryValueExW(IntPtr key, string valueName, IntPtr reserved, out uint type, byte[] data, ref uint dataLength);

        [DllImport("advapi32.dll")]
        static extern int RegCloseKey(IntPtr key);

        [DllImport("ole32.dll")]
        static extern int CoInitializeEx(IntPtr reserved, uint coInit);

        [DllImport("ole32.dll")]
        static extern void CoUninitialize();

        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object instance);

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormatEx
        {
            public ushort FormatTag;
            public ushort Channels;
            public uint SamplesPerSec;
            public uint AvgBytesPerSec;
            public ushort BlockAlign;
            public ushort BitsPerSample;
            public ushort Size;

            public static WaveFormatEx Pcm16Mono(int rate) => new WaveFormatEx
            {
                FormatTag = 1,
                Channels = 1,
                SamplesPerSec = (uint)rate,
                AvgBytesPerSec = (uint)(rate * 2),
                BlockAlign = 2,
                BitsPerSample = 16,
                Size = 0
            };
        }

        // SAPI interfaces (sapi.h). Every inherited method is listed in vtable order; the ones the
        // game never calls are placeholders that only keep the slots in place.

        [ComImport, Guid("6C44DF74-72B9-4992-A1EC-EF996E0422D4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISpVoice
        {
            // ISpNotifySource
            void SetNotifySink();
            void SetNotifyWindowMessage();
            void SetNotifyCallbackFunction();
            void SetNotifyCallbackInterface();
            void SetNotifyWin32Event();
            void WaitForNotifyEvent();
            void GetNotifyEventHandle();
            // ISpEventSource
            void SetInterest();
            void GetEvents();
            void GetInfo();
            // ISpVoice
            [PreserveSig] int SetOutput([MarshalAs(UnmanagedType.IUnknown)] object output, int allowFormatChanges);
            void GetOutputObjectToken();
            void GetOutputStream();
            void Pause();
            void Resume();
            [PreserveSig] int SetVoice(ISpObjectToken token);
            void GetVoice();
            [PreserveSig] int Speak([MarshalAs(UnmanagedType.LPWStr)] string text, uint flags, out uint streamNumber);
            void SpeakStream();
            void GetStatus();
            void Skip();
            void SetPriority();
            void GetPriority();
            void SetAlertBoundary();
            void GetAlertBoundary();
            [PreserveSig] int SetRate(int rateAdjust);
        }

        [ComImport, Guid("14056589-E16C-11D2-BB90-00C04F8EE6C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISpObjectToken
        {
            // ISpDataKey
            void SetData();
            void GetData();
            void SetStringValue();
            void GetStringValue();
            void SetDWORD();
            void GetDWORD();
            void OpenKey();
            void CreateKey();
            void DeleteKey();
            void DeleteValue();
            void EnumKeys();
            void EnumValues();
            // ISpObjectToken
            [PreserveSig] int SetId([MarshalAs(UnmanagedType.LPWStr)] string categoryId, [MarshalAs(UnmanagedType.LPWStr)] string tokenId, int createIfNotExist);
        }

        [ComImport, Guid("12E3CCA9-7518-44C5-A5E7-BA5A79CB929E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISpStream
        {
            // ISequentialStream
            void Read();
            void Write();
            // IStream
            void Seek();
            void SetSize();
            void CopyTo();
            void Commit();
            void Revert();
            void LockRegion();
            void UnlockRegion();
            void Stat();
            void Clone();
            // ISpStreamFormat
            void GetFormat();
            // ISpStream
            void SetBaseStream();
            void GetBaseStream();
            [PreserveSig] int BindToFile([MarshalAs(UnmanagedType.LPWStr)] string fileName, int mode, ref Guid formatId, ref WaveFormatEx waveFormat, ulong eventInterest);
            [PreserveSig] int Close();
        }
    }
}
#endif
