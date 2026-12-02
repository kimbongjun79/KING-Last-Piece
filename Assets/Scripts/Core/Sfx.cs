using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Sound event hub. Gameplay code calls <see cref="Play(string, Vector3)"/> at every moment a sound belongs and
    /// <see cref="Stop(string)"/> when a looping sound's state ends; ids match Docs/Sound/sounds_v2.json (runtime copy:
    /// Resources/Audio/sound_table.json). <see cref="SoundPlayer"/> plays them; other listeners (the sound-reference capture
    /// in the labs) subscribe to <see cref="Played"/> too.
    /// </summary>
    public static class Sfx
    {
        /// <summary>id, world position (Vector3.zero with <c>is2D</c> = true for UI / global sounds).</summary>
        public static event System.Action<string, Vector3, bool> Played;

        /// <summary>id, position, all: stop every voice of the id (<c>all</c>) or only the one nearest the position.</summary>
        public static event System.Action<string, Vector3, bool> Stopped;

        /// <summary>
        /// Extra pitch in semitones of the event being dispatched (0 except during <see cref="Play(string, Vector3, float)"/>);
        /// read by <see cref="Played"/> listeners inside the call.
        /// </summary>
        public static float Semitones { get; private set; }

        /// <summary>3D sound at a world position.</summary>
        public static void Play(string id, Vector3 position)
        {
            if (!string.IsNullOrEmpty(id)) Played?.Invoke(id, position, false);
        }

        /// <summary>3D sound at a world position, pitched by <paramref name="semitones"/> (rising series, e.g. seated rounds).</summary>
        public static void Play(string id, Vector3 position, float semitones)
        {
            if (string.IsNullOrEmpty(id)) return;
            Semitones = semitones;
            try { Played?.Invoke(id, position, false); }
            finally { Semitones = 0f; }
        }

        /// <summary>2D sound (UI, music, global stingers).</summary>
        public static void Play(string id)
        {
            if (!string.IsNullOrEmpty(id)) Played?.Invoke(id, Vector3.zero, true);
        }

        /// <summary>Stops (with a short fade) every playing voice of a looping sound, music or ambience.</summary>
        public static void Stop(string id)
        {
            if (!string.IsNullOrEmpty(id)) Stopped?.Invoke(id, Vector3.zero, true);
        }

        /// <summary>Stops the voice of <paramref name="id"/> nearest <paramref name="near"/> (a per-piece loop among several).</summary>
        public static void Stop(string id, Vector3 near)
        {
            if (!string.IsNullOrEmpty(id)) Stopped?.Invoke(id, near, false);
        }

        /// <summary>
        /// Volume factor of a sound id from the options, by its category in the sound table: music and ambience follow the
        /// music volume, sfx / ui / foley the effects volume. The master volume is already applied by
        /// <see cref="AudioListener.volume"/>; the sound player multiplies each source's volume by this.
        /// </summary>
        public static float Gain(string id)
        {
            var e = SoundTable.Find(id);
            return e != null && e.UsesMusicSlider ? GameSettings.MusicVolume : GameSettings.SfxVolume;
        }
    }
}
