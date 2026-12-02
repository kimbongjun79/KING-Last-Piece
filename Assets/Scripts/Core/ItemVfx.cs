using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// 무쌍 item bursts built from copied Tazo artwork (Resources/ItemFx), standing in the air instead of flat rings
    /// painted on the board: stretched streaks flying out / in, a starburst flash and, for blasts, rising smoke.
    /// Normal mode keeps the original primitive helpers.
    /// </summary>
    public static class ItemVfx
    {
        /// <summary>무쌍 runs, and the practice item lab on the 무쌍 base (<see cref="GameManager.MusouItems"/>).</summary>
        public static bool Enabled => GameManager.Instance != null && GameManager.Instance.MusouItems;

        public static void Shockwave(Vector3 at, float radius, Color color, float duration = 0.4f)
        {
            if (!Enabled) { Effects.Shockwave(at, radius, color, duration); return; }
            ItemParticleFx.Burst(at, radius, color, RangeFx.Life(duration), 1, false);
        }

        public static void Wave(Vector3 at, float radius, Color color, float duration = 0.6f, int rings = 2)
        {
            if (!Enabled) { Effects.Wave(at, radius, color, duration, rings); return; }
            ItemParticleFx.Burst(at, radius, color, RangeFx.Life(duration), Mathf.Clamp(rings, 1, 3), false);
        }

        public static void Blast(Vector3 at, float radius, Color color, float duration = 0.5f)
        {
            if (!Enabled) { Effects.Shockwave(at, radius, color, duration); return; }
            ItemParticleFx.Burst(at, radius, color, RangeFx.Life(duration), 2, true);
        }

        /// <summary>Streaks drawn in from the rim to the centre, at body height.</summary>
        public static void Inflow(Vector3 at, float radius, int count, Color color, float duration) =>
            ItemParticleFx.Inflow(at, radius, color, RangeFx.Life(duration), RangeFx.Count(count));
    }

    /// <summary>Bounded scene-local pool: shared materials, at most 48 live effects and ten new ones per frame.</summary>
    public sealed class ItemParticleFx : MonoBehaviour
    {
        const int Capacity = 48, PerFrame = 10, MaxPerLayer = 48;
        /// <summary>HDR boost so additive layers still read over the sunlit marble.</summary>
        const float Glow = 4f;
        static readonly Stack<ItemParticleFx> pool = new Stack<ItemParticleFx>(Capacity);
        static Transform root;
        static Material shock, streak, smoke;
        static int created, frame, admissions;
        static readonly AnimationCurve Grow = AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1f);
        static readonly AnimationCurve Shrink = AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f);
        static readonly Gradient Fade = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0f, 1f) }
        };

        // 0: streaks (stretched along their flight), 1: starburst flash, 2: smoke.
        ParticleSystem streaks, flash, puffs;
        float remaining;

        /// <summary>Sparks: streaks thrown out of the point, a flash behind them when there are many.</summary>
        public static void Sparks(Vector3 at, Color color, int count, float speed)
        {
            var fx = Take(at, 0.45f);
            if (fx == null) return;
            color = Hdr(color);
            var p = new ParticleSystem.EmitParams();
            int n = Mathf.Clamp(count, 1, 24);
            for (int i = 0; i < n; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.8f + 0.15f;
                p.position = at;
                p.velocity = dir.normalized * (speed * Random.Range(0.6f, 1.1f));
                p.startColor = color;
                p.startSize = Random.Range(0.2f, 0.32f);
                p.startLifetime = Random.Range(0.22f, 0.4f);
                fx.streaks.Emit(p, 1);
            }
            if (count >= 6) fx.Flash(at, color, Mathf.Clamp(speed * 0.3f, 1f, 2.2f), 0.18f);
        }

        /// <summary>A pressure burst: <paramref name="rings"/> waves of streaks racing out low over the board, a flash, smoke for blasts.</summary>
        public static void Burst(Vector3 at, float radius, Color color, float life, int rings, bool smoke)
        {
            var fx = Take(at, life + 0.1f);
            if (fx == null) return;
            color = Hdr(color);
            radius = Mathf.Max(0.4f, radius);
            var p = new ParticleSystem.EmitParams();
            int perRing = Mathf.Clamp(Mathf.RoundToInt(10f + radius * 4f), 12, 26);
            for (int ring = 0; ring < rings; ring++)
            {
                float delayShrink = 1f - 0.18f * ring;
                for (int i = 0; i < perRing; i++)
                {
                    float a = (i + Random.value * 0.6f) / perRing * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    float l = life * Random.Range(0.75f, 1f) * delayShrink;
                    p.position = at + dir * (0.25f + 0.2f * ring) + Vector3.up * Random.Range(0.15f, 1.1f);
                    p.velocity = dir * (radius * 1.05f / l) + Vector3.up * Random.Range(-0.2f, 0.6f);
                    p.startColor = color;
                    p.startSize = Random.Range(0.45f, 0.65f);
                    p.startLifetime = l;
                    fx.streaks.Emit(p, 1);
                }
            }
            fx.Flash(at + Vector3.up * 0.7f, color, Mathf.Clamp(radius * 1.6f, 1.6f, 5f), Mathf.Min(0.32f, life * 0.6f));
            if (!smoke) return;
            var dusty = Color.Lerp(color, new Color(1.2f, 1.1f, 1f), 0.5f);
            dusty.a = 0.55f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward;
                p.position = at + dir * Random.Range(0.1f, radius * 0.35f) + Vector3.up * 0.3f;
                p.velocity = dir * (radius * 0.9f) + Vector3.up * Random.Range(0.6f, 1.4f);
                p.startColor = dusty;
                p.startSize = Random.Range(0.9f, 1.5f) * Mathf.Clamp(radius / 2f, 0.7f, 1.6f);
                p.startLifetime = life * 1.3f;
                p.rotation = Random.value * 360f;
                fx.puffs.Emit(p, 1);
            }
            p.rotation = 0f;
        }

        /// <summary>Streaks from the rim, at varying heights, into the centre within <paramref name="life"/>.</summary>
        public static void Inflow(Vector3 at, float radius, Color color, float life, int count)
        {
            var fx = Take(at, life + 0.1f);
            if (fx == null) return;
            color = Hdr(color);
            radius = Mathf.Max(0.4f, radius);
            var p = new ParticleSystem.EmitParams();
            int n = Mathf.Clamp(count, 4, 30);
            Vector3 end = at + Vector3.up * 0.8f;
            for (int i = 0; i < n; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward;
                float l = life * Random.Range(0.6f, 1f);
                Vector3 start = at + dir * (radius * Random.Range(0.85f, 1.1f)) + Vector3.up * Random.Range(0.15f, 1.6f);
                p.position = start;
                p.velocity = (end - start) * (0.95f / l) + Vector3.Cross(Vector3.up, dir) * (radius * 0.6f / l);
                p.startColor = color;
                p.startSize = Random.Range(0.22f, 0.34f);
                p.startLifetime = l;
                fx.streaks.Emit(p, 1);
            }
        }

        static Color Hdr(Color c)
        {
            float k = Glow * RangeFx.Intensity;
            return new Color(c.r * k, c.g * k, c.b * k, 1f);
        }

        static ItemParticleFx Take(Vector3 at, float life)
        {
            if (!ItemVfx.Enabled) return null;
            if (root == null)
            {
                pool.Clear();
                created = 0;
                root = new GameObject("Endless Item Particle Pool").transform;
                shock = Resources.Load<Material>("ItemFx/Shock");
                streak = Resources.Load<Material>("ItemFx/Streak");
                smoke = Resources.Load<Material>("ItemFx/Smoke");
            }
            if (frame != Time.frameCount) { frame = Time.frameCount; admissions = 0; }
            if (admissions >= PerFrame || (pool.Count == 0 && created >= Capacity)) return null;
            admissions++;
            ItemParticleFx fx;
            if (pool.Count > 0) fx = pool.Pop();
            else
            {
                var go = new GameObject("Tazo Item Burst");
                go.transform.SetParent(root, false);
                fx = go.AddComponent<ItemParticleFx>();
                fx.Build();
                created++;
            }
            fx.gameObject.SetActive(true);
            fx.transform.position = at;
            fx.remaining = Mathf.Max(0.2f, life + 0.15f);
            fx.streaks.Clear();
            fx.flash.Clear();
            fx.puffs.Clear();
            // A pooled burst was deactivated, which stops its systems: they must run again for the new particles to move.
            fx.streaks.Play();
            fx.flash.Play();
            fx.puffs.Play();
            return fx;
        }

        void Flash(Vector3 at, Color color, float size, float life)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = at, velocity = Vector3.zero, startColor = color, startSize = size,
                startLifetime = Mathf.Max(0.06f, life), rotation = Random.value * 360f,
            };
            flash.Emit(p, 1);
        }

        void Build()
        {
            streaks = Layer("Streaks", streak, ParticleSystemRenderMode.Stretch, Shrink);
            flash = Layer("Flash", shock, ParticleSystemRenderMode.Billboard, Grow);
            puffs = Layer("Smoke", smoke, ParticleSystemRenderMode.Billboard, Grow);
        }

        ParticleSystem Layer(string name, Material material, ParticleSystemRenderMode mode, AnimationCurve size)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            var ps = child.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = MaxPerLayer;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            fade.color = Fade;
            var overSize = ps.sizeOverLifetime;
            overSize.enabled = true;
            overSize.size = new ParticleSystem.MinMaxCurve(1f, size);
            var renderer = child.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = mode;
            renderer.velocityScale = mode == ParticleSystemRenderMode.Stretch ? 0.1f : 0f;
            renderer.lengthScale = mode == ParticleSystemRenderMode.Stretch ? 3f : 1f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        void Update()
        {
            remaining -= Time.deltaTime;
            if (remaining > 0f) return;
            gameObject.SetActive(false);
            pool.Push(this);
        }
    }
}
