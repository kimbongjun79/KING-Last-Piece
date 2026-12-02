using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The range route's 검기 (sword waves), design doc §6 / §6.1. Every route that sends blade light flying goes through
    /// <see cref="Fire"/>: 검무 (ks_tempest) and the E skill 회전 폭풍.
    /// <para>Damage (Copy): the sending attack's base damage × 50% × the attack range, then attack power, damage and crit
    /// in the King's pipeline. Reach 7 m × range. Size, colour, sound and board effects follow the range tiers of §6.1
    /// (100–150 white, 150–200 wider with a gold rim and glowing squares, 200–300 an air distortion, 300+ a giant wave that
    /// shakes the screen).</para>
    /// </summary>
    public static class SwordWaves
    {
        public const float BaseReach = 7f, BaseShare = 0.5f, StaggerWave = 12f;

        /// <summary>The King holds an item that sends sword waves (검무).</summary>
        public static bool HasAny(PlayerController p) => p != null && p.Has(TempestCrown.Key);

        /// <summary>How far a wave flies.</summary>
        public static float Reach(PlayerController p) => BaseReach * Range(p);

        static float Range(PlayerController p) => Mathf.Max(0.5f, p.AttackRange);

        /// <summary>§6.1 tier of a range: 0 (–150%), 1 (150–200%), 2 (200–300%), 3 (300%+).</summary>
        public static int Tier(float range) => range >= 3f ? 3 : range >= 2f ? 2 : range >= 1.5f ? 1 : 0;

        /// <summary>
        /// Sends one sword wave from <paramref name="from"/> along <paramref name="dir"/>. Damage = <paramref name="sourceDamage"/>
        /// (the sending attack's base damage, before stats) × share × range, as a Copy blow named <paramref name="sourceId"/>.
        /// </summary>
        /// <param name="roll">The blade's roll in degrees: 0 a horizontal crescent; otherwise a standing slash (180 top to bottom, 135 / 225 the X).</param>
        public static void Fire(PlayerController p, Vector3 from, Vector3 dir, float sourceDamage, string sourceId, float roll = 0f) =>
            Launch(p, from, dir, sourceDamage, sourceId, roll, 1f);

        static int presentedFrame = -1;

        internal static SwordWaveItemFx Launch(PlayerController p, Vector3 from, Vector3 dir, float sourceDamage, string sourceId,
            float roll, float widthMul)
        {
            if (p == null || sourceDamage <= 0f) return null;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return null;
            dir.Normalize();
            float range = Range(p);
            int tier = Tier(p.EffectiveStats.attackRange);   // the item tiers read the stat as shown
            float damage = sourceDamage * BaseShare * range;
            var wave = SwordWaveItemFx.Create(p, from, dir, Reach(p), range, tier, roll, widthMul, damage, sourceId, false);
            // Launch presentation once a frame (eight waves at once sound and shake as one).
            if (presentedFrame != Time.frameCount)
            {
                presentedFrame = Time.frameCount;
                Vector3 at = p.FlatPos;
                Sfx.Play("THR_Release", at);
                if (tier >= 1)
                {
                    Sfx.Play("ATK_Stomp_Charge", at);   // the low "웅"
                    BoardFx.Ripple(at, 3f + 2f * tier, (0.35f + 0.15f * tier) * RangeFx.Intensity);
                }
                if (tier >= 2) Sfx.Play("ATK_Cyclone", at);   // "슈웅"
                if (tier >= 3) GameManager.Instance?.Rig.Shake(0.35f);
            }
            return wave;
        }

        /// <summary>A flying wave passes through <paramref name="e"/>: the blow, its effects and the item reactions.</summary>
        internal static bool Strike(SwordWaveItemFx w, EnemyBase e)
        {
            var p = w.Owner;
            if (p == null || p.IsDead) return false;
            float damage = w.Damage * w.DamageFactor;
            float dealt = p.DealDamage(e, damage, DamageKind.Copy, w.SourceId, w.Direction, stagger: StaggerWave);
            if (dealt <= 0f) return false;
            w.Hits++;
            Vector3 at = e.Visual.position + Vector3.up * 1.0f;
            Vfx.Hit(at, w.Direction, w.Tier >= 2, e.Visual);
            Sfx.Play(e.IsBoss ? "HIT_Boss" : w.Tier >= 3 ? "HIT_Heavy" : "HIT_Light", e.transform.position + Vector3.up);
            // 300%+: the giant wave knocks every piece it cuts off its feet.
            if (w.Tier >= 3 && !e.IsDead && !e.IsBoss) e.ForceLaunch(w.transform.position);
            return true;
        }
    }

    /// <summary>
    /// One flying sword wave of the range tree: NamuFX slashes ride along with it (a crescent, or a standing slash for a
    /// rolled blade), sized by the attack range; it strikes each piece in its lane once (<see cref="SwordWaves.Strike"/>).
    /// Without the NamuFX pack a white crescent mesh flies instead.
    /// </summary>
    public class SwordWaveItemFx : MonoBehaviour
    {
        const float HalfWidth = 1.3f, SlashEvery = 0.11f, SlashScale = 1.5f;
        static Mesh crescent;
        static readonly List<EnemyBase> scratch = new List<EnemyBase>();

        public PlayerController Owner { get; private set; }
        public Vector3 Direction { get; private set; }
        public float Roll { get; private set; }
        public float Damage { get; private set; }
        public string SourceId { get; private set; }
        public int Hits { get; internal set; }
        public int Tier { get; private set; }
        /// <summary>0 at launch → 1 at the end of its reach.</summary>
        public float Progress => reach > 0f ? Mathf.Clamp01(travelled / reach) : 1f;
        /// <summary>저격 검기: ×1 at launch → ×2 at the end of its reach.</summary>
        public float DamageFactor => longShot ? Mathf.Lerp(1f, 2f, Progress) : 1f;

        float reach, size, speed, laneWidth, travelled, slashTimer;
        bool namu, longShot, pinged;
        Vector2Int lastSquare = new Vector2Int(int.MinValue, 0);
        Material coreMat, glowMat, hazeMat;
        Transform haze;
        readonly HashSet<EnemyBase> struck = new HashSet<EnemyBase>();

        bool Standing => Mathf.Abs(Mathf.DeltaAngle(Roll, 0f)) > 1f;
        Quaternion BladeRotation => Quaternion.LookRotation(Direction) * Quaternion.Euler(0f, 0f, Roll);
        /// <summary>Grows a little as it flies (저격 검기: up to ×1.5 at the end).</summary>
        float Growth => longShot ? Mathf.Lerp(0.85f, 1.5f, Progress) : Mathf.Lerp(0.8f, 1.2f, Progress);

        internal static SwordWaveItemFx Create(PlayerController owner, Vector3 from, Vector3 dir, float reach, float range, int tier,
            float roll, float widthMul, float damage, string sourceId, bool longShot)
        {
            var go = new GameObject("Sword Wave (item)");
            go.transform.position = new Vector3(from.x, 0.9f, from.z);
            var w = go.AddComponent<SwordWaveItemFx>();
            w.Owner = owner;
            w.Direction = dir;
            w.Roll = roll;
            w.Damage = damage;
            w.SourceId = sourceId;
            w.Tier = tier;
            w.reach = reach;
            w.longShot = longShot;
            // §6.1: wider from 150%, bigger again from 200%, a board-crossing giant from 300%.
            float tierWidth = tier == 0 ? 1f : tier == 1 ? 1.2f : tier == 2 ? 1.35f : 1.6f;
            w.size = Mathf.Max(0.6f, range) * tierWidth * widthMul;
            w.speed = 20f + 2f * tier;
            // A standing blade cuts a narrower lane than a lying crescent.
            w.laneWidth = HalfWidth * (w.Standing ? 0.6f : 1f);
            go.transform.rotation = w.BladeRotation;
            w.Build();
            return w;
        }

        Color Tint => longShot ? Color.Lerp(RangeFx.White, RangeFx.Ice, Progress) : RangeFx.White;

        void Build()
        {
            namu = Slash();
            if (Tier >= 2) BuildHaze();
            if (namu) return;
            crescent ??= SwordWaveFx.BuildCrescent(24);
            coreMat = new Material(RangedFx.White);
            glowMat = new Material(RangedFx.Streak);
            Layer("Core", coreMat, Vector3.one, 0.02f);
            Layer("Glow", glowMat, new Vector3(1.25f, 1f, 1.6f), 0f);
        }

        /// <summary>Riding slash layers; endless mode omits the duplicate mirror and softens the remaining blade/rim.</summary>
        bool Slash()
        {
            var kind = Standing ? SlashFxKind.SlashBVertical : SlashFxKind.SlashB;
            float scale = SlashScale * size * Growth;
            var rot = BladeRotation;
            Vector3 pos = transform.position;
            bool ok = Vfx.SlashFollowing(kind, pos, rot, scale, Tint, transform, visualIntensity: RangeFx.Intensity);
            if (!ok) return false;
            if (!RangeFx.Softened) Vfx.SlashFollowing(kind, pos, rot, scale, Tint, transform, true);
            if (Tier >= 1) Vfx.SlashFollowing(kind, pos, rot, scale * 1.14f, RangeFx.Ice, transform, visualIntensity: RangeFx.Intensity);
            return true;
        }

        void Layer(string name, Material m, Vector3 scale, float lift)
        {
            var t = new GameObject(name).transform;
            t.SetParent(transform, false);
            t.localScale = scale;
            t.localPosition = Vector3.up * lift;
            t.localRotation = Quaternion.identity;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = crescent;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>200%+: a faint shimmering streak of displaced air trailing the blade.</summary>
        void BuildHaze()
        {
            hazeMat = new Material(RangedFx.Streak);
            haze = new GameObject("Air Distortion").transform;
            haze.SetParent(transform, false);
            haze.gameObject.AddComponent<MeshFilter>().sharedMesh = RangedFx.Quad;
            var r = haze.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = hazeMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Update()
        {
            if (Owner == null) { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            float step = speed * dt;
            travelled += step;
            transform.position += Direction * step;
            float p = Progress, a = p < 0.66f ? 1f : 1f - (p - 0.66f) / 0.34f;
            float scale = HalfWidth * size * Growth;
            if (namu)
            {
                slashTimer -= dt;
                if (slashTimer <= 0f && p < 0.75f) { slashTimer = SlashEvery * (Tier >= 3 ? 0.8f : 1f) * (RangeFx.Softened ? 1.5f : 1f); Slash(); }
            }
            else
            {
                transform.localScale = Vector3.one * scale;
                coreMat.SetColor("_BaseColor", new Color(Tint.r, Tint.g, Tint.b, 0.9f * a * RangeFx.Intensity));
                Color glow = Tier >= 1 ? RangeFx.Ice : RangeFx.White;
                glowMat.SetColor("_BaseColor", new Color(glow.r, glow.g, glow.b, a * RangeFx.Intensity));
            }
            if (haze != null)
            {
                // Wobbling streak behind the blade (world-up quad stretched along the flight).
                float wob = 1f + 0.12f * Mathf.Sin(Time.time * 41f);
                haze.position = transform.position - Direction * (scale * 1.4f);
                haze.rotation = Quaternion.LookRotation(Vector3.up, Direction);
                haze.localScale = new Vector3(scale * 1.6f * wob, scale * 3.2f, 1f) / Mathf.Max(0.01f, transform.localScale.x);
                hazeMat.SetColor("_BaseColor", new Color(RangeFx.Ice.r, RangeFx.Ice.g, RangeFx.Ice.b, 0.25f * a * RangeFx.Intensity));
            }
            // 150%+: the squares it passes over glow for a moment.
            if (Tier >= 1)
            {
                var sq = BoardSlots.ToSquare(transform.position);
                if (sq != lastSquare && BoardSlots.OnBoard(sq))
                {
                    lastSquare = sq;
                    SquareRingFx.Spawn(BoardSlots.Center(sq), GameManager.TileSize * 0.48f, RangeFx.Tint(RangeFx.Ice * 0.9f), RangeFx.Life(0.45f), 0f);
                }
            }
            // Long-range readiness is audible; the Reticle appears only when a distant hit actually lands.
            if (longShot && !pinged && p >= 0.8f)
            {
                pinged = true;
                Sfx.Play("ATK_Whip_2", transform.position);
            }

            float width = laneWidth * size * Growth;
            Vector3 flat = new Vector3(transform.position.x, 0f, transform.position.z);
            Vector3 right = Vector3.Cross(Vector3.up, Direction);
            var game = GameManager.Instance;
            if (game != null)
            {
                scratch.Clear();
                scratch.AddRange(game.Enemies);
                foreach (var e in scratch)
                {
                    if (e == null || e.IsDead || !e.Targetable || struck.Contains(e)) continue;
                    Vector3 to = e.FlatPos - flat;
                    float ahead = Vector3.Dot(to, Direction);
                    if (ahead < -0.6f - e.Radius || ahead > 0.6f + e.Radius) continue;
                    if (Mathf.Abs(Vector3.Dot(to, right)) > width + e.Radius) continue;
                    struck.Add(e);
                    SwordWaves.Strike(this, e);
                    if (Owner == null) break;
                }
            }
            if (travelled >= reach) Destroy(gameObject);
        }

        void OnDestroy()
        {
            RangeTiers.NoteWaveDone(this);
            if (coreMat != null) Destroy(coreMat);
            if (glowMat != null) Destroy(glowMat);
            if (hazeMat != null) Destroy(hazeMat);
        }
    }
}
