using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 회전 폭풍 (E skill, design doc §9): two seconds of a great spin that draws the pieces around in and strikes every
    /// piece within reach every 0.15 s (35 each, faster with attack speed), then flings the gathered pieces outward (200).
    /// The reach follows the attack range. With a sword-wave item the spin sends sword waves all around (twice as many
    /// with 폭풍의 왕관). Look: a column of slashes around the King, a dust swirl and the view widening a little.
    /// </summary>
    public sealed class WhirlwindSkill : ESkillEffect
    {
        public const string EffectId = "e_whirlwind";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reg() => EffectHub.Register(EffectId, () => new WhirlwindSkill());

        const float Duration = 2f, TickEvery = 0.15f, TickDamage = 35f, FlingDamage = 200f;
        const float TickStagger = 4f, FlingStagger = 40f;
        /// <summary>Strike radius in squares at 100% range; pieces are drawn in from <see cref="PullReach"/> times that.</summary>
        const float RadiusSquares = 1.5f, PullReach = 2f, PullSpeed = 6f, BossPull = 0.3f;
        const float SpinDegPerSec = 900f, ColumnEvery = 0.2f, DustEvery = 0.5f, WaveEvery = 0.3f;
        const float FlingSpeed = 13f, FlingUp = 7f;
        const int HitFxPerTick = 6;

        public override float Cooldown => 12f;

        float tickTimer, columnTimer, dustTimer, waveTimer, waveYaw;
        bool spinning, flung;
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();
        static readonly System.Action<EnemyBase, Vector3> NoLanding = (piece, from) => { };

        GameManager Game => GameManager.Instance;
        float Radius => RadiusSquares * GameManager.TileSize * P.EffectiveStats.attackRange;
        float TickInterval => TickEvery / Mathf.Max(0.1f, P.EffectiveStats.attackSpeed);

        public override void OnPressed()
        {
            if (!P.CanStartAction || !Ready) return;
            StartCooldown();
            spinning = true;
            flung = false;
            tickTimer = 0f;
            columnTimer = dustTimer = waveTimer = 0f;
            waveYaw = P.transform.eulerAngles.y;
            P.BeginExternalAction(Duration, false, true, Spin, EndSpin);
            Sfx.Play("ATK_Cyclone", P.FlatPos);
            P.Flash(Vfx.Accent * 1.5f, 0.12f);
            Effects.Wave(P.FlatPos, Radius, Color.white, 0.5f);
            Game.Rig.Shake(0.3f);
        }

        void Spin(float t)
        {
            if (!spinning) return;
            float dt = Game != null ? Game.PlayerDeltaTime : Time.deltaTime;
            float r = Radius;
            Vector3 c = P.FlatPos;

            P.SetPose(BodyPose.P(tilt: 10f, spin: t * SpinDegPerSec, squash: -0.05f));
            Game.Rig.Surge(0.3f);
            Pull(c, r, dt);

            tickTimer -= dt;
            while (tickTimer <= 0f && t < Duration)
            {
                tickTimer += TickInterval;
                Strike(c, r);
            }

            columnTimer -= dt;
            if (columnTimer <= 0f) { columnTimer = ColumnEvery; Column(c, r, t); }
            dustTimer -= dt;
            if (dustTimer <= 0f)
            {
                dustTimer = DustEvery;
                Vfx.Dust(c, r);
                Effects.Shockwave(c, r, Vfx.Accent, 0.35f);
                Sfx.Play("ATK_Cyclone", c);
            }
            waveTimer -= dt;
            if (waveTimer <= 0f && SwordWaves.HasAny(P))
            {
                waveTimer = WaveEvery;
                SendWaves(c);
            }

            if (t >= Duration && !flung) Fling(c, r);
        }

        void EndSpin()
        {
            spinning = false;
            P.SetPose(default);
        }

        /// <summary>Pieces within the pull reach slide toward the King (bosses barely), stopping at his side.</summary>
        void Pull(Vector3 c, float r, float dt)
        {
            float reach = r * PullReach;
            foreach (var e in Game.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable || e.IsAirborne || !e.CanBeGrabbed) continue;
                Vector3 to = c - e.FlatPos;
                float d = to.magnitude;
                float stop = P.Radius + e.Radius + 0.3f;
                if (d > reach + e.Radius || d <= stop) continue;
                float step = Mathf.Min(d - stop, PullSpeed * (e.IsBoss ? BossPull : 1f) * dt);
                e.transform.position += to / d * step;
            }
        }

        void Strike(Vector3 c, float r)
        {
            scratch.Clear();
            scratch.AddRange(Game.Enemies);
            int fx = 0;
            bool any = false;
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - c;
                if (to.magnitude > r + e.Radius) continue;
                Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : P.transform.forward;
                // Tangential: the spin carries the blow around.
                Vector3 swirl = Vector3.Cross(Vector3.up, dir);
                if (P.DealDamage(e, TickDamage, DamageKind.Direct, EffectId, swirl, true, TickStagger) <= 0f) continue;
                any = true;
                if (fx++ < HitFxPerTick) Vfx.Hit(e.Visual.position + Vector3.up, swirl, false, e.Visual);
                else Effects.Sparks(e.transform.position + Vector3.up, Vfx.Accent, 4, 4f);
            }
            if (any) Sfx.Play("HIT_Light", c + Vector3.up);
        }

        /// <summary>The whirlwind column: slashes stacked around the King at three heights, sparks spiralling up.</summary>
        void Column(Vector3 c, float r, float t)
        {
            float reach = r / (RadiusSquares * GameManager.TileSize);
            float yaw = t * SpinDegPerSec;
            for (int k = 0; k < 3; k++)
            {
                Quaternion rot = Quaternion.Euler(0f, yaw + k * 120f, 0f);
                Vfx.Slash(k == 1 ? SlashFxKind.AoeA : SlashFxKind.SlashB, c + Vector3.up * (0.5f + 0.9f * k), rot,
                    (1.1f - 0.15f * k) * Mathf.Max(0.6f, reach), null, k % 2 == 1);
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 around = Quaternion.Euler(0f, yaw + k * 90f, 0f) * Vector3.forward * (r * Random.Range(0.4f, 0.9f));
                Effects.Sparks(c + around + Vector3.up * Random.Range(0.2f, 2.4f), Vfx.Accent, 2, 5f);
            }
        }

        /// <summary>Sword waves all around (4, or 8 with the Tempest crown), turning a little each time.</summary>
        void SendWaves(Vector3 c)
        {
            int n = P.Has("ks_tempest") ? 8 : 4;
            waveYaw += 360f / n * 0.5f;
            for (int k = 0; k < n; k++)
            {
                Vector3 d = Quaternion.Euler(0f, waveYaw + k * 360f / n, 0f) * Vector3.forward;
                SwordWaves.Fire(P, c + d * 0.6f, d, TickDamage, EffectId);
            }
        }

        /// <summary>The finish: every piece within reach takes 200 and is thrown outward (bosses only take the blow).</summary>
        void Fling(Vector3 c, float r)
        {
            flung = true;
            scratch.Clear();
            scratch.AddRange(Game.Enemies);
            float reach = r * 1.2f;
            foreach (var e in scratch)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - c;
                if (to.magnitude > reach + e.Radius) continue;
                Vector3 away = to.sqrMagnitude > 0.0001f ? to.normalized : Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward;
                if (P.DealDamage(e, FlingDamage, DamageKind.Direct, EffectId, away, true, FlingStagger, true) <= 0f) continue;
                Vfx.Hit(e.Visual.position + Vector3.up, away, true, e.Visual);
                if (e.IsDead || e.IsBoss || !e.CanBeGrabbed || e.IsAirborne) continue;
                e.BeginGrab();
                e.Launch(away, FlingSpeed, FlingUp, 0f, false, 0f, NoLanding);
            }
            Sfx.Play("THR_Release", c);
            Vfx.GroundImpact(c, reach, 1.2f, cracks: false);
            Effects.Shockwave(c, reach * 1.3f, Vfx.Accent, 0.45f);
            BoardFx.Ripple(c, reach * 1.5f, 0.8f);
            Game.Rig.Shake(0.55f);
            Game.Rig.Kick(0.35f);
            P.SetPose(default);
        }

        public override void OnRemove()
        {
            if (spinning && P != null && P.InExternalAction) P.EndExternalAction();
        }
    }
}
