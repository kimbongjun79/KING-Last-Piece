using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 일섬의 왕관 (keystone, design doc §3): heavy damage ×2.5 and charge time −40%; the price, light attacks (combo hits
    /// and the gap-closer dash) deal 60% less. Its rush leaves a thick gold lane (<see cref="PowerFeedback"/>) and the
    /// full-charge release cuts a long line of light along the lane.
    /// </summary>
    public sealed class IssenCrown : ItemEffect
    {
        public const string Key = "ks_issen";
        const float HeavyDamage = 2.5f, ChargeTime = 0.6f, LightDamage = 0.4f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(Key, () => new IssenCrown());

        public override void ModifyStats(PlayerStats s)
        {
            s.heavyDamageMult *= HeavyDamage;
            s.heavyChargeTimeMult *= ChargeTime;
        }

        public override void ModifyOutgoing(HitContext h)
        {
            if (h.kind == DamageKind.Direct && !h.isHeavy && (h.sourceId == "light" || h.sourceId == "gap")) h.multiplier *= LightDamage;
        }

        public override void OnHeavyRelease(HeavyInfo hv)
        {
            if (hv.followUp) return;
            // The one flash: a gold blade line shoots ahead along the aim as the rush springs out.
            Vector3 from = hv.from + Vector3.up * 1.1f;
            Vector3 dir = hv.direction;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            dir.Normalize();
            float reach = AttackStyles.RushDistance(hv.charge) * P.HeavyDashLengthMult * P.EffectiveStats.attackRange;
            var mat = MaterialLib.Emissive(PowerFx.TierGold, hv.full ? 6f : 3.5f);
            var line = PieceFactory.Part(PrimitiveType.Cube, null, from + dir * (reach * 0.5f), new Vector3(0.05f, 0.05f, reach),
                mat, Quaternion.LookRotation(dir).eulerAngles);
            line.gameObject.AddComponent<FadeSink>().life = hv.full ? 0.35f : 0.2f;
            Sfx.Play("ATK_Whip_1", hv.from);
        }
    }
}
