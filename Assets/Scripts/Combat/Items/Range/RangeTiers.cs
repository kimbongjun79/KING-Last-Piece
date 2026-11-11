using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The 무쌍 mode's range presentation, items or not (design doc §6.1), run beside the King every frame:
    /// <list type="bullet">
    /// <item>Multi-hit: a swing (or a sword wave) that strikes several pieces shows "×N" over them
    /// (<see cref="Hud.ShowCount"/>; the last one is kept in <see cref="LastMultiHit"/>), and lengthens the running hit
    /// stop a little with the count (up to 0.08 s; <see cref="GameManager.ExtendHitStop"/> paces it in the 무쌍 mode).</item>
    /// <item>From 150% range every hit window ripples the board (big ones with the rattle of squares).</item>
    /// </list>
    /// The camera's pull-back with range lives in <see cref="CameraRig"/>.
    /// </summary>
    [DefaultExecutionOrder(50)]   // after the King (0), before the GameManager's time scale (100)
    public class RangeTiers : MonoBehaviour
    {
        public const float MaxHitStop = 0.08f;
        static RangeTiers instance;
        static readonly string[] counts = BuildCounts();

        /// <summary>The last multi-hit shown: count, where and when (unscaled time).</summary>
        public static int LastMultiHit { get; private set; }
        public static Vector3 LastMultiHitPos { get; private set; }
        public static float LastMultiHitTime { get; private set; } = -10f;

        AttackDef atk;
        int nextWindow, swingHits, shownHits;
        float lastHitAt;
        Vector3 hitCenter;

        static string[] BuildCounts()
        {
            var s = new string[100];
            for (int i = 0; i < s.Length; i++) s[i] = "×" + i;
            return s;
        }

        static string Count(int n) => n < counts.Length ? counts[n] : "×" + n;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("Range Tiers");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<RangeTiers>();
        }

        /// <summary>A world label (Hud's stamped count): "×N", "스트라이크!".</summary>
        public static void ShowLabel(Vector3 at, string text, Color color, float size = 1f) =>
            Hud.ShowCount(at, text, RangeFx.Tint(color), size * (RangeFx.Softened ? 0.85f : 1f));

        static bool Active(out GameManager g, out PlayerController p)
        {
            g = GameManager.Instance;
            p = g != null ? g.Player : null;
            return g != null && p != null && g.IsEndless && g.State == GameManager.GameState.Playing;
        }

        void Update()
        {
            if (!Active(out var g, out var p)) { atk = null; return; }
            var a = p.CurrentAttack;
            if (a != atk)
            {
                Flush();
                atk = a;
                nextWindow = swingHits = shownHits = 0;
            }
            if (a == null) return;

            float t = p.StateTime;
            while (nextWindow < a.hits.Length && t >= a.hits[nextWindow].start) Window(p, a, nextWindow++);

            int n = p.SwingHits;
            if (n > swingHits)
            {
                swingHits = n;
                lastHitAt = Time.unscaledTime;
                hitCenter = p.FlatPos + p.transform.forward * 1.5f;
                // Hit stop grows with the pieces struck at once.
                if (n >= 3) g.ExtendHitStop(Mathf.Min(MaxHitStop, 0.03f + 0.005f * n));
            }
            // Once the count settles a moment, stamp it over the swing.
            if (swingHits >= 2 && swingHits > shownHits && Time.unscaledTime - lastHitAt > 0.08f) Flush();
        }

        void Flush()
        {
            if (swingHits < 2 || swingHits <= shownHits) return;
            shownHits = swingHits;
            Show(hitCenter + Vector3.up * 2.6f, swingHits);
        }

        static void Show(Vector3 at, int n)
        {
            LastMultiHit = n;
            LastMultiHitPos = at;
            LastMultiHitTime = Time.unscaledTime;
            float size = Mathf.Lerp(1f, 1.8f, Mathf.Clamp01((n - 2) / 18f));
            Color c = n >= 12 ? RangeFx.Gold : n >= 6 ? new Color(1f, 0.92f, 0.7f) : Color.white;
            ShowLabel(at, Count(n), c, size);
            if (n >= 5) Sfx.Play("HIT_Multi", at);
        }

        /// <summary>A hit window opened: board ripple from 150% range.</summary>
        static void Window(PlayerController p, AttackDef a, int i)
        {
            var w = a.hits[i];
            if (w.mark) return;   // the rush's lane only marks
            float range = p.EffectiveStats.attackRange, reach = range * p.CurrentAttackRangeMul;
            float r = w.range * reach;
            Vector3 center = p.FlatPos + p.transform.forward * (w.forward * reach);
            bool cyclone = w.shape == HitShape.Circle && w.forward < 0.5f && w.range >= 2f && !w.impact;
            int tier = SwordWaves.Tier(range);
            if (tier < 1) return;
            if (!cyclone || i == 0) BoardFx.Ripple(center, r, (0.2f + 0.1f * tier) * RangeFx.Intensity);
            if (a.heavy || cyclone || w.impact) Sfx.Play("IMP_BoardRipple", center);
        }

        /// <summary>A sword wave is gone: one that cut through several pieces shows how many.</summary>
        internal static void NoteWaveDone(SwordWaveItemFx w)
        {
            if (w == null || w.Hits < 2 || !Active(out _, out _)) return;
            Show(w.transform.position + Vector3.up * 1.6f, w.Hits);
        }
    }
}
