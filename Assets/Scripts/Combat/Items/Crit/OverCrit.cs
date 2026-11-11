using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 초월 치명 (overcrit, legendary): after a crit, the crit chance over 100% makes extra crits — one sure extra for every
    /// full 100% over, plus one more with the remainder's chance (130% → crit + 30% chance of one extra; 220% → crit + one
    /// extra + 20% chance of another). Each extra deals the crit blow's own damage again (blow × crit damage, no falloff),
    /// lands 0.06 s (real time) after the previous one as its own blow and damage number (popup tier 2, 3, 4…), and fires
    /// the tree's on-extra-crit triggers.
    /// </summary>
    public sealed class OverCrit : CritEffect
    {
        public const string Id_ = "overcrit";
        /// <summary>The source id of an extra crit's blow (<see cref="PlayerController.DealExtraCrit"/>).</summary>
        public const string SourceId = "overcrit";
        /// <summary>Real seconds between one extra crit and the next (the "탁-탁-탁" rhythm).</summary>
        public const float Interval = 0.06f;
        /// <summary>Safety cap on extras from one blow (crit chance 1300%+).</summary>
        const int MaxExtras = 12;
        /// <summary>An extra's stagger, as a share of the crit blow's.</summary>
        const float ExtraStagger = 0.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Id_, () => new OverCrit());

        /// <summary>Sources whose crits make no extras (they come from extras themselves: no cascades).</summary>
        static bool NoExtras(string source) =>
            source == SourceId || source == CrackBurst.SourceId || source == ChainLightning.SourceId;

        struct Rolled { public HitContext hit; public int count; }

        struct Pending
        {
            public EnemyBase target;
            public Vector3 at, dir;
            public float damage, stagger, sourceBase, due;
            public int index;
        }

        // Extras rolled in AfterCrit, waiting for their blow's OnHit (the damage is known only then).
        readonly List<Rolled> rolled = new List<Rolled>(4);
        readonly List<Pending> pending = new List<Pending>(16);
        float clock;

        public override void OnRemove()
        {
            rolled.Clear();
            pending.Clear();
        }

        public override void AfterCrit(HitContext h)
        {
            if (!h.isCrit || NoExtras(h.sourceId)) return;
            float over = h.critChance - 1f;
            if (over <= 0f) return;
            int sure = Mathf.FloorToInt(over);
            int count = sure + (Random.value < over - sure ? 1 : 0);
            if (count <= 0) return;
            rolled.Add(new Rolled { hit = h, count = Mathf.Min(count, MaxExtras) });
        }

        public override void OnHit(HitContext h)
        {
            int k = -1;
            for (int i = 0; i < rolled.Count; i++) if (rolled[i].hit == h) { k = i; break; }
            if (k < 0) return;
            int count = rolled[k].count;
            rolled.RemoveAt(k);

            Vector3 at = h.target != null ? h.target.transform.position : h.position;
            float due = clock;
            for (int i = 1; i <= count; i++)
            {
                due += Interval;
                pending.Add(new Pending
                {
                    target = h.target, at = at, dir = h.direction, damage = h.finalDamage, stagger = h.stagger * ExtraStagger,
                    sourceBase = h.baseDamage, due = due, index = i,
                });
            }
            CritWorldFx.ExtraCritsRolled(count);
            CritTree.ExtraCritsRolled(P, count);
        }

        public override void Tick(float dt)
        {
            // A blow that rolled extras but never landed (no OnHit) leaves nothing behind.
            rolled.Clear();
            var g = GameManager.Instance;
            if (g == null || g.Paused) return;
            clock += Time.unscaledDeltaTime;
            for (int i = 0; i < pending.Count; i++)
            {
                var x = pending[i];
                if (x.due > clock) continue;
                pending.RemoveAt(i--);
                Fire(x);
            }
        }

        void Fire(Pending x)
        {
            var e = x.target;
            bool alive = e != null && !e.IsDead;
            if (alive) x.at = e.transform.position;
            float dealt = alive ? P.DealExtraCrit(e, x.damage, 1 + x.index, x.dir, x.stagger) : 0f;
            CritWorldFx.ExtraCrit(dealt > 0f ? e : null, x.at, x.dir, x.index, e != null && e.IsDead);
            CritTree.ExtraCrit(P, dealt > 0f ? e : null, x.at, x.dir, x.index, dealt, x.sourceBase);
        }
    }
}
