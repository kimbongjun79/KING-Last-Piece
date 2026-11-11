using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 폭풍의 왕관's tornado: left by the finisher cyclone, it drifts over the board for 3 s (seeking the nearest pieces,
    /// turning off the board's edges) and hurts what it touches (Derived damage, no pull). Every 10% of attack range
    /// adds 8% to its size and life (from 100%); at most <see cref="MaxAlive"/> at once (a new one blows the oldest away).
    /// Drawn as two twisting funnels of wind with dust and board chips swirling up inside, rippling the squares under it.
    /// </summary>
    public class TempestTornado : MonoBehaviour
    {
        public const int MaxAlive = 2;
        public const float BaseLife = 3f, BaseRadius = 1.6f, TickEvery = 0.3f, TickDamage = 10f, Speed = 2.6f, Height = 3.4f;
        const float FadeIn = 0.25f, FadeOut = 0.45f;

        static readonly List<TempestTornado> live = new List<TempestTornado>();
        /// <summary>Tornados on the board now.</summary>
        public static int Alive => live.Count;
        static Mesh funnel;

        PlayerController owner;
        float life, radius, age, tick, rippleTimer, dustTimer, soundTimer;
        bool dying;
        Vector3 velocity;
        Transform funnelA, funnelB;
        Material matA, matB;
        readonly List<Transform> chips = new List<Transform>();
        readonly List<Vector3> chipState = new List<Vector3>();   // x: angle, y: height, z: speed

        public static void Spawn(PlayerController owner, Vector3 at, Vector3 dir)
        {
            float range = Mathf.Max(0.5f, owner.EffectiveStats.attackRange);
            float k = Mathf.Max(0.5f, 1f + 0.8f * (range - 1f));   // +8% per 10% of range
            while (live.Count >= MaxAlive) live[0].BlowAway();
            var go = new GameObject("Tempest Tornado");
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var t = go.AddComponent<TempestTornado>();
            t.owner = owner;
            t.radius = BaseRadius * k;
            t.life = BaseLife * k;
            dir.y = 0f;
            t.velocity = (dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward) * Speed * Mathf.Sqrt(k);
            t.Build();
            live.Add(t);
            Sfx.Play("ATK_Cyclone", at);
            Vfx.Dust(at, t.radius, RangeFx.Intensity);
            BoardFx.Ripple(at, t.radius * 2f, 0.4f * RangeFx.Intensity);
        }

        void Build()
        {
            funnel ??= BuildFunnel(28, 10);
            matA = new Material(RangedFx.Streak);
            matB = new Material(RangedFx.Streak);
            funnelA = Layer("Wind A", matA);
            funnelB = Layer("Wind B", matB);
            var stone = MaterialLib.Get(new Color(0.32f, 0.3f, 0.28f), 0.2f);
            for (int i = 0; i < RangeFx.Count(6); i++)
            {
                var c = PieceFactory.Part(PrimitiveType.Cube, transform, Vector3.zero, Vector3.one * Random.Range(0.08f, 0.18f), stone,
                    new Vector3(Random.value * 360f, Random.value * 360f, 0f));
                chips.Add(c);
                chipState.Add(new Vector3(Random.value * 360f, Random.value * Height, Random.Range(0.8f, 1.4f)));
            }
            UpdateLook(0f);
        }

        Transform Layer(string name, Material m)
        {
            var t = new GameObject(name).transform;
            t.SetParent(transform, false);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = funnel;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return t;
        }

        /// <summary>A unit funnel (radius 0.3 at the bottom → 1 at the top, height 1), open, its streak texture spiralling up.</summary>
        static Mesh BuildFunnel(int segments, int rings)
        {
            var verts = new List<Vector3>();
            var uv = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float h = r / (float)rings;
                float rad = Mathf.Lerp(0.3f, 1f, h * h * 0.6f + h * 0.4f);
                // Faint at the bottom and the very top so it melts into the board and the air.
                float a = Mathf.Clamp01(h * 4f) * Mathf.Clamp01((1f - h) * 3f);
                for (int s = 0; s <= segments; s++)
                {
                    float ang = s / (float)segments * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Sin(ang) * rad, h, Mathf.Cos(ang) * rad));
                    uv.Add(new Vector2(s / (float)segments * 2f + h * 0.8f, h));
                    colors.Add(new Color(1f, 1f, 1f, a));
                }
            }
            int row = segments + 1;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    int o = r * row + s;
                    // Both faces: the wind wraps all the way round, seen from outside and through it.
                    tris.Add(o); tris.Add(o + row); tris.Add(o + 1);
                    tris.Add(o + 1); tris.Add(o + row); tris.Add(o + row + 1);
                    tris.Add(o); tris.Add(o + 1); tris.Add(o + row);
                    tris.Add(o + 1); tris.Add(o + row + 1); tris.Add(o + row);
                }
            var m = new Mesh { name = "Tornado Funnel" };
            m.SetVertices(verts);
            m.SetUVs(0, uv);
            m.SetColors(colors);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Fade 0–1: grows in, holds, shrinks away.</summary>
        float Presence => Mathf.Clamp01(age / FadeIn) * Mathf.Clamp01((life - age) / FadeOut);

        void UpdateLook(float dt)
        {
            float p = Presence;
            float w = radius * Mathf.Lerp(0.4f, 1f, p);
            funnelA.localScale = new Vector3(w, Height * Mathf.Lerp(0.5f, 1f, p), w);
            funnelB.localScale = new Vector3(w * 0.72f, Height * 0.92f * Mathf.Lerp(0.5f, 1f, p), w * 0.72f);
            funnelA.Rotate(0f, 620f * dt, 0f, Space.Self);
            funnelB.Rotate(0f, 410f * dt, 0f, Space.Self);
            matA.SetColor("_BaseColor", new Color(0.85f, 0.88f, 0.92f, 0.55f * p * RangeFx.Intensity));
            matB.SetColor("_BaseColor", new Color(1f, 0.95f, 0.85f, 0.4f * p * RangeFx.Intensity));
            // Dust and chips pulled in at the foot, swirling up and thrown out at the top.
            for (int i = 0; i < chips.Count; i++)
            {
                var s = chipState[i];
                s.x += (500f / Mathf.Max(0.3f, s.y * 0.4f + 0.6f)) * s.z * dt;
                s.y += 1.6f * s.z * dt;
                if (s.y > Height) s.y = 0f;
                chipState[i] = s;
                float h = s.y / Height;
                float rad = w * Mathf.Lerp(0.95f, 0.45f + h * 0.6f, Mathf.Clamp01(h * 3f));
                float a = s.x * Mathf.Deg2Rad;
                chips[i].localPosition = new Vector3(Mathf.Sin(a) * rad, s.y * Mathf.Lerp(0.5f, 1f, p), Mathf.Cos(a) * rad);
                chips[i].Rotate(370f * dt, 290f * dt, 0f, Space.Self);
                chips[i].gameObject.SetActive(p > 0.1f);
            }
        }

        void Update()
        {
            var game = GameManager.Instance;
            if (owner == null || game == null) { Destroy(gameObject); return; }
            if (game.Paused || game.State == GameManager.GameState.Upgrade) return;
            float dt = Time.deltaTime;
            age += dt;
            if (age >= life) { Destroy(gameObject); return; }
            Drift(game, dt);
            UpdateLook(dt);

            dustTimer -= dt;
            if (dustTimer <= 0f)
            {
                dustTimer = 0.2f;
                Vector3 around = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * (radius * Random.Range(0.8f, 1.3f));
                Effects.Sparks(transform.position + around + Vector3.up * 0.15f, RangeFx.Tint(new Color(0.55f, 0.5f, 0.45f)), RangeFx.Count(2), 2.5f);
            }
            rippleTimer -= dt;
            if (rippleTimer <= 0f)
            {
                rippleTimer = RangeFx.Softened ? 0.9f : 0.5f;
                BoardFx.Ripple(transform.position, radius * 1.6f, 0.22f * Presence * RangeFx.Intensity);
            }
            soundTimer -= dt;
            if (soundTimer <= 0f)
            {
                soundTimer = 1.2f;
                Sfx.Play("ATK_Cyclone", transform.position);
            }

            if (dying || game.State != GameManager.GameState.Playing) return;
            tick -= dt;
            if (tick > 0f) return;
            tick = TickEvery;
            Vector3 c = new Vector3(transform.position.x, 0f, transform.position.z);
            foreach (var e in game.Enemies.ToArray())
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                Vector3 to = e.FlatPos - c;
                if (to.magnitude > radius + e.Radius) continue;
                Vector3 dir = Vector3.Cross(Vector3.up, to).normalized;   // blown round the funnel
                if (owner.DealDamage(e, TickDamage, DamageKind.Derived, "ks_tempest", dir.sqrMagnitude > 0.01f ? dir : Vector3.forward,
                        stagger: 4f, quiet: true) > 0f)
                    Effects.Sparks(e.Visual.position + Vector3.up, RangeFx.Tint(RangeFx.Storm), 1, 5f);
            }
        }

        /// <summary>Wanders toward the nearest pieces (gently), turning back off the board's edges.</summary>
        void Drift(GameManager game, float dt)
        {
            Vector3 pos = new Vector3(transform.position.x, 0f, transform.position.z);
            EnemyBase best = null;
            float bestD = 7f;
            foreach (var e in game.Enemies)
            {
                if (e == null || e.IsDead || !e.Targetable) continue;
                float d = (e.FlatPos - pos).magnitude;
                if (d < bestD) { bestD = d; best = e; }
            }
            float speed = velocity.magnitude;
            Vector3 heading = speed > 0.01f ? velocity / speed : Vector3.forward;
            Vector3 want = best != null && bestD > radius * 0.5f ? (best.FlatPos - pos).normalized : heading;
            // Lazy wandering on top of the seeking.
            want = Quaternion.Euler(0f, Mathf.Sin(age * 2.3f + GetInstanceID()) * 35f, 0f) * want;
            heading = Vector3.RotateTowards(heading, want, 100f * Mathf.Deg2Rad * dt, 0f);
            float h = GameManager.PlayableHalf - radius * 0.5f;
            if ((pos.x > h && heading.x > 0f) || (pos.x < -h && heading.x < 0f)) heading.x = -heading.x;
            if ((pos.z > h && heading.z > 0f) || (pos.z < -h && heading.z < 0f)) heading.z = -heading.z;
            velocity = heading.normalized * speed;
            pos += velocity * dt;
            pos.x = Mathf.Clamp(pos.x, -h - 0.5f, h + 0.5f);
            pos.z = Mathf.Clamp(pos.z, -h - 0.5f, h + 0.5f);
            transform.position = pos;
        }

        /// <summary>Makes room for a new one: fades out quickly, no more damage.</summary>
        void BlowAway()
        {
            live.Remove(this);
            age = Mathf.Max(age, FadeIn);
            life = Mathf.Min(life, age + FadeOut);
            dying = true;
        }

        void OnDestroy()
        {
            live.Remove(this);
            if (matA != null) Destroy(matA);
            if (matB != null) Destroy(matB);
        }
    }
}
