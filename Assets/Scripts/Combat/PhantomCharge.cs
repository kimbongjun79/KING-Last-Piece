using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// A Dark piece's phantom: a see-through deep-violet copy of the piece (always as it was before any break) that
    /// charges down a line of its own while the real piece feints. It has no warning of its own (the feint shows the
    /// piece's usual line, faintly violet) and shows itself only 0.25 s before it charges: a dark crimson ring at its foot
    /// and a growl, then it glows crimson, glinting just before it strikes. It launches with the piece's own charge sound,
    /// a crimson shock ring and a small shake; while it charges it leaves a fading row of its own silhouettes, thin
    /// streaks of cut air off its sides, crimson sparks, dust kicked up from the board and a dark crimson gash torn along
    /// the board that lingers a moment after it.
    /// It strikes the King once, as its owner's attack; a perfect dodge of it answers with the ranged counter on the owner,
    /// however far away. Fades out at the board's edge; gone with its owner.
    /// </summary>
    public class PhantomCharge : MonoBehaviour
    {
        static readonly Color Body = new Color(0.16f, 0.04f, 0.28f, 0.42f), Glow = new Color(0.3f, 0.08f, 0.6f);
        static readonly Color Air = new Color(0.75f, 0.68f, 0.85f, 0.45f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_EmissionColor");
        /// <summary>The danger colour: a deep crimson-violet, the phantom's glow as it is about to strike.</summary>
        static readonly Color Danger = new Color(0.9f, 0.06f, 0.3f);
        static readonly Color Gash = new Color(0.35f, 0.02f, 0.12f, 0.55f);
        /// <summary>Seconds before the charge that the phantom fades in.</summary>
        const float Reveal = 0.25f;
        /// <summary>Silhouettes: one left every this many seconds, each fading over the life.</summary>
        const float ImageEvery = 0.035f, ImageLife = 0.28f, ImageAlpha = 0.55f;
        const float DustEvery = 0.11f, SparkEvery = 0.04f;

        struct MeshPart
        {
            public Mesh mesh;
            public Matrix4x4 local;   // relative to the phantom's root
            public int subMeshes;
        }

        struct Image
        {
            public Matrix4x4 root;
            public float born;
        }

        EnemyBase owner;
        Vector3 start, dir;
        float length, windup, speed, damage, poise, radius, time, nextImage, nextDust, nextSpark;
        float reveal = Reveal;
        bool hit, charging, revealed, launched;
        Material mat, imageMat, airMat, gashMat;
        readonly List<MeshPart> meshes = new List<MeshPart>();
        readonly List<Image> images = new List<Image>();
        readonly List<TrailRenderer> streaks = new List<TrailRenderer>();
        MaterialPropertyBlock block;
        /// <summary>A dark crimson gash torn along the board behind the charge.</summary>
        Transform gash;
        static readonly List<Renderer> spawnRenderers = new List<Renderer>();
        static readonly List<MeshFilter> spawnMeshes = new List<MeshFilter>();
        static readonly List<Material> spawnMaterials = new List<Material>();
        static readonly Stack<Material> bodyMaterials = new Stack<Material>();
        static readonly Stack<Material> gashMaterials = new Stack<Material>();

        static Material RentMaterial(Stack<Material> pool, Material source)
        {
            Material result = null;
            while (pool.Count > 0 && result == null) result = pool.Pop();
            if (result == null) return new Material(source);
            result.shader = source.shader;
            result.CopyPropertiesFromMaterial(source);
            result.shaderKeywords = source.shaderKeywords;
            result.renderQueue = source.renderQueue;
            result.enableInstancing = source.enableInstancing;
            result.doubleSidedGI = source.doubleSidedGI;
            result.globalIlluminationFlags = source.globalIlluminationFlags;
            return result;
        }

        public static PhantomCharge Spawn(EnemyBase owner, Transform model, Vector3 start, Vector3 dir, float length,
            float windup, float speed, float damage, float poise, float radius)
        {
            var go = Instantiate(model.gameObject);
            go.name = "Phantom " + owner.name;
            // The piece as it was before any break: no holes in the phantom.
            PieceDamageFx.UseIntactMeshes(model, go.transform);
            foreach (var b in go.GetComponentsInChildren<MonoBehaviour>()) Destroy(b);
            // Only the piece itself: none of what it wears (the Dark aura, trails) nor the break's layers over its body.
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) if (ps != null) DestroyImmediate(ps.gameObject);
            foreach (var tr in go.GetComponentsInChildren<TrailRenderer>(true)) if (tr != null) DestroyImmediate(tr.gameObject);
            go.GetComponentsInChildren(true, spawnRenderers);
            foreach (var r in spawnRenderers)
                if (r != null && PieceDamageFx.IsOverlay(r.transform)) DestroyImmediate(r.gameObject);
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);

            var p = go.AddComponent<PhantomCharge>();
            p.owner = owner;
            p.start = new Vector3(start.x, 0f, start.z);
            p.dir = new Vector3(dir.x, 0f, dir.z).normalized;
            p.length = length;
            p.windup = Mathf.Max(0.05f, windup);
            p.reveal = Reveal * MusouEnemyTuning.WarningMultiplier(owner);
            p.speed = Mathf.Max(1f, speed);
            p.damage = damage;
            p.poise = poise;
            p.radius = radius;
            p.mat = RentMaterial(bodyMaterials, MaterialLib.Transparent(Body, Glow));
            p.imageMat = MaterialLib.Transparent(Body, Glow * 0.6f);
            go.GetComponentsInChildren(spawnRenderers);
            foreach (var r in spawnRenderers)
            {
                r.GetSharedMaterials(spawnMaterials);
                for (int i = 0; i < spawnMaterials.Count; i++) spawnMaterials[i] = p.mat;
                r.SetSharedMaterials(spawnMaterials);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.SetPropertyBlock(null);
            }
            go.transform.SetPositionAndRotation(p.start, Quaternion.LookRotation(p.dir));
            go.transform.localScale = model.lossyScale;

            // The meshes the silhouettes are drawn from, relative to the root.
            var toRoot = go.transform.worldToLocalMatrix;
            Bounds bounds = default;
            bool any = false;
            go.GetComponentsInChildren(spawnMeshes);
            foreach (var mf in spawnMeshes)
            {
                if (mf.sharedMesh == null) continue;
                p.meshes.Add(new MeshPart { mesh = mf.sharedMesh, local = toRoot * mf.transform.localToWorldMatrix, subMeshes = mf.sharedMesh.subMeshCount });
                var meshRenderer = mf.GetComponent<Renderer>();
                var rb = meshRenderer != null ? meshRenderer.bounds : default;
                if (!any) { bounds = rb; any = true; } else bounds.Encapsulate(rb);
            }
            float height = any ? Mathf.Max(0.5f, bounds.max.y) : 1.5f;
            float width = any ? Mathf.Max(0.3f, Mathf.Max(bounds.extents.x, bounds.extents.z)) : 0.5f;

            // Air cut by the charge: thin streaks off both sides and over the top.
            p.airMat = MaterialLib.Transparent(Air);
            p.AddStreak(new Vector3(-width, height * 0.45f, 0f));
            p.AddStreak(new Vector3(width, height * 0.45f, 0f));
            p.AddStreak(new Vector3(0f, height * 0.95f, 0f));
            p.SetAlpha(0f);
            spawnRenderers.Clear();
            spawnMeshes.Clear();
            spawnMaterials.Clear();
            return p;
        }

        void AddStreak(Vector3 worldOffset)
        {
            var t = new GameObject("Air").transform;
            t.SetParent(transform, false);
            t.position = transform.position + transform.rotation * worldOffset;
            var tr = t.gameObject.AddComponent<TrailRenderer>();
            tr.sharedMaterial = airMat;
            tr.time = 0.16f;
            tr.minVertexDistance = 0.05f;
            tr.widthMultiplier = 0.05f;
            tr.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            streaks.Add(tr);
        }

        void SetAlpha(float k)
        {
            var c = Body;
            c.a *= Mathf.Clamp01(k);
            mat.SetColor(BaseColorId, c);
        }

        void Update()
        {
            var game = GameManager.Instance;
            if (owner == null || owner.IsDead || game == null || game.State != GameManager.GameState.Playing) { Destroy(gameObject); return; }
            time += Time.deltaTime;

            if (time < windup)
            {
                float left = windup - time;
                SetAlpha(1f - left / reveal);
                if (left <= reveal)
                {
                    // Revealed: a dark ring at its foot and a growl, then it glows crimson, glinting just before it strikes.
                    if (!revealed)
                    {
                        revealed = true;
                        Effects.Wave(start, 1.3f, Danger * 0.5f);
                        Sfx.Play("EN_Windup", start);
                    }
                    float k = 1f - left / reveal;
                    SetGlow(left < 0.07f ? Danger * 3f : Color.Lerp(Glow, Danger * 1.6f, k));
                }
                return;
            }
            if (!launched)
            {
                launched = true;
                SetGlow(Danger * 1.2f);
                Sfx.Play(owner.Type == PieceType.Rook ? "ROOK_Ram" : "BISHOP_Charge", start);
                Effects.Shockwave(start, 1.1f, Danger * 0.6f, 0.3f);
                game.Rig.Shake(0.12f);
                MakeGash();
            }

            float along = Mathf.Min(length, (time - windup) * speed);
            transform.position = start + dir * along;
            SetAlpha(1f);
            bool running = along < length;
            if (running != charging)
            {
                charging = running;
                foreach (var s in streaks) s.emitting = running;
                if (running) Vfx.StepDust(transform.position, -dir);   // the kick-off
            }
            if (running)
            {
                if (time >= nextImage)
                {
                    nextImage = time + ImageEvery;
                    images.Add(new Image { root = transform.localToWorldMatrix, born = time });
                }
                if (time >= nextDust)
                {
                    nextDust = time + DustEvery;
                    Vfx.StepDust(transform.position, -dir);
                }
                if (time >= nextSpark)
                {
                    nextSpark = time + SparkEvery;
                    Effects.Sparks(transform.position + Vector3.up * 0.1f, Danger * 0.5f, 1, 2.5f);
                }
            }
            UpdateGash(along, 1f);

            var king = game.Player;
            if (!hit && king != null && !king.IsDead)
            {
                float gap = (king.FlatPos - transform.position).magnitude - radius;
                if (gap <= king.Radius)
                {
                    king.TakeHitFrom(owner, damage, poise, phantom: true);   // one strike per phantom, landed or dodged
                    hit = true;
                }
                else if (gap <= king.Radius + PlayerController.NearMissMargin) king.NotifyNearMiss(owner, phantom: true);
            }
            if (!running)
            {
                float fade = 1f - (time - windup - length / speed) / 0.25f;
                SetAlpha(fade);
                // The gash lingers a little longer than the phantom.
                UpdateGash(along, Mathf.Clamp01(1f - (time - windup - length / speed) / 0.6f));
                if (fade <= 0f && images.Count == 0 && time - windup - length / speed >= 0.6f) Destroy(gameObject);
            }
        }

        void SetGlow(Color c)
        {
            if (mat.HasProperty(EmissionId)) mat.SetColor(EmissionId, c);
        }

        void MakeGash()
        {
            gashMat = RentMaterial(gashMaterials, MaterialLib.Transparent(Gash, Danger * 0.35f));
            gash = PieceFactory.Part(PrimitiveType.Cube, null, start + Vector3.up * 0.03f, new Vector3(radius * 1.2f, 0.01f, 0.01f), gashMat,
                Quaternion.LookRotation(dir).eulerAngles);
            gash.name = "Phantom Gash";
            var r = gash.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>The gash runs from the start to <paramref name="along"/>, at <paramref name="alpha"/> of its colour.</summary>
        void UpdateGash(float along, float alpha)
        {
            if (gash == null) return;
            float len = Mathf.Max(0.01f, along);
            gash.position = start + dir * (len * 0.5f) + Vector3.up * 0.03f;
            gash.localScale = new Vector3(radius * 1.2f, 0.01f, len);
            var c = Gash;
            c.a *= alpha;
            gashMat.SetColor(BaseColorId, c);
        }

        void LateUpdate()
        {
            // The silhouettes left behind, fading.
            block ??= new MaterialPropertyBlock();
            for (int i = images.Count - 1; i >= 0; i--)
            {
                float age = time - images[i].born;
                if (age >= ImageLife) { images.RemoveAt(i); continue; }
                var c = Body;
                c.a = ImageAlpha * Body.a * (1f - age / ImageLife);
                block.SetColor(BaseColorId, c);
                foreach (var m in meshes)
                    for (int s = 0; s < m.subMeshes; s++)
                        Graphics.DrawMesh(m.mesh, images[i].root * m.local, imageMat, gameObject.layer, null, s, block, false, false);
            }
        }

        void OnDestroy()
        {
            if (mat != null) bodyMaterials.Push(mat);
            if (gash != null) Destroy(gash.gameObject);
            if (gashMat != null) gashMaterials.Push(gashMat);
        }
    }
}
