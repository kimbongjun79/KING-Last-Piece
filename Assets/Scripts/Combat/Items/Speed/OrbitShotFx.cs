using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 공전 탄환's shot presentation (design doc v0.3 §4: the rounds are fragments of the black pieces). Every effect is
    /// white: thin air trails, the muzzle snap, the impact flash and sparks, and black chips of the struck piece knocked
    /// off it. Weight comes from a camera punch and jolt and a short hit pause; speed from streaks thrown along the shot.
    /// From combo rank D (무쌍) the shot's release — the muzzle flash and rings, a thrown round's snap, the flying rounds'
    /// rings — takes the rank's tint (<see cref="RankWhite"/>); streaks, impacts, the haze and the flight trail stay as they are.
    /// </summary>
    static class OrbitShotFx
    {
        /// <summary>The one colour of the weapon's effects.</summary>
        internal static readonly Color White = new Color(0.96f, 0.97f, 1f);

        static Material trail, faintTrail;

        static Material Tint(Material template, string name, Color c)
        {
            var m = new Material(template) { name = name };
            m.SetColor("_BaseColor", c);
            return m;
        }

        /// <summary>The thin white streak of air a flying round leaves (its gradient fades it out).</summary>
        internal static Material Trail => trail ??= Tint(RangedFx.Streak, "Orbit Air Trail", White);
        /// <summary>The fainter wake of the circling rounds (shown while they whirl during a charge).</summary>
        internal static Material FaintTrail => faintTrail ??= Tint(RangedFx.Streak, "Orbit Orbit Trail", new Color(1f, 1f, 1f, 0.55f));

        static GameManager Game => GameManager.Instance;

        /// <summary>The weapon's white washed toward the King's combo rank colour (<see cref="ComboAura.RankTinted"/>).</summary>
        internal static Color RankWhite => ComboAura.RankTinted(Game != null ? Game.Player : null, White);

        /// <summary>
        /// How hard an effect hits for a given <paramref name="punch"/> (<see cref="OrbitBullets.Punch"/>: 1 = a plain round
        /// at the start of a run, up to 3): sizes, streak counts and speeds grow by about √punch, camera jolts a little more.
        /// </summary>
        static float Grow(float punch) => Mathf.Sqrt(Mathf.Max(0.5f, punch));
        static float Jolt(float punch) => Mathf.Clamp(Mathf.Pow(Mathf.Max(0.5f, punch), 0.75f), 0.6f, 2.2f);
        /// <summary>The struck piece's tint: a faint pale glow, not a white-out (bosses take none — they are hit too often
        /// and their large bodies lit the whole screen white under bloom).</summary>
        static readonly Color HitTint = new Color(0.32f, 0.32f, 0.34f);
        /// <summary>The impact and capture bursts: translucent so rapid volleys don't strobe the screen.</summary>
        static readonly Color SoftBurst = new Color(1f, 1f, 1f, 0.45f);

        /// <summary>
        /// A round fires from the muzzle: a blast and two shock rings punched along the shot (the second a beat later,
        /// further out — the round breaking through the air) in <see cref="RankWhite"/>, a cone of white streaks, a sharp
        /// report, and a kick that grows with the rounds fired (a volley also slams a ring onto the board, in the same tint).
        /// Everything grows with <paramref name="punch"/>. No screen flash or screen crack (rapid volleys strobed the view).
        /// </summary>
        internal static void Muzzle(Vector3 at, Vector3 dir, int rounds, bool heavy, bool full, float punch)
        {
            float grow = Grow(punch), jolt = Jolt(punch);
            float big = (heavy ? 1f + 0.08f * rounds : 0.7f) * grow;
            float ring = Mathf.Min(0.6f, (heavy ? 0.42f : 0.34f) * Mathf.Sqrt(grow));
            Color rank = RankWhite;
            RangedFx.Burst(at, 0.6f * big, rank, heavy ? 0.12f : 0.08f);
            ShockRing.Spawn(at + dir * 0.15f, dir, 0.12f, 0.75f * big, (heavy ? 0.22f : 0.16f) * Mathf.Sqrt(grow), 0f, ring, rank);
            ShockRing.Spawn(at + dir * 0.9f * grow, dir, 0.08f, 0.5f * big, 0.14f, 0.05f, ring * 0.7f, rank);
            if (punch >= 1.6f) ShockRing.Spawn(at + dir * 1.8f * grow, dir, 0.1f, 0.6f * big, 0.16f, 0.09f, ring * 0.55f, rank);
            StreakSpray.Spawn(at, dir, Mathf.RoundToInt((heavy ? 10 + rounds : 7) * grow), 14f + 4f * (grow - 1f),
                (heavy ? 13f : 11f) * grow, White, (heavy ? 0.8f : 0.6f) * grow, 0.14f);
            Sfx.Play("THR_Release", at);
            if (heavy) Sfx.Play("IMP_CrackBurst", at);
            var rig = Game != null ? Game.Rig : null;
            if (rig == null) return;
            if (heavy)
            {
                rig.Kick(Mathf.Min(0.5f, (0.12f + 0.02f * rounds + (full ? 0.08f : 0f)) * jolt));
                rig.Shake((0.12f + 0.015f * rounds) * jolt);
                if (Game.Player != null)
                    ItemFx.Play("vfx_Shockwave_01", Game.Player.FlatPos, rank, (full ? 0.75f : 0.55f) * Game.Player.ModelScale * grow, gap: 0.05f);
            }
            else
            {
                rig.Kick(0.1f * jolt);
                rig.Shake(0.06f * jolt);
            }
        }

        /// <summary>One of a volley's rounds flung after the first: a small snap and ring (the rank's tint), a few white streaks, a light jolt.</summary>
        internal static void Throw(Vector3 at, Vector3 dir, float punch)
        {
            float grow = Grow(punch);
            Color rank = RankWhite;
            RangedFx.Burst(at, 0.6f * grow, rank, 0.08f);
            ShockRing.Spawn(at + dir * 0.1f, dir, 0.08f, 0.45f * grow, 0.12f, 0f, Mathf.Min(0.45f, 0.28f * Mathf.Sqrt(grow)), rank);
            StreakSpray.Spawn(at, dir, Mathf.RoundToInt(4 * grow), 12f, 10f * grow, White, 0.45f * grow, 0.1f);
            Game?.Rig?.Shake(0.04f * Jolt(punch));
        }

        /// <summary>
        /// The shot's wave around a flying round (<see cref="OrbitBulletFx"/>): a faint ring at its tail that widens and
        /// fades behind it, like the muzzle's but smaller; wider and a touch stronger with <paramref name="punch"/>.
        /// Skipped when too many rings are alive.
        /// </summary>
        internal static void FlightRing(Vector3 at, Vector3 dir, float radius, bool hot, float punch)
        {
            if (ShockRing.Live >= ShockRing.FlightCap) return;
            float grow = Grow(punch);
            ShockRing.Spawn(at, dir, radius * 0.6f, radius * (hot ? 2.8f : 2.3f) * grow, (hot ? 0.2f : 0.16f) * Mathf.Sqrt(grow), 0f,
                Mathf.Min(0.4f, (hot ? 0.24f : 0.18f) * Mathf.Sqrt(grow)), RankWhite);
        }

        /// <summary>
        /// A round strikes a piece. The piece takes it: it alone freezes and shudders for a moment (<see cref="EnemyBase.HitFreeze"/>),
        /// takes a faint pale tint (<see cref="HitTint"/>; bosses none), then its top snaps back, it is shoved along the shot and dust
        /// rises at its foot; a pale scar stays where it was hit (<see cref="HitScars"/>). At the contact: a small translucent burst,
        /// a shock ring, sparks carried on along the shot and flakes of its real shell knocked off; a short hit pause and a jolt.
        /// No screen flash. Heavy hits are bigger; a volley's <paramref name="finisher"/> (its last round to land) is the biggest of all.
        /// </summary>
        internal static void Impact(EnemyBase target, Vector3 at, Vector3 dir, bool heavy, bool finisher, int pieceLook, float punch)
        {
            bool boss = target != null && target.IsBoss;
            float grow = Grow(punch), jolt = Jolt(punch);
            float big = (finisher ? 1.45f : heavy ? 1.15f : 1f) * grow;
            if (target != null && !target.IsDead)
            {
                target.HitFreeze(finisher ? 0.14f : heavy ? 0.09f : 0.065f, dir);
                if (!boss) target.Flash(HitTint, finisher ? 0.08f : 0.05f);
                target.HitReel((finisher ? 1.4f : heavy ? 1f : 0.7f) * Mathf.Min(1.6f, grow));
                target.Knock(at - dir * 2f, (finisher ? 0.9f : heavy ? 0.55f : 0.3f) * Mathf.Min(1.6f, grow));
                HitScars.Mark(target, at, dir);
            }
            if (target != null)
                Effects.Sparks(target.transform.position + Vector3.up * 0.08f, new Color(0.62f, 0.6f, 0.58f), (int)(8 * big), 3.4f * big);
            RangedFx.Burst(at, 0.55f * big, SoftBurst, 0.1f * big);
            ShockRing.Spawn(at - dir * 0.1f, dir, 0.15f, 0.95f * big, 0.17f * big, 0f, Mathf.Min(0.6f, 0.38f * Mathf.Sqrt(grow)));
            if (punch >= 1.6f) ShockRing.Spawn(at + dir * 0.3f, dir, 0.2f, 1.4f * big, 0.22f * big, 0.04f, 0.25f);
            StreakSpray.Spawn(at, dir, (int)(9 * big), 55f, 9.5f * big, White, 0.55f * big, 0.18f);
            ShardChips.Spawn(at, dir, (int)(7 * big), 1.05f * big, pieceLook);
            Sfx.Play("THR_SwingHit", at);
            Sfx.Play(heavy ? "IMP_CrackBurst" : "IMP_Dust", at);
            var g = Game;
            if (g == null) return;
            if (finisher)
            {
                g.Rig?.Shake(0.3f * jolt);
                g.Rig?.Kick(0.25f * jolt);
                g.ExtendHitStop(0.09f);
                if (target != null) ItemFx.Play("vfx_Shockwave_01", target.FlatPos, White, 0.8f * grow, gap: 0.05f);
                ItemFx.Play("Sparks explode blue", at, White, 1f * grow, gap: 0.03f);
            }
            else if (heavy)
            {
                g.Rig?.Shake((boss ? 0.22f : 0.16f) * jolt);
                g.Rig?.Kick(0.1f * jolt);
                g.HitStop(0.06f);
                ItemFx.Play("Sparks explode blue", at, White, 0.75f * grow, gap: 0.05f);
            }
            else
            {
                g.Rig?.Shake((boss ? 0.12f : 0.1f) * jolt);
                g.Rig?.Kick(0.08f * jolt);
                g.HitStop(0.045f);
                ItemFx.Play("Sparks explode blue", at, White, 0.5f * grow, gap: 0.08f);
            }
        }

        /// <summary>
        /// A round took a piece: it bursts harder along the shot (rubble thrown farther), a short freeze lands on top of the
        /// hit's, a soft burst and ring, and a fistful of its shell (the capture's own crumble sound plays as before).
        /// </summary>
        internal static void Kill(EnemyBase target, Vector3 at, Vector3 dir, bool heavy, int pieceLook, float punch)
        {
            float grow = Grow(punch), jolt = Jolt(punch);
            if (target != null) target.DeathForce = (heavy ? 2.6f : 2.1f) * Mathf.Min(1.5f, grow);
            RangedFx.Burst(at, (heavy ? 1.4f : 1.1f) * grow, SoftBurst, 0.18f);
            ShockRing.Spawn(at, Vector3.up, 0.2f, (heavy ? 2.2f : 1.7f) * grow, 0.28f, 0f, Mathf.Min(0.55f, 0.38f * Mathf.Sqrt(grow)));
            ShardChips.Spawn(at, dir, Mathf.RoundToInt(12 * grow), 1.4f * grow, pieceLook);
            var g = Game;
            if (g == null) return;
            g.ExtendHitStop(heavy ? 0.08f : 0.06f);
            g.Rig?.Kick((heavy ? 0.22f : 0.16f) * jolt);
            g.Rig?.Shake((heavy ? 0.25f : 0.18f) * jolt);
        }

        /// <summary>
        /// A round lodges in the piece for a beat before it bursts: a copy of <paramref name="round"/> rides on
        /// <paramref name="target"/> at the contact for <see cref="EmbeddedShard.Seconds"/>, then shatters into black beads.
        /// </summary>
        internal static void Embed(Transform round, EnemyBase target, Vector3 at, Vector3 dir) =>
            EmbeddedShard.Spawn(round, target, at, dir);
    }

    /// <summary>A round stuck in a piece: it holds there a moment (moving with the piece's reel), then shatters.</summary>
    sealed class EmbeddedShard : MonoBehaviour
    {
        public const float Seconds = 0.09f;
        Vector3 dir;
        float age;

        internal static void Spawn(Transform round, EnemyBase target, Vector3 at, Vector3 dir)
        {
            if (round == null) return;
            var go = new GameObject("Orbit Embedded Round");
            var e = go.AddComponent<EmbeddedShard>();
            e.dir = dir;
            var mf = round.GetComponent<MeshFilter>();
            var mr = round.GetComponent<MeshRenderer>();
            go.AddComponent<MeshFilter>().sharedMesh = mf != null ? mf.sharedMesh : null;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mr != null ? mr.sharedMaterial : null;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            // Sunk a little into the struck side, pointing along the shot.
            go.transform.SetPositionAndRotation(at + dir * 0.12f, Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            go.transform.localScale = round.lossyScale;
            if (target != null && target.Visual != null) go.transform.SetParent(target.Visual, true);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age < Seconds) return;
            Vector3 at = transform.position;
            ShardChips.Spawn(at, -dir + Vector3.up * 0.3f, 5, 0.9f, 0, shell: false);
            RangedFx.Burst(at, 0.6f, OrbitShotFx.White, 0.1f);
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Pale chipped scars left where rounds hit a piece: a small light-stone flake set on its surface (found from the
    /// model's own vertices at the hit height on the struck side) that moves with it; at most <see cref="PerPiece"/>
    /// per piece, the oldest replaced. They go with the piece's model when it falls.
    /// </summary>
    static class HitScars
    {
        const int PerPiece = 6, Stride = 3;
        static Material scarMat;
        static readonly Dictionary<Mesh, Vector3[]> sampled = new Dictionary<Mesh, Vector3[]>();
        static readonly Dictionary<EnemyBase, Queue<GameObject>> scars = new Dictionary<EnemyBase, Queue<GameObject>>();
        static readonly List<EnemyBase> gonePieces = new List<EnemyBase>();
        static readonly List<Mesh> goneMeshes = new List<Mesh>();
        static readonly List<MeshFilter> scan = new List<MeshFilter>();
        static int nextCleanupFrame;

        static Material ScarMaterial => scarMat ??= MaterialLib.Get(new Color(0.62f, 0.6f, 0.58f), 0.1f, 0f);

        internal static void Mark(EnemyBase e, Vector3 at, Vector3 dir)
        {
            if (e == null || e.Visual == null) return;
            if (GameManager.Instance != null && GameManager.Instance.IsEndless && Time.frameCount >= nextCleanupFrame)
            {
                nextCleanupFrame = Time.frameCount + 120;
                goneMeshes.Clear();
                foreach (var entry in sampled) if (entry.Key == null) goneMeshes.Add(entry.Key);
                foreach (var mesh in goneMeshes) sampled.Remove(mesh);
                gonePieces.Clear();
                foreach (var entry in scars) if (entry.Key == null) gonePieces.Add(entry.Key);
                foreach (var piece in gonePieces) scars.Remove(piece);
            }
            Vector3 toward = -new Vector3(dir.x, 0f, dir.z);
            if (toward.sqrMagnitude < 1e-6f) return;
            toward.Normalize();
            Vector3 center = e.transform.position;
            MeshFilter bestFilter = null;
            Vector3 bestPoint = default;
            float best = float.MinValue;
            e.Visual.GetComponentsInChildren(false, scan);
            foreach (var mf in scan)
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable || mf.name.StartsWith("Orbit")) continue;
                if (!sampled.TryGetValue(mesh, out var pts))
                {
                    var all = mesh.vertices;
                    pts = new Vector3[(all.Length + Stride - 1) / Stride];
                    for (int i = 0, k = 0; i < all.Length; i += Stride, k++) pts[k] = all[i];
                    sampled[mesh] = pts;
                }
                var m = mf.transform.localToWorldMatrix;
                foreach (var lp in pts)
                {
                    Vector3 w = m.MultiplyPoint3x4(lp);
                    if (Mathf.Abs(w.y - at.y) > 0.3f) continue;
                    Vector3 flat = new Vector3(w.x - center.x, 0f, w.z - center.z);
                    float score = Vector3.Dot(flat, toward);
                    if (score > best) { best = score; bestPoint = w; bestFilter = mf; }
                }
            }
            if (bestFilter == null) return;
            Vector3 outward = new Vector3(bestPoint.x - center.x, 0f, bestPoint.z - center.z);
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : toward;
            var scar = new GameObject("Orbit Scar");
            scar.AddComponent<MeshFilter>().sharedMesh = PieceShards.FlakeOf(0, Random.Range(0, PieceShards.Flakes));
            var r = scar.AddComponent<MeshRenderer>();
            r.sharedMaterial = ScarMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float s = Random.Range(0.06f, 0.09f);
            scar.transform.SetPositionAndRotation(bestPoint + outward * 0.005f,
                Quaternion.LookRotation(outward) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            scar.transform.localScale = new Vector3(s, s, s * 0.25f);
            scar.transform.SetParent(bestFilter.transform, true);
            if (!scars.TryGetValue(e, out var q)) scars[e] = q = new Queue<GameObject>();
            q.Enqueue(scar);
            while (q.Count > PerPiece) { var old = q.Dequeue(); if (old != null) Object.Destroy(old); }
            if (scars.Count > 64)
            {
                // Forget pieces that are gone.
                gonePieces.Clear();
                foreach (var kv in scars) if (kv.Key == null) gonePieces.Add(kv.Key);
                foreach (var k in gonePieces) scars.Remove(k);
            }
        }
    }

    /// <summary>
    /// A soft ring punched out along a direction (white unless tinted): a quad facing along the axis, textured with a thin
    /// bright band in a wide faint halo and a faint fill (<see cref="RangedFx.RingTexture"/>), alpha-blended; it widens fast
    /// (ease-out) and fades. The band thins a little as it widens, so the wave reads as air pushed outward.
    /// </summary>
    sealed class ShockRing : MonoBehaviour
    {
        /// <summary>Rings alive now; the flying rounds' own rings stop at <see cref="FlightCap"/> (the shots' never do).</summary>
        internal static int Live;
        internal const int FlightCap = 60;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static Material mat;
        static MaterialPropertyBlock block;
        MeshRenderer ring;
        float from, to, life, delay, alpha, age;
        Color tint = Color.white;

        /// <param name="normal">The ring's axis (the shot's direction).</param>
        /// <param name="alpha">Peak opacity (it fades from there).</param>
        /// <param name="tint">The ring's colour (its alpha is ignored); white when not given.</param>
        internal static void Spawn(Vector3 center, Vector3 normal, float fromRadius, float toRadius, float life, float delay, float alpha,
            Color? tint = null)
        {
            var go = new GameObject("Orbit Shock Ring");
            Vector3 axis = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.forward;
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(axis) * Quaternion.Euler(0f, 0f, Random.value * 360f));
            var r = go.AddComponent<ShockRing>();
            Live++;
            r.from = fromRadius;
            r.to = toRadius;
            r.life = life;
            r.delay = delay;
            r.alpha = alpha;
            if (tint.HasValue) r.tint = tint.Value;
            go.AddComponent<MeshFilter>().sharedMesh = RangedFx.Quad;
            r.ring = go.AddComponent<MeshRenderer>();
            if (mat == null)
            {
                mat = new Material(RangedFx.White) { name = "Orbit Shock Ring" };
                mat.SetTexture("_BaseMap", RangedFx.RingTexture);
                mat.SetFloat("_Cull", 0f);   // seen from either side of the shot
            }
            r.ring.sharedMaterial = mat;
            r.ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.ring.receiveShadows = false;
            r.ring.enabled = delay <= 0f;
            r.LateUpdate();
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            float t = age - delay;
            if (t < 0f) return;
            ring.enabled = true;
            float p = Mathf.Clamp01(t / life);
            float ease = 1f - (1f - p) * (1f - p) * (1f - p);
            float radius = Mathf.Lerp(from, to, ease);
            // The texture's band sits at RingTexture's radius share of the quad's half-size.
            transform.localScale = Vector3.one * (2f * radius / RangedFx.RingBand);
            block ??= new MaterialPropertyBlock();
            float a = alpha * (1f - p) * (1f - p * 0.5f);
            block.SetColor(BaseColorId, new Color(tint.r, tint.g, tint.b, a));
            ring.SetPropertyBlock(block);
            if (p >= 1f) Destroy(gameObject);
        }

        void OnDestroy() => Live--;
    }

    /// <summary>
    /// Flakes of each piece's shell (curved patches of its real surface at chest height, cut from the enemies' own FBX)
    /// that a round's hit knocks off it, in that piece's own black material (<see cref="MaterialOf"/>).
    /// </summary>
    static class PieceShards
    {
        /// <summary>Looks: 0 a plain chunk; 1–5 pawn, knight, bishop, rook, queen (<c>(int)PieceType + 1</c>).</summary>
        public const int Looks = 6;
        /// <summary>Shell flakes per look.</summary>
        public const int Flakes = 3;
        /// <summary>Longest side of a mesh (a chip's size scales it).</summary>
        const float Extent = 1.5f;

        static readonly Mesh[,] flakes = new Mesh[Looks, Flakes];
        static readonly Material[] materials = new Material[Looks];
        static readonly bool[] built = new bool[Looks];
        static Material fallbackMat;
        static readonly List<MeshFilter> sourceFilters = new List<MeshFilter>();

        public static Material MaterialOf(int look) { Ensure(look = Mathf.Clamp(look, 0, Looks - 1)); return materials[look] != null ? materials[look] : FallbackMaterial; }
        /// <summary>A flake of look <paramref name="look"/>'s shell (variant wraps), or a bead when the model can't be read.</summary>
        public static Mesh FlakeOf(int look, int variant)
        {
            Ensure(look = Mathf.Clamp(look, 0, Looks - 1));
            var m = flakes[look, ((variant % Flakes) + Flakes) % Flakes];
            return m != null ? m : OrbitBulletFx.RoundMesh;
        }
        static Material FallbackMaterial => fallbackMat ??= MaterialLib.Get(new Color(0.07f, 0.07f, 0.08f), 0.85f, 0.3f);

        static void Ensure(int look)
        {
            if (built[look]) return;
            built[look] = true;
            var holder = new GameObject("Shard source (temp)");
            try
            {
                var type = look == 0 ? PieceType.Pawn : (PieceType)(look - 1);
                var model = PieceFactory.BuildEnemy(type, holder.transform);
                holder.SetActive(false);
                if (model == null) return;
                var verts = new List<Vector3>();
                var norms = new List<Vector3>();
                var tris = new List<int>();
                Material mat = null;
                holder.GetComponentsInChildren(true, sourceFilters);
                foreach (var mf in sourceFilters)
                {
                    var mesh = mf.sharedMesh;
                    if (mesh == null || !mesh.isReadable) continue;
                    var m = mf.transform.localToWorldMatrix;
                    int at = verts.Count;
                    var mv = mesh.vertices;
                    var mn = mesh.normals;
                    for (int i = 0; i < mv.Length; i++)
                    {
                        verts.Add(m.MultiplyPoint3x4(mv[i]));
                        norms.Add(mn.Length == mv.Length ? m.MultiplyVector(mn[i]).normalized : Vector3.up);
                    }
                    for (int s = 0; s < mesh.subMeshCount; s++)
                        foreach (int idx in mesh.GetTriangles(s)) tris.Add(at + idx);
                    if (mat == null) mat = mf.GetComponent<MeshRenderer>()?.sharedMaterial;
                }
                if (tris.Count < 30) return;
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (var v in verts) { minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y); }
                float h = maxY - minY;
                // Shell flakes: small patches of the outer surface, facing outward, around chest height.
                for (int f = 0; f < Flakes; f++)
                {
                    float angle = f * 120f + 25f, y0 = minY + h * (0.38f + 0.1f * f);
                    Vector3 facing = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    float reach = h * 0.11f;
                    flakes[look, f] = Cut("Piece flake " + look + "." + f, verts, norms, tris, c =>
                    {
                        Vector3 flat = new Vector3(c.x, 0f, c.z);
                        if (flat.sqrMagnitude < 1e-6f || Vector3.Dot(flat.normalized, facing) < 0.75f) return false;
                        return Mathf.Abs(c.y - y0) < reach;
                    });
                }
                materials[look] = mat;
            }
            finally { sourceFilters.Clear(); Object.Destroy(holder); }
        }

        /// <summary>The triangles whose centres <paramref name="keep"/> accepts, centred, scaled to <see cref="Extent"/> and closed.</summary>
        static Mesh Cut(string name, List<Vector3> verts, List<Vector3> norms, List<int> tris, System.Func<Vector3, bool> keep)
        {
            var remap = new Dictionary<int, int>();
            var sv = new List<Vector3>();
            var sn = new List<Vector3>();
            var st = new List<int>();
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 c = (verts[tris[t]] + verts[tris[t + 1]] + verts[tris[t + 2]]) / 3f;
                if (!keep(c)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int idx = tris[t + k];
                    if (!remap.TryGetValue(idx, out int ni)) { ni = sv.Count; remap[idx] = ni; sv.Add(verts[idx]); sn.Add(norms[idx]); }
                    st.Add(ni);
                }
            }
            if (st.Count < 9) return null;
            var b = new Bounds(sv[0], Vector3.zero);
            foreach (var v in sv) b.Encapsulate(v);
            float scale = Extent / Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            for (int i = 0; i < sv.Count; i++) sv[i] = (sv[i] - b.center) * scale;
            // The cut leaves an open shell: its back faces close it in the same black.
            int n = sv.Count, front = st.Count;
            for (int i = 0; i < n; i++) { sv.Add(sv[i]); sn.Add(-sn[i]); }
            for (int t = 0; t < front; t += 3) { st.Add(st[t] + n); st.Add(st[t + 2] + n); st.Add(st[t + 1] + n); }
            var mesh = new Mesh { name = name };
            if (sv.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(sv);
            mesh.SetNormals(sn);
            mesh.SetTriangles(st, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// Chips knocked off a struck piece: flakes of its real shell (<see cref="PieceShards.FlakeOf"/>) that fly on along the
    /// shot, tumble, bounce on the board and shrink away. <c>shell</c> false: black beads (a shattered round).
    /// </summary>
    sealed class ShardChips : MonoBehaviour
    {
        const int Max = 14;
        const float Life = 0.6f, Gravity = 14f;
        readonly Transform[] chips = new Transform[Max];
        readonly Vector3[] velocity = new Vector3[Max], spin = new Vector3[Max];
        readonly float[] baseSize = new float[Max];
        int count;
        float age;

        internal static void Spawn(Vector3 at, Vector3 dir, int count, float scale, int look, bool shell = true)
        {
            var go = new GameObject("Orbit Hit Chips");
            go.transform.position = at;
            var s = go.AddComponent<ShardChips>();
            s.count = Mathf.Min(Max, count);
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            int variant = Random.Range(0, PieceShards.Flakes);
            for (int i = 0; i < s.count; i++)
            {
                s.baseSize[i] = Random.Range(0.06f, 0.12f) * scale;
                var t = OrbitBulletFx.Round("Chip", go.transform, s.baseSize[i], false);
                if (shell)
                {
                    t.GetComponent<MeshFilter>().sharedMesh = PieceShards.FlakeOf(look, variant + i);
                    t.GetComponent<MeshRenderer>().sharedMaterial = PieceShards.MaterialOf(look);
                }
                t.localRotation = Random.rotation;
                Vector3 v = dir * Random.Range(2.5f, 6f) + Random.insideUnitSphere * 3f;
                v.y = Mathf.Abs(v.y) + Random.Range(1.5f, 3.5f);
                s.velocity[i] = v * scale;
                s.spin[i] = Random.insideUnitSphere * 900f;
                s.chips[i] = t;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            float p = Mathf.Clamp01(age / Life);
            for (int i = 0; i < count; i++)
            {
                var t = chips[i];
                velocity[i].y -= Gravity * dt;
                Vector3 next = t.position + velocity[i] * dt;
                if (next.y < 0.03f) { next.y = 0.03f; velocity[i] = new Vector3(velocity[i].x * 0.5f, -velocity[i].y * 0.3f, velocity[i].z * 0.5f); }
                t.position = next;
                t.Rotate(spin[i] * dt, Space.Self);
                t.localScale = Vector3.one * baseSize[i] * (1f - p * p);
            }
            if (p >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>A burst of short bright streaks thrown in a cone, slowing and fading (no physics, one mesh each).</summary>
    sealed class StreakSpray : MonoBehaviour
    {
        const int Max = 24;
        readonly Transform[] streaks = new Transform[Max];
        readonly Vector3[] velocity = new Vector3[Max];
        Material mat;
        Color color;
        int count;
        float life, age, length;

        internal static void Spawn(Vector3 at, Vector3 dir, int count, float spreadDeg, float speed, Color color, float length, float life)
        {
            var go = new GameObject("Orbit Streaks");
            go.transform.position = at;
            var s = go.AddComponent<StreakSpray>();
            s.color = color;
            s.life = life;
            s.length = length;
            s.count = Mathf.Min(Max, count);
            s.mat = ItemFxMaterialPool.Rent(RangedFx.Streak);
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            for (int i = 0; i < s.count; i++)
            {
                var t = new GameObject("Streak").transform;
                t.SetParent(go.transform, false);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = RangedFx.Quad;
                var r = t.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterial = s.mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                Vector3 d = Quaternion.AngleAxis(Random.Range(-spreadDeg, spreadDeg), Vector3.up) *
                            Quaternion.AngleAxis(Random.Range(-spreadDeg, spreadDeg) * 0.6f, Vector3.Cross(Vector3.up, dir)) * dir;
                s.velocity[i] = d * speed * Random.Range(0.55f, 1.25f);
                s.streaks[i] = t;
            }
            s.LateUpdate();
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            float p = Mathf.Clamp01(age / life);
            var cam = Camera.main;
            Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
            float drag = Mathf.Exp(-9f * Time.deltaTime);
            for (int i = 0; i < count; i++)
            {
                var t = streaks[i];
                velocity[i] *= drag;
                t.position += velocity[i] * Time.deltaTime;
                Vector3 v = velocity[i];
                Vector3 up = Vector3.Cross(fwd, v);
                if (up.sqrMagnitude < 1e-6f) up = Vector3.up;
                t.rotation = Quaternion.LookRotation(fwd, up);
                float len = length * Mathf.Lerp(1f, 0.25f, p) * Mathf.Clamp(v.magnitude / 6f, 0.3f, 1.4f);
                t.localScale = new Vector3(len, len * 0.16f, 1f);
            }
            mat.SetColor("_BaseColor", new Color(color.r, color.g, color.b, 1f - p * p));
            if (p >= 1f) Destroy(gameObject);
        }

        void OnDestroy() => ItemFxMaterialPool.Return(RangedFx.Streak, mat);
    }
}
