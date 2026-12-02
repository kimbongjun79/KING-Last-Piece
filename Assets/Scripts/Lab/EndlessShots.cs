using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Endless-mode check: a player build of the EndlessMode scene run with "-autoshot &lt;dir&gt;" logs the generated armies of
    /// rounds 1–60 (endless_rounds.tsv) and captures the empowered tiers, a dark round, a boss round, the grown board,
    /// the upgrade cards and the stats tab, then quits.
    /// </summary>
    public class EndlessShots : MonoBehaviour
    {
        string dir;
        GameManager game;
        readonly StringBuilder stats = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            string d = SoundRefCapture.GetArg("-autoshot");
            var g = GameManager.Instance;
            if (d == null || g == null || g.CurrentMode != GameManager.Mode.Endless) return;
            Directory.CreateDirectory(d);
            new GameObject("EndlessShots").AddComponent<EndlessShots>().dir = d;
        }

        IEnumerator Start()
        {
            game = GameManager.Instance;
            Application.targetFrameRate = 60;
            yield return Frames(90);   // the title fades in
            yield return Shot("19_Title.png");
            game.DebugStartGame();
            game.Player.GodMode = true;
            yield return Frames(60);
            yield return ClockShots();
            File.WriteAllText(Path.Combine(dir, "endless_stats.tsv"), stats.ToString());
            Application.Quit();
            yield break;
#pragma warning disable CS0162   // the full-run and old round-mode captures, kept for reference
            yield return MusouRun();
            File.WriteAllText(Path.Combine(dir, "endless_stats.tsv"), stats.ToString());
            Application.Quit();
            yield break;
            LogArmies();
            yield return ClassroomShots();
            yield return EliteTiers();
            yield return DarkWindup();
            yield return DarkPatterns();
            yield return DizzyShot();
            yield return RoundShot(11, "21_Round11_First_Dark_Pawn.png", closeOnElite: true);
            yield return RoundShot(29, "22_Round29_Half_Dark.png", closeOnElite: false);
            yield return RoundShot(20, "23_Round20_Dark_Queen.png", closeOnElite: true);
            yield return RoundShot(21, "24_Round21_Board_10x10.png", closeOnElite: false, top: true);
            yield return UpgradeShots();

            File.WriteAllText(Path.Combine(dir, "endless_stats.tsv"), stats.ToString());
            Application.Quit();
        }
