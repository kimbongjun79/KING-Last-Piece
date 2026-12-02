using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The 무쌍 mode's best run on this machine (PlayerPrefs): a clear (the 체스메가트론 taken) beats any run that fell —
    /// the faster clear first; otherwise the longest time survived, then more pieces taken.
    /// Saved when a run ends; shown on the title and flagged on the results screen when beaten.
    /// </summary>
    public static class BestRecord
    {
        const string Key = "KLP.Musou.Best.";

        public static bool Exists => PlayerPrefs.GetFloat(Key + "Time", 0f) > 0f;
        public static float Time => PlayerPrefs.GetFloat(Key + "Time", 0f);
        public static int Level => PlayerPrefs.GetInt(Key + "Level", 0);
        public static float Damage => PlayerPrefs.GetFloat(Key + "Damage", 0f);
        public static int Kills => PlayerPrefs.GetInt(Key + "Kills", 0);
        public static string Date => PlayerPrefs.GetString(Key + "Date", "");
        /// <summary>The best run is a clear (the 체스메가트론 taken).</summary>
        public static bool Cleared => PlayerPrefs.GetInt(Key + "Cleared", 0) > 0;

        /// <summary>Records a finished run; true when it is the new best.</summary>
        public static bool Submit(float survived, int level, float damage, int kills, bool cleared)
        {
            bool better = !Exists
                || (cleared && !Cleared)
                || (cleared && Cleared && survived < Time - 0.5f)
                || (!cleared && !Cleared && (survived > Time + 0.5f || (Mathf.Abs(survived - Time) <= 0.5f && kills > Kills)));
            if (!better) return false;
            PlayerPrefs.SetFloat(Key + "Time", survived);
            PlayerPrefs.SetInt(Key + "Level", level);
            PlayerPrefs.SetFloat(Key + "Damage", damage);
            PlayerPrefs.SetInt(Key + "Kills", kills);
            PlayerPrefs.SetInt(Key + "Cleared", cleared ? 1 : 0);
            PlayerPrefs.SetString(Key + "Date", System.DateTime.Now.ToString("yyyy.MM.dd"));
            PlayerPrefs.Save();
            return true;
        }

        public static string FormatTime(float seconds) => $"{Mathf.FloorToInt(seconds / 60f):00}:{Mathf.FloorToInt(seconds % 60f):00}";
    }

    /// <summary>
    /// The normal mode's best clear on this machine (PlayerPrefs): the fewest deaths, then the shorter time. Saved when the
    /// ten rounds are won; shown on the title and flagged on the victory screen when beaten.
    /// </summary>
    public static class NormalRecord
    {
        const string Key = "KLP.Normal.Best.";

        public static bool Exists => PlayerPrefs.GetInt(Key + "Cleared", 0) > 0;
        public static int Deaths => PlayerPrefs.GetInt(Key + "Deaths", 0);
        public static float Time => PlayerPrefs.GetFloat(Key + "Time", 0f);
        public static string Date => PlayerPrefs.GetString(Key + "Date", "");

        /// <summary>Records a clear; true when it is the new best.</summary>
        public static bool Submit(int deaths, float time)
        {
            bool better = !Exists || deaths < Deaths || (deaths == Deaths && time < Time);
            if (!better) return false;
            PlayerPrefs.SetInt(Key + "Cleared", 1);
            PlayerPrefs.SetInt(Key + "Deaths", deaths);
            PlayerPrefs.SetFloat(Key + "Time", time);
            PlayerPrefs.SetString(Key + "Date", System.DateTime.Now.ToString("yyyy.MM.dd"));
            PlayerPrefs.Save();
            return true;
        }

        const string ChallengeKey = "KLP.Normal.Challenge.";
        /// <summary>The furthest unfinished run: the round reached, then the pieces captured.</summary>
        public static int ChallengeRound => PlayerPrefs.GetInt(ChallengeKey + "Round", 0);
        public static int ChallengeKills => PlayerPrefs.GetInt(ChallengeKey + "Kills", 0);

        /// <summary>
        /// Records an unfinished run (round reached, captures); true when it is the new best — never while a clear is on
        /// record (a clear always ranks above a run that stopped).
        /// </summary>
        public static bool SubmitChallenge(int round, int kills)
        {
            if (Exists || kills <= 0) return false;
            bool better = round > ChallengeRound || (round == ChallengeRound && kills > ChallengeKills);
            if (!better) return false;
            PlayerPrefs.SetInt(ChallengeKey + "Round", round);
            PlayerPrefs.SetInt(ChallengeKey + "Kills", kills);
            PlayerPrefs.Save();
            return true;
        }
    }
}
