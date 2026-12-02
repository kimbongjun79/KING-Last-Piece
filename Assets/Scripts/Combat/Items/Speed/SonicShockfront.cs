using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// Cosmetic sound-barrier break around the King: swept air streaks blown back past him. The boom itself is the camera
    /// (<see cref="SpeedFx"/>'s pulse); this only rate-limits it and adds the streaks. No sphere, no cone.
    /// </summary>
    public sealed class SonicShockfront : MonoBehaviour
    {
        const float Cooldown = 0.55f;
        static SonicShockfront instance;
        static Material streakMaterial;
        ParticleSystem air;
        float nextBurst;

        void Awake() => instance = this;

        /// <summary>Returns true only for an accepted Endless pulse, so camera and sound share its limiter.</summary>
        public static bool Burst(Vector3 center, float radius)
        {
            var g = GameManager.Instance;
            if (instance == null || g == null || !g.MusouItems || g.State != GameManager.GameState.Playing ||
                g.Player == null || g.Player.IsDead || g.PlayerDeltaTime <= 0f || Time.unscaledTime < instance.nextBurst)
                return false;
            instance.nextBurst = Time.unscaledTime + Cooldown;
            instance.EnsureLook();
            float size = Mathf.Clamp(radius * 0.48f, 0.8f, 1.65f);
            instance.BlowAir(center + Vector3.up * 1.05f, Quaternion.LookRotation(g.Player.transform.forward, Vector3.up), size);
            return true;
        }

        void EnsureLook()
        {
            if (air != null) return;
            if (streakMaterial == null)
            {
                var moteShader = Resources.Load<Shader>("Shaders/DustMote");
                if (moteShader == null) return;
                streakMaterial = new Material(moteShader) { name = "Sonic swept air", hideFlags = HideFlags.HideAndDontSave };
                streakMaterial.SetColor("_Color", Color.white);
            }
            var go = new GameObject("Sonic swept air streaks");
            go.transform.SetParent(transform, false);
            air = go.AddComponent<ParticleSystem>();
            air.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = air.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startSpeed = 0f;
            main.startLifetime = 0.26f;
            main.startSize = 0.045f;
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            var emission = air.emission;
            emission.enabled = false;
            var shape = air.shape;
            shape.enabled = false;
            var fading = air.colorOverLifetime;
            fading.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.65f, 0.25f), new GradientAlphaKey(0f, 1f) });
            fading.color = fade;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = streakMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.08f;
            renderer.lengthScale = 4f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            air.Play();
        }

        void BlowAir(Vector3 center, Quaternion heading, float size)
        {
            if (air == null) return;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < 28; i++)
            {
                float a = i * (Mathf.PI * 2f / 28f);
                Vector3 radial = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                p.position = center + heading * (radial * size * 0.65f - Vector3.forward * 0.25f);
                p.velocity = heading * (radial * 3f - Vector3.forward * 13f);
                p.startColor = new Color(0.85f, 0.96f, 1f, 0.6f);
                p.startSize = i % 3 == 0 ? 0.065f : 0.035f;
                p.startLifetime = 0.2f + (i % 3) * 0.04f;
                air.Emit(p, 1);
            }
        }

        void Update()
        {
            var g = GameManager.Instance;
            if (air != null && air.particleCount > 0 &&
                (g == null || !g.MusouItems || g.State != GameManager.GameState.Playing || g.Player == null || g.Player.IsDead))
                air.Clear();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            // The immutable material is shared across successive scene instances.
        }
    }
}