#pragma warning restore CS0162

        /// <summary>
        /// 무쌍 check: jumps the clock to a series of times and plays ~20 s at each, taking pieces off now and then (and
        /// picking the first card at every level-up) — logs the board (alive, by type, dark), the pattern, level and frame
        /// rate, with a few captures.
        /// </summary>
        IEnumerator MusouRun()
        {
            var d = game.Director;
            if (d == null) { stats.Append("NoDirector\n"); yield break; }
            stats.Append("Musou\tmin\talive\tpawn\tknight\tbishop\trook\tqueen\tdark\tpattern\tlevel\tkills\tfps\n");
            float[] marks = { 0f, 3f, 5f, 7.4f, 10f, 15f, 20f, 25f };
            bool levelShot = false;
            foreach (float mark in marks)
            {
                d.DebugAdvanceTo(mark * 60f);
                float t = 0f, kill = 0f, log = 0f;
                int frames = 0;
                float fpsT = 0f;
                while (t < 20f)
                {
                    yield return null;
                    float dt = Time.unscaledDeltaTime;
                    t += dt; kill += dt; log += dt; fpsT += dt; frames++;
                    if (game.State == GameManager.GameState.Upgrade)
                    {
                        if (!levelShot && game.Offers.Count > 0) { levelShot = true; yield return new WaitForSecondsRealtime(0.6f); yield return Shot("51_Musou_LevelUp.png"); }
                        for (int i = 0; i < game.PicksNeeded; i++) game.PickUpgrade(i);
                        game.ConfirmUpgrades();
                        continue;
                    }
                    if (kill > 0.5f)
                    {
                        kill = 0f;
                        foreach (var e in game.Enemies.ToArray())
                        {
                            if (e == null || e.IsDead || Random.value < 0.6f) continue;
                            e.TakeHit(99999f, 0f, game.Player.transform.position);
                            break;
                        }
                    }
                    if (log > 5f)
                    {
                        log = 0f;
                        int Of(PieceType p) => d.Count(e => e.Type == p);
                        stats.Append($"Musou\t{d.Minutes:0.0}\t{d.Alive}\t{Of(PieceType.Pawn)}\t{Of(PieceType.Knight)}\t{Of(PieceType.Bishop)}\t{Of(PieceType.Rook)}\t{Of(PieceType.Queen)}\t" +
                                     $"{d.Count(e => e.EliteTier > 0)}\t{d.CurrentName ?? "-"}\t{d.Level}\t{game.Record.kills}\t{frames / Mathf.Max(0.01f, fpsT):0}\n");
                        frames = 0; fpsT = 0f;
                    }
                }
                if (mark == 3f || mark == 15f || mark == 25f) yield return Shot($"50_Musou_{mark:00}min.png");
            }
            stats.Append($"End\tstate={game.State}\tlevel={d.Level}\titems={game.Player.Items.Count}\tkills={game.Record.kills}\n");
        }

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        IEnumerator Shot(string file)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, file));
            yield return null;
        }

        void LogArmies()
        {
            var sb = new StringBuilder("round\tboard\thp\tpieces\tdark\tshare\tT1\tT2\tT3\tpawn\tknight\tbishop\trook\tqueen\n");
            for (int r = 1; r <= 60; r++)
            {
                var army = EndlessRounds.Army(r);
                int[] tiers = new int[4];
                int[] types = new int[6];
                foreach (var s in army) { tiers[s.tier]++; types[(int)s.type]++; }
                int dark = army.Count - tiers[0];
                sb.Append($"{r}\t{EndlessRounds.BoardSize(r)}\t{EndlessRounds.HealthMultiplier(r):0.0}\t{army.Count}\t{dark}\t{(army.Count > 0 ? dark * 100 / army.Count : 0)}%\t")
                  .Append($"{tiers[1]}\t{tiers[2]}\t{tiers[3]}\t{types[0]}\t{types[1]}\t{types[2]}\t{types[3]}\t{types[4]}\n");
            }
            File.WriteAllText(Path.Combine(dir, "endless_rounds.tsv"), sb.ToString());
        }

        /// <summary>A pawn and a rook at each tier, side by side (normal, Dark I, II), plus their stats.</summary>
        IEnumerator EliteTiers()
        {
            game.ClearEnemies();
            var spawned = new List<EnemyBase>();
            for (int t = 0; t <= EnemyBase.MaxEliteTier; t++)
            {
                float x = (t - 1f) * 3f;
                spawned.Add(game.SpawnEmpowered(PieceType.Pawn, t, new Vector3(x, 0f, 4f)));
                spawned.Add(game.SpawnEmpowered(PieceType.Rook, t, new Vector3(x, 0f, 6.5f)));
            }
            foreach (var e in spawned)
                stats.Append($"Tier\t{e.Type}\tT{e.EliteTier}\thp={e.MaxHealth:0}\tradius={e.Radius:0.00}\t{e.DisplayName}\n");
            game.Player.transform.position = new Vector3(0f, 0f, -7f);
            game.Rig.UseOverride = true;
            game.Rig.OverridePosition = new Vector3(0f, 3.4f, -0.8f);
            game.Rig.OverrideLookAt = new Vector3(0f, 1f, 5f);
            yield return Frames(100);   // drop-in, then the auras build up
            // Freeze the moment (pause) without the pause screen, so the pieces stand still for the shot.
            var hud = game.GetComponent<Hud>();
            game.DebugTogglePause();
            if (hud != null) hud.enabled = false;
            foreach (var e in spawned)
            {
                int alive = 0, systems = 0;
                string shapes = "";
                foreach (var ps in e.Visual.GetComponentsInChildren<ParticleSystem>())
                {
                    systems++;
                    alive += ps.particleCount;
                    shapes += $"{ps.name}:{ps.shape.shapeType}/{(ps.shape.mesh != null ? ps.shape.mesh.vertexCount.ToString() : "-")} ";
                }
                var mf = e.Visual.GetComponentInChildren<MeshFilter>();
                stats.Append($"Aura\t{e.Type}\tT{e.EliteTier}\tsystems={systems}\tparticles={alive}\treadable={(mf != null && mf.sharedMesh.isReadable)}\t{shapes}\n");
            }
            yield return Shot("20_Dark_Tiers.png");
            if (hud != null) hud.enabled = true;
            game.DebugTogglePause();
            game.Rig.UseOverride = false;
            game.ClearEnemies();
        }

        /// <summary>The grey-box classroom: a wide view across the room, and the play camera's usual view.</summary>
        /// <summary>The chess clock: the play view, then close from the front and from behind, with its digits' placement logged.</summary>
        IEnumerator ClockShots()
        {
            yield return Frames(120);
            yield return Shot("60_Play_View.png");
            var clock = GameObject.Find("Chess Clock");
            if (clock == null) { stats.Append("NoClock\n"); yield break; }
            var t = clock.transform;
            stats.Append($"Clock\tpos={t.position}\tfwd={t.forward}\tcam={game.Rig.Cam.transform.position}\n");
            foreach (var r in clock.GetComponentsInChildren<Renderer>())
                if (r.name == "Segment" || r.name.StartsWith("Display") || r.name.StartsWith("Face"))
                {
                    stats.Append($"{r.name}\t{t.InverseTransformPoint(r.bounds.center)}\tparent={r.transform.parent.name}\n");
                    if (r.name == "Segment") break;
                }
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            game.Rig.UseOverride = true;
            Vector3 c = t.position + Vector3.up * 1.5f;
            game.Rig.OverridePosition = c - t.forward * 9f + Vector3.up * 3f;
            game.Rig.OverrideLookAt = c;
            yield return Frames(5);
            yield return Shot("61_Clock_Front.png");
            game.Rig.OverridePosition = c + t.forward * 9f + Vector3.up * 3f;
            yield return Frames(5);
            yield return Shot("62_Clock_Back.png");
        }

        IEnumerator ClassroomShots()
        {
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            // Real chess scale: 1 real metre = ClassroomBlockout.Scale game metres; the table top is at y ≈ -0.4.
            float m = ClassroomBlockout.Scale, floor = -0.4f - 0.75f * m;
            game.Rig.UseOverride = true;
            // From a back corner of the room, at a standing person's eye height, looking at the chess table.
            game.Rig.OverridePosition = new Vector3(-4.2f * m, floor + 1.7f * m, -4.4f * m);
            game.Rig.OverrideLookAt = new Vector3(0f, -0.2f * m, 0f);
            yield return Frames(5);
            yield return Shot("32_Classroom_Wide.png");
            // From the table's far edge toward the windows in front of the battlefield.
            game.Rig.OverridePosition = new Vector3(-4f, 6f, 20f);
            game.Rig.OverrideLookAt = new Vector3(0f, floor + 1.6f * m, 5f * m);
            yield return Frames(3);
            yield return Shot("33_Classroom_Window.png");
            // A famous game on a student desk (the first desk with a board), seen from close by.
            var desk = GameObject.Find("Desk Game — " + ClassroomBlockout.Games[0].name);
            if (desk != null)
            {
                Vector3 c = desk.transform.position;
                game.Rig.OverridePosition = c + new Vector3(0.25f * m, 0.3f * m, -0.45f * m);
                game.Rig.OverrideLookAt = c;
                yield return Frames(3);
                yield return Shot("35_Desk_Game.png");
            }
            // A champion's portrait on the wall, from in front.
            var portrait = GameObject.Find("Portrait 13th — Garry Kasparov");
            if (portrait != null)
            {
                Vector3 c = portrait.transform.position;
                game.Rig.OverridePosition = c + portrait.transform.forward * (2.1f * m) + Vector3.up * (0.05f * m);
                game.Rig.OverrideLookAt = c - Vector3.up * (0.12f * m);
                yield return Frames(3);
                yield return Shot("37_Champion_Portrait.png");
            }
            // The chess clock beside the board.
            var clock = GameObject.Find("Chess Clock");
            if (clock != null)
            {
                Vector3 c = clock.transform.position + Vector3.up * 1.5f;
                game.Rig.OverridePosition = c + new Vector3(-2.5f, 3f, -9f);
                game.Rig.OverrideLookAt = c;
                yield return Frames(3);
                yield return Shot("36_Chess_Clock.png");
            }
            game.Rig.UseOverride = false;
            yield return Frames(20);
            yield return Shot("34_Classroom_Play_View.png");
            if (hud != null) hud.enabled = true;
        }

        /// <summary>A pawn whose guard is broken (gauge filled at once): the black Dizzy swirl over its head.</summary>
        IEnumerator DizzyShot()
        {
            game.ClearEnemies();
            var at = GameManager.SquareToWorld("e4");
            game.Player.ReturnToStart(GameManager.SquareToWorld("e1"), 0f);
            var pawn = game.SpawnEmpowered(PieceType.Pawn, 0, at);
            yield return Frames(50);   // dropped in
            pawn.AddStagger(9999f, game.Player.transform.position);
            yield return Frames(25);
            game.Rig.UseOverride = true;
            game.Rig.OverridePosition = pawn.FlatPos + new Vector3(1.6f, 2.6f, -3.2f);
            game.Rig.OverrideLookAt = pawn.FlatPos + Vector3.up * 1.7f;
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            yield return Frames(2);
            yield return Shot("38_Dizzy.png");
            if (hud != null) hud.enabled = true;
            string where = "-";
            foreach (var t in pawn.GetComponentsInChildren<Transform>())
            {
                if (!t.name.StartsWith("L_Dizzy")) continue;
                var rs = t.GetComponentsInChildren<Renderer>();
                var b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero);
                foreach (var r in rs) b.Encapsulate(r.bounds);
                where = $"root={t.position} bounds={b.center} size={b.size}";
            }
            stats.Append($"Dizzy\tvulnerable={pawn.IsVulnerable}\tpawn={pawn.transform.position}\t{where}\n");
            game.Rig.UseOverride = false;
            game.ClearEnemies();
        }

        /// <summary>
        /// The Dark attacks: each piece at Dark I / II fights the (invincible) King for a while; the attacks it starts are
        /// logged in order with their start times (a charge that comes back shows as two dashes in a row), and a top view
        /// is taken during a square attack's wind-up. Then the Dark II queen's four attacks, one by one.
        /// </summary>
        IEnumerator DarkPatterns()
        {
            var hud = game.GetComponent<Hud>();
            (PieceType type, int tier, string want, string file)[] runs =
            {
                (PieceType.Pawn, 2, "Lunge", null),
                (PieceType.Knight, 1, "Leap", "40_Dark1_Knight_Block.png"),
                (PieceType.Bishop, 1, "Dash", null),
                (PieceType.Bishop, 2, "Zone", "41_Dark2_Bishop_Diagonals.png"),
                (PieceType.Rook, 2, "Zone", "42_Dark2_Rook_Lines.png"),
                (PieceType.Knight, 2, "Leap", null),
            };
            foreach (var run in runs)
            {
                game.ClearEnemies();
                game.Player.ReturnToStart(GameManager.SquareToWorld("d4"), 0f);
                var e = game.SpawnEmpowered(run.type, run.tier, GameManager.SquareToWorld("e7"));
                var log = new StringBuilder();
                bool shot = false;
                int seen = 0;
                float t0 = Time.time;
                for (int f = 0; f < 60 * 22; f++)
                {
                    float wp = e.WindupProgress;
                    if (e.AttacksStarted != seen) { seen = e.AttacksStarted; log.Append($"{Time.time - t0:0.0}s:{e.AttackLabel} "); }
                    if (!shot && run.file != null && e.IsAttacking && wp > 0.65f && e.AttackLabel.StartsWith(run.want))
                    {
                        shot = true;
                        game.Rig.UseOverride = true;
                        game.Rig.OverridePosition = new Vector3(0f, 21f, -9f);
                        game.Rig.OverrideLookAt = Vector3.zero;
                        if (hud != null) hud.enabled = false;
                        yield return Frames(1);
                        yield return Shot(run.file);
                        if (hud != null) hud.enabled = true;
                        game.Rig.UseOverride = false;
                    }
                    yield return null;
                }
                stats.Append($"DarkPattern\t{run.type}\tT{run.tier}\tshot={shot}\t{log}\n");
            }

            // The Dark II queen: each of her patterns (QueenEnemy.DebugSpecial order).
            string[] names = { "Check", "Chase", "Rain", "Purge", "Sweep", "Fork", "Checkmate" };
            for (int k = 0; k < names.Length; k++)
            {
                game.ClearEnemies();
                game.Player.ReturnToStart(GameManager.SquareToWorld("d3"), 0f);
                var q = (QueenEnemy)game.SpawnEmpowered(PieceType.Queen, 2, GameManager.SquareToWorld("f6"));
                yield return Frames(70);   // dropped in
                q.DebugSpecial(k);
                var log = new StringBuilder();
                int seen = 0;
                float t0 = Time.time;
                bool shot = false, everOff = false;
                for (int f = 0; f < 60 * 8; f++)
                {
                    float wp = q.WindupProgress;
                    if (q.AttacksStarted != seen) { seen = q.AttacksStarted; log.Append($"{Time.time - t0:0.0}s:{q.AttackLabel} "); }
                    everOff |= q.IsOffBoard;
                    if (!shot && q.IsAttacking && wp > 0.7f)
                    {
                        shot = true;
                        game.Rig.UseOverride = true;
                        game.Rig.OverridePosition = new Vector3(0f, 22f, -10f);
                        game.Rig.OverrideLookAt = Vector3.zero;
                        if (hud != null) hud.enabled = false;
                        yield return Frames(1);
                        yield return Shot($"{43 + k}_Dark2_Queen_{names[k]}.png");
                        if (hud != null) hud.enabled = true;
                        game.Rig.UseOverride = false;
                    }
                    yield return null;
                }
                stats.Append($"QueenDark\t{names[k]}\twentOff={everOff}\tbackOn={!q.IsOffBoard}\tpos={q.FlatPos}\tplayerHits={game.Record.damageTaken:0}\t{log}\n");
            }
            game.ClearEnemies();
        }

        /// <summary>A Dark II rook winding up next to the King: the aura steps back so the red glow shows; its slam strikes 5×5.</summary>
        IEnumerator DarkWindup()
        {
            game.ClearEnemies();
            var at = GameManager.SquareToWorld("e4");
            game.Player.ReturnToStart(at, 0f);
            var rook = game.SpawnEmpowered(PieceType.Rook, 2, at + new Vector3(0f, 0f, 2f));
            for (int f = 0; f < 600 && !(rook.IsAttacking && rook.WindupProgress > 0.7f); f++) yield return null;
            game.Rig.UseOverride = true;
            game.Rig.OverridePosition = rook.FlatPos + new Vector3(2.6f, 2.4f, -2.6f);
            game.Rig.OverrideLookAt = rook.FlatPos + Vector3.up * 1f;
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.enabled = false;
            yield return Frames(2);
            yield return Shot("31_Dark_Windup.png");
            if (hud != null) hud.enabled = true;
            stats.Append($"DarkWindup\tattacking={rook.IsAttacking}\twindup={rook.WindupProgress:0.00}\n");
            game.Rig.UseOverride = false;
            game.ClearEnemies();
        }

        IEnumerator RoundShot(int round, string file, bool closeOnElite, bool top = false)
        {
            game.DebugStartWave(round - 1);
            game.Player.GodMode = true;
            yield return Frames(80);
            int dark = 0;
            EnemyBase focus = null;
            foreach (var e in game.Enemies)
            {
                if (e == null) continue;
                if (e.EliteTier > 0) { dark++; if (focus == null || e.EliteTier > focus.EliteTier) focus = e; }
            }
            stats.Append($"Round\t{round}\tpieces={game.Enemies.Count}\tdark={dark}\tboard={BoardSlots.Size}\tbanner={game.Banner}\n");
            game.Rig.UseOverride = true;
            if (top)
            {
                float h = GameManager.BoardHalf;
                game.Rig.OverridePosition = new Vector3(0f, h * 2.1f, -h * 1.2f);
                game.Rig.OverrideLookAt = Vector3.zero;
            }
            else if (closeOnElite && focus != null)
            {
                Vector3 p = focus.FlatPos;
                game.Rig.OverridePosition = p + new Vector3(2.2f, 2.6f, -4.2f) * (focus.IsBoss ? 1.4f : 1f);
                game.Rig.OverrideLookAt = p + Vector3.up * (focus.IsBoss ? 1.6f : 0.9f);
            }
            else
            {
                game.Rig.OverridePosition = new Vector3(0f, 13f, -12f);
                game.Rig.OverrideLookAt = new Vector3(0f, 0f, 2f);
            }
            yield return Frames(3);
            yield return Shot(file);
            game.Rig.UseOverride = false;
        }

        /// <summary>
        /// The first combo hit with the weakest and the strongest King: the lean / hop (dynamism 80% vs 140%), the slash
        /// effect and the ground range arc should all be smaller vs bigger, the arc matching the real hit reach.
        /// </summary>
        IEnumerator AttackScaleShots(PlayerController p)
        {
            var saved = p.Stats.Clone();
            (string file, float power, float speed, float range)[] cases =
            {
                ("29_Attack_Weakest.png", 0.7f, 0.75f, 0.7f),
                ("30_Attack_Strongest.png", 1.7f, 1.35f, 1.3f),
            };
            var hud = game.GetComponent<Hud>();
            foreach (var c in cases)
            {
                game.ClearEnemies();
                // A still dummy far out of dash range keeps the round live without drawing a gap-closer dash.
                game.SpawnCustom<TrainingDummy>(PieceType.Pawn, GameManager.SquareToWorld("h8"));
                p.Stats.attackPower = c.power;
                p.Stats.attackSpeed = c.speed;
                p.Stats.attackRange = c.range;
                p.Stats.attackCostCut = 0f;
                var at = GameManager.SquareToWorld("e3");
                p.ReturnToStart(at, 0f);
                p.Rest();   // full stamina: the previous test may have drained it
                game.Rig.UseOverride = true;
                game.Rig.OverridePosition = at + new Vector3(3.2f, 4.6f, -3.6f);
                game.Rig.OverrideLookAt = at + new Vector3(0f, 0.6f, 0.8f);
                yield return Frames(20);
                p.Press(PlayerController.Buffered.Light);
                // The first whip's window runs 0.13–0.29 s of attack time; shoot near its end (scaled by attack speed).
                float wait = 0.27f / c.speed;
                float t0 = Time.time;
                while (Time.time - t0 < wait) yield return null;
                string state = $"attacking={p.IsAttacking}\tattack={(p.CurrentAttack != null ? p.CurrentAttack.name : "-")}\tt={p.StateTime:0.00}";
                if (hud != null) hud.enabled = false;
                yield return Shot(c.file);
                if (hud != null) hud.enabled = true;
                stats.Append($"AttackScale\t{c.file}\tpower={c.power}\tspeed={c.speed}\trange={c.range}\tdynamism={p.Stats.Dynamism * 100f:0}%\t" +
                             $"motion=x{p.Motion:0.00}\t{state}\tarc_radius={2.8f * c.range * 0.82f:0.00}\thit_reach={2.8f * c.range:0.00}\n");
                for (int f = 0; f < 90 && p.IsAttacking; f++) yield return null;
            }
            game.Rig.UseOverride = false;

            // Dash (gap closer) vs plain swing at different distances: the dash limit (7 m) and hit 1's reach both scale
            // with the attack range, so a far piece gets the dash, a near one the swing.
            (float range, float dist)[] gaps = { (0.7f, 3.5f), (0.7f, 6f), (1.3f, 6f), (1.3f, 2.4f) };
            var gapLog = new StringBuilder();
            foreach (var c in gaps)
            {
                game.ClearEnemies();
                p.Stats.attackRange = c.range;
                p.Stats.attackSpeed = c.range > 1f ? 1.35f : 0.75f;
                p.Stats.attackPower = c.range > 1f ? 1.7f : 0.7f;
                var at = GameManager.SquareToWorld("d2");
                p.ReturnToStart(at, 0f);
                var dummy = game.SpawnCustom<TrainingDummy>(PieceType.Pawn, at + Vector3.forward * c.dist);
                yield return Frames(50);
                float d = (dummy.FlatPos - p.FlatPos).magnitude;
                p.Press(PlayerController.Buffered.Light);
                yield return Frames(2);
                gapLog.Append($"[range {c.range * 100f:0}% · {d:0.0}m → {(p.CurrentAttack != null ? p.CurrentAttack.name : "-")}] ");
                for (int f = 0; f < 120 && p.IsAttacking; f++) yield return null;
            }
            stats.Append($"GapCloser\tlimit 7m × range\t{gapLog}\n");

            p.Stats = saved;
            game.ClearEnemies();
        }

        /// <summary>Clears a round to bring up the cards, takes two, and opens the stats tab.</summary>
        IEnumerator UpgradeShots()
        {
            game.DebugStartWave(2);
            game.Player.GodMode = true;
            yield return Frames(60);
            var before = game.Player.Stats.Clone();
            foreach (var e in game.Enemies.ToArray())
                if (e != null) e.TakeHit(99999f, 0f, game.Player.transform.position);
            for (int f = 0; f < 600 && game.State != GameManager.GameState.Upgrade; f++) yield return null;
            yield return Frames(30);
            yield return Shot("25_Upgrade_Cards.png");
            var offered = new StringBuilder();
            foreach (var o in game.Offers)
            {
                offered.Append($"[{o.GradeName}] {o.name} (");
                foreach (var fx in o.effects) offered.Append($"{Upgrades.Def(fx.kind).title}{fx.amount:+0.###;-0.###} ");
                offered.Append("); ");
            }
            stats.Append($"Offers\t{offered}\n");
            // Choose 1, switch to 3, cancel 3, choose 2: one chosen, nothing applied until the confirm button.
            game.PickUpgrade(0);
            game.PickUpgrade(2);
            game.PickUpgrade(2);
            game.PickUpgrade(1);
            game.OfferCursor = game.ConfirmSlot;
            bool appliedEarly = game.Player.Stats.maxDodges != before.maxDodges || game.Player.Stats.maxStamina != before.maxStamina ||
                                game.Player.Stats.defense != before.defense || game.Player.Stats.maxHealth != before.maxHealth;
            stats.Append($"Picked\t{string.Join(",", game.Picked)}\tcanConfirm={game.CanConfirmUpgrades}\tappliedBeforeConfirm={appliedEarly}\n");
            yield return Frames(10);
            yield return Shot("26_Upgrade_Two_Chosen.png");
            game.ConfirmUpgrades();
            for (int f = 0; f < 200 && game.State != GameManager.GameState.Playing; f++) yield return null;
            var after = game.Player.Stats;
            stats.Append($"Upgraded\titem={(game.Player.Items.Count > 0 ? game.Player.Items[game.Player.Items.Count - 1].name : "-")}\tround={game.Round}\tpower {before.attackPower:0.00}->{after.attackPower:0.00}\thp {before.maxHealth}->{after.maxHealth}\t" +
                         $"def {before.defense}->{after.defense}\tflasks {before.maxFlasks}->{after.maxFlasks}\trolls {before.maxDodges}->{after.maxDodges}\n");
            yield return Frames(30);

            // The charged heavy drains stamina while held and needs enough for its minimum charge to start: full charges
            // back to back, until one is refused.
            var p = game.Player;
            var heavyLog = new StringBuilder();
            for (int i = 0; i < 3; i++)
            {
                float before2 = p.Stamina;
                p.DebugHeavyHeld = true;
                p.Press(PlayerController.Buffered.Heavy);
                yield return Frames(2);
                bool started = p.IsCharging;
                for (int f = 0; f < 120 && p.IsCharging && p.Stamina > 0f; f++) yield return null;
                p.DebugHeavyHeld = false;
                for (int f = 0; f < 10 && p.IsCharging; f++) yield return null;
                heavyLog.Append($"[{before2:0}/{p.HeavyStartCost:0} → {(started ? $"charged, {p.Stamina:0} left" : "refused")}] ");
                for (int f = 0; f < 120 && p.IsAttacking; f++) yield return null;
                yield return Frames(30);   // the buffer window runs out before the next press
            }
            stats.Append($"HeavyGate\t{heavyLog}\n");

            yield return AttackScaleShots(p);

            game.DebugTogglePause();
            var hud = game.GetComponent<Hud>();
            if (hud != null) hud.PauseTab = 1;
            yield return Frames(3);
            yield return Shot("27_Pause_Stats.png");
            Hud.DebugMouse = new Vector2(Screen.width * 0.42f, Screen.height * 0.47f);   // a row hovered: its description box
            yield return Frames(3);
            yield return Shot("27b_Pause_Stats_Hover.png");
            Hud.DebugMouse = null;
            if (hud != null) hud.PauseTab = 2;
            yield return Frames(3);
            yield return Shot("28_Pause_Controls.png");
            game.DebugTogglePause();
        }
    }
}
