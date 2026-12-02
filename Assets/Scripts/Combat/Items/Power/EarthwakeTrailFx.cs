using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// The look of 대지 폭발's trail (LoL Arena's 대지 각성): a charred crack torn into the board behind the rush, with a
    /// hot ember core and a soft heat glow, burning hotter and flickering faster through its fuse while embers rise off it.
    /// When it goes off the core flashes white-hot and a row of eruptions runs down it a few ms apart (one wave) into a
    /// bigger eruption at its end, then the scorch cools off. Three ribbon meshes (scorch, heat glow, core) are rebuilt only
    /// while the crack grows or its core widens; their colours go through a property block. At most
    /// <see cref="MaxPathEruptions"/> + 2 prefab instances per trail. Pooled. The damage is <see cref="IssenCrown"/>'s.
    /// </summary>
    sealed class EarthwakeTrailFx : MonoBehaviour
    {
        const int PoolCap = 4;
        /// <summary>How far a crack corner may wander off the rush line (m, at size 1), and the share of corners a short side crack forks from.</summary>
        const float Wander = 0.11f, ForkChance = 0.3f;
        /// <summary>Full widths (m, at size 1) of the scorch and of the core; the heat glow's as a share of the trail's half-width.</summary>
        const float ScorchWidth = 0.26f, CoreWidth = 0.085f, HaloShare = 1.3f;
        /// <summary>The core's width while the rush draws it, and at the end of the fuse (it splits open as the fuse burns).</summary>
        const float CoreGrowFrom = 0.75f, CoreGrowTo = 1.35f;
        const float FizzleTime = 0.25f, Flash = 0.06f, Afterglow = 0.5f, ScorchHold = 0.7f, ScorchFade = 0.6f;
        /// <summary>[제안 - 개발 기본값] One path eruption per this many metres of trail (the end's own excluded), at most
        /// <see cref="MaxPathEruptions"/>, each this many seconds after the one before it down the trail.</summary>
        const float EruptEvery = 2f, EruptStagger = 0.02f;
        const int MaxPathEruptions = 6;
        /// <summary>"Ground AOE explosion"'s crater is 8 m wide and "Red energy explosion"'s shock sphere 7 m at scale 1.</summary>
        const float GroundAoeRadius = 4f, RedEnergyRadius = 3.5f;
        const string GroundAoe = "Ground AOE explosion", Fire = "vfx_Explosion_02", RedEnergy = "Red energy explosion";

        static readonly Color Ember = new Color(1f, 0.42f, 0.12f);
        static readonly Color EmberDeep = new Color(0.9f, 0.16f, 0.04f);
        static readonly Color Hot = new Color(1f, 0.8f, 0.45f);
        static readonly Color Char = new Color(0.045f, 0.03f, 0.025f, 0.85f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static Material glowMaterial;
        static MaterialPropertyBlock block;
        // Shared mesh-building buffers.
        static readonly List<Vector3> verts = new List<Vector3>(256), normals = new List<Vector3>(256), line = new List<Vector3>(64);
        static readonly List<Vector2> uvs = new List<Vector2>(256);
        static readonly List<Color32> colors = new List<Color32>(256);
        static readonly List<int> tris = new List<int>(768);
        static readonly List<float> lineWidth = new List<float>(64);

        enum Phase { Drawing, Fuse, Erupting, Fizzling }

        struct Eruption
        {
            public Vector3 at;
            public float time;
            public int index;
            public bool end;
        }

        MeshRenderer scorchRenderer, haloRenderer, coreRenderer;
        Mesh scorchMesh, haloMesh, coreMesh;
        /// <summary>The crack's corners (jittered off the rush line) and their width factors.</summary>
        readonly List<Vector3> corners = new List<Vector3>();
        readonly List<float> cornerWidth = new List<float>();
        /// <summary>Short side cracks, three corners each.</summary>
        readonly List<Vector3> forks = new List<Vector3>();
        readonly List<Eruption> eruptions = new List<Eruption>();
        Vector3 lastBase, tip;
        bool hasTip;
        Phase phase;
        float phaseAt, fuse, size, halfWidth, endRadius, fxScale, drift, nextEmber, coreGrow;
        PlayerController owner;

        static Material GlowMaterial =>
            glowMaterial != null ? glowMaterial : glowMaterial = RangedFx.AdditiveMaterial("Earthwake Glow", RangedFx.GlowTexture);

        /// <summary>A new trail starting at <paramref name="start"/>, for a strip <paramref name="half"/> m to each side.</summary>
        internal static EarthwakeTrailFx Spawn(Vector3 start, float half)
        {
            var fx = EffectPool<EarthwakeTrailFx>.Take();
            if (fx == null)
            {
                fx = new GameObject("Earthwake Trail").AddComponent<EarthwakeTrailFx>();
                fx.Build();
            }
            else fx.gameObject.SetActive(true);
            fx.Begin(start, half);
            return fx;
        }

        void Build()
        {
            scorchRenderer = Layer("Scorch", MaterialLib.Transparent(Char), out scorchMesh);
            haloRenderer = Layer("Heat", GlowMaterial, out haloMesh);
            coreRenderer = Layer("Core", GlowMaterial, out coreMesh);
        }

        MeshRenderer Layer(string name, Material material, out Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            mesh = new Mesh { name = "Earthwake " + name };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        void Begin(Vector3 start, float half)
        {
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            start.y = 0f;
            corners.Clear();
            cornerWidth.Clear();
            forks.Clear();
            eruptions.Clear();
            corners.Add(start);
            cornerWidth.Add(1f);
            lastBase = start;
            halfWidth = half;
            size = Mathf.Clamp(half / IssenCrown.TrailRadius, 0.6f, 2.2f);
            drift = 0f;
            hasTip = false;
            owner = null;
            phase = Phase.Drawing;
            phaseAt = Time.time;
            coreGrow = CoreGrowFrom;
            Rebuild();
            Paint(0.3f, 1f, 1f);
        }

        // ---------------------------------------------------------------- driven by IssenCrown

        /// <summary>The rush has passed <paramref name="at"/> (a point of its path): the crack reaches it.</summary>
        internal void Add(Vector3 at, bool jitter = true)
        {
            at.y = 0f;
            Vector3 dir = at - lastBase;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();
            lastBase = at;
            Vector3 side = new Vector3(-dir.z, 0f, dir.x);
            drift = jitter ? Mathf.Lerp(drift, Random.Range(-1f, 1f) * Wander * size, 0.7f) : 0f;
            Vector3 corner = at + side * drift;
            corners.Add(corner);
            cornerWidth.Add(Random.Range(0.7f, 1.25f));
            if (jitter && corners.Count >= 3 && Random.value < ForkChance)
            {
                float sign = Random.value < 0.5f ? -1f : 1f;
                Vector3 d1 = Quaternion.Euler(0f, sign * Random.Range(28f, 55f), 0f) * dir;
                Vector3 d2 = Quaternion.Euler(0f, sign * Random.Range(-5f, 25f), 0f) * d1;
                float len = Random.Range(0.35f, 0.8f) * size;
                Vector3 mid = corner + d1 * (len * 0.5f);
                forks.Add(corner);
                forks.Add(mid);
                forks.Add(mid + d2 * (len * 0.5f));
            }
            Rebuild();
        }

        /// <summary>Where the rush is now: the crack's head follows it.</summary>
        internal void SetTip(Vector3 head)
        {
            head.y = 0f;
            if (hasTip && (head - tip).sqrMagnitude < 0.0004f) return;
            tip = head;
            hasTip = true;
            Rebuild();
        }

        /// <summary>The rush is over (its end already added): the fuse burns for <paramref name="seconds"/>.</summary>
        internal void Arm(float seconds)
        {
            hasTip = false;
            fuse = seconds;
            phase = Phase.Fuse;
            phaseAt = Time.time;
            nextEmber = phaseAt + 0.05f;
            Rebuild();
        }

        /// <summary>The rush was cut short: the crack fades away without going off.</summary>
        internal void Fizzle()
        {
            if (phase == Phase.Erupting || phase == Phase.Fizzling) return;
            phase = Phase.Fizzling;
            phaseAt = Time.time;
        }

        /// <summary>
        /// The whole trail goes off: one camera shake now, then eruptions down <paramref name="path"/> (one per
        /// <see cref="EruptEvery"/> m, at most <see cref="MaxPathEruptions"/>, <see cref="EruptStagger"/> s apart) and a
        /// bigger one at its end, <paramref name="end"/> m wide.
        /// </summary>
        internal void Detonate(List<Vector3> path, float end, PlayerController p)
        {
            owner = p;
            endRadius = end;
            fxScale = ItemExplosions.FxScale(p);
            phase = Phase.Erupting;
            phaseAt = Time.time;
            hasTip = false;
            eruptions.Clear();
            float length = 0f;
            for (int i = 1; i < path.Count; i++) length += Vector3.Distance(path[i - 1], path[i]);
            int count = length < 0.3f ? 0 : Mathf.Clamp(Mathf.CeilToInt(length / EruptEvery), 1, MaxPathEruptions);
            for (int i = 0; i < count; i++)
                eruptions.Add(new Eruption { at = PointAt(path, length * i / count), time = phaseAt + i * EruptStagger, index = i });
            eruptions.Add(new Eruption { at = path[path.Count - 1], time = phaseAt + count * EruptStagger, end = true });
            var g = GameManager.Instance;
            if (g != null && g.Rig != null)
            {
                g.Rig.Shake(0.6f);
                g.Rig.Kick(0.45f);
            }
            Sfx.Play("IMP_CrackBurst", path[0]);
            Erupt(phaseAt);
        }

        static Vector3 PointAt(List<Vector3> path, float distance)
        {
            for (int i = 1; i < path.Count; i++)
            {
                float seg = Vector3.Distance(path[i - 1], path[i]);
                if (distance <= seg && seg > 1e-4f) return Vector3.Lerp(path[i - 1], path[i], distance / seg);
                distance -= seg;
            }
            return path[path.Count - 1];
        }

        // ---------------------------------------------------------------- eruptions

        void Erupt(float now)
        {
            for (int i = 0; i < eruptions.Count;)
            {
                var e = eruptions[i];
                if (e.time > now) { i++; continue; }
                eruptions.RemoveAt(i);
                if (e.end) EndEruption(e.at);
                else PathEruption(e.at, e.index);
            }
        }

        /// <summary>One eruption along the trail: ground blasts and ember fire bursts by turns, a crack and sparks.</summary>
        void PathEruption(Vector3 at, int index)
        {
            float r = halfWidth;
            if (ItemVfx.Enabled)
            {
                if (index % 2 == 0) ItemFx.Play(GroundAoe, at, null, r * 1.15f / GroundAoeRadius * fxScale, life: 0.9f, gap: 0f, cap: 12);
                else ItemFx.Play(Fire, at, Ember, r * 0.7f * fxScale, gap: 0f, cap: 12);
                CrackDecalFx.Spawn(at, r * 1.6f, 0.8f, 0.5f);
            }
            else Vfx.GroundImpact(at, r, 0.8f, cracks: false, ring: Ember);
            Effects.Sparks(at + Vector3.up * 0.3f, Ember, 8, 6f);
        }

        /// <summary>The end of the trail: the biggest eruption — ground blast, red energy, a shock ring, cracks, dust.</summary>
        void EndEruption(Vector3 at)
        {
            float r = endRadius;
            if (ItemVfx.Enabled)
            {
                ItemFx.Play(GroundAoe, at, null, r / GroundAoeRadius * fxScale, life: 0.9f, gap: 0f, cap: 12);
                ItemFx.Play(RedEnergy, at + Vector3.up * 0.4f, null, r / RedEnergyRadius * fxScale, gap: 0f, cap: 8);
                CrackDecalFx.Spawn(at, r * 1.1f, 0.9f, 1.1f);
                BoardFx.Ripple(at, r * 1.4f, 0.9f);
            }
            else Vfx.GroundImpact(at, r, 1.4f, cracks: true, ring: Ember);
            ShockRing.Spawn(at + Vector3.up * 0.15f, Vector3.up, 0.4f, r * 1.25f, 0.5f, 0f, 0.85f, Ember);
            Vfx.Dust(at, r);
            Effects.Sparks(at + Vector3.up * 0.4f, Ember, 26, 9f);
            ItemExplosions.ExtraFx(owner, at, r);
            Sfx.Play("ATK_Meteor_Slam", at);
            Sfx.Play("IMP_CrackBurst", at);
        }

        // ---------------------------------------------------------------- the crack

        void Update()
        {
            float now = Time.time, age = now - phaseAt;
            switch (phase)
            {
                case Phase.Drawing:
                    Paint(0.3f + 0.05f * Mathf.Sin(now * 23f), 1f, 1f);
                    break;
                case Phase.Fuse:
                {
                    float p = fuse > 0f ? Mathf.Clamp01(age / fuse) : 1f;
                    float grow = Mathf.Lerp(CoreGrowFrom, CoreGrowTo, p * p);
                    if (Mathf.Abs(grow - coreGrow) > 0.03f)
                    {
                        coreGrow = grow;
                        BuildLines(coreMesh, CoreWidth * size * coreGrow, 0.026f, true);
                    }
                    float flicker = 1f + 0.22f * p * Mathf.Sin(now * Mathf.Lerp(18f, 60f, p));
                    Paint(Mathf.Lerp(0.3f, 1f, p * p) * flicker, 1f, 1f);
                    if (now >= nextEmber && corners.Count > 0)
                    {
                        Effects.Sparks(corners[Random.Range(0, corners.Count)] + Vector3.up * 0.05f, Ember, 2, Mathf.Lerp(1.2f, 3f, p));
                        nextEmber = now + Mathf.Lerp(0.15f, 0.06f, p);
                    }
                    break;
                }
                case Phase.Erupting:
                {
                    Erupt(now);
                    float glow = 1f - Mathf.Clamp01((age - Flash) / Afterglow);
                    float scorch = 1f - Mathf.Clamp01((age - ScorchHold) / ScorchFade);
                    Paint(age < Flash ? 1.8f : 1.4f * glow, glow, scorch);
                    if (scorch <= 0f && eruptions.Count == 0) Finish();
                    break;
                }
                case Phase.Fizzling:
                {
                    float k = 1f - Mathf.Clamp01(age / FizzleTime);
                    Paint(0.3f * k, k, k);
                    if (k <= 0f) Finish();
                    break;
                }
            }
        }

        /// <summary>The core at <paramref name="heat"/> (0 dim ember … 1 about to blow, above 1 the flash), the glows × <paramref name="glowFade"/>, the scorch × <paramref name="scorchFade"/>.</summary>
        void Paint(float heat, float glowFade, float scorchFade)
        {
            block ??= new MaterialPropertyBlock();
            float h = Mathf.Max(0f, heat);
            Color core = Color.Lerp(EmberDeep, Hot, Mathf.Clamp01(h)) * (1f + 4.5f * h);
            core.a = Mathf.Clamp01(0.35f + h) * glowFade;
            block.SetColor(BaseColorId, core);
            coreRenderer.SetPropertyBlock(block);
            Color halo = Ember * (0.6f + 1.6f * Mathf.Min(h, 1.2f));
            halo.a = (0.1f + 0.32f * Mathf.Clamp01(h)) * glowFade;
            block.SetColor(BaseColorId, halo);
            haloRenderer.SetPropertyBlock(block);
            Color scorch = Char;
            scorch.a *= scorchFade;
            block.SetColor(BaseColorId, scorch);
            scorchRenderer.SetPropertyBlock(block);
        }

        void Rebuild()
        {
            BuildLines(scorchMesh, ScorchWidth * size, 0.018f, true);
            BuildLines(haloMesh, halfWidth * HaloShare, 0.022f, false);
            BuildLines(coreMesh, CoreWidth * size * coreGrow, 0.026f, true);
        }

        /// <summary>The crack (and its side cracks when <paramref name="withForks"/>) as flat ribbons <paramref name="width"/> m wide at height <paramref name="y"/>.</summary>
        void BuildLines(Mesh mesh, float width, float y, bool withForks)
        {
            verts.Clear();
            normals.Clear();
            uvs.Clear();
            colors.Clear();
            tris.Clear();
            line.Clear();
            lineWidth.Clear();
            line.AddRange(corners);
            lineWidth.AddRange(cornerWidth);
            if (hasTip)
            {
                line.Add(tip);
                lineWidth.Add(0.6f);
            }
            int last = line.Count - 1;
            if (last >= 1)
            {
                lineWidth[0] *= 0.35f;
                lineWidth[last] *= 0.35f;
            }
            Strip(width, y);
            if (withForks)
                for (int f = 0; f + 2 < forks.Count; f += 3)
                {
                    line.Clear();
                    lineWidth.Clear();
                    line.Add(forks[f]);
                    line.Add(forks[f + 1]);
                    line.Add(forks[f + 2]);
                    lineWidth.Add(0.6f);
                    lineWidth.Add(0.4f);
                    lineWidth.Add(0.05f);
                    Strip(width, y);
                }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        /// <summary>One ribbon along <see cref="line"/>, facing up; across it the glow texture's soft profile (u fixed at its middle).</summary>
        static void Strip(float width, float y)
        {
            int n = line.Count;
            if (n < 2) return;
            int b = verts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 t = line[Mathf.Min(i + 1, n - 1)] - line[Mathf.Max(i - 1, 0)];
                t.y = 0f;
                t = t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
                Vector3 side = new Vector3(-t.z, 0f, t.x) * (width * lineWidth[i] * 0.5f);
                Vector3 c = new Vector3(line[i].x, y, line[i].z);
                verts.Add(c + side);
                verts.Add(c - side);
                normals.Add(Vector3.up);
                normals.Add(Vector3.up);
                uvs.Add(new Vector2(0.5f, 0f));
                uvs.Add(new Vector2(0.5f, 1f));
                colors.Add(new Color32(255, 255, 255, 255));
                colors.Add(new Color32(255, 255, 255, 255));
            }
            for (int i = 0; i < n - 1; i++)
            {
                int k = b + 2 * i;
                tris.Add(k);
                tris.Add(k + 2);
                tris.Add(k + 1);
                tris.Add(k + 1);
                tris.Add(k + 2);
                tris.Add(k + 3);
            }
        }

        void Finish()
        {
            owner = null;
            if (!EffectPool<EarthwakeTrailFx>.Park(this, PoolCap)) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (scorchMesh != null) Destroy(scorchMesh);
            if (haloMesh != null) Destroy(haloMesh);
            if (coreMesh != null) Destroy(coreMesh);
        }
    }
}
