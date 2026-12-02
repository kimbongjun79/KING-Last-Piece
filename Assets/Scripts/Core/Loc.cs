namespace KingLastPiece
{
    /// <summary>The game's text languages (options ▸ 언어 / Language). Korean is the original text.</summary>
    public enum Language { Korean = 0, English = 1 }

    /// <summary>
    /// Player-facing text in the chosen language. Every call site carries both texts inline — <c>Loc.T("닫기", "Close")</c> —
    /// so there is no key table to keep in sync; the literals are returned as they are (no allocation). Interpolated text
    /// picks its template with <see cref="En"/>. Text cached across frames (HUD strings, item descriptions) must be rebuilt
    /// when <see cref="Version"/> changes.
    /// </summary>
    public static class Loc
    {
        /// <summary>True when the game is set to English.</summary>
        public static bool En => GameSettings.Language == Language.English;

        /// <summary>The Korean or the English text, by the language setting.</summary>
        public static string T(string ko, string en) => GameSettings.Language == Language.English ? en : ko;

        /// <summary>Bumped on every language change: caches of translated text compare it to know when to rebuild.</summary>
        public static int Version { get; private set; }

        internal static void Changed() => Version++;
    }
}
