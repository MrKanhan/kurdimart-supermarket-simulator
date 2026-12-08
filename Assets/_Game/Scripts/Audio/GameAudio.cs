using System.Collections.Generic;
using KurdiMart.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KurdiMart.Audio
{
    /// <summary>
    /// Plays the game's sounds: pooled 3D/2D sound effects, background music (menu track, shuffled
    /// store playlist with crossfades), the city ambience and UI click sounds. Volumes follow
    /// GameSettings (Music / Sound effects). Created on first use; survives scene loads.
    /// </summary>
    public sealed class GameAudio : MonoBehaviour
    {
        const int k_Pool = 16;
        const float k_SceneQuietSeconds = 1.5f;
        const float k_MusicLevel = 0.55f;
        const float k_AmbienceLevel = 0.22f;
        const float k_FadeSeconds = 2.5f;

        static GameAudio s_Instance;
        static bool s_Quitting;

        SoundLibrary m_Library;
        readonly List<AudioSource> m_Pool = new List<AudioSource>();
        readonly Dictionary<SoundId, float> m_LastPlayed = new Dictionary<SoundId, float>();
        readonly Dictionary<AudioSource, float> m_StopAt = new Dictionary<AudioSource, float>();
        readonly HashSet<VisualElement> m_UiRoots = new HashSet<VisualElement>();
        AudioSource m_MusicA;
        AudioSource m_MusicB;
        AudioSource m_Ambience;
        AudioSource m_Birds;
        float m_QuietUntil;
        bool m_StoreMusic;
        readonly List<AudioClip> m_Playlist = new List<AudioClip>();
        int m_PlaylistIndex;
        float m_UiScanAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            s_Quitting = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() => EnsureInstance();

        static GameAudio EnsureInstance()
        {
            if (s_Instance != null || s_Quitting)
                return s_Instance;
            var go = new GameObject("GameAudio");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<GameAudio>();
            return s_Instance;
        }

        /// <summary>Plays a sound effect; with a position it is a 3D sound in the world, otherwise 2D (UI).</summary>
        public static void Play(SoundId id, Vector3? position = null, float volume = 1f)
        {
            var audio = EnsureInstance();
            if (audio != null)
                audio.PlayInternal(id, position, volume);
        }

        void Awake()
        {
            m_Library = Resources.Load<SoundLibrary>(SoundLibrary.ResourcePath);
            if (m_Library == null)
                Debug.LogWarning("[GameAudio] Sound library not found (run KurdiMart > Build Game Content).");
            for (var i = 0; i < k_Pool; i++)
                m_Pool.Add(NewSource($"Sfx{i}"));
            m_MusicA = NewSource("MusicA");
            m_MusicB = NewSource("MusicB");
            m_Ambience = NewSource("Ambience");
            m_Ambience.loop = true;
            m_Birds = NewSource("Birds");
            m_Birds.loop = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            GameSettings.Changed += ApplyVolumes;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            GameSettings.Changed -= ApplyVolumes;
            if (s_Instance == this)
                s_Instance = null;
        }

        void OnApplicationQuit() => s_Quitting = true;

        AudioSource NewSource(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            return source;
        }

        // ---------- sound effects ----------

        void PlayInternal(SoundId id, Vector3? position, float volume)
        {
            if (m_Library == null || id == SoundId.None)
                return;
            var entry = m_Library.Get(id);
            if (entry == null || entry.Clips.Length == 0)
                return;
            var now = Time.unscaledTime;
            // World sounds right after a scene load are the save being restored (shelves filling up).
            if (position.HasValue && now < m_QuietUntil)
                return;
            if (m_LastPlayed.TryGetValue(id, out var last) && now - last < entry.MinInterval)
                return;
            m_LastPlayed[id] = now;

            var source = FreeSource();
            var clip = entry.Clips[Random.Range(0, entry.Clips.Length)];
            if (clip == null)
                return;
            source.clip = clip;
            source.volume = entry.Volume * volume * GameSettings.SoundVolume;
            source.pitch = 1f + Random.Range(-entry.PitchJitter, entry.PitchJitter);
            if (position.HasValue)
            {
                source.transform.position = position.Value;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = 1.5f;
                source.maxDistance = 30f;
            }
            else
            {
                source.transform.localPosition = Vector3.zero;
                source.spatialBlend = 0f;
            }
            source.Play();
            if (entry.MaxSeconds > 0f)
                m_StopAt[source] = now + entry.MaxSeconds;
            else
                m_StopAt.Remove(source);
        }

        AudioSource FreeSource()
        {
            AudioSource oldest = m_Pool[0];
            foreach (var source in m_Pool)
            {
                if (!source.isPlaying)
                    return source;
                if (source.time > oldest.time)
                    oldest = source;
            }
            oldest.Stop();
            return oldest;
        }

        // ---------- music and ambience ----------

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
                return;
            m_QuietUntil = Time.unscaledTime + k_SceneQuietSeconds;
            m_UiRoots.Clear();
            m_UiScanAt = Time.unscaledTime + 0.3f;
            if (m_Library == null)
                return;

            var inCity = scene.name == "City";
            if (inCity && !m_StoreMusic)
            {
                m_StoreMusic = true;
                m_Playlist.Clear();
                foreach (var clip in m_Library.StoreMusic)
                {
                    if (clip != null)
                        m_Playlist.Add(clip);
                }
                for (var i = m_Playlist.Count - 1; i > 0; i--)
                {
                    var j = Random.Range(0, i + 1);
                    (m_Playlist[i], m_Playlist[j]) = (m_Playlist[j], m_Playlist[i]);
                }
                m_PlaylistIndex = 0;
                CrossfadeTo(m_Playlist.Count > 0 ? m_Playlist[0] : null, false);
            }
            else if (!inCity)
            {
                m_StoreMusic = false;
                CrossfadeTo(m_Library.MenuMusic, true);
            }

            SetLoop(m_Ambience, inCity ? m_Library.CityAmbience : null);
            SetLoop(m_Birds, inCity ? m_Library.BirdsAmbience : null);
            ApplyVolumes();
        }

        static void SetLoop(AudioSource source, AudioClip clip)
        {
            if (source.clip == clip && (clip == null || source.isPlaying))
                return;
            source.Stop();
            source.clip = clip;
            if (clip != null)
                source.Play();
        }

        void CrossfadeTo(AudioClip clip, bool loop)
        {
            // The quieter source takes the new track and fades in; the other fades out.
            var incoming = m_MusicA.volume <= m_MusicB.volume ? m_MusicA : m_MusicB;
            if (incoming.clip == clip && incoming.isPlaying)
                return;
            incoming.clip = clip;
            incoming.loop = loop;
            incoming.volume = 0f;
            if (clip != null)
                incoming.Play();
            else
                incoming.Stop();
        }

        void Update()
        {
            var now = Time.unscaledTime;
            if (m_StopAt.Count > 0)
            {
                List<AudioSource> done = null;
                foreach (var pair in m_StopAt)
                {
                    if (now >= pair.Value || !pair.Key.isPlaying)
                        (done ??= new List<AudioSource>()).Add(pair.Key);
                }
                if (done != null)
                {
                    foreach (var source in done)
                    {
                        if (now >= m_StopAt[source])
                            source.Stop();
                        m_StopAt.Remove(source);
                    }
                }
            }

            UpdateMusic();

            if (m_UiScanAt > 0f && now >= m_UiScanAt)
            {
                m_UiScanAt = 0f;
                HookUiClicks();
            }
        }

        void UpdateMusic()
        {
            var target = GameSettings.MusicVolume * k_MusicLevel;
            var step = Time.unscaledDeltaTime / k_FadeSeconds * Mathf.Max(0.05f, target);
            // The newest playing source is the one being faded in.
            var active = m_MusicA.isPlaying && (!m_MusicB.isPlaying || m_MusicA.time < m_MusicB.time) ? m_MusicA : m_MusicB;
            var other = active == m_MusicA ? m_MusicB : m_MusicA;
            active.volume = Mathf.MoveTowards(active.volume, active.isPlaying ? target : 0f, step);
            other.volume = Mathf.MoveTowards(other.volume, 0f, step);
            if (other.volume <= 0f && other.isPlaying)
                other.Stop();

            // Next playlist track a few seconds before this one ends.
            if (m_StoreMusic && m_Playlist.Count > 0 && active.clip != null && !active.loop
                && active.time >= active.clip.length - k_FadeSeconds)
            {
                m_PlaylistIndex = (m_PlaylistIndex + 1) % m_Playlist.Count;
                CrossfadeTo(m_Playlist[m_PlaylistIndex], false);
            }
        }

        void ApplyVolumes()
        {
            var sound = GameSettings.SoundVolume;
            m_Ambience.volume = k_AmbienceLevel * sound;
            m_Birds.volume = k_AmbienceLevel * 0.6f * sound;
        }

        // ---------- UI clicks ----------

        void HookUiClicks()
        {
            foreach (var document in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var root = document != null ? document.rootVisualElement : null;
                if (root == null || !m_UiRoots.Add(root))
                    continue;
                root.RegisterCallback<ClickEvent>(OnUiClick, TrickleDown.TrickleDown);
            }
        }

        void OnUiClick(ClickEvent evt)
        {
            for (var element = evt.target as VisualElement; element != null; element = element.parent)
            {
                if (element is Button)
                {
                    if (element.enabledInHierarchy)
                        PlayInternal(SoundId.UiClick, null, 1f);
                    return;
                }
            }
        }
    }
}
