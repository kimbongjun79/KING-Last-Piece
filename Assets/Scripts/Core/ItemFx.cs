using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KingLastPiece
{
    /// <summary>
    /// 무쌍 item effects played from authored VFX prefabs (copies of the Hovl Studio / Gabriel Aguiar packs'
    /// prefabs in Resources/ItemFx/Prefabs, addressed by file name). Pooled per prefab and capped, recoloured
    /// to the item's tree colour, never played outside the 무쌍 mode.
    /// </summary>
    public sealed class ItemFx : MonoBehaviour
    {
        const string Folder = "ItemFx/Prefabs/";
        const int MaxActive = 40, MaxPerPrefab = 6;
        /// <summary>Default seconds between two plays of the same prefab, so fast procs read as single bursts instead of a wash.</summary>
        public const float MinGap = 0.15f;
        const float MaxOneShot = 2.5f, LoopLife = 1f, Fade = 0.5f;

        sealed class Entry
        {
            public string name;
            public GameObject go;
            public Transform tr, follow;
            public ParticleSystem[] systems;
            public ParticleSystem.MinMaxGradient[] colors;
            public bool[] subEmitter;   // driven by a parent system (e.g. a meteor's impact): never played on its own
            public Vector3 baseScale, offset;
            public Quaternion baseRotation;   // the prefab root's authored rotation (some stand on a rotated root)
            public float oneShotLife, stopAt, endAt;
            public bool loops, stopped, following;
        }

        static ItemFx runner;
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Stack<Entry>> pool = new Dictionary<string, Stack<Entry>>();
        static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        static readonly Dictionary<string, int> activeCount = new Dictionary<string, int>();
        readonly List<Entry> active = new List<Entry>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            runner = null;
            prefabs.Clear();
            ForgetInstances();
        }

        static void ForgetInstances()
        {
            pool.Clear();
            lastPlayed.Clear();
            activeCount.Clear();
        }

        /// <summary>
        /// One burst of <paramref name="prefab"/> at <paramref name="at"/>.
        /// </summary>
        /// <param name="tint">Recolours every particle to this hue (its own brightness and alpha kept); null keeps the authored colours.</param>
        /// <param name="life">Seconds before it stops emitting; 0 = the prefab's own length (1 s for looping prefabs).</param>
        /// <param name="follow">Moves with this transform (offset = <paramref name="at"/> minus its position at the start).</param>
        /// <param name="gap">Seconds since the same prefab last played before it may play again (chained bursts pass a short one).</param>
        /// <param name="cap">Most copies of this prefab alive at once (a release striking many pieces at once passes a higher one).</param>
        /// <param name="alpha">Multiplies every particle's authored alpha (1 = as authored).</param>
        public static void Play(string prefab, Vector3 at, Color? tint = null, float scale = 1f,
            Quaternion? rotation = null, float life = 0f, Transform follow = null, float gap = MinGap, int cap = MaxPerPrefab,
            float alpha = 1f)
        {
            if (lastPlayed.TryGetValue(prefab, out float last) && Time.time - last < gap) return;
            var e = Begin(prefab, at, rotation ?? Quaternion.identity, tint, scale, follow, cap, alpha);
            if (e == null) return;
            lastPlayed[prefab] = Time.time;
            float length = life > 0f ? life : e.loops ? LoopLife : e.oneShotLife;
            // A prefab without loops simply runs out; a looping one is told to stop and then fades.
            e.stopAt = e.loops || life > 0f ? Time.time + length : float.MaxValue;
            e.endAt = e.loops || life > 0f ? float.MaxValue : Time.time + length;
        }

        static Entry Begin(string prefab, Vector3 at, Quaternion rotation, Color? tint, float scale, Transform follow, int cap, float alpha)
        {
            if (!ItemVfx.Enabled) return null;
            if (runner == null) runner = new GameObject("Item Fx").AddComponent<ItemFx>();
            if (runner.active.Count >= MaxActive) return null;
            activeCount.TryGetValue(prefab, out int count);
            if (count >= cap) return null;

            Entry e = null;
            if (pool.TryGetValue(prefab, out var stack) && stack.Count > 0) e = stack.Pop();
            else e = Create(prefab);
            if (e == null) return null;

            e.follow = follow;
            e.following = follow != null;
            e.offset = follow != null ? at - follow.position : Vector3.zero;
            e.stopped = false;
            e.tr.SetPositionAndRotation(at, rotation * e.baseRotation);
            e.tr.localScale = e.baseScale * scale;
            Color t = tint ?? Color.white;
            float over = Mathf.Max(1f, t.maxColorComponent);
            t = new Color(t.r / over, t.g / over, t.b / over, 1f);
            for (int i = 0; i < e.systems.Length; i++)
            {
                var main = e.systems[i].main;
                main.startColor = tint.HasValue || alpha < 1f ? Tinted(e.colors[i], tint.HasValue ? t : (Color?)null, alpha) : e.colors[i];
            }
            e.go.SetActive(true);
            for (int i = 0; i < e.systems.Length; i++)
            {
                e.systems[i].Clear(false);
                if (!e.subEmitter[i]) e.systems[i].Play(false);
            }
            activeCount[prefab] = count + 1;
            runner.active.Add(e);
            return e;
        }

        static Entry Create(string prefab)
        {
            if (!prefabs.TryGetValue(prefab, out var source))
            {
                source = Resources.Load<GameObject>(Folder + prefab);
                prefabs[prefab] = source;
                if (source == null) Debug.LogError($"ItemFx: prefab '{prefab}' is missing from Resources/{Folder}");
            }
            if (source == null) return null;

            var go = Instantiate(source, runner.transform);
            go.name = prefab;
            var e = new Entry
            {
                name = prefab, go = go, tr = go.transform,
                baseScale = go.transform.localScale, baseRotation = source.transform.localRotation,
            };
            e.systems = go.GetComponentsInChildren<ParticleSystem>(true);
            e.colors = new ParticleSystem.MinMaxGradient[e.systems.Length];
            float length = 0.3f;
            for (int i = 0; i < e.systems.Length; i++)
            {
                var main = e.systems[i].main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.stopAction = ParticleSystemStopAction.None; // pooled: the packs' prefabs destroy themselves otherwise
                main.playOnAwake = false;
                e.colors[i] = main.startColor;
                if (main.loop) e.loops = true;
                else length = Mathf.Max(length, main.startDelay.constantMax + main.duration + main.startLifetime.constantMax);
                var renderer = e.systems[i].GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }
            e.subEmitter = new bool[e.systems.Length];
            foreach (var ps in e.systems)
            {
                var subs = ps.subEmitters;
                if (!subs.enabled) continue;
                for (int s = 0; s < subs.subEmittersCount; s++)
                {
                    int at = System.Array.IndexOf(e.systems, subs.GetSubEmitterSystem(s));
                    if (at >= 0) e.subEmitter[at] = true;
                }
            }
            e.oneShotLife = Mathf.Min(length, MaxOneShot);
            foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            return e;
        }

        /// <summary>The source colours in <paramref name="tint"/>'s hue (null: their own) with their alpha × <paramref name="alpha"/>.</summary>
        static ParticleSystem.MinMaxGradient Tinted(ParticleSystem.MinMaxGradient source, Color? tint, float alpha = 1f)
        {
            switch (source.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(Recolor(source.color, tint, alpha));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(Recolor(source.colorMin, tint, alpha), Recolor(source.colorMax, tint, alpha));
                case ParticleSystemGradientMode.Gradient:
                case ParticleSystemGradientMode.RandomColor:
                    var result = new ParticleSystem.MinMaxGradient(Recolor(source.gradient, tint, alpha));
                    result.mode = source.mode;
                    return result;
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(Recolor(source.gradientMin, tint, alpha), Recolor(source.gradientMax, tint, alpha));
                default:
                    return source;
            }
        }

        /// <summary>The tint's hue at the source colour's brightness (or the source colour itself), alpha × <paramref name="alpha"/>.</summary>
        static Color Recolor(Color c, Color? tint, float alpha)
        {
            if (!tint.HasValue) return new Color(c.r, c.g, c.b, c.a * alpha);
            float v = c.maxColorComponent;
            var t = tint.Value;
            return new Color(t.r * v, t.g * v, t.b * v, c.a * alpha);
        }

        static Gradient Recolor(Gradient source, Color? tint, float alpha)
        {
            if (source == null) return null;
            var keys = source.colorKeys;
            for (int i = 0; i < keys.Length; i++) keys[i].color = Recolor(keys[i].color, tint, 1f);
            var alphas = source.alphaKeys;
            for (int i = 0; i < alphas.Length; i++) alphas[i].alpha *= alpha;
            var g = new Gradient { mode = source.mode };
            g.SetKeys(keys, alphas);
            return g;
        }

        /// <summary>
        /// A looping prefab kept by its owner (not pooled or capped): it rides on the transform it was attached to
        /// and its colour, size and pace can change every frame.
        /// </summary>
        public sealed class Held
        {
            readonly GameObject go;
            readonly ParticleSystem[] systems;
            readonly ParticleSystem.MinMaxGradient[] colors;
            readonly Vector3 baseScale;
            Color tint = Color.clear;
            float scale = -1f, speed = -1f, fade = 1f;

            internal Held(GameObject go, ParticleSystem[] systems, ParticleSystem.MinMaxGradient[] colors, Vector3 baseScale)
            {
                this.go = go; this.systems = systems; this.colors = colors; this.baseScale = baseScale;
            }

            /// <summary>Shown or not (hidden it stops at once; shown again it restarts).</summary>
            public bool Visible
            {
                get => go != null && go.activeSelf;
                set
                {
                    if (go == null || go.activeSelf == value) return;
                    go.SetActive(value);
                    if (value) foreach (var s in systems) { s.Clear(false); s.Play(false); }
                }
            }

            /// <summary>Recolours new particles to <paramref name="hue"/> (brightness kept, alpha × <paramref name="alpha"/>),
            /// sizes it and sets its playback pace (1 = as authored). Only what changed is touched.</summary>
            public void Set(Color hue, float size, float pace, float alpha = 1f)
            {
                if (go == null) return;
                if (!Mathf.Approximately(size, scale)) { scale = size; go.transform.localScale = baseScale * size; }
                bool recolour = (hue - tint).maxColorComponent > 0.02f || (tint - hue).maxColorComponent > 0.02f ||
                                Mathf.Abs(alpha - fade) > 0.02f;
                bool repace = Mathf.Abs(pace - speed) > 0.02f;
                if (!recolour && !repace) return;
                if (recolour)
                {
                    tint = hue;
                    fade = alpha;
                    float over = Mathf.Max(1f, hue.maxColorComponent);
                    hue = new Color(hue.r / over, hue.g / over, hue.b / over, 1f);
                }
                if (repace) speed = pace;
                for (int i = 0; i < systems.Length; i++)
                {
                    var main = systems[i].main;
                    if (recolour) main.startColor = Tinted(colors[i], hue, alpha);
                    if (repace) main.simulationSpeed = pace;
                }
            }

            /// <summary>Drops the particles alive now and starts again (so a new colour shows at once).</summary>
            public void Restart()
            {
                if (go == null || !go.activeSelf) return;
                foreach (var s in systems) { s.Clear(false); s.Play(false); }
            }

            public void Release()
            {
                if (go != null) Object.Destroy(go);
            }
        }

        /// <summary>A looping <paramref name="prefab"/> attached to <paramref name="follow"/> at <paramref name="offset"/>,
        /// kept until <see cref="Held.Release"/>; null outside the 무쌍 rules or when the prefab is missing.</summary>
        public static Held Hold(string prefab, Transform follow, Vector3 offset)
        {
            if (!ItemVfx.Enabled || follow == null) return null;
            if (runner == null) runner = new GameObject("Item Fx").AddComponent<ItemFx>();
            var e = Create(prefab);
            if (e == null) return null;
            e.tr.SetParent(follow, false);
            e.tr.localPosition = offset;
            e.tr.localRotation = e.baseRotation;
            e.go.SetActive(true);
            foreach (var s in e.systems) { s.Clear(false); s.Play(false); }
            return new Held(e.go, e.systems, e.colors, e.baseScale);
        }

        void LateUpdate()
        {
            float now = Time.time;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var e = active[i];
                if (e.following)
                {
                    if (e.follow == null) { e.stopAt = Mathf.Min(e.stopAt, now); e.following = false; }
                    else e.tr.position = e.follow.position + e.offset;
                }
                if (!e.stopped && now >= e.stopAt)
                {
                    e.stopped = true;
                    e.endAt = now + Fade;
                    for (int s = 0; s < e.systems.Length; s++) e.systems[s].Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
                if (now < e.endAt) continue;
                e.go.SetActive(false);
                active.RemoveAt(i);
                activeCount[e.name] = Mathf.Max(0, activeCount[e.name] - 1);
                if (!pool.TryGetValue(e.name, out var stack)) pool[e.name] = stack = new Stack<Entry>();
                stack.Push(e);
            }
        }

        void OnDestroy()
        {
            if (runner != this) return;
            runner = null;
            ForgetInstances();
        }
    }
}
