using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The 무쌍 mode's range presentation, items or not (design doc §6.1), run beside the King every frame:
    /// <list type="bullet">
    /// <item>Multi-hit: a swing (or a sword wave) that strikes several pieces lengthens the running hit stop a little
    /// with the count (up to 0.08 s; <see cref="GameManager.ExtendHitStop"/> paces it in the 무쌍 mode) and, from five
    /// pieces, plays the multi-hit sound.</item>
    /// <item>From 150% range every hit window ripples the board (big ones with the rattle of squares).</item>
    /// </list>
    /// The camera's pull-back with range lives in <see cref="CameraRig"/>.
    /// </summary>
    [DefaultExecutionOrder(50)]   // after the King (0), before the GameManager's time scale (100)
    public class RangeTiers : MonoBehaviour
    {
        public const float MaxHitStop = 0.08f;
        static RangeTiers instance;

        AttackDef atk;
        int nextWindow, swingHits, shownHits;
        float lastHitAt;
        Vector3 hitCenter;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("Range Tiers");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<RangeTiers>();
        }

        static bool Active(out GameManager g, out PlayerController p)
        {
            g = GameManager.Instance;
            p = g != null ? g.Player : null;
            return g != null && p != null && g.MusouItems && g.State == GameManager.GameState.Playing;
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
            // Once the count settles a moment, sound the multi-hit.
            if (swingHits >= 2 && swingHits > shownHits && Time.unscaledTime - lastHitAt > 0.08f) Flush();
        }

        void Flush()
        {
            if (swingHits < 2 || swingHits <= shownHits) return;
            shownHits = swingHits;
            if (swingHits >= 5) Sfx.Play("HIT_Multi", hitCenter + Vector3.up * 2.6f);
        }

        /// <summary>A hit window opened: board ripple from 150% range.</summary>
        static void Window(PlayerController p, AttackDef a, int i)
        {
            var w = a.hits[i];
            if (w.mark) return;   // the rush's lane only marks
            float reach = p.AttackRange * p.CurrentAttackRangeMul;
            float r = w.range * reach;
            Vector3 center = p.FlatPos + p.transform.forward * (w.forward * reach);
            bool cyclone = w.shape == HitShape.Circle && w.forward < 0.5f && w.range >= 2f && !w.impact;
            int tier = SwordWaves.Tier(p.EffectiveStats.attackRange);   // the tiers read the stat as shown
            if (tier < 1) return;
            if (!cyclone || i == 0) BoardFx.Ripple(center, r, (0.2f + 0.1f * tier) * RangeFx.Intensity);
            if (a.heavy || cyclone || w.impact) Sfx.Play("IMP_BoardRipple", center);
        }

        /// <summary>A sword wave is gone: one that cut through five or more pieces sounds the multi-hit.</summary>
        internal static void NoteWaveDone(SwordWaveItemFx w)
        {
            if (w == null || w.Hits < 5 || !Active(out _, out _)) return;
            Sfx.Play("HIT_Multi", w.transform.position + Vector3.up * 1.6f);
        }
    }
}
