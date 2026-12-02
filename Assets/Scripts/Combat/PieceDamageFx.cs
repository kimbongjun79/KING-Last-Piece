using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// What the two-stage posture does to a piece's body. Exposed (and stunned): silver cracks spread over the shell from
    /// the struck point, breathe while it lasts and fade when it ends. Broken: a few slabs of shell are cut cleanly off the
    /// side that was struck (a smooth cut line, a rim wall and a recessed floor left in the hole) and fly away; the piece
    /// goes on without them for the rest of its life (up to <see cref="DamageFxBalance.maxChipSteps"/> breaks). Purely
    /// visual — the numbers are on the balance sheet (<c>damageFx</c>). The piece's mesh is copied once on its first break,
    /// so the shared model is never touched.
    /// </summary>
    public class PieceDamageFx : MonoBehaviour
    {
        const string CrackName = "SilverCracks", InsideName = "ChipInside", EdgeName = "ChipEdge";
        static readonly int CrackId = Shader.PropertyToID("_Crack");
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        static readonly int PulseId = Shader.PropertyToID("_PulseSpeed");
        static readonly int WidthId = Shader.PropertyToID("_Width");
        static readonly int SegCountId = Shader.PropertyToID("_SegCount");
        static readonly int SegAId = Shader.PropertyToID("_SegA");
        static readonly int SegBId = Shader.PropertyToID("_SegB");
        const int MaxSegments = 160;   // must match MAX_SEGS in PieceCrack.shader
        static readonly int CenterId = Shader.PropertyToID("_BoundsCenter");
        static readonly int ScaleId = Shader.PropertyToID("_BoundsScale");
        static readonly Color Silver = new Color(0.8f, 0.88f, 1f);
        static readonly Color Interior = new Color(0.02f, 0.02f, 0.025f);

        static Material crackMaterial, insideMaterial;
        static Shader crackShader;
        static bool crackShaderLoaded;
        // Unity invokes these synchronous mesh operations on the main thread; scratch buffers never escape a call.
        static readonly List<MeshFilter> filterScratch = new List<MeshFilter>();
        static readonly List<int> indexScratch = new List<int>(), canonScratch = new List<int>(), pathScratch = new List<int>();
        static readonly List<Vector3> vertexScratch = new List<Vector3>(), normalScratch = new List<Vector3>();
        static readonly Dictionary<Vector3Int, int> weldScratch = new Dictionary<Vector3Int, int>();

        static Shader CrackShader
        {
            get
            {
                if (!crackShaderLoaded)
                {
                    crackShader = Resources.Load<Shader>("Shaders/PieceCrack");
                    crackShaderLoaded = true;
                }
                return crackShader;
            }
        }

        sealed class Part
        {
            public MeshFilter filter;
            public Renderer renderer;
            public MeshRenderer overlay, inside;
            public MeshFilter overlayFilter;
            public Mesh mesh;               // the piece's own copy once it has been chipped
            public Mesh original;           // the shared, intact mesh it started with
            public Vector3 center;          // the original mesh's bounds, for the crack shader
            public MaterialPropertyBlock crackBlock;
            public bool cracksDirty;
            public float appliedGrow, appliedFade, appliedPulse, appliedWidth;
            public bool propertiesApplied;
            public float scale;
            // The cracks: short polylines walked along the mesh's edges, as segments in normalised mesh space.
            public readonly Vector4[] segA = new Vector4[MaxSegments], segB = new Vector4[MaxSegments];
            public int segCount;
            public List<Vector3> graphPos, graphNormal;   // the mesh with seam duplicates welded
            public List<int>[] graphLinks;
            public Vector3[] verts, normals;
            public Vector2[] uvs;
            public int[] a, b, c, sub;      // every triangle: its vertices and its submesh
            public float[] area;
            public bool[] alive;
            // The clean edges of the holes (mesh space, by submesh): the kept parts of the cut triangles, the rim walls going
            // in and the recessed floor under each chip. Drawn by its own renderer with the piece's materials.
            public MeshRenderer edge;
            public Mesh edgeMesh;
            public readonly List<Vector3> edgeVerts = new List<Vector3>(), edgeNormals = new List<Vector3>();
            public readonly List<Vector2> edgeUvs = new List<Vector2>();
            public List<int>[] edgeTris;
        }

        /// <summary>A vertex of a cut triangle, in mesh space.</summary>
        struct V
        {
            public Vector3 pos, normal;
            public Vector2 uv;
            public static V Lerp(V x, V y, float s) => new V
            {
                pos = Vector3.Lerp(x.pos, y.pos, s), normal = Vector3.Lerp(x.normal, y.normal, s).normalized, uv = Vector2.Lerp(x.uv, y.uv, s),
            };
        }

        struct Tri
        {
            public int part, index;
            public Vector3 centre, normal;
            public float area;
        }

        readonly List<Part> parts = new List<Part>();
        readonly List<Tri> tris = new List<Tri>();
        readonly List<Vector3> crackPath = new List<Vector3>();
        readonly List<Vector3> previewPath = new List<Vector3>();
        readonly List<(float angle, Vector3 pos)> previewPoints = new List<(float angle, Vector3 pos)>();
        readonly Vector3[] previewVertices = new Vector3[3];
        readonly float[] previewDistances = new float[3];
        EnemyBase owner;
        Transform model;
        float grow, fade, originalArea;
        bool wasOpen, hasHit, prepared;
        Vector3 exposedFrom;

        /// <summary>One cut of the coming break, in the model's space (the piece may move and turn before it lands).</summary>
        struct PlannedChip
        {
            public Vector3 seed, normal;
            public float radius;
        }
        readonly List<PlannedChip> plan = new List<PlannedChip>();
        int chipSteps;

        /// <summary>The effects for this piece's model, or null when they are off or the model's meshes can't be read.</summary>
        public static PieceDamageFx Attach(EnemyBase owner, Transform model)
        {
            if (!Balance.D.damageFx.enabled || model == null || CrackShader == null) return null;
            var fx = owner.gameObject.AddComponent<PieceDamageFx>();
            fx.owner = owner;
            fx.model = model;
            model.GetComponentsInChildren(true, filterScratch);
            foreach (var mf in filterScratch)
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var bounds = mf.sharedMesh.bounds;
                fx.parts.Add(new Part
                {
                    filter = mf, renderer = r, original = mf.sharedMesh, center = bounds.center,
                    scale = 1f / Mathf.Max(0.0001f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z))),
                });
            }
            filterScratch.Clear();
            if (fx.parts.Count > 0) return fx;
            Destroy(fx);
            return null;
        }

        /// <summary>
        /// Fills <paramref name="result"/> with the piece's own renderers (not the crack and inside layers this adds): what
        /// the death shatter breaks up.
        /// </summary>
        public void BodyRenderers(List<Renderer> result)
        {
            model.GetComponentsInChildren(false, result);
            for (int i = result.Count - 1; i >= 0; i--)
            {
                string n = result[i].name;
                if (n == CrackName || n == InsideName) result.RemoveAt(i);
            }
        }

        /// <summary>
        /// One of the layers this adds over a piece's body (cracks, the inside behind the holes, the cut rims): copies of the
        /// piece (a leap's landing ghost, a phantom) leave them out, or the stacked see-through layers glare.
        /// </summary>
        public static bool IsOverlay(Transform t) => t.name == CrackName || t.name == InsideName || t.name == EdgeName;

        /// <summary>
        /// Points <paramref name="copy"/> (a clone of a piece's <paramref name="model"/>: a leap's landing ghost, a phantom)
        /// back at the piece's intact meshes, so it shows the piece as it was before any break. Call before removing any of
        /// the copy's children. Nothing to do for a piece never chipped.
        /// </summary>
        public static void UseIntactMeshes(Transform model, Transform copy)
        {
            var fx = model != null ? model.GetComponentInParent<PieceDamageFx>() : null;
            if (fx == null || fx.model != model) return;
            var path = pathScratch;
            foreach (var p in fx.parts)
            {
                if (p.mesh == null || p.original == null) continue;
                // The same child, by sibling indices from the model down (the clone keeps the order).
                path.Clear();
                for (var t = p.filter.transform; t != model && t != null; t = t.parent) path.Add(t.GetSiblingIndex());
                Transform c = copy;
                for (int i = path.Count - 1; i >= 0 && c != null; i--) c = path[i] < c.childCount ? c.GetChild(path[i]) : null;
                var mf = c != null ? c.GetComponent<MeshFilter>() : null;
                if (mf != null) mf.sharedMesh = p.original;
            }
        }

        /// <summary>The posture was spent by a blow from <paramref name="attacker"/>: the coming break's cuts face that side.</summary>
        public void Expose(Vector3 attacker)
        {
            exposedFrom = attacker;
            hasHit = true;
        }

        void Update()
        {
            if (owner == null || owner.IsDead) return;
            var fx = Balance.D.damageFx;
            float dt = Time.deltaTime;
            // Cracks while the posture is spent (exposed); once it is broken (stunned) they are gone at once.
            bool broken = owner.IsStunned;
            bool open = owner.IsExposed && !broken;
            if (open && !wasOpen) BeginCracks();
            wasOpen = open;
            if (open)
            {
                grow = Mathf.MoveTowards(grow, 1f, dt / Mathf.Max(0.01f, fx.crackGrowSeconds));
                fade = 1f;
            }
            else if (broken) fade = 0f;
            else if (fade > 0f) fade = Mathf.MoveTowards(fade, 0f, dt / Mathf.Max(0.01f, fx.crackFadeSeconds));

            bool show = fade > 0f && grow > 0f;
            foreach (var p in parts)
            {
                if (p.overlay == null) continue;
                if (p.overlay.enabled != show) p.overlay.enabled = show;
                if (show) Apply(p, fx);
            }
        }

        /// <summary>
        /// Exposed: decides now where the coming break will cut (<see cref="PlanChips"/>), then lays the cracks — some arcs
        /// along those cut lines (a preview of the slabs that will come off) and hairlines all over the body.
        /// </summary>
        void BeginCracks()
        {
            grow = 0f;
            fade = 1f;
            Vector3 from = hasHit ? exposedFrom : owner.transform.position + owner.transform.forward * 3f;
            hasHit = false;
            if (chipSteps < Balance.D.damageFx.maxChipSteps && Prepare()) PlanChips(from);
            else plan.Clear();
            EnsureMaterials();
            foreach (var p in parts)
            {
                if (p.overlay == null) p.overlay = AddLayer(p, CrackName, crackMaterial);
                MakeCracks(p);
                p.cracksDirty = true;
            }
        }

        void Apply(Part p, DamageFxBalance fx)
        {
            var properties = p.crackBlock ??= new MaterialPropertyBlock();
            float pulse = Mathf.PI * 2f / Mathf.Max(0.1f, fx.crackPulseSeconds);
            bool changed = p.cracksDirty || !p.propertiesApplied;
            if (changed || p.appliedGrow != grow) properties.SetFloat(CrackId, grow);
            if (changed || p.appliedFade != fade) properties.SetFloat(FadeId, fade);
            if (changed || p.appliedPulse != pulse) properties.SetFloat(PulseId, pulse);
            if (changed || p.appliedWidth != fx.crackWidth) properties.SetFloat(WidthId, fx.crackWidth);
            changed |= p.appliedGrow != grow || p.appliedFade != fade || p.appliedPulse != pulse || p.appliedWidth != fx.crackWidth;
            if (p.cracksDirty || !p.propertiesApplied)
            {
                // Geometry stays fixed during the reveal; the shader advances its own pulse using time.
                properties.SetFloat(SegCountId, p.segCount);
                properties.SetVectorArray(SegAId, p.segA);
                properties.SetVectorArray(SegBId, p.segB);
                properties.SetVector(CenterId, p.center);
                properties.SetFloat(ScaleId, p.scale);
                p.cracksDirty = false;
            }
            if (!changed) return;
            p.overlay.SetPropertyBlock(properties);
            p.appliedGrow = grow;
            p.appliedFade = fade;
            p.appliedPulse = pulse;
            p.appliedWidth = fx.crackWidth;
            p.propertiesApplied = true;
        }

        /// <summary>Welds the mesh's seam-duplicate vertices and lists which vertices share an edge, so a crack can walk the surface.</summary>
        static void BuildGraph(Part p)
        {
            var mesh = p.filter.sharedMesh;
            mesh.GetVertices(vertexScratch);
            mesh.GetNormals(normalScratch);
            var v = vertexScratch;
            var n = normalScratch;
            var ids = weldScratch;
            ids.Clear();
            var canon = canonScratch;
            canon.Clear();
            var pos = p.graphPos = new List<Vector3>();
            var nrm = p.graphNormal = new List<Vector3>();
            for (int i = 0; i < v.Count; i++)
            {
                var key = Vector3Int.RoundToInt((v[i] - p.center) * p.scale * 2000f);   // welds within 0.0005 of the model's length
                if (!ids.TryGetValue(key, out int id))
                {
                    id = pos.Count;
                    ids[key] = id;
                    pos.Add(v[i]);
                    nrm.Add(n.Count == v.Count ? n[i] : Vector3.up);
                }
                canon.Add(id);
            }
            var links = new List<int>[pos.Count];
            for (int i = 0; i < links.Length; i++) links[i] = new List<int>(6);
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                mesh.GetTriangles(indexScratch, s);
                var idx = indexScratch;
                for (int t = 0; t + 2 < idx.Count; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = canon[idx[t + e]], b = canon[idx[t + (e + 1) % 3]];
                        if (a == b) continue;
                        if (!links[a].Contains(b)) links[a].Add(b);
                        if (!links[b].Contains(a)) links[b].Add(a);
                    }
            }
            p.graphLinks = links;
        }

        /// <summary>
        /// The cracks of one exposure: first broken arcs along the planned cut lines (<see cref="AddCutPreview"/>), then
        /// hairlines (balance sheet: crackCountMin..Max) starting anywhere on the body, each a few steps along the mesh's
        /// edges, wandering away from where it began.
        /// </summary>
        void MakeCracks(Part p)
        {
            if (p.graphLinks == null) BuildGraph(p);
            var fx = Balance.D.damageFx;
            p.segCount = 0;
            AddCutPreview(p);
            if (p.graphPos.Count == 0) return;

            int cracks = Random.Range(fx.crackCountMin, Mathf.Max(fx.crackCountMin, fx.crackCountMax) + 1);
            var path = crackPath;
            for (int c = 0; c < cracks && p.segCount < MaxSegments; c++)
            {
                int cur = Random.Range(0, p.graphPos.Count), prev = -1;
                Vector3 heading = Random.onUnitSphere;
                heading -= p.graphNormal[cur] * Vector3.Dot(heading, p.graphNormal[cur]);
                heading = heading.sqrMagnitude > 0.0001f ? heading.normalized : Vector3.up;
                path.Clear();
                path.Add(p.graphPos[cur]);
                int steps = Random.Range(Mathf.Max(2, fx.crackSteps - 1), fx.crackSteps + 2);
                for (int s = 0; s < steps; s++)
                {
                    int best = -1;
                    float bestScore = float.MinValue;
                    Vector3 bestDir = Vector3.zero;
                    foreach (int nb in p.graphLinks[cur])
                    {
                        if (nb == prev) continue;
                        Vector3 d = p.graphPos[nb] - p.graphPos[cur];
                        float len = d.magnitude;
                        if (len < 1e-6f) continue;
                        d /= len;
                        float score = Vector3.Dot(d, heading) + Random.Range(-0.45f, 0.45f);   // keeps going the same way, with a wobble
                        if (score > bestScore) { bestScore = score; best = nb; bestDir = d; }
                    }
                    if (best < 0) break;
                    heading = (heading * 0.55f + bestDir * 0.45f).normalized;
                    prev = cur;
                    cur = best;
                    path.Add(p.graphPos[cur]);
                }
                AddCrack(p, path, 0.45f * c / Mathf.Max(1, cracks));   // each crack starts a little after the last
            }
        }

        /// <summary>One crack: the mesh-space polyline <paramref name="path"/>, growing from its start after <paramref name="delay"/> (0-1).</summary>
        static void AddCrack(Part p, List<Vector3> path, float delay)
        {
            if (path.Count < 2) return;
            float total = 0f;
            for (int i = 1; i < path.Count; i++) total += (path[i] - path[i - 1]).magnitude;
            if (total <= 0f) return;
            float run = 0f;
            for (int i = 1; i < path.Count && p.segCount < MaxSegments; i++)
            {
                float len = (path[i] - path[i - 1]).magnitude;
                Vector3 a = (path[i - 1] - p.center) * p.scale, b = (path[i] - p.center) * p.scale;
                p.segA[p.segCount] = new Vector4(a.x, a.y, a.z, delay + (1f - delay) * run / total);
                p.segB[p.segCount] = new Vector4(b.x, b.y, b.z, delay + (1f - delay) * (run + len) / total);
                p.segCount++;
                run += len;
            }
        }

        /// <summary>
        /// Broken arcs along each planned cut line on this part: the line is where the cut's sphere crosses the shell (the
        /// same crossings <see cref="CutChip"/> will split along); only a few stretches of it crack (about a third to a half
        /// of the way round), slightly wavering, so the slab's outline is hinted rather than drawn.
        /// </summary>
        void AddCutPreview(Part p)
        {
            if (plan.Count == 0 || p.alive == null) return;
            var tr = p.filter.transform;
            var m = tr.localToWorldMatrix;
            float ms = ScaleOf(model), ps = ScaleOf(tr);
            var pts = previewPoints;
            var path = previewPath;
            var w = previewVertices;
            var d = previewDistances;
            for (int ci = 0; ci < plan.Count; ci++)
            {
                var c = plan[ci];
                Vector3 seed = model.TransformPoint(c.seed), n = model.TransformDirection(c.normal).normalized;
                float r = c.radius * ms;
                Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(n, u);
                pts.Clear();
                for (int t = 0; t < p.a.Length; t++)
                {
                    if (!p.alive[t]) continue;
                    w[0] = m.MultiplyPoint3x4(p.verts[p.a[t]]);
                    w[1] = m.MultiplyPoint3x4(p.verts[p.b[t]]);
                    w[2] = m.MultiplyPoint3x4(p.verts[p.c[t]]);
                    Vector3 fn = Vector3.Cross(w[1] - w[0], w[2] - w[0]);
                    if (fn.sqrMagnitude < 1e-12f || Vector3.Dot(fn.normalized, n) <= 0.2f) continue;
                    for (int k = 0; k < 3; k++) d[k] = (w[k] - seed).magnitude - r;
                    for (int k = 0; k < 3; k++)
                    {
                        int k2 = (k + 1) % 3;
                        if ((d[k] <= 0f) == (d[k2] <= 0f)) continue;
                        Vector3 x = Vector3.Lerp(w[k], w[k2], d[k] / (d[k] - d[k2]));
                        Vector3 dir = x - seed;
                        pts.Add((Mathf.Atan2(Vector3.Dot(dir, v), Vector3.Dot(dir, u)), tr.InverseTransformPoint(x)));
                    }
                }
                if (pts.Count < 4) continue;
                pts.Sort((x, y) => x.angle.CompareTo(y.angle));
                Vector3 seedLocal = tr.InverseTransformPoint(seed);
                float jitter = 0.05f * r / ps;
                int arcs = Random.Range(2, 4);
                for (int a = 0; a < arcs; a++)
                {
                    float start = Random.Range(-Mathf.PI, Mathf.PI), span = Random.Range(0.8f, 1.3f);
                    int samples = Mathf.Max(3, Mathf.CeilToInt(span / 0.2f));
                    path.Clear();
                    for (int s = 0; s <= samples; s++)
                    {
                        float ang = Mathf.Repeat(start + span * s / samples + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
                        Vector3 q = Nearest(pts, ang);
                        if (path.Count > 0 && (path[path.Count - 1] - q).sqrMagnitude < 1e-10f) continue;
                        // A slight waver in and out of the line, fixed per point so neighbouring arcs agree.
                        Vector3 outward = q - seedLocal;
                        if (outward.sqrMagnitude > 1e-10f) q += outward.normalized * jitter * (Hash(q) - 0.5f);
                        path.Add(q);
                    }
                    AddCrack(p, path, 0.1f + 0.1f * a);
                }
            }
        }

        /// <summary>The crossing point whose angle round the cut is nearest <paramref name="angle"/> (the list is sorted by angle).</summary>
        static Vector3 Nearest(List<(float angle, Vector3 pos)> pts, float angle)
        {
            int lo = 0, hi = pts.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (pts[mid].angle < angle) lo = mid + 1; else hi = mid;
            }
            float Gap(int i) => Mathf.Abs(Mathf.DeltaAngle(pts[i].angle * Mathf.Rad2Deg, angle * Mathf.Rad2Deg));
            // The neighbours either side, wrapping round the circle.
            int best = lo, before = (lo - 1 + pts.Count) % pts.Count, after = (lo + 1) % pts.Count;
            if (Gap(before) < Gap(best)) best = before;
            if (Gap(after) < Gap(best)) best = after;
            return pts[best].pos;
        }

        static float Hash(Vector3 v)
        {
            float x = Mathf.Sin(Vector3.Dot(v, new Vector3(12.9898f, 78.233f, 37.719f)) * 97.13f) * 43758.547f;
            return x - Mathf.Floor(x);
        }

        static void EnsureMaterials()
        {
            if (crackMaterial == null)
            {
                crackMaterial = new Material(CrackShader) { name = "PieceCrack", hideFlags = HideFlags.HideAndDontSave };
                crackMaterial.SetColor("_Color", new Color(Silver.r * 2.2f, Silver.g * 2.2f, Silver.b * 2.2f, 1f));
            }
            if (insideMaterial == null)
            {
                var shader = Resources.Load<Shader>("Shaders/PieceInside");
                if (shader == null) return;
                insideMaterial = new Material(shader) { name = "PieceInside", hideFlags = HideFlags.HideAndDontSave };
                insideMaterial.SetColor("_Color", Interior);
            }
        }

        /// <summary>A second renderer on the same mesh and transform: the crack layer, or the inside layer behind the holes.</summary>
        static MeshRenderer AddLayer(Part p, string layerName, Material material)
        {
            if (material == null) return null;
            var go = new GameObject(layerName);
            go.transform.SetParent(p.filter.transform, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = p.filter.sharedMesh;
            if (layerName == CrackName) p.overlayFilter = filter;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return r;
        }

        // ---------------------------------------------------------------- chips

        /// <summary>
        /// The posture was broken by a blow from <paramref name="attacker"/>: slabs of shell come off where the exposure's
        /// cracks foretold (<see cref="PlanChips"/>; planned now if the piece was never seen exposed). False when the piece is
        /// already chipped as far as it goes.
        /// </summary>
        public bool Chip(Vector3 attacker)
        {
            var fx = Balance.D.damageFx;
            if (chipSteps >= fx.maxChipSteps || !Prepare()) return false;
            if (plan.Count == 0) PlanChips(attacker);
            if (plan.Count == 0) return false;
            chipSteps++;
            EnsureMaterials();

            Bounds wb = parts[0].renderer.bounds;
            foreach (var p in parts) wb.Encapsulate(p.renderer.bounds);
            Vector3 toward = attacker - wb.center;
            toward.y = 0f;
            toward = toward.sqrMagnitude > 0.001f ? toward.normalized : -owner.transform.forward;

            var chips = new List<Crumble.Chip>();
            var seeds = new List<Vector3>();
            var changed = new HashSet<int>();
            float thick = Mathf.Clamp(wb.size.y * ChipThickness, 0.02f, 0.09f);
            float ms = ScaleOf(model);
            foreach (var c in plan)
            {
                Vector3 seedAt = model.TransformPoint(c.seed);
                seeds.Add(seedAt);
                var chip = CutChip(seedAt, model.TransformDirection(c.normal).normalized, c.radius * ms, thick, changed);
                if (chip != null) chips.Add(chip);
            }
            plan.Clear();
            if (chips.Count == 0) return false;

            foreach (int pi in changed) Rebuild(parts[pi]);

            // The break reads as the shell bursting: the chunks fly off the struck side and stone dust rises at the foot
            // (no glowing streaks, glints or sparks on the chunks: too bright).
            Crumble.SpawnChips(chips, wb, -toward, fx.debrisForce);
            Vfx.Dust(new Vector3(wb.center.x, 0f, wb.center.z), Mathf.Max(wb.extents.x, wb.extents.z) + 0.6f);
            Sfx.Play("EN_Debris", wb.center);
            return true;
        }

        /// <summary>
        /// Decides the coming break's cuts on the side facing <paramref name="attacker"/>: a few seeds at chest height, apart
        /// from each other, each with the radius whose (same-facing) shell adds up to its share of the break's area. Kept in
        /// the model's space in <see cref="plan"/>.
        /// </summary>
        void PlanChips(Vector3 attacker)
        {
            plan.Clear();
            var fx = Balance.D.damageFx;
            Bounds wb = parts[0].renderer.bounds;
            foreach (var p in parts) wb.Encapsulate(p.renderer.bounds);
            Vector3 toward = attacker - wb.center;
            toward.y = 0f;
            toward = toward.sqrMagnitude > 0.001f ? toward.normalized : -owner.transform.forward;

            // Every surviving triangle in world space.
            tris.Clear();
            for (int pi = 0; pi < parts.Count; pi++)
            {
                var p = parts[pi];
                var m = p.filter.transform.localToWorldMatrix;
                for (int t = 0; t < p.alive.Length; t++)
                {
                    if (!p.alive[t]) continue;
                    Vector3 v0 = m.MultiplyPoint3x4(p.verts[p.a[t]]), v1 = m.MultiplyPoint3x4(p.verts[p.b[t]]), v2 = m.MultiplyPoint3x4(p.verts[p.c[t]]);
                    tris.Add(new Tri
                    {
                        part = pi, index = t, centre = (v0 + v1 + v2) / 3f,
                        normal = Vector3.Cross(v1 - v0, v2 - v0).normalized, area = p.area[t],
                    });
                }
            }
            if (tris.Count == 0) return;

            // Seeds: triangles on the struck side, at chest height rather than the base or the very top.
            var candidates = new List<int>();
            for (int i = 0; i < tris.Count; i++)
            {
                float h = (tris[i].centre.y - wb.min.y) / Mathf.Max(0.01f, wb.size.y);
                if (Vector3.Dot(tris[i].normal, toward) > 0.25f && h > 0.25f && h < 0.9f) candidates.Add(i);
            }
            if (candidates.Count == 0)
                for (int i = 0; i < tris.Count; i++) if (Vector3.Dot(tris[i].normal, toward) > 0f) candidates.Add(i);
            if (candidates.Count == 0)
                for (int i = 0; i < tris.Count; i++) candidates.Add(i);

            int count = Random.Range(fx.chipMinPieces, Mathf.Max(fx.chipMinPieces, fx.chipMaxPieces) + 1);
            var weights = new float[count];
            float weightSum = 0f;
            for (int i = 0; i < count; i++) weightSum += weights[i] = Random.Range(0.7f, 1.3f);
            float budget = fx.chipAreaPercent * originalArea;
            float minGap = wb.size.magnitude * 0.18f;
            float ms = ScaleOf(model);
            var seeds = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                int seed = -1;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    int cand = candidates[Random.Range(0, candidates.Count)];
                    bool apart = true;
                    foreach (var s in seeds) if ((s - tris[cand].centre).sqrMagnitude < minGap * minGap) apart = false;
                    seed = cand;
                    if (apart) break;
                }
                if (seed < 0) continue;
                Vector3 seedAt = tris[seed].centre, seedNormal = tris[seed].normal;
                seeds.Add(seedAt);

                float target = budget * weights[i] / weightSum;
                float lo = 0f, hi = wb.size.magnitude;
                for (int iter = 0; iter < 14; iter++)
                {
                    float mid = (lo + hi) * 0.5f, sum = 0f;
                    for (int t = 0; t < tris.Count; t++)
                    {
                        if (Vector3.Dot(tris[t].normal, seedNormal) <= 0.2f) continue;
                        if ((tris[t].centre - seedAt).sqrMagnitude <= mid * mid) sum += tris[t].area;
                    }
                    if (sum < target) lo = mid; else hi = mid;
                }
                plan.Add(new PlannedChip
                {
                    seed = model.InverseTransformPoint(seedAt), normal = model.InverseTransformDirection(seedNormal), radius = hi / ms,
                });
            }
        }

        /// <summary>A chip's thickness, as a share of the piece's height (the depth of the hole and of the flying slab).</summary>
        const float ChipThickness = 0.03f;

        static V Vert(Part p, int i) => new V { pos = p.verts[i], normal = p.normals[i], uv = p.uvs[i] };

        static float ScaleOf(Transform t)
        {
            var s = t.lossyScale;
            return Mathf.Max(1e-4f, (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f);
        }

        /// <summary>
        /// Cuts one chip out of the shell: the (same-facing) skin inside the sphere around <paramref name="seedAt"/>, with the
        /// triangles that cross the sphere split along it, so the cut runs as a smooth line instead of following the mesh's
        /// triangles. The chip comes out as a closed slab <paramref name="thick"/> deep (outer skin, inner face, cut rim);
        /// the piece keeps the outer parts of the split triangles, a rim wall down into the hole and a recessed floor, so the
        /// hole shows a clean cut face instead of the hollow inside. Null when nothing lies inside.
        /// </summary>
        Crumble.Chip CutChip(Vector3 seedAt, Vector3 seedNormal, float radius, float thick, HashSet<int> changed)
        {
            var chip = new Crumble.Chip();
            var d = new float[3];
            var vs = new V[3];
            var inPoly = new List<V>(4);
            var outPoly = new List<V>(4);
            var cross = new List<V>(2);
            for (int pi = 0; pi < parts.Count; pi++)
            {
                var p = parts[pi];
                var tr = p.filter.transform;
                var m = tr.localToWorldMatrix;
                float tl = thick / ScaleOf(tr);
                Vector3 seedLocal = tr.InverseTransformPoint(seedAt);
                var mats = p.renderer.sharedMaterials;
                int n = p.a.Length;
                for (int t = 0; t < n; t++)
                {
                    if (!p.alive[t]) continue;
                    vs[0] = Vert(p, p.a[t]); vs[1] = Vert(p, p.b[t]); vs[2] = Vert(p, p.c[t]);
                    Vector3 w0 = m.MultiplyPoint3x4(vs[0].pos), w1 = m.MultiplyPoint3x4(vs[1].pos), w2 = m.MultiplyPoint3x4(vs[2].pos);
                    Vector3 fn = Vector3.Cross(w1 - w0, w2 - w0);
                    if (fn.sqrMagnitude < 1e-12f || Vector3.Dot(fn.normalized, seedNormal) <= 0.2f) continue;
                    d[0] = (w0 - seedAt).magnitude - radius;
                    d[1] = (w1 - seedAt).magnitude - radius;
                    d[2] = (w2 - seedAt).magnitude - radius;
                    bool any = d[0] <= 0f || d[1] <= 0f || d[2] <= 0f;
                    if (!any) continue;
                    p.alive[t] = false;
                    changed.Add(pi);
                    int sub = p.sub[t];
                    if (chip.material == null) chip.material = mats[Mathf.Clamp(sub, 0, mats.Length - 1)];
                    if (d[0] <= 0f && d[1] <= 0f && d[2] <= 0f)
                    {
                        AddChipTri(chip, p, m, sub, vs[0], vs[1], vs[2], tl, thick);
                        continue;
                    }
                    // Split along the sphere: walk the edges, keeping each corner on its side and adding the crossings to both.
                    inPoly.Clear(); outPoly.Clear(); cross.Clear();
                    for (int k = 0; k < 3; k++)
                    {
                        int k2 = (k + 1) % 3;
                        bool inside = d[k] <= 0f;
                        (inside ? inPoly : outPoly).Add(vs[k]);
                        if (inside == (d[k2] <= 0f)) continue;
                        var x = V.Lerp(vs[k], vs[k2], d[k] / (d[k] - d[k2]));
                        inPoly.Add(x);
                        outPoly.Add(x);
                        cross.Add(x);
                    }
                    for (int k = 1; k + 1 < inPoly.Count; k++) AddChipTri(chip, p, m, sub, inPoly[0], inPoly[k], inPoly[k + 1], tl, thick);
                    for (int k = 1; k + 1 < outPoly.Count; k++) AddEdgeTri(p, sub, outPoly[0], outPoly[k], outPoly[k + 1]);
                    if (cross.Count == 2) AddRim(chip, p, m, sub, cross[0], cross[1], seedLocal, tl);
                }
            }
            return chip.tris.Count > 0 ? chip : null;
        }

        /// <summary>One triangle of the chip: its outer skin and inner face on the slab, and the recessed floor left on the piece.</summary>
        static void AddChipTri(Crumble.Chip chip, Part p, Matrix4x4 m, int sub, V a, V b, V c, float tl, float thick)
        {
            int at = chip.verts.Count;
            AddChipVert(chip, m, a);
            AddChipVert(chip, m, b);
            AddChipVert(chip, m, c);
            chip.tris.Add(at); chip.tris.Add(at + 1); chip.tris.Add(at + 2);
            int inner = chip.verts.Count;
            for (int k = 0; k < 3; k++)
            {
                Vector3 nw = chip.norms[at + k];
                chip.verts.Add(chip.verts[at + k] - nw * thick);
                chip.norms.Add(-nw);
                chip.uvs.Add(chip.uvs[at + k]);
            }
            chip.tris.Add(inner); chip.tris.Add(inner + 2); chip.tris.Add(inner + 1);

            V Sunk(V v) => new V { pos = v.pos - v.normal * tl, normal = v.normal, uv = v.uv };
            AddEdgeTri(p, sub, Sunk(a), Sunk(b), Sunk(c));
        }

        static void AddChipVert(Crumble.Chip chip, Matrix4x4 m, V v)
        {
            chip.verts.Add(m.MultiplyPoint3x4(v.pos));
            chip.norms.Add(m.MultiplyVector(v.normal).normalized);
            chip.uvs.Add(v.uv);
        }

        /// <summary>
        /// One segment of the cut line: a wall down into the hole on the piece (facing the hole's middle) and the matching
        /// side face on the chip (facing out), both flat-shaded so the cut reads as a clean face.
        /// </summary>
        static void AddRim(Crumble.Chip chip, Part p, Matrix4x4 m, int sub, V x0, V x1, Vector3 seedLocal, float tl)
        {
            Vector3 a = x0.pos, b = x1.pos;
            Vector3 a2 = a - x0.normal * tl, b2 = b - x1.normal * tl;
            Vector3 q = Vector3.Cross(b - a, a2 - a);
            if (q.sqrMagnitude < 1e-14f) return;
            Vector2 ua = x0.uv, ub = x1.uv;
            if (Vector3.Dot(q, seedLocal - (a + b) * 0.5f) < 0f)
            {
                (a, b) = (b, a);
                (a2, b2) = (b2, a2);
                (ua, ub) = (ub, ua);
                q = -q;
            }
            // The piece's wall faces the hole: a, b, b2, a2.
            Vector3 nl = q.normalized;
            AddEdgeTri(p, sub, new V { pos = a, normal = nl, uv = ua }, new V { pos = b, normal = nl, uv = ub }, new V { pos = b2, normal = nl, uv = ub });
            AddEdgeTri(p, sub, new V { pos = a, normal = nl, uv = ua }, new V { pos = b2, normal = nl, uv = ub }, new V { pos = a2, normal = nl, uv = ua });
            // The chip's side faces the other way: b, a, a2, b2 (world space).
            Vector3 nw = -m.MultiplyVector(nl).normalized;
            Vector3 wa = m.MultiplyPoint3x4(a), wb = m.MultiplyPoint3x4(b), wa2 = m.MultiplyPoint3x4(a2), wb2 = m.MultiplyPoint3x4(b2);
            int at = chip.verts.Count;
            chip.verts.Add(wb); chip.verts.Add(wa); chip.verts.Add(wa2); chip.verts.Add(wb2);
            for (int k = 0; k < 4; k++) chip.norms.Add(nw);
            chip.uvs.Add(ub); chip.uvs.Add(ua); chip.uvs.Add(ua); chip.uvs.Add(ub);
            chip.tris.Add(at); chip.tris.Add(at + 1); chip.tris.Add(at + 2);
            chip.tris.Add(at); chip.tris.Add(at + 2); chip.tris.Add(at + 3);
        }

        static void AddEdgeTri(Part p, int sub, V a, V b, V c)
        {
            // Averaged normals at a cut can come out zero; lit, they glare. Fall back on the face's own normal.
            Vector3 face = Vector3.Cross(b.pos - a.pos, c.pos - a.pos);
            face = face.sqrMagnitude > 1e-12f ? face.normalized : Vector3.up;
            if (!(a.normal.sqrMagnitude > 0.25f)) a.normal = face;
            if (!(b.normal.sqrMagnitude > 0.25f)) b.normal = face;
            if (!(c.normal.sqrMagnitude > 0.25f)) c.normal = face;
            int at = p.edgeVerts.Count;
            p.edgeVerts.Add(a.pos); p.edgeNormals.Add(a.normal); p.edgeUvs.Add(a.uv);
            p.edgeVerts.Add(b.pos); p.edgeNormals.Add(b.normal); p.edgeUvs.Add(b.uv);
            p.edgeVerts.Add(c.pos); p.edgeNormals.Add(c.normal); p.edgeUvs.Add(c.uv);
            var list = p.edgeTris[Mathf.Clamp(sub, 0, p.edgeTris.Length - 1)];
            list.Add(at); list.Add(at + 1); list.Add(at + 2);
        }

        /// <summary>Copies the meshes once and reads their triangles; the first call does the work.</summary>
        bool Prepare()
        {
            if (prepared) return true;
            foreach (var p in parts)
            {
                p.mesh = p.filter.mesh;   // this piece's own copy
                p.verts = p.mesh.vertices;
                var n = p.mesh.normals;
                p.normals = n.Length == p.verts.Length ? n : new Vector3[p.verts.Length];
                var uv = p.mesh.uv;
                p.uvs = uv.Length == p.verts.Length ? uv : new Vector2[p.verts.Length];
                int triangleCount = 0;
                for (int s = 0; s < p.mesh.subMeshCount; s++)
                    triangleCount += (int)p.mesh.GetIndexCount(s) / 3;
                p.a = new int[triangleCount]; p.b = new int[triangleCount];
                p.c = new int[triangleCount]; p.sub = new int[triangleCount];
                int triangle = 0;
                for (int s = 0; s < p.mesh.subMeshCount; s++)
                {
                    p.mesh.GetTriangles(indexScratch, s);
                    for (int i = 0; i + 2 < indexScratch.Count; i += 3)
                    {
                        p.a[triangle] = indexScratch[i]; p.b[triangle] = indexScratch[i + 1];
                        p.c[triangle] = indexScratch[i + 2]; p.sub[triangle++] = s;
                    }
                }
                p.edgeTris = new List<int>[Mathf.Max(1, p.mesh.subMeshCount)];
                for (int s = 0; s < p.edgeTris.Length; s++) p.edgeTris[s] = new List<int>();
                p.area = new float[p.a.Length];
                p.alive = new bool[p.a.Length];
                for (int t = 0; t < p.area.Length; t++)
                {
                    p.alive[t] = true;
                    p.area[t] = 0.5f * Vector3.Cross(p.verts[p.b[t]] - p.verts[p.a[t]], p.verts[p.c[t]] - p.verts[p.a[t]]).magnitude;
                    originalArea += p.area[t];
                }
                // The crack layer (if it exists already) follows the copy.
                if (p.overlayFilter != null) p.overlayFilter.sharedMesh = p.filter.sharedMesh;
            }
            return prepared = originalArea > 0f;
        }

        /// <summary>
        /// Writes the surviving triangles back, rebuilds the hole edges (cut skin, rim walls, recessed floors) and keeps the
        /// dark inside layer behind them for anything the cut leaves open.
        /// </summary>
        void Rebuild(Part p)
        {
            for (int s = 0; s < p.mesh.subMeshCount; s++)
            {
                var list = indexScratch;
                list.Clear();
                for (int t = 0; t < p.alive.Length; t++)
                    if (p.alive[t] && p.sub[t] == s) { list.Add(p.a[t]); list.Add(p.b[t]); list.Add(p.c[t]); }
                p.mesh.SetTriangles(list, s);
            }
            if (p.edge == null)
            {
                var go = new GameObject(EdgeName) { layer = p.filter.gameObject.layer };
                go.transform.SetParent(p.filter.transform, false);
                p.edgeMesh = new Mesh { name = EdgeName };
                go.AddComponent<MeshFilter>().sharedMesh = p.edgeMesh;
                p.edge = go.AddComponent<MeshRenderer>();
                p.edge.sharedMaterials = p.renderer.sharedMaterials;
                p.edge.shadowCastingMode = p.renderer.shadowCastingMode;
                owner.AddTintable(p.edge);   // flashes and the wind-up glow light the cut faces like the shell
            }
            var e = p.edgeMesh;
            e.Clear();
            if (p.edgeVerts.Count > 65000) e.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            e.SetVertices(p.edgeVerts);
            e.SetNormals(p.edgeNormals);
            e.SetUVs(0, p.edgeUvs);
            e.subMeshCount = p.edgeTris.Length;
            for (int s = 0; s < p.edgeTris.Length; s++) e.SetTriangles(p.edgeTris[s], s);
            e.RecalculateBounds();
            if (p.inside == null)
            {
                p.inside = AddLayer(p, InsideName, insideMaterial);
                owner.AddTintable(p.inside);   // flashes and the wind-up glow light the inside too, not just the shell
            }
        }

        void OnDestroy()
        {
            foreach (var p in parts)
            {
                if (p.mesh != null) Destroy(p.mesh);
                if (p.edgeMesh != null) Destroy(p.edgeMesh);
            }
        }
    }
}
