using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>Megatron: the 체스메가트론 boss (built of pawns; its model type is the pawn).</summary>
    public enum PieceType { Pawn, Knight, Bishop, Rook, Queen, King, Megatron }

    /// <summary>Builds chess piece models out of primitives. Model origin is at the base of the piece.</summary>
    public static class PieceFactory
    {
        public static readonly Color BlackPiece = new Color(0.07f, 0.07f, 0.085f);
        public static readonly Color WhitePiece = new Color(0.93f, 0.9f, 0.82f);
        public static readonly Color EyeGlow = new Color(1f, 0.15f, 0.05f);

        public static Transform Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(euler);
            t.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return t;
        }

        /// <summary>
        /// A small visual-effect primitive (sparks, rings, slash strips, flashes, cracks): a <see cref="Part"/> that casts no
        /// shadow — its shadow is a few pixels at most, while every caster adds to the shadow pass.
        /// </summary>
        public static Transform FxPart(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            var t = Part(type, parent, pos, scale, mat, euler);
            t.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        public static Transform Build(PieceType type, Transform parent, bool white)
        {
            var root = new GameObject(type + "_Model").transform;
            root.SetParent(parent, false);
            var mat = white ? MaterialLib.Get(WhitePiece, 0.55f) : MaterialLib.Get(BlackPiece, 0.85f, 0.15f);
            var eye = MaterialLib.Emissive(EyeGlow, 3f);

            Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.08f, 0), new Vector3(0.95f, 0.08f, 0.95f), mat);
            Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.2f, 0), new Vector3(0.78f, 0.05f, 0.78f), mat);

            switch (type)
            {
                case PieceType.Pawn:
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.5f, 0), new Vector3(0.42f, 0.26f, 0.42f), mat);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.8f, 0), new Vector3(0.62f, 0.04f, 0.62f), mat);
                    Part(PrimitiveType.Sphere, root, new Vector3(0, 1.08f, 0), Vector3.one * 0.52f, mat);
                    if (!white) Part(PrimitiveType.Cube, root, new Vector3(0, 1.1f, 0.24f), new Vector3(0.22f, 0.04f, 0.06f), eye);
                    break;

                case PieceType.Rook:
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.75f, 0), new Vector3(0.62f, 0.52f, 0.62f), mat);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 1.36f, 0), new Vector3(0.82f, 0.1f, 0.82f), mat);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = (i * 90f + 45f) * Mathf.Deg2Rad;
                        Part(PrimitiveType.Cube, root, new Vector3(Mathf.Cos(a) * 0.3f, 1.58f, Mathf.Sin(a) * 0.3f),
                            new Vector3(0.24f, 0.26f, 0.24f), mat, new Vector3(0, i * 90f + 45f, 0));
                    }
                    break;

                case PieceType.Bishop:
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.65f, 0), new Vector3(0.44f, 0.42f, 0.44f), mat);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 1.1f, 0), new Vector3(0.62f, 0.04f, 0.62f), mat);
                    Part(PrimitiveType.Sphere, root, new Vector3(0, 1.45f, 0), new Vector3(0.5f, 0.68f, 0.5f), mat);
                    Part(PrimitiveType.Sphere, root, new Vector3(0, 1.86f, 0), Vector3.one * 0.16f, mat);
                    Part(PrimitiveType.Cube, root, new Vector3(0, 1.55f, 0.2f), new Vector3(0.05f, 0.3f, 0.14f),
                        white ? mat : eye, new Vector3(0, 0, 35f));
                    break;

                case PieceType.Knight:
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.45f, 0), new Vector3(0.55f, 0.22f, 0.55f), mat);
                    Part(PrimitiveType.Cube, root, new Vector3(0, 0.95f, -0.05f), new Vector3(0.42f, 0.7f, 0.5f), mat, new Vector3(-12f, 0, 0));
                    Part(PrimitiveType.Cube, root, new Vector3(0, 1.32f, 0.22f), new Vector3(0.36f, 0.32f, 0.75f), mat, new Vector3(18f, 0, 0));
                    Part(PrimitiveType.Cube, root, new Vector3(0, 1.05f, -0.32f), new Vector3(0.12f, 0.75f, 0.12f), mat, new Vector3(-15f, 0, 0));
                    Part(PrimitiveType.Cube, root, new Vector3(0.1f, 1.55f, -0.02f), new Vector3(0.08f, 0.2f, 0.08f), mat);
                    Part(PrimitiveType.Cube, root, new Vector3(-0.1f, 1.55f, -0.02f), new Vector3(0.08f, 0.2f, 0.08f), mat);
                    if (!white)
                    {
                        Part(PrimitiveType.Cube, root, new Vector3(0.185f, 1.4f, 0.24f), new Vector3(0.02f, 0.06f, 0.08f), eye, new Vector3(18f, 0, 0));
                        Part(PrimitiveType.Cube, root, new Vector3(-0.185f, 1.4f, 0.24f), new Vector3(0.02f, 0.06f, 0.08f), eye, new Vector3(18f, 0, 0));
                    }
                    break;

                case PieceType.Queen:
                case PieceType.King:
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.8f, 0), new Vector3(0.6f, 0.56f, 0.6f), mat);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 1.4f, 0), new Vector3(0.74f, 0.05f, 0.74f), mat);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 1.7f, 0), new Vector3(0.42f, 0.28f, 0.42f), mat);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 2.02f, 0), new Vector3(0.72f, 0.06f, 0.72f), mat);
                    if (type == PieceType.Queen)
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            float a = i * 45f * Mathf.Deg2Rad;
                            Part(PrimitiveType.Sphere, root, new Vector3(Mathf.Cos(a) * 0.33f, 2.16f, Mathf.Sin(a) * 0.33f), Vector3.one * 0.15f, white ? mat : eye);
                        }
                        Part(PrimitiveType.Sphere, root, new Vector3(0, 2.2f, 0), new Vector3(0.4f, 0.3f, 0.4f), mat);
                        Part(PrimitiveType.Sphere, root, new Vector3(0, 2.42f, 0), Vector3.one * 0.18f, mat);
                        if (!white) Part(PrimitiveType.Cube, root, new Vector3(0, 1.75f, 0.21f), new Vector3(0.3f, 0.05f, 0.04f), eye);
                    }
                    else
                    {
                        Part(PrimitiveType.Sphere, root, new Vector3(0, 2.18f, 0), new Vector3(0.45f, 0.25f, 0.45f), mat);
                        Part(PrimitiveType.Cube, root, new Vector3(0, 2.48f, 0), new Vector3(0.09f, 0.4f, 0.09f), mat);
                        Part(PrimitiveType.Cube, root, new Vector3(0, 2.55f, 0), new Vector3(0.3f, 0.09f, 0.09f), mat);
                    }
                    break;
            }
            return root;
        }

        // ---------------------------------------------------------------- designed models (FBX in Resources/Models)

        /// <summary>The White King's height on the board (the pieces' sizes are set against it).</summary>
        public const float KingHeight = 2.1f;

        /// <summary>Designed model per piece type, its height on the board and a yaw fix so it faces +Z.</summary>
        static readonly Dictionary<PieceType, (string path, float height, float yaw)> Designed =
            new Dictionary<PieceType, (string, float, float)>
            {
                { PieceType.Pawn, ("Models/Black_Chess_Pawn_v03", 1.35f, 0f) },
                { PieceType.Knight, ("Models/Black_Chess_Knight_v03", 1.75f, 0f) },
                { PieceType.Bishop, ("Models/Black_Chess_Bishop_v03", 1.95f, 0f) },
                { PieceType.Rook, ("Models/Black_Chess_Rook_v03", 1.75f, 0f) },
                { PieceType.Queen, ("Models/Black_Chess_Queen_v03", 2.5f, 0f) },
                { PieceType.King, ("Models/White_Chess_King_v02", KingHeight, 0f) },
            };

        /// <summary>Black piece: the designed FBX when there is one, otherwise primitives.</summary>
        public static Transform BuildEnemy(PieceType type, Transform parent)
        {
            if (Designed.TryGetValue(type, out var d))
            {
                var model = LoadDesigned(d.path, parent, d.height, d.yaw);
                if (model != null) return model;
            }
            return Build(type, parent, false);
        }

        /// <summary>Loads the White King FBX and normalizes it to the given height.</summary>
        public static Transform BuildPlayerKing(Transform parent, float height)
        {
            var d = Designed[PieceType.King];
            return LoadDesigned(d.path, parent, height, d.yaw) ?? Build(PieceType.King, parent, true);
        }

        /// <summary>
        /// Instantiates a model from Resources, keeps its own textures (converted onto emissive-capable
        /// materials so hit flashes/glows work), stands it up, scales it to <paramref name="height"/> and puts
        /// its base center at the container origin. Returns null if the model is missing.
        /// </summary>
        static Transform LoadDesigned(string path, Transform parent, float height, float yaw) => LoadModel(path, parent, height, yaw);

        /// <summary>Any model in Resources (pieces, classroom furniture): stood up, scaled to <paramref name="height"/>, base-centred.</summary>
        public static Transform LoadModel(string path, Transform parent, float height, float yaw = 0f, bool standUp = true)
        {
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null) return null;

            var inst = Object.Instantiate(prefab);
            inst.name = prefab.name;
            // Keep the FBX root rotation (Blender exports carry a -90° X axis conversion).
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation);
            foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            var renderers = inst.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Object.DestroyImmediate(inst);
                return null;
            }

            foreach (var r in renderers)
            {
                var src = r.sharedMaterials;
                var mats = new Material[src.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = MaterialLib.FromImported(src[i]);
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            Bounds b = WorldBounds(renderers);
            // If the model was exported lying down, stand it up (pieces only: furniture is wider than tall).
            if (standUp && b.size.y < Mathf.Max(b.size.x, b.size.z) * 0.8f)
            {
                inst.transform.rotation = Quaternion.Euler(b.size.z > b.size.x ? -90f : 0f, 0f, b.size.x >= b.size.z ? 90f : 0f)
                                          * inst.transform.rotation;
                b = WorldBounds(renderers);
            }

            float s = height / Mathf.Max(0.001f, b.size.y);
            inst.transform.localScale *= s;
            b = WorldBounds(renderers);
            inst.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);

            var container = new GameObject(prefab.name + "_Model").transform;
            container.SetParent(parent, false);
            inst.transform.SetParent(container, false);
            return container;
        }

        static Bounds WorldBounds(Renderer[] renderers)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }

    /// <summary>
    /// 무쌍 mode: the common pieces' models (the hierarchy under an enemy's root) are reused instead of being destroyed
    /// and built again, so a horde no longer instantiates a model per piece. Only the model is kept: the enemy component
    /// and everything it adds are made afresh for every piece. A model remembers its pristine state when it is made and
    /// gets exactly that back before reuse: its own hierarchy only (anything parented or added to it since is destroyed),
    /// active flags, layers, tags, sibling order, local transforms, renderer materials and settings with no property
    /// blocks, and meshes (a chipped piece's own copy gives way to the shared intact mesh). A released model waits
    /// <see cref="ReuseDelayFrames"/> frames, so whatever still tracks it (hit effects riding on a piece) sees it gone first.
    /// </summary>
    internal static class PieceModelPool
    {
        const int ReuseDelayFrames = 2;

        internal sealed class Entry
        {
            internal Transform model;
            internal System.Type owner;
            internal PieceType type;
            internal Node[] nodes;
            internal RendererState[] renderers;
            internal MeshFilter[] filters;
            internal Mesh[] meshes;
            internal int releasedFrame;
        }

        internal struct Node
        {
            public Transform t, parent;
            public GameObject go;
            public Transform[] children;
            public Component[] components;
            public int sibling, layer;
            public string tag;
            public bool active;
            public Vector3 position, scale;
            public Quaternion rotation;
        }

        internal struct RendererState
        {
            public Renderer r;
            public Material[] materials;
            public bool enabled, receiveShadows, allowOcclusionWhenDynamic, forceRenderingOff;
            public UnityEngine.Rendering.ShadowCastingMode shadows;
            public uint renderingLayerMask;
            public UnityEngine.Rendering.LightProbeUsage lightProbes;
            public UnityEngine.Rendering.ReflectionProbeUsage reflectionProbes;
            public MotionVectorGenerationMode motionVectors;
            public int sortingLayerID, sortingOrder, rendererPriority;
            public Transform probeAnchor;
        }

        static readonly Dictionary<System.Type, Queue<Entry>[]> queues = new Dictionary<System.Type, Queue<Entry>[]>();
        static readonly List<Transform> transformScratch = new List<Transform>();
        static readonly List<Component> componentScratch = new List<Component>();
        static readonly List<Renderer> rendererScratch = new List<Renderer>();
        static readonly List<MeshFilter> filterScratch = new List<MeshFilter>();
        static readonly List<Material> materialScratch = new List<Material>();
        static Transform root;
        static bool hadRoot;

        /// <summary>The piece kinds whose models are reused (the boss colossus and the training dummy are not).</summary>
        internal static bool Pools(System.Type owner) =>
            owner == typeof(PawnEnemy) || owner == typeof(KnightEnemy) || owner == typeof(BishopEnemy) ||
            owner == typeof(RookEnemy) || owner == typeof(QueenEnemy);

        /// <summary>The pool's (inactive) holder in the current scene; a scene change took the old one and its models.</summary>
        static bool Alive()
        {
            if (root != null) return true;
            if (hadRoot)
            {
                queues.Clear();
                hadRoot = false;
            }
            return false;
        }

        static Transform Root()
        {
            if (Alive()) return root;
            var go = new GameObject("Piece Model Pool");
            go.SetActive(false);
            root = go.transform;
            hadRoot = true;
            return root;
        }

        static Queue<Entry> QueueOf(System.Type owner, PieceType type)
        {
            if (!queues.TryGetValue(owner, out var byType))
                queues[owner] = byType = new Queue<Entry>[(int)PieceType.Megatron + 1];
            return byType[(int)type] ??= new Queue<Entry>();
        }

        /// <summary>A model just made (before the piece sets it up): remembers its pristine state for later reuse.</summary>
        internal static Entry Track(System.Type owner, PieceType type, Transform model)
        {
            model.GetComponentsInChildren(true, transformScratch);
            var nodes = new Node[transformScratch.Count];
            for (int i = 0; i < nodes.Length; i++)
            {
                var t = transformScratch[i];
                var go = t.gameObject;
                var children = new Transform[t.childCount];
                for (int c = 0; c < children.Length; c++) children[c] = t.GetChild(c);
                go.GetComponents(componentScratch);
                nodes[i] = new Node
                {
                    t = t, parent = t.parent, go = go, children = children, components = componentScratch.ToArray(),
                    sibling = t.GetSiblingIndex(), layer = go.layer, tag = go.tag, active = go.activeSelf,
                    position = t.localPosition, rotation = t.localRotation, scale = t.localScale,
                };
            }
            transformScratch.Clear();
            componentScratch.Clear();

            model.GetComponentsInChildren(true, rendererScratch);
            var renderers = new RendererState[rendererScratch.Count];
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = rendererScratch[i];
                renderers[i] = new RendererState
                {
                    r = r, materials = r.sharedMaterials, enabled = r.enabled, receiveShadows = r.receiveShadows,
                    allowOcclusionWhenDynamic = r.allowOcclusionWhenDynamic, forceRenderingOff = r.forceRenderingOff,
                    shadows = r.shadowCastingMode, renderingLayerMask = r.renderingLayerMask, lightProbes = r.lightProbeUsage,
                    reflectionProbes = r.reflectionProbeUsage, motionVectors = r.motionVectorGenerationMode,
                    sortingLayerID = r.sortingLayerID, sortingOrder = r.sortingOrder, rendererPriority = r.rendererPriority,
                    probeAnchor = r.probeAnchor,
                };
            }
            rendererScratch.Clear();

            model.GetComponentsInChildren(true, filterScratch);
            var filters = filterScratch.ToArray();
            var meshes = new Mesh[filters.Length];
            for (int i = 0; i < filters.Length; i++) meshes[i] = filters[i].sharedMesh;
            filterScratch.Clear();

            return new Entry { model = model, owner = owner, type = type, nodes = nodes, renderers = renderers, filters = filters, meshes = meshes };
        }

        /// <summary>
        /// The piece is gone (where its root used to be destroyed): what was parented or added to its model goes now, as it
        /// went with the root, and the model waits, inactive, for the next piece of its kind.
        /// </summary>
        internal static void Release(Entry e)
        {
            if (e == null || e.model == null) return;
            var holder = Root();
            if (!RemoveAdditions(e, false))
            {
                Object.Destroy(e.model.gameObject);
                return;
            }
            e.model.SetParent(holder, false);
            e.releasedFrame = Time.frameCount;
            QueueOf(e.owner, e.type).Enqueue(e);
        }

        /// <summary>A released model of this kind, back in its pristine state (still under the inactive pool), or null.</summary>
        internal static Entry Take(System.Type owner, PieceType type)
        {
            if (!Alive() || !queues.TryGetValue(owner, out var byType)) return null;
            var q = byType[(int)type];
            while (q != null && q.Count > 0)
            {
                var e = q.Peek();
                // Oldest first: if this one is too recent, so are the rest.
                if (e.model != null && Time.frameCount < e.releasedFrame + ReuseDelayFrames) return null;
                q.Dequeue();
                if (e.model == null) continue;
                if (Restore(e)) return e;
                Object.Destroy(e.model.gameObject);
            }
            return null;
        }

        /// <summary>Destroys the children and components that are not the model's own. False if a part of the model is gone.</summary>
        static bool RemoveAdditions(Entry e, bool immediate)
        {
            for (int i = 0; i < e.nodes.Length; i++)
            {
                var n = e.nodes[i];
                if (n.t == null) return false;
                for (int c = n.t.childCount - 1; c >= 0; c--)
                {
                    var child = n.t.GetChild(c);
                    if (System.Array.IndexOf(n.children, child) >= 0) continue;
                    if (immediate) Object.DestroyImmediate(child.gameObject);
                    else Object.Destroy(child.gameObject);
                }
                n.go.GetComponents(componentScratch);
                foreach (var component in componentScratch)
                {
                    if (component == null || System.Array.IndexOf(n.components, component) >= 0) continue;
                    if (immediate) Object.DestroyImmediate(component);
                    else Object.Destroy(component);
                }
                componentScratch.Clear();
            }
            return true;
        }

        static bool Restore(Entry e)
        {
            if (!RemoveAdditions(e, true)) return false;
            for (int i = 0; i < e.nodes.Length; i++)
            {
                var n = e.nodes[i];
                // The model's root moves between pieces; every part below it must still sit where it was made.
                if (i > 0)
                {
                    if (n.t.parent != n.parent) return false;
                    if (n.t.GetSiblingIndex() != n.sibling) n.t.SetSiblingIndex(n.sibling);
                }
                if (n.go.layer != n.layer) n.go.layer = n.layer;
                if (!n.go.CompareTag(n.tag)) n.go.tag = n.tag;
                if (n.go.activeSelf != n.active) n.go.SetActive(n.active);
                n.t.SetLocalPositionAndRotation(n.position, n.rotation);
                n.t.localScale = n.scale;
            }
            foreach (var s in e.renderers)
            {
                var r = s.r;
                if (r == null) return false;
                r.GetSharedMaterials(materialScratch);
                bool same = materialScratch.Count == s.materials.Length;
                for (int m = 0; same && m < s.materials.Length; m++) same = materialScratch[m] == s.materials[m];
                materialScratch.Clear();
                if (!same) r.sharedMaterials = s.materials;
                if (r.HasPropertyBlock()) r.SetPropertyBlock(null);
                r.enabled = s.enabled;
                r.receiveShadows = s.receiveShadows;
                r.allowOcclusionWhenDynamic = s.allowOcclusionWhenDynamic;
                r.forceRenderingOff = s.forceRenderingOff;
                r.shadowCastingMode = s.shadows;
                r.renderingLayerMask = s.renderingLayerMask;
                r.lightProbeUsage = s.lightProbes;
                r.reflectionProbeUsage = s.reflectionProbes;
                r.motionVectorGenerationMode = s.motionVectors;
                r.sortingLayerID = s.sortingLayerID;
                r.sortingOrder = s.sortingOrder;
                r.rendererPriority = s.rendererPriority;
                r.probeAnchor = s.probeAnchor;
            }
            for (int i = 0; i < e.filters.Length; i++)
            {
                var f = e.filters[i];
                if (f == null) return false;
                if (f.sharedMesh != e.meshes[i]) f.sharedMesh = e.meshes[i];
            }
            return true;
        }
    }
}
