using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Thin, realistic lightning: arcs drawn with the "Lightning Bolt Effect for Unity" sprite sheet (Digital Ruby; copied to
    /// Resources/Lightning/LightningSheet.png, its cyan rows), shaped by midpoint displacement and redrawn every few
    /// frames so they crackle. Each arc snaps out from its source in a few hundredths of a second, flashes, then fades with
    /// re-strikes; long arcs fork into thinner branches. <see cref="Impact"/> adds tiny arcs, thin spark streaks and a
    /// blink of light where a bolt lands. Everything is pooled and capped (<see cref="MaxArcs"/>, <see cref="MaxSparks"/>,
    /// <see cref="MaxLights"/>): a storm of crits only drops the extra visuals, never the damage.
    /// </summary>
    public static class LightningFx
    {
        // ---------------------------------------------------------------- tuning
        public const int MaxArcs = 48, MaxSparks = 64, MaxLights = 3;
        /// <summary>Sprite sheet rows (bottom = 0): 4–7 are the cyan bolts, 7 the thinnest.</summary>
        internal const int SheetRows = 8, FirstRow = 4, ThinRow = 7;
        internal const float Intensity = 3.2f;   // HDR tint: well over the bloom threshold
        internal static readonly Color Tint = new Color(0.85f, 0.95f, 1f);

        static Material streak;
        static Material[] rowMats;
        static readonly Stack<LightningArc> freeArcs = new Stack<LightningArc>();
        static readonly Stack<LightningSpark> freeSparks = new Stack<LightningSpark>();
        static readonly Stack<LightningLight> freeLights = new Stack<LightningLight>();
        internal static int ArcsAlive, SparksAlive, LightsAlive;
        static Transform root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            freeArcs.Clear(); freeSparks.Clear(); freeLights.Clear();
            ArcsAlive = SparksAlive = LightsAlive = 0;
            root = null;
        }

        /// <summary>
        /// The additive material showing sheet row <paramref name="row"/> alone. URP's particle shader ignores texture
        /// tiling, so the sheet is cut into one texture per row on first use (the sheet is imported readable).
        /// </summary>
        internal static Material Row(int row)
        {
            rowMats ??= new Material[SheetRows];
            row = Mathf.Clamp(row, 0, SheetRows - 1);
            if (rowMats[row] != null) return rowMats[row];
            var sheet = Resources.Load<Texture2D>("Lightning/LightningSheet");
            Texture2D tex = null;
            if (sheet != null && sheet.isReadable)
            {
                int h = sheet.height / SheetRows;
                tex = new Texture2D(sheet.width, h, TextureFormat.RGBA32, true) { name = "Lightning Row " + row, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels(sheet.GetPixels(0, row * h, sheet.width, h));
                tex.Apply(true, true);
            }
            return rowMats[row] = RangedFx.AdditiveMaterial("Lightning Row " + row, tex);
        }

        internal static Material Streak => streak ??= RangedFx.Streak;

        static Transform Root
        {
            get
            {
                if (root == null) root = new GameObject("Lightning Fx").transform;   // dies with the scene; the pools forget it
                return root;
            }
        }

        static T Take<T>(Stack<T> pool, string name) where T : Component
        {
            while (pool.Count > 0)
            {
                var c = pool.Pop();
                if (c != null) { c.gameObject.SetActive(true); return c; }
            }
            var go = new GameObject(name);
            go.transform.SetParent(Root, false);
            return go.AddComponent<T>();
        }

        internal static void Release(LightningArc a) { ArcsAlive--; a.gameObject.SetActive(false); freeArcs.Push(a); }
        internal static void Release(LightningSpark s) { SparksAlive--; s.gameObject.SetActive(false); freeSparks.Push(s); }
        internal static void Release(LightningLight l) { LightsAlive--; l.gameObject.SetActive(false); freeLights.Push(l); }

        /// <summary>
        /// A lightning arc from <paramref name="from"/> to <paramref name="to"/> lasting <paramref name="life"/> seconds
        /// (real time). <paramref name="width"/> is the textured band (the visible bolt is about a tenth of it).
        /// </summary>
        public static void Arc(Vector3 from, Vector3 to, float life = 0.24f, float width = 0.36f, bool branches = true)
        {
            if (ArcsAlive >= MaxArcs) return;
            ArcsAlive++;
            Take(freeArcs, "Arc").Begin(from, to, life, width, branches, -1);
        }

        /// <summary>Where a bolt lands: a few tiny arcs around the point, thin spark streaks and a blink of light.</summary>
        public static void Impact(Vector3 at, int arcs = 3, int sparks = 7)
        {
            for (int i = 0; i < arcs && ArcsAlive < MaxArcs; i++)
            {
                Vector3 d = Random.onUnitSphere;
                d.y = Mathf.Abs(d.y) * 0.6f;
                ArcsAlive++;
                Take(freeArcs, "Arc").Begin(at, at + d.normalized * Random.Range(0.35f, 0.85f), Random.Range(0.08f, 0.14f), 0.2f, false, ThinRow);
            }
            for (int i = 0; i < sparks && SparksAlive < MaxSparks; i++)
            {
                SparksAlive++;
                Take(freeSparks, "Spark").Begin(at);
            }
            if (LightsAlive < MaxLights)
            {
                LightsAlive++;
                Take(freeLights, "Flash Light").Begin(at);
            }
        }
    }

    /// <summary>One crackling arc (a main LineRenderer and up to two thinner branches).</summary>
    public sealed class LightningArc : MonoBehaviour
    {
        const float Chaos = 0.17f, BranchChaos = 0.22f, Reveal = 0.035f, Peak = 0.05f, Redraw = 0.035f;
        const int Generations = 5, BranchGenerations = 4, MaxBranches = 2;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        LineRenderer main;
        readonly LineRenderer[] branch = new LineRenderer[MaxBranches];
        MaterialPropertyBlock block;
        readonly List<Vector3> pts = new List<Vector3>(64), work = new List<Vector3>(64);
        Vector3 from, to;
        float life, t, redraw, width;
        int fixedRow, branchCount;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            main = Line("Main");
            for (int i = 0; i < MaxBranches; i++) branch[i] = Line("Branch");
        }

        LineRenderer Line(string n)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = LightningFx.Row(LightningFx.ThinRow);
            l.textureMode = LineTextureMode.Stretch;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.alignment = LineAlignment.View;
            l.numCapVertices = 0;
            l.positionCount = 0;
            return l;
        }

        public void Begin(Vector3 a, Vector3 b, float lifeSeconds, float w, bool withBranches, int row)
        {
            from = a; to = b; life = Mathf.Max(0.05f, lifeSeconds); width = w; fixedRow = row;
            t = 0f; redraw = 0f;
            float len = (b - a).magnitude;
            branchCount = withBranches && len > 1.5f ? Random.Range(1, MaxBranches + 1) : 0;
            for (int i = 0; i < MaxBranches; i++) branch[i].enabled = i < branchCount;
            Strike();
            Apply(1f);
        }

        /// <summary>A fresh jagged shape (and texture row) for the arc and its branches.</summary>
        void Strike()
        {
            Displace(from, to, Generations, Chaos, pts);
            Set(main, pts, fixedRow >= 0 ? fixedRow : Random.Range(LightningFx.FirstRow, LightningFx.SheetRows), width);
            for (int i = 0; i < branchCount; i++)
            {
                int at = Random.Range(pts.Count / 5, pts.Count * 4 / 5);
                Vector3 start = pts[at];
                Vector3 dir = to - from;
                float len = dir.magnitude * Random.Range(0.22f, 0.42f);
                Vector3 axis = Vector3.Cross(dir, Random.onUnitSphere);
                if (axis.sqrMagnitude < 1e-4f) axis = Vector3.up;
                dir = Quaternion.AngleAxis(Random.Range(25f, 50f) * (Random.value < 0.5f ? -1f : 1f), axis) * dir.normalized;
                Displace(start, start + dir * len, BranchGenerations, BranchChaos, work);
                Set(branch[i], work, LightningFx.ThinRow, width * 0.55f);
            }
        }

        /// <summary>Midpoint displacement: each generation splits every segment and pushes the middle sideways (half as far each time).</summary>
        static void Displace(Vector3 a, Vector3 b, int generations, float chaos, List<Vector3> outPts)
        {
            outPts.Clear();
            outPts.Add(a);
            outPts.Add(b);
            float offset = (b - a).magnitude * chaos;
            for (int g = 0; g < generations; g++)
            {
                for (int i = outPts.Count - 1; i > 0; i--)
                {
                    Vector3 p = outPts[i - 1], q = outPts[i];
                    Vector3 d = q - p;
                    Vector3 side = Vector3.Cross(d, Vector3.up);
                    if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(d, Vector3.right);
                    side = Quaternion.AngleAxis(Random.value * 360f, d) * side.normalized;
                    outPts.Insert(i, (p + q) * 0.5f + side * (Random.value + 0.1f) * offset);
                }
                offset *= 0.5f;
            }
        }

        static void Set(LineRenderer l, List<Vector3> p, int row, float w)
        {
            l.positionCount = p.Count;
            for (int i = 0; i < p.Count; i++) l.SetPosition(i, p[i]);
            l.widthMultiplier = w;
            l.sharedMaterial = LightningFx.Row(row);
        }

        void Apply(float brightness)
        {
            // Grow out from the source during the first instants.
            float reveal = Mathf.Clamp01(t / Reveal);
            Tint(main, brightness, reveal);
            for (int i = 0; i < branchCount; i++) Tint(branch[i], brightness * 0.7f, reveal);
        }

        void Tint(LineRenderer l, float brightness, float reveal)
        {
            var c = LightningFx.Tint * (LightningFx.Intensity * brightness);
            c.a = 1f;
            l.GetPropertyBlock(block);
            block.SetColor(BaseColor, c);
            l.SetPropertyBlock(block);
            var g = l.colorGradient;
            // A hard cut at the reveal front: everything past it is invisible.
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, Mathf.Max(0.001f, reveal - 0.001f)),
                        new GradientAlphaKey(0f, Mathf.Min(1f, reveal + 0.001f)) });
            l.colorGradient = g;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            if (t >= life) { LightningFx.Release(this); return; }
            redraw -= dt;
            if (redraw <= 0f) { redraw = Redraw; Strike(); }
            // Peak flash, then a damped fade with re-strikes (the bolt blinks back on a few times).
            float brightness;
            if (t < Reveal + Peak) brightness = 1.35f;
            else
            {
                float k = (t - Reveal - Peak) / Mathf.Max(0.01f, life - Reveal - Peak);
                brightness = (1f - k) * (1f - k);
                if (Random.value < 0.22f) brightness *= 0.15f;
                else if (Random.value < 0.12f) brightness = Mathf.Max(brightness, 0.9f);
            }
            Apply(brightness);
        }
    }

    /// <summary>A thin spark streak flying out from an impact and falling, stretched along its velocity.</summary>
    public sealed class LightningSpark : MonoBehaviour
    {
        LineRenderer line;
        Vector3 pos, vel;
        float life, t;

        void Awake()
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = LightningFx.Streak;
            line.positionCount = 2;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;
            line.widthMultiplier = 0.035f;
        }

        public void Begin(Vector3 at)
        {
            pos = at;
            Vector3 d = Random.onUnitSphere;
            d.y = Mathf.Abs(d.y) * 0.8f + 0.15f;
            vel = d.normalized * Random.Range(4f, 9f);
            life = Random.Range(0.12f, 0.26f);
            t = 0f;
            Step(0f);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            if (t >= life) { LightningFx.Release(this); return; }
            Step(dt);
        }

        void Step(float dt)
        {
            vel += Vector3.down * 18f * dt;
            vel *= 1f - 3f * dt;
            pos += vel * dt;
            float a = 1f - t / life;
            var c = new Color(0.8f, 0.92f, 1f, a);
            line.startColor = c;
            line.endColor = new Color(c.r, c.g, c.b, 0f);
            line.SetPosition(0, pos);
            line.SetPosition(1, pos - vel * 0.025f);
        }
    }

    /// <summary>A blink of blue-white light on the board where a bolt lands.</summary>
    public sealed class LightningLight : MonoBehaviour
    {
        const float Life = 0.09f, Peak = 4f, Range = 3.5f;
        Light lamp;
        float t;

        void Awake()
        {
            lamp = gameObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(0.7f, 0.85f, 1f);
            lamp.range = Range;
            lamp.shadows = LightShadows.None;
        }

        public void Begin(Vector3 at)
        {
            transform.position = at;
            t = 0f;
            lamp.intensity = Peak;
        }

        void Update()
        {
            t += Time.unscaledDeltaTime;
            if (t >= Life) { LightningFx.Release(this); return; }
            float k = 1f - t / Life;
            lamp.intensity = Peak * k * k * (Random.value < 0.25f ? 0.3f : 1f);
        }
    }
}
