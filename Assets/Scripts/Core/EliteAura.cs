using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// One shared look for every empowered piece: silhouette smoke from "Dark Lvl 1" and a restrained violet
    /// ember from Tazo's Ghost Fire. The pack's additive smoke materials are replaced with alpha-blended URP copies.
    /// </summary>
    public static class EliteAura
    {
        static readonly Color Ink = new Color(0.02f, 0.02f, 0.025f);
        static readonly Dictionary<PieceType, Mesh> silhouettes = new Dictionary<PieceType, Mesh>();
        static ParticleSystem emberSource;
        static bool searchedEmber;

        /// <summary>Wraps an empowered piece in the same aura regardless of its combat tier.</summary>
        public static GameObject Attach(Transform model, PieceType type)
        {
            var lib = FxLibrary.Instance;
            if (lib == null || lib.eliteAura == null) return null;
            var prefab = lib.eliteAura;
            Mesh mesh = Silhouette(model, type);
            var fx = Object.Instantiate(prefab, model);
            fx.name = "Dark Aura";
            fx.transform.localPosition = Vector3.zero;
            fx.transform.localRotation = Quaternion.identity;
            fx.transform.localScale = Vector3.one;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;   // hugs the piece (no smoke trail left behind as it moves)
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                // Keep the black silhouette tight so it does not cover the red attack telegraph.
                if (main.startSizeMultiplier >= 1f) main.startSizeMultiplier *= 0.8f;
                main.startSizeMultiplier *= 0.7f;
                float a = main.startColor.mode == ParticleSystemGradientMode.Color ? main.startColor.color.a : 1f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(Ink.r, Ink.g, Ink.b, Mathf.Min(0.92f, a * 4f)));
                var emission = ps.emission;
                emission.rateOverTimeMultiplier *= 2f;
                var rise = ps.velocityOverLifetime;
                rise.enabled = true;
                rise.space = ParticleSystemSimulationSpace.Local;
                rise.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                rise.y = new ParticleSystem.MinMaxCurve(0.25f, 0.63f);
                rise.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                var col = ps.colorOverLifetime;
                if (col.enabled)
                {
                    // Keep the fades, drop the hues (the start color makes it black).
                    var src = col.color.mode == ParticleSystemGradientMode.TwoGradients ? col.color.gradientMax : col.color.gradient;
                    if (src != null)
                    {
                        var g = new Gradient();
                        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, src.alphaKeys);
                        col.color = new ParticleSystem.MinMaxGradient(g);
                    }
                }
                var shape = ps.shape;
                if (mesh != null && (shape.shapeType == ParticleSystemShapeType.MeshRenderer || shape.shapeType == ParticleSystemShapeType.Mesh ||
                                     shape.shapeType == ParticleSystemShapeType.SkinnedMeshRenderer))
                {
                    shape.shapeType = ParticleSystemShapeType.Mesh;
                    shape.mesh = mesh;
                    shape.position = Vector3.zero;
                    shape.rotation = Vector3.zero;
                    shape.scale = Vector3.one;
                }
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r != null) r.sharedMaterials = Swap(lib, r.sharedMaterials);
            }
            // Copy only one ember emitter; Ghost Fire's ground circles, stamp and smoke obscure the board.
            if (!searchedEmber && lib.ghostFire != null)
            {
                searchedEmber = true;
                foreach (var ps in lib.ghostFire.GetComponentsInChildren<ParticleSystem>(true))
                    if (ps.name == "Stamp_pfireball01") { emberSource = ps; break; }
            }
            if (emberSource != null && lib.eliteAuraBlack != null && lib.eliteAuraBlack.Length > 0 && lib.eliteAuraBlack[0] != null)
            {
                var source = emberSource;
                var ember = Object.Instantiate(source.gameObject, fx.transform);
                ember.name = "Violet Ember";
                ember.transform.localPosition = new Vector3(0f, 0.2f, 0f);
                ember.transform.localRotation = source.transform.localRotation;
                ember.transform.localScale = Vector3.one;
                var ps = ember.GetComponent<ParticleSystem>();
                var main = ps.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.scalingMode = ParticleSystemScalingMode.Local;
                main.startSizeMultiplier *= 0.35f;
                main.startColor = new ParticleSystem.MinMaxGradient(Color.white);
                var shape = ps.shape;
                shape.scale *= 0.35f;
                var emission = ps.emission;
                emission.rateOverTimeMultiplier *= 0.4f;
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                var texture = source.GetComponent<ParticleSystemRenderer>().sharedMaterial.mainTexture;
                renderer.sharedMaterial = lib.eliteAuraBlack[0];
                var block = new MaterialPropertyBlock();
                block.SetTexture("_BaseMap", texture);
                block.SetColor(BaseColorId, new Color(0.24f, 0.1f, 0.32f, 0.65f));
                renderer.SetPropertyBlock(block);
            }
            foreach (var a in fx.GetComponentsInChildren<AudioSource>()) a.enabled = false;
            return fx;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static MaterialPropertyBlock mpb;

        /// <summary>Fades the aura (0 = gone, 1 = full) without touching the shared materials.</summary>
        public static void SetOpacity(GameObject aura, float opacity)
        {
            if (aura == null) return;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in aura.GetComponentsInChildren<ParticleSystemRenderer>())
            {
                r.GetPropertyBlock(mpb);
                mpb.SetColor(BaseColorId, r.name == "Violet Ember"
                    ? new Color(0.24f, 0.1f, 0.32f, 0.65f * opacity)
                    : new Color(0.03f, 0.03f, 0.035f, opacity));
                r.SetPropertyBlock(mpb);
            }
        }

        static Material[] Swap(FxLibrary lib, Material[] mats) => Swap(mats, lib.eliteAuraSource, lib.eliteAuraBlack);

        static Material[] Swap(Material[] mats, Material[] sources, Material[] blacks)
        {
            if (sources == null || blacks == null) return mats;
            for (int i = 0; i < mats.Length; i++)
            {
                int k = System.Array.IndexOf(sources, mats[i]);
                if (k >= 0 && k < blacks.Length && blacks[k] != null) mats[i] = blacks[k];
            }
            return mats;
        }

        /// <summary>
        /// Turns an effect black (e.g. the Dizzy swirl): black start colour (alpha × <paramref name="alphaBoost"/>), fades
        /// kept but hues dropped, and its additive materials swapped for alpha-blended black copies (black would vanish
        /// in additive). Trails too.
        /// </summary>
        public static void Blacken(GameObject fx, Material[] sources, Material[] blacks, float alphaBoost = 1f)
        {
            if (fx == null) return;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                float a = main.startColor.mode == ParticleSystemGradientMode.Color ? main.startColor.color.a : 1f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(Ink.r, Ink.g, Ink.b, Mathf.Min(0.95f, a * alphaBoost)));
                var col = ps.colorOverLifetime;
                if (col.enabled)
                {
                    var src = col.color.mode == ParticleSystemGradientMode.TwoGradients ? col.color.gradientMax : col.color.gradient;
                    if (src != null)
                    {
                        var g = new Gradient();
                        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, src.alphaKeys);
                        col.color = new ParticleSystem.MinMaxGradient(g);
                    }
                }
                var trails = ps.trails;
                if (trails.enabled)
                {
                    trails.inheritParticleColor = true;
                    trails.colorOverLifetime = new ParticleSystem.MinMaxGradient(Color.white);
                }
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r == null) continue;
                r.sharedMaterials = Swap(r.sharedMaterials, sources, blacks);
                if (r.trailMaterial != null)
                {
                    var t = Swap(new[] { r.trailMaterial }, sources, blacks);
                    r.trailMaterial = t[0];
                }
            }
            // Trail renderers (the swirl's ribbons): black copies of their materials, black along the whole trail.
            foreach (var tr in fx.GetComponentsInChildren<TrailRenderer>(true))
            {
                tr.sharedMaterials = Swap(tr.sharedMaterials, sources, blacks);
                var g = tr.colorGradient;
                var alphas = g.alphaKeys;
                for (int i = 0; i < alphas.Length; i++) alphas[i].alpha = Mathf.Min(0.95f, alphas[i].alpha * alphaBoost);
                var ng = new Gradient();
                ng.SetKeys(new[] { new GradientColorKey(Ink, 0f), new GradientColorKey(Ink, 1f) }, alphas);
                tr.colorGradient = ng;
            }
        }

        /// <summary>The model's parts merged into one mesh in its own space (cached per piece type), for the aura to emit from.</summary>
        static Mesh Silhouette(Transform model, PieceType type)
        {
            if (silhouettes.TryGetValue(type, out var cached) && cached != null) return cached;
            var parts = new List<CombineInstance>();
            Matrix4x4 toModel = model.worldToLocalMatrix;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (m == null || !m.isReadable) continue;
                parts.Add(new CombineInstance { mesh = m, transform = toModel * mf.transform.localToWorldMatrix });
            }
            if (parts.Count == 0) return null;
            var mesh = new Mesh { name = model.name + " Silhouette" };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            silhouettes[type] = mesh;
            return mesh;
        }
    }
}
