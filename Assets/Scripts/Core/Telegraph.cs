using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Enemy attack warning, drawn on the chessboard itself while a piece winds up and strikes — timed on the moment the
    /// attack reaches the King (<see cref="SetTiming"/>), not on the end of the wind-up:
    /// <list type="bullet">
    /// <item>Lit squares — the attacker's own square (knights excepted) and every square the attack will reach glow
    /// red and fill as the attack comes; they are full at the moment it lands. Charges fill square by square from the
    /// attacker to the end of the charge; a knight's cross fills its centre, then the arms.</item>
    /// <item>Timing — the squares fill as the attack comes (that is the "get ready"); the outlines and the route light
    /// up solid white once, as long as the perfect dodge's window lasts but <see cref="ReactionLead"/> earlier, so that a
    /// roll pressed on seeing the white (a human's reaction time later) starts inside the window.</item>
    /// <item>Route — a dotted path that lights up in sequence: along the line for charges and thrusts, the L for a
    /// knight's leap.</item>
    /// <item>Knight leaps — the landing square (and the cross it strikes) lit, plus a translucent ghost of the knight
    /// standing where it will land.</item>
    /// </list>
    /// </summary>
    public class Telegraph : MonoBehaviour
    {
        /// <summary>A player's reaction time: the white comes this much before the perfect dodge's window.</summary>
        public const float ReactionLead = 0.2f;
        /// <summary>
        /// Seconds before the attack lands during which the warning shows white: the perfect dodge's window (a roll started
        /// 0.03–0.14 s before the blow lands), moved <see cref="ReactionLead"/> earlier.
        /// </summary>
        public static float PerfectFrom => PlayerController.IFrameStart + ReactionLead;
        public static float PerfectTo => PlayerController.JustWindow + ReactionLead;

        enum Kind { Line, Area, Leap, Strip }

        class Cell
        {
            public Vector2Int square;
            public Vector2Int grow;   // zero: fill grows from the centre; else it grows from the edge facing -grow toward grow
            public float delay, span = 1f;   // the share of the wind-up before this square starts filling, and how long it fills
            public Transform root, background, fill;
            public Transform[] edges;
        }

        /// <summary>Big square sets (the whole board) drop the outlines of their squares: one red field, safe squares outlined.</summary>
        const int OutlineLimit = 40;
        static readonly Color Safe = new Color(0.85f, 1f, 0.9f);
        static Material SafeMat => MaterialLib.Emissive(Safe, 3.2f);

        Kind kind;
        float windup, progress;
        /// <summary>Seconds until the attack lands (drives the white cues).</summary>
        float impactIn = float.PositiveInfinity;
        Vector3 start, dir, center;
        float length;
        readonly List<Cell> cells = new List<Cell>();
        readonly List<Vector2Int> squares = new List<Vector2Int>();
        readonly List<Vector2Int> scratch = new List<Vector2Int>();
        Transform cellRoot, routeRoot, ghost;
        // Pawn strip parts.
        Transform stripBase, stripFill, stripFront;
        Transform[] stripRails;
        float stripWidth;
        readonly List<Transform> dots = new List<Transform>();
        Vector3 routeStart, routeDir;
        float routeLength = -1f;
        Material baseMat, fillMat, ghostMat;
        // ---- reuse (Release / Create): a released warning keeps its parts hidden and lays them out again, exactly as a
        // new one would build them, the next time a warning of any kind is made.
        static readonly Stack<Telegraph> pool = new Stack<Telegraph>();
        bool released;
        readonly Stack<Cell> spareOutlined = new Stack<Cell>(), sparePlain = new Stack<Cell>();
        readonly Stack<Transform> spareDots = new Stack<Transform>();
        readonly List<Transform> safeRoots = new List<Transform>();
        static Material BaseTemplate => MaterialLib.Transparent(new Color(0.85f, 0.06f, 0.03f, 0.2f), new Color(0.25f, 0.02f, 0f));
        static Material FillTemplate => MaterialLib.Transparent(new Color(1f, 0.1f, 0.04f, 0.5f), new Color(0.9f, 0.08f, 0.02f));
        // Tinted outline and route-dot materials (see Tint); null: the shared red ones. Not field initializers: making a
        // material loads its template, which Unity forbids while the component is being constructed.
        Material edgeMat, dotMat;
        Material Edge => edgeMat != null ? edgeMat : EdgeMat;
        Material Dot => dotMat != null ? dotMat : DotMat;

        static float Tile => GameManager.TileSize;
        static readonly Color Red = new Color(1f, 0.12f, 0.05f);
        static Material EdgeMat => MaterialLib.Emissive(Red, 2.6f);
        static Material DotMat => MaterialLib.Emissive(new Color(1f, 0.32f, 0.08f), 3f);
        static Material FlashMat => MaterialLib.Emissive(new Color(1f, 0.97f, 0.92f), 4f);

        // ---------------------------------------------------------------- factories

        /// <summary>A charge or thrust along a line: path squares lit in order, dotted route along the line.</summary>
        public static Telegraph Line(Vector3 start, Vector3 dir, float length, float width, float windup)
        {
            var t = Create("Telegraph_Line", Kind.Line, windup);
            t.SetLine(start, dir, length, width);
            return t;
        }

        /// <summary>
        /// A pawn's thrust: the classic strip along the line (not tied to the board squares) — a translucent lane with
        /// thin glowing side rails and end line, filling from the pawn toward the tip behind a bright leading edge.
        /// </summary>
        public static Telegraph Strip(Vector3 start, Vector3 dir, float length, float width, float windup)
        {
            var t = Create("Telegraph_Strip", Kind.Strip, windup);
            t.start = Flat(start);
            t.dir = dir.sqrMagnitude > 0.0001f ? Flat(dir).normalized : Vector3.forward;
            t.length = Mathf.Max(0.3f, length);
            t.stripWidth = width;
            var root = t.cellRoot;
            if (t.stripBase == null)
            {
                t.stripBase = PieceFactory.Part(PrimitiveType.Cube, root, Vector3.zero, Vector3.one, t.baseMat);
                t.stripFill = PieceFactory.Part(PrimitiveType.Cube, root, Vector3.zero, Vector3.one, t.fillMat);
                t.stripFront = PieceFactory.Part(PrimitiveType.Cube, root, Vector3.zero, Vector3.one, t.Edge);
                t.stripRails = new[]
                {
                    PieceFactory.Part(PrimitiveType.Cube, root, Vector3.zero, Vector3.one, t.Edge),
                    PieceFactory.Part(PrimitiveType.Cube, root, Vector3.zero, Vector3.one, t.Edge),
                    PieceFactory.Part(PrimitiveType.Cube, root, Vector3.zero, Vector3.one, t.Edge),
                };
                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else
            {
                // Reused: back to the state the lines above leave new parts in.
                ResetPart(t.stripBase, t.baseMat);
                ResetPart(t.stripFill, t.fillMat);
                ResetPart(t.stripFront, t.Edge);
                foreach (var rail in t.stripRails) ResetPart(rail, t.Edge);
            }
            return t;
        }

        static void ResetPart(Transform part, Material mat)
        {
            part.localPosition = Vector3.zero;
            part.localRotation = Quaternion.identity;
            part.localScale = Vector3.one;
            part.GetComponent<Renderer>().sharedMaterial = mat;
            part.gameObject.SetActive(true);
        }

        void UpdateStrip(float p, bool white)
        {
            var rot = Quaternion.LookRotation(dir);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float w = stripWidth, len = length;
            Vector3 mid = start + dir * (len * 0.5f);
            stripBase.SetPositionAndRotation(mid + Vector3.up * 0.022f, rot);
            stripBase.localScale = new Vector3(w, 0.01f, len);

            // Fill from the pawn to the tip, eased so it surges at the end.
            float fl = Mathf.Max(0.01f, len * PoseTrack.Curve(Ease.In, p) * 0.85f + len * 0.15f * p);
            stripFill.SetPositionAndRotation(start + dir * (fl * 0.5f) + Vector3.up * 0.028f, rot);
            stripFill.localScale = new Vector3(w * 0.92f, 0.01f, fl);
            stripFront.SetPositionAndRotation(start + dir * fl + Vector3.up * 0.036f, rot);
            stripFront.localScale = new Vector3(w * 0.96f, 0.012f, 0.07f);

            // Thin rails along both sides and a line across the tip.
            const float rail = 0.05f;
            stripRails[0].SetPositionAndRotation(mid + side * (w * 0.5f) + Vector3.up * 0.034f, rot);
            stripRails[0].localScale = new Vector3(rail, 0.012f, len);
            stripRails[1].SetPositionAndRotation(mid - side * (w * 0.5f) + Vector3.up * 0.034f, rot);
            stripRails[1].localScale = new Vector3(rail, 0.012f, len);
            stripRails[2].SetPositionAndRotation(start + dir * len + Vector3.up * 0.034f, rot);
            stripRails[2].localScale = new Vector3(w + rail, 0.012f, rail);

            var m = white ? FlashMat : Edge;
            foreach (var t in stripRails)
            {
                var r = t.GetComponent<Renderer>();
                if (r.sharedMaterial != m) r.sharedMaterial = m;
            }
            var fr = stripFront.GetComponent<Renderer>();
            if (fr.sharedMaterial != m) fr.sharedMaterial = m;
        }

        /// <summary>A blast around a point (slams; the queen's leap), plus the attacker's own square at <paramref name="origin"/>.</summary>
        public static Telegraph Area(Vector3 center, float radius, float windup, Vector3 origin)
        {
            var t = Create("Telegraph_Area", Kind.Area, windup);
            t.center = Flat(center);
            t.RebuildCells(WithSquare(AreaSquares(t.center, radius, t.scratch), BoardSlots.ToSquare(origin)));
            return t;
        }

        /// <summary>Landing area only, without lighting the attacker's own square (queen leap).</summary>
        public static Telegraph Area(Vector3 center, float radius, float windup)
        {
            var t = Create("Telegraph_Area", Kind.Area, windup);
            t.center = Flat(center);
            t.RebuildCells(AreaSquares(t.center, radius, t.scratch));
            return t;
        }

        /// <summary>
        /// The knight's leap: the squares it strikes lit (the cross, or the block of a Dark knight), dotted L route, and a
        /// ghost on the landing square.
        /// </summary>
        public static Telegraph Leap(Vector3 from, Vector3 target, float windup, Transform ghostModel, IList<Vector2Int> strikes = null)
        {
            var t = Create("Telegraph_Leap", Kind.Leap, windup);
            t.start = Flat(from);
            t.center = Flat(target);
            // Not the knight's own square: the centre fills first, then each arm grows outward from it (corners last).
            var landing = BoardSlots.ToSquare(t.center);
            if (strikes != null)
            {
                t.scratch.Clear();
                t.scratch.AddRange(strikes);
                t.RebuildCells(t.scratch);
            }
            else t.RebuildCells(CrossSquares(landing, t.scratch));
            foreach (var c in t.cells)
            {
                Vector2Int d = c.square - landing;
                bool arm = (d.x == 0) != (d.y == 0) && Mathf.Abs(d.x) + Mathf.Abs(d.y) == 1;
                c.grow = arm ? d : Vector2Int.zero;
                if (d == Vector2Int.zero) c.span = 0.5f;
                else if (arm) { c.delay = 0.5f; c.span = 0.5f; }
                else { c.delay = 0.65f; c.span = 0.35f; }
            }
            t.BuildKnightRoute();
            if (ghostModel != null) t.BuildGhost(ghostModel);
            return t;
        }

        /// <summary>
        /// Any set of squares struck at once (lines, blocks, a rain of squares): they fill outward from
        /// <paramref name="focus"/>, the nearest first, all of them full at the moment of the strike.
        /// </summary>
        public static Telegraph Squares(IList<Vector2Int> strikes, float windup, Vector2Int focus)
        {
            var t = Create("Telegraph_Squares", Kind.Area, windup);
            t.scratch.Clear();
            t.scratch.AddRange(strikes);
            t.RebuildCells(t.scratch);
            float far = 1f;
            foreach (var c in t.cells) far = Mathf.Max(far, BoardSlots.Chebyshev(c.square, focus));
            foreach (var c in t.cells)
            {
                c.delay = 0.45f * BoardSlots.Chebyshev(c.square, focus) / far;
                c.span = 1f - c.delay;
            }
            return t;
        }

        /// <summary>
        /// The whole board at once (the queen's attack from outside the board): one red field over every struck square,
        /// and the safe squares outlined in pale white so they read at a glance.
        /// </summary>
        public static Telegraph Purge(IList<Vector2Int> strikes, IList<Vector2Int> safe, float windup)
        {
            var t = Squares(strikes, windup, safe.Count > 0 ? safe[0] : Vector2Int.zero);
            foreach (var c in t.cells) { c.delay *= 0.5f; c.span = 1f - c.delay; }
            float size = Tile * 0.92f, h = size * 0.5f, w = 0.1f;
            foreach (var s in safe)
            {
                var root = new GameObject("Safe " + BoardSlots.Name(s)).transform;
                root.SetParent(t.routeRoot, false);
                t.safeRoots.Add(root);
                Vector3 c = BoardSlots.Center(s) + Vector3.up * 0.04f;
                PieceFactory.Part(PrimitiveType.Cube, root, c + new Vector3(0f, 0f, h), new Vector3(size + w, 0.014f, w), SafeMat);
                PieceFactory.Part(PrimitiveType.Cube, root, c - new Vector3(0f, 0f, h), new Vector3(size + w, 0.014f, w), SafeMat);
                PieceFactory.Part(PrimitiveType.Cube, root, c + new Vector3(h, 0f, 0f), new Vector3(w, 0.014f, size + w), SafeMat);
                PieceFactory.Part(PrimitiveType.Cube, root, c - new Vector3(h, 0f, 0f), new Vector3(w, 0.014f, size + w), SafeMat);
                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return t;
        }

        static Telegraph Create(string name, Kind kind, float windup)
        {
            Telegraph t = null;
            while (pool.Count > 0 && t == null) t = pool.Pop();   // destroyed with their scene: skipped
            if (t == null)
            {
                t = new GameObject(name).AddComponent<Telegraph>();
                t.baseMat = new Material(BaseTemplate);
                t.fillMat = new Material(FillTemplate);
                t.cellRoot = new GameObject("Squares").transform;
                t.cellRoot.SetParent(t.transform, false);
                t.routeRoot = new GameObject("Route").transform;
                t.routeRoot.SetParent(t.transform, false);
            }
            else
            {
                t.name = name;
                t.released = false;
                t.gameObject.SetActive(true);
            }
            t.kind = kind;
            t.windup = Mathf.Max(0.05f, windup);
            return t;
        }

        /// <summary>
        /// Takes the warning off the board (instead of destroying it) and keeps it for the next one. Callers drop their
        /// reference afterwards, as they did after destroying it.
        /// </summary>
        public void Release()
        {
            if (released || this == null) return;
            released = true;
            gameObject.SetActive(false);
            RecycleCells();
            squares.Clear();
            ClearDots();
            foreach (var r in safeRoots) if (r != null) Destroy(r.gameObject);
            safeRoots.Clear();
            if (ghost != null) Destroy(ghost.gameObject);
            ghost = null;
            if (ghostMat != null) Destroy(ghostMat);
            ghostMat = null;
            if (stripBase != null)
            {
                stripBase.gameObject.SetActive(false);
                stripFill.gameObject.SetActive(false);
                stripFront.gameObject.SetActive(false);
                foreach (var rail in stripRails) rail.gameObject.SetActive(false);
            }
            // Every field a new warning starts with.
            progress = 0f;
            impactIn = float.PositiveInfinity;
            start = dir = center = Vector3.zero;
            length = stripWidth = 0f;
            routeStart = routeDir = Vector3.zero;
            routeLength = -1f;
            edgeMat = dotMat = null;
            // Tint and the fill's alpha change only these two colours.
            RestoreColours(baseMat, BaseTemplate);
            RestoreColours(fillMat, FillTemplate);
            pool.Push(this);
        }

        static void RestoreColours(Material m, Material template)
        {
            m.SetColor("_BaseColor", template.GetColor("_BaseColor"));
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", template.GetColor("_EmissionColor"));
        }

        void RecycleCells()
        {
            foreach (var c in cells)
            {
                c.root.gameObject.SetActive(false);
                (c.edges.Length > 0 ? spareOutlined : sparePlain).Push(c);
            }
            cells.Clear();
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void OnDestroy()
        {
            if (baseMat != null) Destroy(baseMat);
            if (fillMat != null) Destroy(fillMat);
            if (ghostMat != null) Destroy(ghostMat);
        }

        // ---------------------------------------------------------------- updates from the attacker

        /// <summary>Re-aims a line (a tracking thrust); squares and dots are only rebuilt when they change.</summary>
        public void SetLine(Vector3 s, Vector3 d, float len, float w)
        {
            start = Flat(s);
            dir = d.sqrMagnitude > 0.0001f ? Flat(d).normalized : Vector3.forward;
            length = Mathf.Max(0.1f, len);
            RebuildCells(LineSquares(start, dir, length, scratch));
            if (Vector3.Angle(dir, routeDir) > 1f || Mathf.Abs(length - routeLength) > 0.05f || (start - routeStart).sqrMagnitude > 0.0025f)
            {
                routeStart = start;
                routeDir = dir;
                routeLength = length;
                ClearDots();
                // Dots run from this square to the centre of the last square the charge reaches.
                Vector3 end = squares.Count > 1 ? BoardSlots.Center(squares[squares.Count - 1]) : start + dir * Mathf.Max(0.6f, length - 0.2f);
                Vector3 along = end - start;
                AddDots(start + along.normalized * 0.5f, end);
            }
        }

        /// <summary>Fill <paramref name="p"/> (0–1) with the attack landing at the end of the wind-up.</summary>
        public void SetProgress(float p)
        {
            progress = Mathf.Clamp01(p);
            impactIn = windup * (1f - progress);
        }

        /// <summary>Fill <paramref name="p"/> (0–1, full when it lands) and the seconds until the attack reaches the King.</summary>
        public void SetTiming(float p, float timeToImpact)
        {
            progress = Mathf.Clamp01(p);
            impactIn = timeToImpact;
        }

        /// <summary>
        /// Mixes <paramref name="amount"/> (0–1) of <paramref name="tint"/> into the warning's red: its squares, outlines and
        /// route dots (a Dark piece's feint shows its usual warning, just faintly of another colour).
        /// </summary>
        public void Tint(Color tint, float amount)
        {
            edgeMat = MaterialLib.Emissive(Color.Lerp(Red, tint, amount), 2.6f);
            dotMat = MaterialLib.Emissive(Color.Lerp(new Color(1f, 0.32f, 0.08f), tint, amount), 3f);
            foreach (var m in new[] { baseMat, fillMat })
            {
                var c = m.GetColor("_BaseColor");
                var mixed = Color.Lerp(c, tint, amount);
                mixed.a = c.a;
                m.SetColor("_BaseColor", mixed);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.Lerp(m.GetColor("_EmissionColor"), tint * 0.6f, amount));
            }
        }

        // ---------------------------------------------------------------- squares

        /// <summary>Squares along a line, nearest first: square by square for the 8 chess directions, sampled otherwise.</summary>
        static List<Vector2Int> LineSquares(Vector3 start, Vector3 dir, float length, List<Vector2Int> list)
        {
            list.Clear();
            var from = BoardSlots.ToSquare(start);
            list.Add(from);   // the attacker's own square lights first
            Vector3 snapped = BoardSlots.Snap8(dir);
            if (Vector3.Angle(snapped, dir) < 3f)
            {
                var step = new Vector2Int(Mathf.RoundToInt(snapped.x), Mathf.RoundToInt(snapped.z));
                float stepLen = Tile * (step.x != 0 && step.y != 0 ? 1.4142f : 1f);
                for (int k = 1; k * stepLen <= length + 0.05f; k++)
                {
                    var s = from + step * k;
                    if (!BoardSlots.OnBoard(s)) break;
                    list.Add(s);
                }
                if (list.Count == 1 && BoardSlots.OnBoard(from + step)) list.Add(from + step);
                return list;
            }
            for (float t = 0.4f; t <= length; t += 0.25f)
            {
                Vector3 p = start + dir * t;
                if (Mathf.Abs(p.x) >= GameManager.BoardHalf || Mathf.Abs(p.z) >= GameManager.BoardHalf) break;
                var s = BoardSlots.ToSquare(p);
                if (s != from && !list.Contains(s)) list.Add(s);
            }
            return list;
        }

        /// <summary>Squares a circular blast really covers (the square's nearest point well inside the radius).</summary>
        static List<Vector2Int> AreaSquares(Vector3 center, float radius, List<Vector2Int> list)
        {
            list.Clear();
            float h = Tile * 0.5f, reach = radius * 0.85f;
            for (int x = 0; x < BoardSlots.Size; x++)
            for (int y = 0; y < BoardSlots.Size; y++)
            {
                var s = new Vector2Int(x, y);
                Vector3 c = BoardSlots.Center(s);
                float dx = Mathf.Max(0f, Mathf.Abs(center.x - c.x) - h), dz = Mathf.Max(0f, Mathf.Abs(center.z - c.z) - h);
                if (dx * dx + dz * dz <= reach * reach) list.Add(s);
            }
            return list;
        }

        static List<Vector2Int> WithSquare(List<Vector2Int> list, Vector2Int s)
        {
            if (!list.Contains(s)) list.Add(s);
            return list;
        }

        /// <summary>The landing square and its four straight neighbours (the knight's strike).</summary>
        static List<Vector2Int> CrossSquares(Vector2Int c, List<Vector2Int> list)
        {
            list.Clear();
            list.Add(c);
            foreach (var o in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                if (BoardSlots.OnBoard(c + o)) list.Add(c + o);
            return list;
        }

        void RebuildCells(List<Vector2Int> wanted)
        {
            bool same = wanted.Count == squares.Count;
            for (int i = 0; same && i < wanted.Count; i++) same = squares[i] == wanted[i];
            if (same && cells.Count > 0) return;

            squares.Clear();
            squares.AddRange(wanted);
            RecycleCells();
            bool outlines = squares.Count <= OutlineLimit;
            foreach (var s in squares) cells.Add(BuildCell(s, outlines));
        }

        Cell BuildCell(Vector2Int s, bool outlines = true)
        {
            Vector3 c0 = BoardSlots.Center(s);
            float size = Tile * 0.96f;
            float h = size * 0.5f, w = 0.06f;
            Vector3 c = c0 + Vector3.up * 0.036f;
            var spare = outlines ? spareOutlined : sparePlain;
            if (spare.Count > 0)
            {
                // A kept square: every part back where (and as) a new one is built below.
                var cell = spare.Pop();
                cell.square = s;
                cell.grow = Vector2Int.zero;
                cell.delay = 0f;
                cell.span = 1f;
                cell.root.name = BoardSlots.Name(s);
                Place(cell.background, c0 + Vector3.up * 0.022f, new Vector3(size, 0.01f, size), baseMat);
                Place(cell.fill, c0 + Vector3.up * 0.028f, new Vector3(0.001f, 0.01f, 0.001f), fillMat);
                if (outlines)
                {
                    Place(cell.edges[0], c + new Vector3(0f, 0f, h), new Vector3(size + w, 0.012f, w), Edge);
                    Place(cell.edges[1], c - new Vector3(0f, 0f, h), new Vector3(size + w, 0.012f, w), Edge);
                    Place(cell.edges[2], c + new Vector3(h, 0f, 0f), new Vector3(w, 0.012f, size + w), Edge);
                    Place(cell.edges[3], c - new Vector3(h, 0f, 0f), new Vector3(w, 0.012f, size + w), Edge);
                }
                cell.root.gameObject.SetActive(true);
                return cell;
            }
            // The cell root stays at the origin: its parts are placed in world coordinates.
            var root = new GameObject(BoardSlots.Name(s)).transform;
            root.SetParent(cellRoot, false);
            var made = new Cell
            {
                square = s,
                root = root,
                background = PieceFactory.Part(PrimitiveType.Cube, root, c0 + Vector3.up * 0.022f, new Vector3(size, 0.01f, size), baseMat),
                fill = PieceFactory.Part(PrimitiveType.Cube, root, c0 + Vector3.up * 0.028f, new Vector3(0.001f, 0.01f, 0.001f), fillMat),
                edges = new Transform[outlines ? 4 : 0],
            };
            if (!outlines) return made;
            made.edges[0] = PieceFactory.Part(PrimitiveType.Cube, root, c + new Vector3(0f, 0f, h), new Vector3(size + w, 0.012f, w), Edge);
            made.edges[1] = PieceFactory.Part(PrimitiveType.Cube, root, c - new Vector3(0f, 0f, h), new Vector3(size + w, 0.012f, w), Edge);
            made.edges[2] = PieceFactory.Part(PrimitiveType.Cube, root, c + new Vector3(h, 0f, 0f), new Vector3(w, 0.012f, size + w), Edge);
            made.edges[3] = PieceFactory.Part(PrimitiveType.Cube, root, c - new Vector3(h, 0f, 0f), new Vector3(w, 0.012f, size + w), Edge);
            foreach (var e in made.edges) e.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return made;
        }

        /// <summary>A kept part laid out as <see cref="PieceFactory.Part"/> lays out a new one (no rotation).</summary>
        static void Place(Transform part, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            part.localPosition = pos;
            part.localRotation = Quaternion.Euler(euler);
            part.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = mat;
        }

        // ---------------------------------------------------------------- dotted route

        void ClearDots()
        {
            foreach (var d in dots)
                if (d != null) { d.gameObject.SetActive(false); spareDots.Push(d); }
            dots.Clear();
        }

        /// <summary>Small diamond dots every 0.4 m from <paramref name="a"/> to <paramref name="b"/>.</summary>
        void AddDots(Vector3 a, Vector3 b)
        {
            float len = (b - a).magnitude;
            Vector3 step = len > 0.001f ? (b - a) / len : Vector3.forward;
            var euler = new Vector3(0f, 45f, 0f);
            var scale = new Vector3(0.13f, 0.012f, 0.13f);
            for (float s = 0f; s <= len + 0.001f; s += 0.4f)
            {
                Vector3 pos = a + step * s + Vector3.up * 0.05f;
                if (spareDots.Count > 0)
                {
                    var dot = spareDots.Pop();
                    Place(dot, pos, scale, Dot, euler);
                    dot.gameObject.SetActive(true);
                    dots.Add(dot);
                }
                else dots.Add(PieceFactory.Part(PrimitiveType.Cube, routeRoot, pos, scale, Dot, euler));
            }
        }

        /// <summary>The knight's L: the long leg first, then the short one.</summary>
        void BuildKnightRoute()
        {
            var from = BoardSlots.ToSquare(start);
            var to = BoardSlots.ToSquare(center);
            Vector2Int d = to - from;
            var corner = Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? new Vector2Int(to.x, from.y) : new Vector2Int(from.x, to.y);
            Vector3 a = BoardSlots.Center(from), b = BoardSlots.Center(corner), c = BoardSlots.Center(to);
            Vector3 ab = (b - a).normalized, bc = (c - b).normalized;
            AddDots(a + ab * 0.5f, b);
            AddDots(b + bc * 0.4f, c - bc * 0.6f);
        }

        void BuildGhost(Transform model)
        {
            ghostMat = new Material(MaterialLib.Transparent(new Color(1f, 0.15f, 0.08f, 0.3f), new Color(1.2f, 0.12f, 0.04f)));
            var clone = Instantiate(model.gameObject, transform);
            clone.name = "Ghost";
            // The piece as it was before any break: no holes in the ghost.
            PieceDamageFx.UseIntactMeshes(model, clone.transform);
            foreach (var b in clone.GetComponentsInChildren<MonoBehaviour>()) Destroy(b);
            // Only the piece itself: no copy of what it wears (a Dark piece's aura, the dizzy swirl, trails) nor of the
            // break's layers over its body (stacked in the ghost's see-through material, they glared on the landing square).
            foreach (var ps in clone.GetComponentsInChildren<ParticleSystem>(true))
                if (ps != null) DestroyImmediate(ps.gameObject);
            foreach (var tr in clone.GetComponentsInChildren<TrailRenderer>(true))
                if (tr != null) DestroyImmediate(tr.gameObject);
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true))
                if (r != null && PieceDamageFx.IsOverlay(r.transform)) DestroyImmediate(r.gameObject);
            foreach (var r in clone.GetComponentsInChildren<Renderer>())
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = ghostMat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.SetPropertyBlock(null);
            }
            ghost = clone.transform;
            Vector3 face = center - start;
            ghost.SetPositionAndRotation(center, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : model.rotation);
        }

        // ---------------------------------------------------------------- animation

        void SetFillAlpha(float p)
        {
            var col = fillMat.GetColor("_BaseColor");
            col.a = Mathf.Lerp(0.35f, 0.65f, p);
            fillMat.SetColor("_BaseColor", col);
        }

        void Update()
        {
            float p = progress;
            float t = impactIn;
            // Solid white once, the reaction time before the perfect dodge's window; red otherwise (the fill is the "get ready").
            bool white = t >= PerfectFrom && t <= PerfectTo;
            if (kind == Kind.Strip)
            {
                UpdateStrip(p, white);
                SetFillAlpha(p);
                return;
            }

            float size = Tile * 0.96f;
            int n = cells.Count;
            for (int i = 0; i < n; i++)
            {
                var c = cells[i];
                // Centre-out fill. A charge fills its squares one after another, from the attacker to the end; a knight's
                // cross fills its centre first, then the arms outward.
                float f = kind == Kind.Line ? Mathf.Clamp01(p * n - i) : Mathf.Clamp01((p - c.delay) / Mathf.Max(0.01f, c.span));
                float s = Mathf.Max(0.001f, size * PoseTrack.Curve(Ease.Out, f));
                Vector3 sc = BoardSlots.Center(c.square) + Vector3.up * 0.028f;
                if (c.grow == Vector2Int.zero)
                {
                    c.fill.position = sc;
                    c.fill.localScale = new Vector3(s, 0.01f, s);
                }
                else
                {
                    // Anchored on the edge nearest the cross centre, growing outward.
                    var g = new Vector3(c.grow.x, 0f, c.grow.y);
                    c.fill.position = sc - g * (size * 0.5f) + g * (s * 0.5f);
                    c.fill.localScale = c.grow.x != 0 ? new Vector3(s, 0.01f, size) : new Vector3(size, 0.01f, s);
                }
                foreach (var e in c.edges)
                {
                    var r = e.GetComponent<Renderer>();
                    var m = white ? FlashMat : Edge;
                    if (r.sharedMaterial != m) r.sharedMaterial = m;
                }
            }

            SetFillAlpha(p);

            // Route dots light up in sequence, toward the target, quicker as the wind-up runs out.
            float speed = Mathf.Lerp(2f, 4.5f, p);
            for (int i = 0; i < dots.Count; i++)
            {
                if (dots[i] == null) continue;
                float wave = Mathf.Repeat(Time.time * speed - i * 0.12f, 1f);
                dots[i].localScale = new Vector3(0.13f, 0.012f, 0.13f) * Mathf.Lerp(0.6f, 1.3f, wave < 0.3f ? 1f - wave / 0.3f : 0f);
                var r = dots[i].GetComponent<Renderer>();
                var m = white ? FlashMat : Dot;
                if (r.sharedMaterial != m) r.sharedMaterial = m;
            }

            if (ghost != null)
            {
                var gc = ghostMat.GetColor("_BaseColor");
                gc.a = Mathf.Lerp(0.3f, 0.65f, p) * (white ? 1.4f : 1f);
                ghostMat.SetColor("_BaseColor", gc);
                ghost.position = center + Vector3.up * (0.08f + Mathf.Sin(Time.time * 5f) * 0.05f);
            }
        }
    }
}
