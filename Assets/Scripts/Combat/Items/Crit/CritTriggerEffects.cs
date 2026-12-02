using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 연쇄 번개 (chain_lightning, shared, design doc v0.3 §2): crit chance +15% (the item's stat change), and only when a
    /// DIRECT blow crits, lightning leaps from the piece it struck to two other pieces within 3 m, each for 60% of that
    /// blow's damage (fixed, never a crit). Copies, derived damage and the lightning itself never set it off. Once per
    /// attack — a swing, a rush, one 공전 탄환 light shot — and at most twice per charged volley shot. Inside a live 블랙홀
    /// the pieces held in it are linked first. Electricity is drawn only here, on a real crit.
    /// </summary>
    public sealed class ChainLightning : ItemEffect
    {
        public const string EffectId = "chain_lightning";
        public const string SourceId = "chain_lightning";
        public const float Radius = 3f, Share = 0.6f;
        public const int Targets = 2, VolleyCap = 2;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new ChainLightning());

        readonly List<EnemyBase> picks = new List<EnemyBase>();
        int attackSerial, fired;
        long key = -1;

        public override void OnAttackStart(AttackInfo a) => attackSerial++;

        public override void OnHit(HitContext h)
        {
            if (!h.isCrit || h.kind != DamageKind.Direct || h.target == null || h.finalDamage <= 0f) return;
            long k;
            int cap = 1;
            if (OrbitBullets.Striking && h.sourceId == OrbitBullets.SourceId)
            {
                k = (1L << 40) + OrbitBullets.StrikingVolley;
                if (OrbitBullets.StrikingHeavy) cap = VolleyCap;
            }
            else if (P.IsAttacking && (h.sourceId == "light" || h.sourceId == "heavy" || h.sourceId == "gap")) k = attackSerial;
            else k = (2L << 40) + Time.frameCount;   // E skills, counters: one chain per frame of blows
            if (k != key) { key = k; fired = 0; }
            if (fired >= cap) return;
            fired++;
            Chain(h.target, h.finalDamage * Share, h.direction);
        }

        void Chain(EnemyBase from, float damage, Vector3 fallbackDir)
        {
            var g = GameManager.Instance;
            if (g == null) return;
            Vector3 origin = from.FlatPos;
            bool hole = BlackHoleSkill.TryGetActive(out Vector3 holeCenter, out float holeRadius) &&
                        (origin - holeCenter).magnitude <= holeRadius + from.Radius;
            picks.Clear();
            // Pieces trapped in the black hole first (any of them, wherever in it), then the nearest within 3 m.
            for (int pass = 0; pass < 2 && picks.Count < Targets; pass++)
            {
                if (pass == 0 && !hole) continue;
                while (picks.Count < Targets)
                {
                    EnemyBase best = null;
                    float bestD = float.MaxValue;
                    foreach (var e in g.Enemies)
                    {
                        if (e == null || e == from || e.IsDead || !e.Targetable || picks.Contains(e)) continue;
                        float d = (e.FlatPos - origin).magnitude;
                        bool ok = pass == 0
                            ? (e.FlatPos - holeCenter).magnitude <= holeRadius + e.Radius
                            : d <= Radius + e.Radius;
                        if (ok && d < bestD) { bestD = d; best = e; }
                    }
                    if (best == null) break;
                    picks.Add(best);
                }
            }
            if (picks.Count == 0) return;
            Vector3 a = from.Visual.position + Vector3.up * 1.1f;
            foreach (var next in picks)
            {
                Vector3 b = next.Visual.position + Vector3.up * 1.1f;
                LightningFx.Arc(a, b);
                LightningFx.Impact(b);
                Vector3 dir = next.FlatPos - origin;
                P.DealFixed(next, damage, SourceId, dir.sqrMagnitude > 0.001f ? dir.normalized : fallbackDir);
            }
            Sfx.Play("HIT_Armor", a);
        }
    }
}
