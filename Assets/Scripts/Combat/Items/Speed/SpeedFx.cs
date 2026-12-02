using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// The attack-speed look of the 무쌍 King (design doc §4.1) and the shared machinery of the speed tree's effects.
    /// One runner lives across scenes and only acts in the 무쌍 mode while a run is being played.
    /// <list type="bullet">
    /// <item>Tiers by attack speed (<see cref="Tier"/>): 150% cyan slashes and a longer cyan crown trail, wind at the feet;
    /// 200% a magenta trail beside the cyan one (chromatic fringe) and a touch of chromatic aberration; 250% cyan and magenta
    /// silhouettes trail the King and the world loses some colour; 300% a sonic ring on every swing, a slight lens warp and a
    /// wider view.</item>
    /// <item>Sandevistan look (킹데비스탄, 오버 드라이브's afterimages): the world desaturates, the King's ghosts stay in colour
    /// (<see cref="RequestSandevistan"/>, <see cref="RequestGhosts"/>).</item>
    /// <item>Afterimage ghosts: the King's meshes replayed a few hundredths of a second late, in cyan / magenta.</item>
    /// <item>Delayed copy blows (<see cref="Echo"/>) and cinematic sound-barrier breaks (<see cref="SonicRing"/>).</item>
    /// <item>A screen flash on the post volume (<see cref="Flash"/>).</item>
    /// </list>
    /// Screen-space parts (edge speed lines, combo counter, damage waterfall) are drawn by the HUD.
    /// </summary>
    [DefaultExecutionOrder(-50)]   // before the King: slash tints must be set before he swings this frame
    public sealed class SpeedFx : MonoBehaviour
    {
        // ---------------------------------------------------------------- public state

        /// <summary>0: below 150% attack speed, 1: 150–200%, 2: 200–250%, 3: 250–300%, 4: 300% and over.</summary>
        public static int Tier { get; private set; }
        /// <summary>The King's attack speed this frame (1 = 100%).</summary>
        public static float SpeedLevel { get; private set; } = 1f;
        /// <summary>Seconds on the King's own clock (ignores slow motion, stops while paused). Effects time their ghosts on it.</summary>
        public static float KingClock { get; private set; }

        public static readonly Color Cyan = new Color(0.35f, 1f, 1f);
        public static readonly Color Magenta = new Color(1f, 0.3f, 0.9f);
        public static readonly Color GhostCyan = new Color(0.35f, 1.35f, 1.35f, 0.6f);
        public static readonly Color GhostMagenta = new Color(1.35f, 0.3f, 1.15f, 0.6f);
        /// <summary>The plain attack-speed blur (no item): pale cyan-white, so the items' coloured ghosts stay distinct.</summary>
        public static readonly Color GhostPale = new Color(0.95f, 1.3f, 1.45f, 0.35f);
        // Speed-tree palette: bright active flashes, dim cooldowns and pale cyan wind.
        public static readonly Color CyanFlash = new Color(0.7f, 1.8f, 2f);
        public static readonly Color MagentaFlash = new Color(1.8f, 0.55f, 1.65f);
        public static readonly Color FinisherFlash = new Color(1.4f, 2f, 2.1f);
        public static readonly Color MagentaDim = new Color(0.48f, 0.2f, 0.44f);
        public static readonly Color WindEmission = new Color(1.4f, 1.8f, 1.9f);
        public static readonly Color WindParticle = new Color(0.75f, 0.97f, 1f, 0.55f);
        /// <summary>The Sandevistan world tint: Cyberpunk's sickly yellow-green over the greyed world.</summary>
        public static readonly Color WorldFilter = new Color(0.92f, 1f, 0.82f);

        /// <summary>Tier of an attack speed (1 = 100%).</summary>
        public static int TierOf(float attackSpeed) =>
            attackSpeed >= 3f ? 4 : attackSpeed >= 2.5f ? 3 : attackSpeed >= 2f ? 2 : attackSpeed >= 1.5f ? 1 : 0;

        // Per-frame requests from effects (made during the King's Update, used by the next frame's runner, then cleared).
        static float sandevistanRequest, sandevistanUsed;
        static int ghostRequest, ghostUsed;
        static float flash, sonicRemaining, sonicStrength;

        /// <summary>This frame: the world desaturates by <paramref name="level"/> (0–1); the strongest request wins.</summary>
        public static void RequestSandevistan(float level) => sandevistanRequest = Mathf.Max(sandevistanRequest, Mathf.Clamp01(level));

        /// <summary>This frame: at least <paramref name="count"/> afterimage silhouettes follow the King.</summary>
        public static void RequestGhosts(int count) => ghostRequest = Mathf.Max(ghostRequest, count);

        /// <summary>A white screen flash of <paramref name="strength"/> (post exposure, ~1 = bright), fading in a fraction of a second.</summary>
        public static void Flash(float strength) => flash = Mathf.Max(flash, strength);

        // ---------------------------------------------------------------- echoes (delayed copy blows)

        struct EchoHit
        {
            public PlayerController p;
            public EnemyBase target;
            public float baseDamage, at;
            public DamageKind kind;
            public string sourceId;
            public Vector3 dir;
            public Color color;
        }

        static readonly List<EchoHit> echoes = new List<EchoHit>();

        /// <summary>
        /// A blow on <paramref name="target"/> <paramref name="delay"/> seconds from now (King's clock) through
        /// <see cref="PlayerController.DealDamage"/>, with a small flash in <paramref name="color"/> where it lands.
        /// </summary>
        public static void Echo(PlayerController p, EnemyBase target, float baseDamage, DamageKind kind, string sourceId, Vector3 dir,
            float delay, Color color)
        {
            if (p == null || target == null || baseDamage <= 0f) return;
            echoes.Add(new EchoHit
            {
                p = p, target = target, baseDamage = baseDamage, kind = kind, sourceId = sourceId, dir = dir,
                at = KingClock + Mathf.Max(0f, delay), color = color,
            });
        }

        // ---------------------------------------------------------------- sonic shockfront

        /// <summary>A harmless, rate-limited sound-barrier break; also used by the 300% generic speed look.</summary>
        public static void SonicRing(Vector3 center, float radius)
        {
            if (runner == null || !SonicShockfront.Burst(center, radius)) return;
            SonicPulse(1f);
            Sfx.Play("SPD_SonicBoom", center);
        }

        /// <summary>Short camera crack, white flash and radial lens/fringe impulse, Endless only.</summary>
        public static void SonicPulse(float strength)
        {
            var g = GameManager.Instance;
            if (runner == null || g == null || !g.MusouItems || g.State != GameManager.GameState.Playing ||
                g.Player == null || g.Player.IsDead || g.PlayerDeltaTime <= 0f || sonicRemaining > 0f) return;
            sonicStrength = Mathf.Clamp01(strength);
            sonicRemaining = 0.38f;
            Flash(0.75f * sonicStrength);
            if (g.Rig != null)
            {
                g.Rig.Surge(0.95f * sonicStrength);
                g.Rig.Shake(0.12f * sonicStrength);
            }
        }

        // ---------------------------------------------------------------- runner

        static SpeedFx runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            runner = null;
            Tier = 0;
            SpeedLevel = 1f;
            KingClock = 0f;
            sandevistanRequest = sandevistanUsed = 0f;
            ghostRequest = ghostUsed = 0;
            flash = sonicRemaining = sonicStrength = 0f;
            echoes.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (runner != null) return;
            var go = new GameObject("Speed Fx");
            DontDestroyOnLoad(go);
            runner = go.AddComponent<SpeedFx>();
            go.AddComponent<SonicShockfront>();
            go.AddComponent<LightspeedClones>();
        }

        PlayerController player;
        Transform body;
        ParticleSystem wind;
        Vector3 lastPos;
        bool moving;

        void Update()
        {
            var g = GameManager.Instance;
            var p = g != null ? g.Player : null;
            bool active = p != null && g.MusouItems && g.State == GameManager.GameState.Playing && !p.IsDead;
            float dt = active ? g.PlayerDeltaTime : 0f;
            KingClock += dt;

            sandevistanUsed = sandevistanRequest;
            ghostUsed = ghostRequest;
            sandevistanRequest = 0f;
            ghostRequest = 0;

            // (again while the King's body isn't built yet)
            if (p != player || (p != null && body == null)) Attach(p);
            SpeedLevel = active ? p.EffectiveStats.attackSpeed : 1f;
            Tier = active ? TierOf(SpeedLevel) : 0;

            if (!active)
            {
                echoes.Clear();
                SetWorldFx(false);
                UpdatePost(0f, Time.unscaledDeltaTime);
                return;
            }

            Vector3 pos = p.FlatPos;
            moving = dt > 0f && (pos - lastPos).sqrMagnitude > (0.6f * dt) * (0.6f * dt);
            lastPos = pos;

            // Slash colour: cyan from 150%, magenta during overdrive.
            if (sandevistanUsed >= 0.99f) p.TintSlashes(Magenta, 5);
            else if (Tier >= 1) p.TintSlashes(Cyan, Tier);

            // 300%+: a slightly wider view while swinging.
            if (Tier >= 4 && p.IsAttacking && g.Rig != null) g.Rig.Surge(0.35f);

            SandevistanLook(p);
            UpdateEchoes();
            SetWorldFx(true);
            UpdatePost(dt, Time.unscaledDeltaTime);
        }

        // ---------------------------------------------------------------- Sandevistan (오버 드라이브's afterimages)

        const float TrailEvery = 0.03f, TrailLife = 0.45f;
        float trailClock;

        /// <summary>오버 드라이브 with afterimages earned by its streak: the Sandevistan look replaces its plain ghosts.</summary>
        public static bool Sandevistan(PlayerController p) => p != null && LightspeedCrown.Count(p) > 0;

        /// <summary>The Sandevistan spectrum at <paramref name="hue"/> (0–1 runs cyan → green → yellow → magenta → cyan).</summary>
        public static Color Spectrum(float hue, float alpha)
        {
            Color c = Color.HSVToRGB(Mathf.Repeat(0.5f - hue * 0.85f, 1f), 0.75f, 1f) * 1.6f;
            c.a = alpha;
            return c;
        }

        /// <summary>
        /// Cyberpunk's Sandevistan: while the King moves or swings, an afterimage every 0.03 s in a colour drifting through
        /// the spectrum, lingering ~0.45 s; while he swings, the world greys toward yellow-green (deeper at higher speed).
        /// </summary>
        void SandevistanLook(PlayerController p)
        {
            if (!Sandevistan(p) || body == null) return;
            if ((moving || p.IsAttacking) && KingClock - trailClock >= TrailEvery)
            {
                trailClock = KingClock;
                AfterimageFx.Snapshot(body, Spectrum(KingClock * 0.9f, 0.45f), TrailLife);
            }
            if (p.IsAttacking) RequestSandevistan(Mathf.Lerp(0.3f, 0.8f, Mathf.InverseLerp(1.5f, 5f, SpeedLevel)));
        }

        void LateUpdate()
        {
            var g = GameManager.Instance;
            if (player == null || body == null || g == null || !g.MusouItems) return;
            if (g.State != GameManager.GameState.Playing && g.State != GameManager.GameState.WaveClear) return;
            Record();
            DrawGhosts();
        }

        void Attach(PlayerController p)
        {
            if (player != null) player.OnComboStep -= ComboStepped;
            player = p;
            body = null;
            wind = null;
            parts.Clear();
            framesRecorded = 0;
            if (p == null) return;
            p.OnComboStep += ComboStepped;
            lastPos = p.FlatPos;
            body = p.transform.Find("Body");
            if (body == null) return;
            wind = MakeWind(p.transform);
        }

        /// <summary>300%+: light swings break the sound barrier (at most every 0.8 s); 소닉 붐 holders pulse at buff milestones.</summary>
        void ComboStepped(int step, int length)
        {
            if (Tier < 4 || player == null || KingClock < nextRing) return;
            nextRing = KingClock + 0.8f;
            SonicRing(player.FlatPos, 2.2f * player.AttackRange);
        }

        float nextRing;

        // ---------------------------------------------------------------- wind

        static Material windMaterial;

        static ParticleSystem MakeWind(Transform root)
        {
            if (windMaterial == null)
            {
                var shader = Resources.Load<Shader>("Shaders/DustMote");
                if (shader == null) return null;
                windMaterial = new Material(shader) { name = "Speed Wind", hideFlags = HideFlags.HideAndDontSave };
                windMaterial.SetColor("_Color", WindEmission);
            }
            var go = new GameObject("Speed Wind");
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // the circle shape lies flat on the board
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.42f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startColor = WindParticle;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.55f;
            shape.radiusThickness = 0.3f;
            // A swirl around the feet, rising a little.
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(0f);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(9f);
            vel.radial = new ParticleSystem.MinMaxCurve(0.6f);
            vel.x = new ParticleSystem.MinMaxCurve(0f);
            vel.y = new ParticleSystem.MinMaxCurve(0f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.5f);   // local −z = up (the system is turned flat)
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            fade.color = grad;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = windMaterial;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.06f;
            pr.lengthScale = 2.5f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static readonly float[] WindRate = { 0f, 22f, 34f, 48f, 64f };

        void SetWorldFx(bool on)
        {
            var p = player;
            if (wind != null)
            {
                var em = wind.emission;
                em.rateOverTime = on && (moving || (p != null && p.IsAttacking)) ? WindRate[Mathf.Clamp(Tier, 0, 4)] : 0f;
            }
        }

        // ---------------------------------------------------------------- echoes

        void UpdateEchoes()
        {
            for (int i = 0; i < echoes.Count; i++)
            {
                var e = echoes[i];
                if (e.at > KingClock) continue;
                echoes.RemoveAt(i--);
                if (e.p == null || e.target == null || e.target.IsDead) continue;
                Vector3 at = e.target.Visual.position + Vector3.up * 1.0f;
                float dealt = e.p.DealDamage(e.target, e.baseDamage, e.kind, e.sourceId, e.dir);
                if (dealt <= 0f) continue;
                HitFlashFx.Spawn(at, e.color, 0.6f);
                Effects.Sparks(at, e.color, 3, 5f);
                if (e.target != null) e.target.Flash(new Color(e.color.r, e.color.g, e.color.b) * 1.2f, 0.05f);
            }
        }


        // ---------------------------------------------------------------- afterimage ghosts

        const int Frames = 48;
        const float GhostSpacing = 0.05f;
        const int MaxGhosts = 8;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly List<MeshFilter> parts = new List<MeshFilter>();
        readonly List<MeshFilter> scan = new List<MeshFilter>();
        readonly List<MeshFilter> drawableParts = new List<MeshFilter>();
        readonly Dictionary<MeshFilter, MeshRenderer> partRenderers = new Dictionary<MeshFilter, MeshRenderer>();
        Matrix4x4[,] partMats = new Matrix4x4[Frames, 0];
        readonly Matrix4x4[] bodyMats = new Matrix4x4[Frames];
        readonly float[] frameTimes = new float[Frames];
        int head, framesRecorded;
        float lastRecorded = -1f;
        static Material ghostMaterial;
        static bool ghostMaterialMissing;
        MaterialPropertyBlock block;

        /// <summary>Ghosts asked for by items (오버 드라이브's afterimages, 킹데비스탄): drawn in their colours. 오버 드라이브's own become the Sandevistan trail.</summary>
        int ItemGhosts() => Sandevistan(player) ? ghostUsed : Mathf.Max(ghostUsed, LightspeedCrown.Count(player));

        /// <summary>
        /// Ghosts to draw now. 오버 드라이브's Sandevistan trail follows the King while he moves or swings; every other
        /// ghost (킹데비스탄's, 오버 드라이브's plain ones, and the 1 / 2 / 3 speed blurs from 150% attack speed) only while
        /// he swings — walking leaves none.
        /// </summary>
        int GhostCount()
        {
            if (Sandevistan(player)) return Mathf.Min(ItemGhosts(), MaxGhosts);
            if (!player.IsAttacking) return 0;
            int n = ItemGhosts();
            if (Tier >= 1) n = Mathf.Max(n, Mathf.Min(Tier, 3));
            return Mathf.Min(n, MaxGhosts);
        }

        void Record()
        {
            if (Mathf.Approximately(lastRecorded, KingClock) && framesRecorded > 0) return;
            lastRecorded = KingClock;
            // Keep the live hierarchy scan: crowns and item visuals can be added, hidden or replaced.
            // Renderer references and the filtered list are reused, so each part is tested only once.
            body.GetComponentsInChildren(false, scan);
            drawableParts.Clear();
            foreach (var mf in scan) if (Drawable(mf)) drawableParts.Add(mf);
            if (drawableParts.Count != parts.Count)
            {
                parts.Clear();
                parts.AddRange(drawableParts);
                partMats = new Matrix4x4[Frames, parts.Count];
                framesRecorded = 0;
            }
            head = (head + 1) % Frames;
            frameTimes[head] = KingClock;
            bodyMats[head] = body.localToWorldMatrix;
            for (int i = 0; i < parts.Count; i++)
                partMats[head, i] = parts[i] != null ? parts[i].transform.localToWorldMatrix : Matrix4x4.zero;
            framesRecorded = Mathf.Min(Frames, framesRecorded + 1);
        }

        bool Drawable(MeshFilter mf)
        {
            if (mf == null || mf.sharedMesh == null) return false;
            if (!partRenderers.TryGetValue(mf, out var r) || r == null)
                partRenderers[mf] = r = mf.GetComponent<MeshRenderer>();
            return r != null && r.enabled;
        }

        void DrawGhosts()
        {
            int n = GhostCount();
            if (n <= 0 || framesRecorded < 2 || parts.Count == 0 || !EnsureGhostMaterial()) return;
            block ??= new MaterialPropertyBlock();
            var rp = new RenderParams(ghostMaterial)
            {
                matProps = block,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Vector3 curPos = body.position;
            Quaternion curRot = body.rotation;
            int itemGhosts = ItemGhosts();
            bool critImages = ghostUsed <= 0 && LightspeedCrown.Count(player) > 0;
            for (int gi = 0; gi < n; gi++)
            {
                int f = FrameAt(KingClock - GhostSpacing * (gi + 1));
                if (f < 0) break;
                Matrix4x4 bm = bodyMats[f];
                // A ghost right inside the King (standing still) would only light him up: fade it in with the distance.
                float apart = (bm.GetPosition() - curPos).magnitude / 0.3f;
                float turned = Quaternion.Angle(bm.rotation, curRot) / 35f;
                float vis = Mathf.Clamp01(Mathf.Max(apart, turned));
                if (vis <= 0.02f) continue;
                Color c = gi >= itemGhosts ? GhostPale
                    : critImages ? LightspeedCrown.Tint(gi)
                    : gi % 2 == 0 ? GhostCyan : GhostMagenta;
                c.a *= vis * (1f - 0.45f * gi / Mathf.Max(1f, n));
                block.SetColor(ColorId, c);
                for (int i = 0; i < parts.Count; i++)
                {
                    var mf = parts[i];
                    if (mf == null) continue;
                    var mesh = mf.sharedMesh;
                    if (mesh == null) continue;
                    var m = partMats[f, i];
                    for (int s = 0; s < mesh.subMeshCount; s++) Graphics.RenderMesh(rp, mesh, s, m);
                }
            }
        }

        /// <summary>The newest recorded frame at or before <paramref name="time"/>, or −1.</summary>
        int FrameAt(float time)
        {
            for (int k = 0; k < framesRecorded; k++)
            {
                int f = (head - k + Frames) % Frames;
                if (frameTimes[f] <= time) return f;
            }
            return framesRecorded > 0 ? (head - framesRecorded + 1 + Frames) % Frames : -1;
        }

        static bool EnsureGhostMaterial()
        {
            if (ghostMaterial != null) return true;
            if (ghostMaterialMissing) return false;
            var shader = Resources.Load<Shader>("Shaders/Afterimage");
            if (shader == null) { ghostMaterialMissing = true; return false; }
            ghostMaterial = new Material(shader) { name = "Speed Ghost", hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        // ---------------------------------------------------------------- post-processing (own volume)

        Volume volume;
        VolumeProfile profile;
        ColorAdjustments color;
        ChromaticAberration aberration;
        LensDistortion lens;
        MotionBlur blur;
        Camera cameraSeen;
        float desat, fringe, warp, filter, smear;

        static readonly float[] TierAberration = { 0f, 0f, 0.12f, 0.2f, 0.3f };

        void EnsureVolume()
        {
            if (volume != null) return;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Speed Look (runtime)";
            color = profile.Add<ColorAdjustments>(true);
            aberration = profile.Add<ChromaticAberration>(true);
            lens = profile.Add<LensDistortion>(true);
            // Object motion blur smears the King's swings; kept low on the camera so the board doesn't wash.
            blur = profile.Add<MotionBlur>(true);
            blur.mode.Override(MotionBlurMode.CameraAndObjects);
            blur.quality.Override(MotionBlurQuality.Medium);
            blur.clamp.Override(0.03f);
            var go = new GameObject("Speed Volume");
            go.transform.SetParent(transform, false);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 99f;   // over the scene's look; the low-health volume (100) still wins where both speak
            volume.sharedProfile = profile;
            volume.weight = 0f;
        }

        void OnDestroy()
        {
            if (profile != null) Destroy(profile);
        }

        /// <param name="dt">King's delta (0 when nothing plays): the look eases toward its target.</param>
        void UpdatePost(float dt, float realDt)
        {
            var g = GameManager.Instance;
            bool sonicActive = g != null && g.MusouItems && g.State == GameManager.GameState.Playing &&
                player != null && !player.IsDead && dt > 0f;
            sonicRemaining = sonicActive ? Mathf.Max(0f, sonicRemaining - realDt) : 0f;
            float sonicEnvelope = sonicRemaining / 0.38f;
            float sonic = sonicStrength * sonicEnvelope * sonicEnvelope;
            if (sonic > 0f && g.Rig != null) g.Rig.Surge(sonic * 0.95f);
            bool swinging = player != null && player.IsAttacking;
            float s = sandevistanUsed;
            float desatTarget = Mathf.Max(75f * s, Tier >= 3 ? 22f : 0f);
            float fringeTarget = TierAberration[Mathf.Clamp(Tier, 0, 4)] + 0.25f * s;
            float warpTarget = Tier >= 4 && swinging ? 1f : 0f;
            // 오버 드라이브: the King's motion smears while he swings or runs, harder up to 500%.
            float smearTarget = LightspeedClones.Active(player) && (swinging || moving)
                ? Mathf.Lerp(0.15f, 0.4f, Mathf.InverseLerp(2f, 5f, SpeedLevel)) : 0f;
            float k = 1f - Mathf.Exp(-8f * realDt);
            desat = Mathf.Lerp(desat, dt > 0f ? desatTarget : 0f, k);
            fringe = Mathf.Lerp(fringe, dt > 0f ? fringeTarget : 0f, k);
            warp = Mathf.Lerp(warp, dt > 0f ? warpTarget : 0f, k);
            smear = Mathf.Lerp(smear, dt > 0f ? smearTarget : 0f, k);
            filter = Mathf.Lerp(filter, dt > 0f ? s : 0f, k);
            flash = Mathf.MoveTowards(flash, 0f, realDt * 5f);

            bool any = desat > 0.5f || fringe > 0.005f || warp > 0.01f || flash > 0.01f || smear > 0.01f || sonic > 0.001f;
            if (!any)
            {
                if (volume != null) volume.weight = 0f;
                return;
            }
            EnsureVolume();
            EnsurePostProcessing();
            volume.weight = 1f;
            color.saturation.Override(-desat);
            color.postExposure.Override(flash * 1.2f);
            color.colorFilter.Override(Color.Lerp(Color.white, WorldFilter, filter));
            aberration.intensity.Override(Mathf.Clamp01(fringe + 0.8f * sonic));
            // A faint breathing warp at 300%+ (the "micro distortion"), widening the view a touch.
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 18f);
            lens.intensity.Override(Mathf.Clamp(-(0.1f + 0.04f * pulse) * warp - 0.42f * sonic, -0.65f, 0f));
            lens.scale.Override(1f);
            blur.intensity.Override(smear);
        }

        void EnsurePostProcessing()
        {
            var cam = Camera.main;
            if (cam == null || cam == cameraSeen) return;
            cameraSeen = cam;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }
    }
}
