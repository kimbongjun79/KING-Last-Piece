using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingLastPiece
{
    /// <summary>Mix bus of a sound: the options' music slider drives Music + Ambience, the effects slider Sfx (+UI) + Foley.</summary>
    public enum SoundBus { Music, Ambience, Sfx, Foley }

    /// <summary>One sound id of the runtime table (Resources/Audio/sound_table.json, generated from Docs/Sound/sounds_v2.json).</summary>
    [Serializable]
    public class SoundEntry
    {
        public string id, category, dir, aliasOf;
        public bool loop, is3D, reverse, off;
        public int variations, maxPerSecond, maxVoices, priority;
        public float gainDb, pitchSemitones, durationSec;

        // Runtime state (filled by SoundTable / SoundPlayer, not in the JSON).
        [NonSerialized] public SoundBus bus;
        /// <summary>UI sound: keeps playing in the pause menu.</summary>
        [NonSerialized] public bool ui;
        /// <summary>Random pitch / volume per play (3D one-shot sfx and foley).</summary>
        [NonSerialized] public bool jitter;
        /// <summary>3D foley and enemy sounds: skipped beyond the cull distance.</summary>
        [NonSerialized] public bool cull;
        /// <summary>Ducks the music for a moment (big 2D stingers).</summary>
        [NonSerialized] public bool ducks;
        /// <summary>Category gain × the id's dB trim.</summary>
        [NonSerialized] public float linear;
        /// <summary>Pitch ratio of a reused (alias) asset.</summary>
        [NonSerialized] public float pitch;
        [NonSerialized] public SoundEntry alias;
        /// <summary>Null until first resolved; empty when the files are missing.</summary>
        [NonSerialized] public AudioClip[] clips;
        [NonSerialized] public int lastClip, voices;
        [NonSerialized] public float tokens, tokensAt;

        public bool UsesMusicSlider => bus == SoundBus.Music || bus == SoundBus.Ambience;
        /// <summary>BGM_*: exclusive, crossfaded music.</summary>
        public bool IsMusicLoop => bus == SoundBus.Music && loop;
        /// <summary>GAME_Victory / Defeat / RoundClear: a one-shot on the music bus that stops the music.</summary>
        public bool IsStinger => bus == SoundBus.Music && !loop;
    }

    [Serializable]
    public class SoundCategoryGain
    {
        public float music = 1f, sfx = 0.75f, foley = 0.45f, ambience = 0.25f;
    }

    /// <summary>Mix numbers of sounds_v2.json "mix" (spatial, pitchVariation, ducking).</summary>
    [Serializable]
    public class SoundMix
    {
        public float minDistance = 6f, maxDistance = 45f, cullDistance = 20f;
        public int voiceLimit = 24;
        public float pitchJitter = 0.05f, volumeJitterDb = 1f;
        public float duckDb = -3f, duckSeconds = 1.5f;
        public string[] duckIds = new string[0];
        public float muffleCutoffHz = 1200f, muffleDb = -4f, muffleRelease = 0.3f;
    }

    [Serializable]
    public class SoundTableData
    {
        public string note, version;
        public SoundCategoryGain categoryGain = new SoundCategoryGain();
        public SoundMix mix = new SoundMix();
        public SoundEntry[] sounds = new SoundEntry[0];
    }

    /// <summary>
    /// The runtime sound table: Resources/Audio/sound_table.json (regenerate with Docs/Sound/build_sound_table.js) and the
    /// clips of each id, loaded from Resources/Audio/&lt;dir&gt;/&lt;id&gt;[_NN] (or the top folder, Audio/SFX/&lt;id&gt;) on first use.
    /// </summary>
    public static class SoundTable
    {
        public const string ResourcePath = "Audio/sound_table";

        static Dictionary<string, SoundEntry> byId;
        static SoundTableData data;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            byId = null;
            data = null;
        }

        public static SoundMix Mix { get { Ensure(); return data.mix; } }
        public static int Count { get { Ensure(); return data.sounds.Length; } }
        public static SoundEntry At(int index) { Ensure(); return data.sounds[index]; }

        public static SoundEntry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            Ensure();
            return byId.TryGetValue(id, out var e) ? e : null;
        }

        static void Ensure()
        {
            if (byId != null) return;
            data = new SoundTableData();
            var sheet = Resources.Load<TextAsset>(ResourcePath);
            if (sheet == null) Debug.LogWarning($"Sound table 'Resources/{ResourcePath}.json' not found: no sounds will play.");
            else
            {
                try { JsonUtility.FromJsonOverwrite(sheet.text, data); }
                catch (Exception ex) { Debug.LogError($"Sound table is not valid JSON ({ex.Message}): no sounds will play."); data = new SoundTableData(); }
            }
            data.sounds ??= new SoundEntry[0];
            data.mix ??= new SoundMix();
            data.mix.duckIds ??= new string[0];
            data.categoryGain ??= new SoundCategoryGain();

            byId = new Dictionary<string, SoundEntry>(data.sounds.Length, StringComparer.Ordinal);
            foreach (var e in data.sounds)
                if (e != null && !string.IsNullOrEmpty(e.id)) byId[e.id] = e;
            var g = data.categoryGain;
            foreach (var e in byId.Values)
            {
                e.ui = e.category == "ui";
                e.bus = e.category switch
                {
                    "music" => SoundBus.Music,
                    "ambience" => SoundBus.Ambience,
                    "foley" => SoundBus.Foley,
                    _ => SoundBus.Sfx,
                };
                float category = e.bus switch
                {
                    SoundBus.Music => g.music,
                    SoundBus.Ambience => g.ambience,
                    SoundBus.Foley => g.foley,
                    _ => g.sfx,
                };
                e.linear = category * Mathf.Pow(10f, e.gainDb / 20f);
                e.variations = Mathf.Max(1, e.variations);
                e.priority = Mathf.Clamp(e.priority, 1, 3);
                e.jitter = e.is3D && !e.loop && (e.bus == SoundBus.Sfx || e.bus == SoundBus.Foley);
                e.cull = e.is3D && (e.bus == SoundBus.Foley || e.id.StartsWith("EN_", StringComparison.Ordinal));
                e.ducks = Array.IndexOf(data.mix.duckIds, e.id) >= 0;
                e.alias = !string.IsNullOrEmpty(e.aliasOf) && byId.TryGetValue(e.aliasOf, out var a) && a != e ? a : null;
                e.pitch = e.alias != null ? Mathf.Pow(2f, e.pitchSemitones / 12f) : 1f;
                e.lastClip = -1;
                e.voices = 0;
                e.tokens = Mathf.Max(1f, e.maxPerSecond * 0.25f);
                e.tokensAt = 0f;
                e.clips = null;
            }
        }

        /// <summary>The clips of <paramref name="e"/> (its alias's for a reused asset), loaded on first use. Empty when missing.</summary>
        public static AudioClip[] Clips(SoundEntry e)
        {
            if (e.clips != null) return e.clips;
            if (e.alias != null)
            {
                var source = Clips(e.alias);
                if (!e.reverse || source.Length == 0) return e.clips = source;
                var reversed = new AudioClip[source.Length];
                for (int i = 0; i < source.Length; i++) reversed[i] = Reversed(source[i]);
                return e.clips = reversed;
            }

            var found = new List<AudioClip>(e.variations);
            string top = TopFolder(e.dir);
            for (int i = 0; i < e.variations; i++)
            {
                string file = e.variations > 1 ? $"{e.id}_{i + 1:00}" : e.id;
                var clip = Resources.Load<AudioClip>($"Audio/{e.dir}/{file}");
                if (clip == null && top != e.dir) clip = Resources.Load<AudioClip>($"Audio/{top}/{file}");
                if (clip != null) found.Add(clip);
                else if (Debug.isDebugBuild) Debug.LogWarning($"[Sound] missing clip '{file}' (Resources/Audio/{e.dir}/ or Resources/Audio/{top}/): skipped.");
            }
            return e.clips = found.ToArray();
        }

        static string TopFolder(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return dir;
            int slash = dir.IndexOf('/');
            return slash < 0 ? dir : dir.Substring(0, slash);
        }

        /// <summary>A backwards copy (SPD_Overdrive_Off from SPD_Overdrive_On); the clip itself if its samples can't be read.</summary>
        static AudioClip Reversed(AudioClip c)
        {
            if (c == null || c.loadType != AudioClipLoadType.DecompressOnLoad) return c;
            if (c.loadState != AudioDataLoadState.Loaded && !c.LoadAudioData()) return c;
            int channels = c.channels, frames = c.samples;
            var samples = new float[frames * channels];
            if (!c.GetData(samples, 0)) return c;
            for (int a = 0, b = frames - 1; a < b; a++, b--)
                for (int ch = 0; ch < channels; ch++)
                {
                    int ia = a * channels + ch, ib = b * channels + ch;
                    (samples[ia], samples[ib]) = (samples[ib], samples[ia]);
                }
            var r = AudioClip.Create(c.name + "_reversed", frames, channels, c.frequency, false);
            r.SetData(samples, 0);
            return r;
        }
    }

    /// <summary>
    /// Plays the <see cref="Sfx"/> events. Created before the first scene and kept across scenes.
    /// <list type="bullet">
    /// <item>Music (BGM_*): two crossfading decks; one track at a time (see <see cref="MusicFade"/> for the routing).
    /// Stingers (GAME_Victory / Defeat / RoundClear) fade the music out over 1 s; a BGM_Results asked for meanwhile waits
    /// for the stinger's end and fades in over 2 s.</item>
    /// <item>Ambience (AMB_*): two decks, 2 s crossfade.</item>
    /// <item>Everything else: a pool of <see cref="SoundMix.voiceLimit"/> voices (2D and 3D), with each id's
    /// maxPerSecond (token bucket) and maxVoices, priority stealing (never P1, never loops), random variation without
    /// immediate repeats, alias pitch, and ±5% pitch / ±1 dB on 3D one-shots.</item>
    /// <item>Volume = category gain × dB trim × the options slider (master on <see cref="AudioListener.volume"/>).</item>
    /// <item>Pause: <see cref="AudioListener.pause"/> holds the effects; music, ambience and UI ignore it. Pause and slow
    /// motion low-pass the music and ambience and take 4 dB off. Audio never follows <see cref="Time.timeScale"/> (pitch 1).</item>
    /// </list>
    /// Missing clips are skipped (one warning per file in development builds). Nothing allocates per frame.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class SoundPlayer : MonoBehaviour
    {
        public static SoundPlayer Instance { get; private set; }

        // ---------------------------------------------------------------- routing (sounds_v2.json "musicRouting")
        const string Title = "BGM_Title", Battle = "BGM_Battle", Rising = "BGM_Battle_Rising", Boss = "BGM_Boss",
            Megatron = "BGM_Megatron", Results = "BGM_Results";
        const float FirstFadeIn = 0.3f, TitleFadeOut = 0.8f, BossFade = 1.5f, PressureFade = 4f, ResultsFadeIn = 2f,
            DefaultFade = 1.5f, StingerMusicFade = 1f, MusicStopFade = 1f, AmbienceFade = 2f, AmbienceFirstFadeIn = 1f;
        const float VoiceStopFade = 0.2f, MuffleAttack = 0.15f, DuckRamp = 0.2f, FullBand = 22000f;
        /// <summary>A 3D loop nobody stopped (its piece pooled away) ends after this long.</summary>
        const float LoopSafetySeconds = 15f;
        /// <summary>The King's distance from the camera added to the 3D distances, capped (the 무쌍 range zoom).</summary>
        const float MaxFocusDistance = 20f;

        sealed class Voice
        {
            public AudioSource src;
            public Transform tr;
            public SoundEntry entry;
            public float baseVolume, startedAt, fade;
            public bool busy, stopping;
        }

        sealed class Deck
        {
            public AudioSource src;
            public AudioLowPassFilter lowPass;
            public SoundEntry entry;
            public float fade, target, rate;
            /// <summary>Playing and not on its way out.</summary>
            public bool Live => entry != null && target > 0f;
        }

        Voice[] voices;
        readonly Deck[] music = new Deck[2], ambience = new Deck[2];
        Deck stinger;
        SoundMix mix;
        SoundEntry pendingMusic;
        float stingerEndsAt = -1f, duckUntil = -1f, muffle, duck;
        AudioListener listener;
        Transform listenerTr;
        Vector3 listenerPos;
        float focusDistance, nextListenerCheck;
        int preloadIndex;
        HashSet<string> unknownIds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Sound Player");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SoundPlayer>();
        }

        void Awake()
        {
            mix = SoundTable.Mix;
            voices = new Voice[Mathf.Max(4, mix.voiceLimit)];
            for (int i = 0; i < voices.Length; i++)
            {
                var src = NewSource("Voice " + i, false);
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                voices[i] = new Voice { src = src, tr = src.transform };
            }
            for (int i = 0; i < 2; i++)
            {
                music[i] = NewDeck("Music " + i, true);
                ambience[i] = NewDeck("Ambience " + i, true);
            }
            stinger = NewDeck("Stinger", false);
            Sfx.Played += OnPlayed;
            Sfx.Stopped += OnStopped;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy()
        {
            Sfx.Played -= OnPlayed;
            Sfx.Stopped -= OnStopped;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// A pooled source, built inactive and switched on only once configured: a source (above all one with a filter) must
        /// never start by itself without a clip ("Only custom filters can be played").
        /// </summary>
        AudioSource NewSource(string name, bool lowPass)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.clip = null;
            src.dopplerLevel = 0f;   // the camera rushes about: no pitch bends
            src.spread = 0f;
            src.spatialBlend = 0f;
            if (lowPass)
            {
                var filter = go.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = FullBand;
                filter.enabled = false;
            }
            go.SetActive(true);
            return src;
        }

        Deck NewDeck(string name, bool lowPass)
        {
            var src = NewSource(name, lowPass);
            src.priority = 0;   // never culled by Unity's voice limit
            src.ignoreListenerPause = true;   // music and ambience go on (muffled) in the pause menu
            return new Deck { src = src, lowPass = lowPass ? src.GetComponent<AudioLowPassFilter>() : null };
        }

        /// <summary>A new scene (reload, title slide): loops tied to the old scene's pieces fade out; music carries on.</summary>
        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            foreach (var v in voices)
                if (v.busy && v.entry.loop) v.stopping = true;
            listener = null;
            listenerTr = null;
            nextListenerCheck = 0f;
        }

        // ---------------------------------------------------------------- events

        void OnPlayed(string id, Vector3 position, bool is2D)
        {
            var e = SoundTable.Find(id);
            if (e == null)
            {
                if (Debug.isDebugBuild && (unknownIds ??= new HashSet<string>()).Add(id))
                    Debug.LogWarning($"[Sound] '{id}' is not in the sound table (Docs/Sound/sounds_v2.json).");
                return;
            }
            if (e.off) return;
            if (e.ducks) duckUntil = Time.unscaledTime + mix.duckSeconds;
            if (e.IsMusicLoop) PlayMusic(e);
            else if (e.IsStinger) PlayStinger(e);
            else if (e.bus == SoundBus.Ambience) PlayAmbience(e);
            else PlayVoice(e, position, is2D, Sfx.Semitones);
        }

        void OnStopped(string id, Vector3 near, bool all)
        {
            var e = SoundTable.Find(id);
            if (e == null) return;
            if (e.IsMusicLoop)
            {
                if (pendingMusic == e) pendingMusic = null;
                FadeOut(music, e, MusicStopFade);
                return;
            }
            if (e.bus == SoundBus.Ambience) { FadeOut(ambience, e, MusicStopFade); return; }
            if (e.IsStinger)
            {
                if (stinger.entry == e) { stinger.src.Stop(); stinger.entry = null; }
                return;
            }
            Voice nearest = null;
            float best = float.PositiveInfinity;
            foreach (var v in voices)
            {
                if (!v.busy || v.entry != e || v.stopping) continue;
                if (all) { v.stopping = true; continue; }
                float d = (v.tr.position - near).sqrMagnitude;
                if (d < best) { best = d; nearest = v; }
            }
            if (nearest != null) nearest.stopping = true;
        }

        // ---------------------------------------------------------------- music and ambience

        void PlayMusic(SoundEntry e)
        {
            // Results after a stinger: wait for its end (then a 2 s fade-in).
            if (e.id == Results && Time.unscaledTime < stingerEndsAt) { pendingMusic = e; return; }
            pendingMusic = null;
            var current = LiveDeck(music);
            if (current != null && current.entry == e) return;
            float fade = current == null ? (e.id == Results ? ResultsFadeIn : FirstFadeIn) : MusicFade(current.entry.id, e.id);
            // Calm ↔ rising: the same tempo and key, so the new one starts where the old one is (keeps the beat).
            bool keepBeat = current != null && IsPressurePair(current.entry.id, e.id);
            Crossfade(music, current, e, fade, current != null ? fade : 0f, keepBeat);
        }

        /// <summary>Crossfade length from <paramref name="from"/> to <paramref name="to"/> (sounds_v2.json musicRouting).</summary>
        static float MusicFade(string from, string to)
        {
            if (IsPressurePair(from, to)) return PressureFade;
            if (from == Title) return TitleFadeOut;
            if (to == Boss || to == Megatron) return BossFade;
            if (to == Results) return ResultsFadeIn;
            return DefaultFade;
        }

        static bool IsPressurePair(string a, string b) => (a == Battle && b == Rising) || (a == Rising && b == Battle);

        void PlayAmbience(SoundEntry e)
        {
            var current = LiveDeck(ambience);
            if (current != null && current.entry == e) return;
            Crossfade(ambience, current, e, current == null ? AmbienceFirstFadeIn : AmbienceFade, AmbienceFade, false);
        }

        void PlayStinger(SoundEntry e)
        {
            pendingMusic = null;
            foreach (var d in music)
                if (d.entry != null) Fade(d, 0f, StingerMusicFade);
            var clip = Pick(e);
            // Without the file, the music that follows still waits the stinger's length.
            stingerEndsAt = Time.unscaledTime + (clip != null ? clip.length : e.durationSec);
            if (clip == null) return;
            var s = stinger.src;
            s.Stop();
            s.clip = clip;
            s.loop = false;
            s.pitch = e.pitch;
            s.volume = e.linear * GameSettings.MusicVolume;
            stinger.entry = e;
            stinger.fade = stinger.target = 1f;
            s.Play();
        }

        static Deck LiveDeck(Deck[] pair) => pair[0].Live ? pair[0] : pair[1].Live ? pair[1] : null;

        /// <summary>
        /// <paramref name="e"/> takes over the pair: the same track on its way out comes back up; otherwise the other deck
        /// starts it (a missing file keeps the old one playing).
        /// </summary>
        void Crossfade(Deck[] pair, Deck current, SoundEntry e, float fadeIn, float fadeOut, bool keepBeat)
        {
            Deck next = pair[0].entry == e ? pair[0] : pair[1].entry == e ? pair[1] : null;
            if (next == null)
            {
                next = current == pair[0] ? pair[1] : current == pair[1] ? pair[0] : pair[0].fade <= pair[1].fade ? pair[0] : pair[1];
                var clip = Pick(e);
                if (clip == null) return;
                var s = next.src;
                s.Stop();
                s.clip = clip;
                s.loop = e.loop;
                s.pitch = e.pitch;
                s.volume = 0f;
                if (keepBeat && current != null && current.src.clip != null && current.src.isPlaying)
                {
                    var old = current.src;
                    // Same position in seconds (sample rates may differ), wrapped into the new clip.
                    long at = (long)old.timeSamples * clip.frequency / Mathf.Max(1, old.clip.frequency);
                    s.timeSamples = (int)(at % Mathf.Max(1, clip.samples));
                }
                next.entry = e;
                next.fade = 0f;
                s.Play();
            }
            Fade(next, 1f, fadeIn);
            if (current != null && current != next) Fade(current, 0f, fadeOut);
        }

        static void Fade(Deck d, float target, float seconds)
        {
            d.target = target;
            d.rate = seconds > 0f ? 1f / seconds : 1000f;   // finite: rate × a zero frame time must not be NaN
        }

        static void FadeOut(Deck[] pair, SoundEntry e, float seconds)
        {
            foreach (var d in pair)
                if (d.entry == e) Fade(d, 0f, seconds);
        }

        static void UpdateDeck(Deck d, float dt, float gain, float cutoff)
        {
            if (d.entry == null) return;
            d.fade = Mathf.MoveTowards(d.fade, d.target, d.rate * dt);
            if (d.target <= 0f && d.fade <= 0f)
            {
                d.src.Stop();
                d.src.clip = null;
                if (d.lowPass != null) d.lowPass.enabled = false;   // a filter on a clipless source would try to play
                d.entry = null;
                return;
            }
            d.src.volume = d.entry.linear * d.fade * gain;
            if (d.lowPass == null) return;
            bool on = cutoff < FullBand - 1f && d.src.clip != null;
            if (d.lowPass.enabled != on) d.lowPass.enabled = on;
            if (on) d.lowPass.cutoffFrequency = cutoff;
        }

        // ---------------------------------------------------------------- voices

        void PlayVoice(SoundEntry e, Vector3 position, bool is2D, float semitones)
        {
            float now = Time.unscaledTime;
            // A position from the caller and a 3D entry: spatial. Either side 2D: 2D (UI cues called with a position).
            bool spatial = e.is3D && !is2D;
            if (spatial && e.cull && listenerTr != null)
            {
                float cull = mix.cullDistance + focusDistance;
                if ((position - listenerPos).sqrMagnitude > cull * cull) return;
            }

            if (e.loop)
            {
                // A loop already sounding is kept (one that was fading out comes back); a new one only below its cap.
                Voice fading = null;
                foreach (var v in voices)
                    if (v.busy && v.entry == e && v.stopping) fading = v;
                if (e.voices >= Mathf.Max(1, e.maxVoices))
                {
                    if (fading == null) return;
                    fading.stopping = false;
                    fading.startedAt = now;
                    if (spatial) fading.tr.position = position;
                    return;
                }
            }

            if (e.maxPerSecond > 0 && !TakeToken(e, now)) return;
            var clip = Pick(e);
            if (clip == null) return;

            Voice voice = null;
            if (!e.loop && e.maxVoices > 0 && e.voices >= e.maxVoices) voice = OldestOf(e);
            voice ??= FreeVoice() ?? Victim(e.priority);
            if (voice == null) return;
            if (voice.busy)
            {
                voice.src.Stop();
                Release(voice);
            }

            float pitch = e.pitch, volume = e.linear;
            if (semitones != 0f) pitch *= Mathf.Pow(2f, semitones / 12f);
            if (e.jitter)
            {
                pitch *= 1f + UnityEngine.Random.Range(-mix.pitchJitter, mix.pitchJitter);
                volume *= Mathf.Pow(10f, UnityEngine.Random.Range(-mix.volumeJitterDb, mix.volumeJitterDb) / 20f);
            }

            var s = voice.src;
            s.clip = clip;
            s.loop = e.loop;
            s.pitch = pitch;
            s.ignoreListenerPause = e.ui;
            s.priority = e.priority == 1 ? 32 : e.priority == 2 ? 128 : 200;
            if (spatial)
            {
                s.spatialBlend = 1f;
                // Distances count from the King, not the camera behind him: his own sounds are never attenuated.
                s.minDistance = mix.minDistance + focusDistance;
                s.maxDistance = mix.maxDistance + focusDistance;
                voice.tr.position = position;
            }
            else s.spatialBlend = 0f;

            voice.entry = e;
            voice.busy = true;
            voice.stopping = false;
            voice.fade = 1f;
            voice.baseVolume = volume;
            voice.startedAt = now;
            e.voices++;
            s.volume = volume * (e.UsesMusicSlider ? GameSettings.MusicVolume : GameSettings.SfxVolume);
            s.Play();
        }

        /// <summary>maxPerSecond as a token bucket: short bursts (a quarter second's worth) pass, the rate holds.</summary>
        static bool TakeToken(SoundEntry e, float now)
        {
            float capacity = Mathf.Max(1f, e.maxPerSecond * 0.25f);
            e.tokens = Mathf.Min(capacity, e.tokens + (now - e.tokensAt) * e.maxPerSecond);
            e.tokensAt = now;
            if (e.tokens < 1f) return false;
            e.tokens -= 1f;
            return true;
        }

        /// <summary>A random variation, never the same one twice in a row.</summary>
        static AudioClip Pick(SoundEntry e)
        {
            var clips = SoundTable.Clips(e);
            int n = clips.Length;
            if (n == 0) return null;
            int i;
            if (n == 1) i = 0;
            else if (e.lastClip < 0 || e.lastClip >= n) i = UnityEngine.Random.Range(0, n);
            else
            {
                i = UnityEngine.Random.Range(0, n - 1);
                if (i >= e.lastClip) i++;
            }
            e.lastClip = i;
            return clips[i];
        }

        Voice FreeVoice()
        {
            foreach (var v in voices)
                if (!v.busy) return v;
            return null;
        }

        Voice OldestOf(SoundEntry e)
        {
            Voice oldest = null;
            foreach (var v in voices)
                if (v.busy && v.entry == e && (oldest == null || v.startedAt < oldest.startedAt)) oldest = v;
            return oldest;
        }

        /// <summary>The voice to steal for a sound of <paramref name="priority"/>: the least important (P3 before P2, never
        /// P1, never a loop) and no more important than the new sound, oldest first.</summary>
        Voice Victim(int priority)
        {
            Voice best = null;
            foreach (var v in voices)
            {
                if (!v.busy || v.entry.loop || v.entry.priority <= 1 || v.entry.priority < priority) continue;
                if (best == null || v.entry.priority > best.entry.priority ||
                    (v.entry.priority == best.entry.priority && v.startedAt < best.startedAt)) best = v;
            }
            return best;
        }

        static void Release(Voice v)
        {
            if (v.entry != null) v.entry.voices = Mathf.Max(0, v.entry.voices - 1);
            v.entry = null;
            v.busy = v.stopping = false;
        }

        // ---------------------------------------------------------------- frame

        void Update()
        {
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            var game = GameManager.Instance;
            bool paused = game != null && game.Paused;
            if (AudioListener.pause != paused) AudioListener.pause = paused;
            TrackListener(now, game);

            // Pause and slow motion (perfect dodge, 더 킹덤, the throw): music and ambience low-passed and 4 dB down.
            bool muffled = game != null && (paused || game.SlowMoActive);
            muffle = Mathf.MoveTowards(muffle, muffled ? 1f : 0f, dt / (muffled ? MuffleAttack : Mathf.Max(0.01f, mix.muffleRelease)));
            duck = Mathf.MoveTowards(duck, now < duckUntil ? 1f : 0f, dt / DuckRamp);
            float musicVolume = GameSettings.MusicVolume, sfxVolume = GameSettings.SfxVolume;
            float muffleGain = muffle > 0f ? Mathf.Pow(10f, mix.muffleDb * muffle / 20f) : 1f;
            float duckGain = duck > 0f ? Mathf.Pow(10f, mix.duckDb * duck / 20f) : 1f;
            float cutoff = muffle > 0.001f ? FullBand * Mathf.Pow(mix.muffleCutoffHz / FullBand, muffle) : FullBand;

            for (int i = 0; i < 2; i++)
            {
                UpdateDeck(music[i], dt, musicVolume * muffleGain * duckGain, cutoff);
                UpdateDeck(ambience[i], dt, musicVolume * muffleGain, cutoff);
            }
            if (stinger.entry != null)
            {
                if (!stinger.src.isPlaying) stinger.entry = null;
                else stinger.src.volume = stinger.entry.linear * musicVolume;
            }
            if (pendingMusic != null && now >= stingerEndsAt)
            {
                var next = pendingMusic;
                pendingMusic = null;
                PlayMusic(next);
            }

            foreach (var v in voices)
            {
                if (!v.busy) continue;
                var s = v.src;
                if (!s.isPlaying)
                {
                    // Held by the pause (AudioListener.pause): not finished.
                    if (s.ignoreListenerPause || !paused) Release(v);
                    continue;
                }
                if (v.stopping)
                {
                    v.fade -= dt / VoiceStopFade;
                    if (v.fade <= 0f)
                    {
                        s.Stop();
                        Release(v);
                        continue;
                    }
                }
                else if (v.entry.loop && s.spatialBlend > 0f && now - v.startedAt > LoopSafetySeconds) v.stopping = true;
                s.volume = v.baseVolume * v.fade * (v.entry.UsesMusicSlider ? musicVolume : sfxVolume);
            }

            // Effects' clips load a few per frame up front, so the first hit of each doesn't load mid-fight.
            if (preloadIndex < SoundTable.Count)
            {
                var e = SoundTable.At(preloadIndex++);
                if (!e.off && e.bus != SoundBus.Music && e.bus != SoundBus.Ambience) SoundTable.Clips(e);
            }
        }

        /// <summary>The scene's listener (one on the main camera if the scene has none) and the King's distance from it.</summary>
        void TrackListener(float now, GameManager game)
        {
            if (listener == null || !listener.isActiveAndEnabled)
            {
                listener = null;
                listenerTr = null;
                if (now < nextListenerCheck) { focusDistance = 0f; return; }
                nextListenerCheck = now + 1f;
                var found = FindAnyObjectByType<AudioListener>();
                if (found != null && found.isActiveAndEnabled) listener = found;
                else
                {
                    var cam = Camera.main;
                    if (cam == null) { focusDistance = 0f; return; }
                    listener = cam.GetComponent<AudioListener>();
                    if (listener == null) listener = cam.gameObject.AddComponent<AudioListener>();
                    listener.enabled = true;
                }
                listenerTr = listener.transform;
            }
            listenerPos = listenerTr.position;
            var king = game != null ? game.Player : null;
            focusDistance = king != null ? Mathf.Min(MaxFocusDistance, Vector3.Distance(listenerPos, king.transform.position)) : 0f;
        }
    }
}
