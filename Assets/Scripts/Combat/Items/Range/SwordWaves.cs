using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The range tree's 검기 (sword waves), design doc §6 / §6.1. Every route that sends blade light flying goes through
    /// <see cref="Fire"/>: 검풍 (sword_gale), 엑스칼리버 (x_caliber), 폭풍의 왕관 (ks_tempest), the E skill 회전 폭풍.
    /// <para>Damage (Copy): the sending attack's base damage × 50% (대검기 80%) × the attack range, then attack power,
    /// damage and crit in the King's pipeline. Reach 7 m × range (대검기 +30%). Size, colour, sound and board effects
    /// follow the range tiers of §6.1 (100–150 white, 150–200 wider with a gold rim and glowing squares, 200–300 an air
    /// distortion, 300+ a giant wave that shakes the screen).</para>
    /// Item hooks while a wave strikes: <see cref="Striking"/>, <see cref="StrikeHits"/> (일망타진), <see cref="BisectTarget"/>
    /// (일도양단); 저격 검기 grows the wave and its damage with distance; 넌 이미 베였다 marks what it cuts.
    /// </summary>
    public static class SwordWaves
    {
        public const float BaseReach = 7f, BaseShare = 0.5f, GreatShare = 0.8f, GreatReach = 1.3f, StaggerWave = 12f;
        /// <summary>일도양단: a piece at or under this share of its health is cut in two.</summary>
        public const float BisectHealth = 0.2f;

        /// <summary>The King holds an item that sends sword waves (검풍, 엑스칼리버, 폭풍의 왕관).</summary>
        public static bool HasAny(PlayerController p) =>
            p != null && (p.Has("sword_gale") || p.Has("x_caliber") || p.Has("ks_tempest"));

        /// <summary>Share of the attack's damage a wave deals (before the range factor).</summary>
        public static float Share(PlayerController p) => p.Has("great_wave") ? GreatShare : BaseShare;

        /// <summary>How far a wave flies.</summary>
        public static float Reach(PlayerController p) => BaseReach * Range(p) * (p.Has("great_wave") ? GreatReach : 1f);

        static float Range(PlayerController p) => Mathf.Max(0.5f, p.EffectiveStats.attackRange);

        /// <summary>§6.1 tier of a range: 0 (–150%), 1 (150–200%), 2 (200–300%), 3 (300%+).</summary>
        public static int Tier(float range) => range >= 3f ? 3 : range >= 2f ? 2 : range >= 1.5f ? 1 : 0;

        // ---------------------------------------------------------------- strike context (read by item effects)

        /// <summary>True while a sword wave's blow goes through the pipeline.</summary>
        public static bool Striking { get; private set; }
        /// <summary>Pieces this wave's swing has hit, this one included (the sending swing's hits + the wave's own).</summary>
        public static int StrikeHits { get; private set; }
        /// <summary>The swing (<see cref="RangeEffect.Current"/> id) that sent the striking wave; 0 for waves from outside a swing.</summary>
        public static int StrikeSwingId { get; private set; }
        /// <summary>The striking wave's own id (unique per wave).</summary>
        public static int StrikingWaveId { get; private set; }
        /// <summary>The piece being cut in two by this blow (일도양단), or null.</summary>
        public static EnemyBase BisectTarget { get; private set; }

        /// <summary>
        /// Sends one sword wave from <paramref name="from"/> along <paramref name="dir"/>. Damage = <paramref name="sourceDamage"/>
        /// (the sending attack's base damage, before stats) × share × range, as a Copy blow named <paramref name="sourceId"/>.
        /// </summary>
        /// <param name="roll">The blade's roll in degrees: 0 a horizontal crescent; otherwise a standing slash (180 top to bottom, 135 / 225 the X).</param>
        public static void Fire(PlayerController p, Vector3 from, Vector3 dir, float sourceDamage, string sourceId, float roll = 0f) =>
            Launch(p, from, dir, sourceDamage, sourceId, roll, 1f, 0, 0);

        static int presentedFrame = -1;

        internal static SwordWaveItemFx Launch(PlayerController p, Vector3 from, Vector3 dir, float sourceDamage, string sourceId,
            float roll, float widthMul, int swingId, int parentHits)
        {
            if (p == null || sourceDamage <= 0f) return null;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return null;
            dir.Normalize();
            float range = Range(p);
            int tier = Tier(range);
            float damage = sourceDamage * Share(p) * range;
            var wave = SwordWaveItemFx.Create(p, from, dir, Reach(p), range, tier, roll, widthMul, damage, sourceId, swingId, parentHits,
                p.Has("long_shot"));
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
            bool bisect = p.Has("bisect") && !e.IsBoss && e.Health <= e.MaxHealth * BisectHealth;
            Striking = true;
            StrikeHits = w.ParentHits + w.Hits + 1;
            StrikeSwingId = w.SwingId;
            StrikingWaveId = w.GetInstanceID();
            BisectTarget = bisect ? e : null;
            float dealt;
            try { dealt = p.DealDamage(e, damage, DamageKind.Copy, w.SourceId, w.Direction, stagger: StaggerWave); }
            finally
            {
                Striking = false;
                BisectTarget = null;
            }
            if (dealt <= 0f) return false;
            w.Hits++;
            Vector3 at = e.Visual.position + Vector3.up * 1.0f;
            if (bisect && e.IsDead) RangeFx.Split(e, w.Direction, w.Roll);
            else
            {
                Vfx.Hit(at, w.Direction, w.Tier >= 2, e.Visual);
                RangedFx.Burst(at, 1.4f + 0.3f * w.Tier, RangeFx.Tint(w.Tier >= 1 ? RangeFx.Gold : Color.white), RangeFx.Life(0.18f));
            }
            Sfx.Play(e.IsBoss ? "HIT_Boss" : w.Tier >= 3 ? "HIT_Heavy" : "HIT_Light", e.transform.position + Vector3.up);
            if (!e.IsDead) p.Hub.Get<AlreadyCut>()?.Mark(e, damage, w.Direction, w.Roll);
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
        public int SwingId { get; private set; }
        public int ParentHits { get; private set; }
        public int Hits { get; internal set; }
        public int Tier { get; private set; }
        /// <summary>0 at launch → 1 at the end of its reach.</summary>
        public float Progress => reach > 0f ? Mathf.Clamp01(travelled / reach) : 1f;
        /// <summary>저격 검기: ×1 at launch → ×2 at the end of its reach.</summary>
        public float DamageFactor => longShot ? Mathf.Lerp(1f, 2f, Progress) : 1f;

        float reach, size, speed, laneWidth, travelled, slashTimer, sparkTimer;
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
            float roll, float widthMul, float damage, string sourceId, int swingId, int parentHits, bool longShot)
        {
            var go = new GameObject("Sword Wave (item)");
            go.transform.position = new Vector3(from.x, 0.9f, from.z);
            var w = go.AddComponent<SwordWaveItemFx>();
            w.Owner = owner;
            w.Direction = dir;
            w.Roll = roll;
            w.Damage = damage;
            w.SourceId = sourceId;
            w.SwingId = swingId;
            w.ParentHits = parentHits;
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

        Color Tint => longShot ? Color.Lerp(Vfx.Accent, RangeFx.Gold, Progress) : Vfx.Accent;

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
            if (Tier >= 1) Vfx.SlashFollowing(kind, pos, rot, scale * 1.14f, RangeFx.Gold, transform, visualIntensity: RangeFx.Intensity);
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
                glowMat.SetColor("_BaseColor", Tier >= 1 ? new Color(RangeFx.Gold.r, RangeFx.Gold.g, RangeFx.Gold.b, a * RangeFx.Intensity) : new Color(1f, 0.9f, 0.65f, a * RangeFx.Intensity));
            }
            if (haze != null)
            {
                // Wobbling streak behind the blade (world-up quad stretched along the flight).
                float wob = 1f + 0.12f * Mathf.Sin(Time.time * 41f);
                haze.position = transform.position - Direction * (scale * 1.4f);
                haze.rotation = Quaternion.LookRotation(Vector3.up, Direction);
                haze.localScale = new Vector3(scale * 1.6f * wob, scale * 3.2f, 1f) / Mathf.Max(0.01f, transform.localScale.x);
                hazeMat.SetColor("_BaseColor", new Color(0.55f, 0.6f, 0.7f, 0.25f * a * RangeFx.Intensity));
            }
            sparkTimer -= dt;
            if (sparkTimer <= 0f)
            {
                sparkTimer = RangeFx.Softened ? 0.065f : 0.035f;
                Vector3 side = Vector3.Cross(Vector3.up, Direction) * Random.Range(-laneWidth, laneWidth) * size;
                Effects.Sparks(transform.position + side, RangeFx.Tint(Tier >= 1 ? RangeFx.Gold : Vfx.Accent), 1, 4f);
            }
            // 150%+: the squares it passes over glow for a moment.
            if (Tier >= 1)
            {
                var sq = BoardSlots.ToSquare(transform.position);
                if (sq != lastSquare && BoardSlots.OnBoard(sq))
                {
                    lastSquare = sq;
                    SquareRingFx.Spawn(BoardSlots.Center(sq), GameManager.TileSize * 0.48f, RangeFx.Tint(RangeFx.Gold * 0.9f), RangeFx.Life(0.45f), 0f);
                }
            }
            // 저격 검기: the air tears at the end of its reach.
            if (longShot && !pinged && p >= 0.8f)
            {
                pinged = true;
                Sfx.Play("ATK_Whip_2", transform.position);
                RangedFx.Burst(transform.position, 2.2f * size, RangeFx.Tint(RangeFx.Gold), RangeFx.Life(0.2f));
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
