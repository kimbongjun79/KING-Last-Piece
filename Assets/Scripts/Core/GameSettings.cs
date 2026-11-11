using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Player options (title ▸ 옵션, pause ▸ 옵션): mouse sensitivity and the three volumes. Stored in PlayerPrefs and applied
    /// live — the mouse sensitivity multiplies <see cref="GameInput.Look"/>, the master volume is <see cref="AudioListener.volume"/>,
    /// the music / effects volumes are read per sound id through <see cref="Sfx.Gain"/>.
    /// </summary>
    public static class GameSettings
    {
        public const float SensitivityMin = 0.2f, SensitivityMax = 3f, SensitivityDefault = 1f;
        public const float VolumeDefault = 1f;

        const string SensitivityKey = "KLP.Options.MouseSensitivity";
        const string MasterKey = "KLP.Options.MasterVolume";
        const string MusicKey = "KLP.Options.MusicVolume";
        const string SfxKey = "KLP.Options.SfxVolume";

        static float sensitivity = -1f, master = -1f, music = -1f, sfx = -1f;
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

        /// <summary>0–1; the BGM_ and AMB_ sounds.</summary>
        public static float MusicVolume
        {
            get => Load(ref music, MusicKey, VolumeDefault, 0f, 1f);
            set => Store(ref music, MusicKey, value, 0f, 1f);
        }

        /// <summary>0–1; every other sound (effects, voices, UI).</summary>
        public static float SfxVolume
        {
            get => Load(ref sfx, SfxKey, VolumeDefault, 0f, 1f);
            set => Store(ref sfx, SfxKey, value, 0f, 1f);
        }

        /// <summary>Writes pending changes to disk (called when a drag or a key step ends, not on every value).</summary>
        public static void Flush()
        {
            if (!dirty) return;
            dirty = false;
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply() => AudioListener.volume = MasterVolume;
    }
}
