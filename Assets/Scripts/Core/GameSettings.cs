using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Player options (title ▸ 옵션, pause ▸ 옵션): mouse sensitivity, the three volumes, the frame-rate cap and the text
    /// language. Stored in
    /// PlayerPrefs and applied live — the mouse sensitivity multiplies <see cref="GameInput.Look"/>, the master volume is
    /// <see cref="AudioListener.volume"/>, the music / effects volumes are read per sound id through <see cref="Sfx.Gain"/>,
    /// the frame-rate cap is <see cref="Application.targetFrameRate"/> (with vSync off, which would override it).
    /// </summary>
    public static class GameSettings
    {
        public const float SensitivityMin = 0.2f, SensitivityMax = 3f, SensitivityDefault = 1f;
        public const float VolumeDefault = 1f;
        /// <summary>[제안 - 개발 기본값] The 프레임 제한 choices in frames per second; 0 is 무제한 (no cap).</summary>
        public static readonly int[] FrameRateChoices = { 30, 60, 120, 144, 240, 0 };
        /// <summary>[제안 - 개발 기본값] The default cap: 60 fps.</summary>
        public const int FrameRateDefault = 60;

        const string SensitivityKey = "KLP.Options.MouseSensitivity";
        const string MasterKey = "KLP.Options.MasterVolume";
        const string MusicKey = "KLP.Options.MusicVolume";
        const string SfxKey = "KLP.Options.SfxVolume";
        const string FrameRateKey = "KLP.Options.FrameRateCap";
        const string LanguageKey = "KLP.Options.Language";

        static float sensitivity = -1f, master = -1f, music = -1f, sfx = -1f;
        static int frameRate = -1, language = -1;
        static bool dirty;

        static float Load(ref float field, string key, float fallback, float min, float max)
        {
            if (field < 0f) field = Mathf.Clamp(PlayerPrefs.GetFloat(key, fallback), min, max);
            return field;
        }

        static void Store(ref float field, string key, float value, float min, float max)
        {
            value = Mathf.Clamp(value, min, max);
            if (Mathf.Approximately(field, value)) return;
            field = value;
            PlayerPrefs.SetFloat(key, value);
            dirty = true;
        }

        /// <summary>Multiplier on the mouse look (0.2× – 3×, default 1×).</summary>
        public static float MouseSensitivity
        {
            get => Load(ref sensitivity, SensitivityKey, SensitivityDefault, SensitivityMin, SensitivityMax);
            set => Store(ref sensitivity, SensitivityKey, value, SensitivityMin, SensitivityMax);
        }

        /// <summary>0–1; applied to every sound through the audio listener.</summary>
        public static float MasterVolume
        {
            get => Load(ref master, MasterKey, VolumeDefault, 0f, 1f);
            set { Store(ref master, MasterKey, value, 0f, 1f); AudioListener.volume = MasterVolume; }
        }

        /// <summary>0–1; the music and ambience categories of the sound table (BGM_, AMB_ and the GAME_ music stingers).</summary>
        public static float MusicVolume
        {
            get => Load(ref music, MusicKey, VolumeDefault, 0f, 1f);
            set => Store(ref music, MusicKey, value, 0f, 1f);
        }

        /// <summary>0–1; the sfx, ui and foley categories of the sound table.</summary>
        public static float SfxVolume
        {
            get => Load(ref sfx, SfxKey, VolumeDefault, 0f, 1f);
            set => Store(ref sfx, SfxKey, value, 0f, 1f);
        }

        /// <summary>Frames-per-second cap, one of <see cref="FrameRateChoices"/> (0 = 무제한); default 60.</summary>
        public static int FrameRateCap
        {
            get
            {
                if (frameRate < 0)
                {
                    int stored = PlayerPrefs.GetInt(FrameRateKey, FrameRateDefault);
                    frameRate = System.Array.IndexOf(FrameRateChoices, stored) >= 0 ? stored : FrameRateDefault;
                }
                return frameRate;
            }
            set
            {
                if (System.Array.IndexOf(FrameRateChoices, value) < 0 || value == FrameRateCap) return;
                frameRate = value;
                PlayerPrefs.SetInt(FrameRateKey, value);
                dirty = true;
                ApplyFrameRate();
            }
        }

        /// <summary>Text language (options ▸ 언어 / Language); default Korean. Changing it bumps <see cref="Loc.Version"/>.</summary>
        public static Language Language
        {
            get
            {
                if (language < 0) language = Mathf.Clamp(PlayerPrefs.GetInt(LanguageKey, (int)Language.Korean), 0, 1);
                return (Language)language;
            }
            set
            {
                int v = Mathf.Clamp((int)value, 0, 1);
                if (v == (int)Language) return;
                language = v;
                PlayerPrefs.SetInt(LanguageKey, v);
                dirty = true;
                Loc.Changed();
            }
        }

        /// <summary>
        /// Puts <see cref="FrameRateCap"/> into effect. Skipped while the balancing bot runs (<see cref="MusouBot.Active"/>):
        /// it keeps its own uncapped frame rate. The lab capture scripts set their own 60 fps after startup.
        /// </summary>
        static void ApplyFrameRate()
        {
            if (MusouBot.Active) return;
            QualitySettings.vSyncCount = 0;   // vSync would override targetFrameRate
            int cap = FrameRateCap;
            Application.targetFrameRate = cap > 0 ? cap : -1;
        }

        /// <summary>Writes pending changes to disk (called when a drag or a key step ends, not on every value).</summary>
        public static void Flush()
        {
            if (!dirty) return;
            dirty = false;
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            AudioListener.volume = MasterVolume;
            ApplyFrameRate();
        }
    }
}
