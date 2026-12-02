using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingLastPiece
{
    /// <summary>Player-build balance runner: -musoubot 10 -botspeed 3. No scene component is needed.</summary>
    [DefaultExecutionOrder(-200)]
    public sealed class MusouBot : MonoBehaviour
    {
        /// <summary>True for the entire automated batch, including result screens and scene transitions.</summary>
        public static bool Active { get; private set; }
        /// <summary>Opt-in read-only use of saved king upgrades; bot runs never award or save progression.</summary>
        public static bool UseMetaProgress { get; private set; }
        /// <summary>Which attack build the bot commits to (<c>-bottree</c>): its core and items are taken over everything
        /// else, the other builds' are never taken, and it fights the way that build is played.</summary>
        public enum BuildTree { Any, Light, Heavy, Orbit }
        static BuildTree Tree = BuildTree.Any;
        /// <summary><c>-botupgrades N</c>: king upgrades bought (−1 = not set); <c>-botout tag</c>: output file tag.</summary>
        static int Upgrades = -1;
        static string Out = "";
        static readonly string[] HeavyItems = { "ks_thunder", "ks_issen", "charge_up", "double_dash", "overcharge", "kill_reload" };
        static readonly string[] OrbitItems = { "orbit_bullets", "million_volt", "ricochet", "magazine" };
        static readonly string[] LightItems = { "ks_tempest", "ks_lightspeed", "accel_gear" };
        /// <summary>Heavy build: how long the charge is held on past full with 오버차지; orbit build: how long a volley charges.</summary>
        const float OverchargeExtra = 0.55f, VolleyHold = 1.0f, HeavyReach = 5f, VolleyCrowd = 3;
        // [제안 - 개발 기본값] All bot tuning lives here; distances are metres, times are simulation seconds.
        const float DefaultSpeed = 3f, MaxSpeed = 10f, RunLimit = 21f * 60f;
        const float CrowdRadius = 2.2f, StandOff = 1.7f, AttackReach = 2.8f, ThreatRadius = 3.2f;
        /// <summary>Kite only when this many pieces crowd the King (an average player keeps swinging into a few).</summary>
        const int CrowdCount = 6, HeavyCount = 3;
        /// <summary>How fast the bot turns the view toward its target (degrees per real second).</summary>
        const float TurnPerSecond = 540f;
        const float DodgeGap = 1.25f, WindupReaction = 0.45f, HeavyGap = 5f, HeavyHold = 0.55f;
        const float SkillGap = 0.65f, RandomPickChance = 0.3f, CoreScore = 4f, OffenseScore = 2f;
        const float GradeScore = 0.15f, EdgeMargin = 1.5f, ReloadDelay = 1.05f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        int runs, revives;
        float speed, nextDodge, nextHeavy, heavyUntil, nextSkill, holdStart, fullAt;
        /// <summary>A charged heavy (or volley) is being held by <see cref="HeavyBuild"/> / <see cref="OrbitBuild"/>.</summary>
        bool holding;
        /// <summary>A nearby piece is about to strike (this frame): a held charge or volley is let go.</summary>
        bool threatened;
        /// <summary>
        /// <c>-botrevive</c>: the King is topped up whenever he drops under <see cref="ReviveShare"/> of his health (counted,
        /// logged as "revive" events), so a weak bot still records the whole 20 minutes (experience income, kill rates,
        /// boss times). Damage taken stays real, so the log shows how much a run would have needed to survive.
        /// </summary>
        static bool Revive;
        /// <summary>Topped up below this share: high enough that one more blow can't land on a nearly dead King.</summary>
        const float ReviveShare = 0.35f;
        bool playing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (Application.isEditor) return;
            string[] args = Environment.GetCommandLineArgs();
            int count = 0;
            float rate = DefaultSpeed;
            bool requested = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("-musoubot", StringComparison.OrdinalIgnoreCase))
                {
                    requested = true;
                    if (++i >= args.Length || !int.TryParse(args[i], out count) || count <= 0)
                    {
                        Debug.LogError("[MusouBot] -musoubot requires a positive run count.");
                        Application.Quit(1);
                        return;
                    }
                }
                else if (args[i].Equals("-botspeed", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length || !float.TryParse(args[i], NumberStyles.Float, Inv, out rate) ||
                        float.IsNaN(rate) || float.IsInfinity(rate) || rate <= 0f || rate > MaxSpeed)
                    {
                        Debug.LogError($"[MusouBot] -botspeed must be greater than zero and at most {MaxSpeed}.");
                        Application.Quit(1);
                        return;
                    }
                }
                else if (args[i].Equals("-botmeta", StringComparison.OrdinalIgnoreCase))
                    UseMetaProgress = true;
                else if (args[i].Equals("-botrevive", StringComparison.OrdinalIgnoreCase))
                    Revive = true;
                else if (args[i].Equals("-botupgrades", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length || !int.TryParse(args[i], out int purchases) || purchases < 0)
                    {
                        Debug.LogError("[MusouBot] -botupgrades requires a count of king upgrades (0 or more).");
                        Application.Quit(1);
                        return;
                    }
                    UseMetaProgress = true;
                    MetaProgress.Simulate(purchases);
                    Upgrades = purchases;
                }
                else if (args[i].Equals("-bottree", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length || !Enum.TryParse(args[i], true, out BuildTree tree))
                    {
                        Debug.LogError("[MusouBot] -bottree must be light, heavy or orbit.");
                        Application.Quit(1);
                        return;
                    }
                    Tree = tree;
                }
                else if (args[i].Equals("-botout", StringComparison.OrdinalIgnoreCase))
                {
                    if (++i >= args.Length || args[i].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    {
                        Debug.LogError("[MusouBot] -botout requires a file-name tag.");
                        Application.Quit(1);
                        return;
                    }
                    Out = args[i];
                    MusouTelemetry.Tag = Out + "_";
                }
            }
            if (!requested) return;
            Active = true;
            var bot = new GameObject("MusouBot").AddComponent<MusouBot>();
            bot.runs = count;
            bot.speed = rate;
            DontDestroyOnLoad(bot.gameObject);
            Application.runInBackground = true;
            GameInput.BotEnabled = true;
            GameManager.SimSpeed = rate;
            // The bot keeps its uncapped frame rate: the player's 프레임 제한 option (GameSettings) is not applied while it runs.
            Application.targetFrameRate = -1;
            // Keep the project's fixed simulation step: increasing it would make collision sampling coarser.
        }

        IEnumerator Start()
        {
            for (int run = 1; run <= runs; run++)
            {
                ClearInput();
                GameManager.StartMode = GameManager.Mode.Endless;
                SceneManager.LoadScene(GameManager.EndlessScene);
                yield return null;
                // Awake must complete before the title's normal start path can create the director.
                while (GameManager.Instance == null || !GameManager.Instance.IsEndless) yield return null;
                var game = GameManager.Instance;
                game.DebugStartGame();
                game.Player.GodMode = false;
                game.Player.InfiniteStamina = false;
                nextDodge = nextHeavy = heavyUntil = nextSkill = 0f;
                holding = false;
                revives = 0;
                yield return null; // Let the player's held-over input gate observe released buttons.
                playing = true;
                while (game != null && game.State != GameManager.GameState.Dead &&
                       game.State != GameManager.GameState.Victory && game.RunTime < RunLimit)
                    yield return null;
                playing = false;
                ClearInput();
                if (game == null)
                {
                    Debug.LogError("[MusouBot] GameManager disappeared during a run.");
                    Application.Quit(1);
                    yield break;
                }
                string result = game.State == GameManager.GameState.Victory ? "victory" :
                    game.State == GameManager.GameState.Dead ? "death" : "timeout";
                if (result == "timeout")
                {
                    game.Director?.Telemetry?.Finish("bot_timeout");
                    game.Director?.EndRun();
                }
                if (!WriteSummary(run, game, result))
                {
                    Application.Quit(1);
                    yield break;
                }
                // Telemetry filenames have second resolution; even immediate deaths must not overwrite one another.
                yield return new WaitForSecondsRealtime(ReloadDelay);
            }
            GameManager.SimSpeed = 1f;
            GameInput.BotEnabled = false;
            Application.Quit();
        }

        void Update()
        {
            ClearInput();
            var game = GameManager.Instance;
            if (!playing || game == null || !game.IsEndless) return;
            if (game.State == GameManager.GameState.Upgrade)
            {
                ChooseUpgrade(game);
                return;
            }
            if (game.State != GameManager.GameState.Playing || game.Player == null || game.Player.IsDead) return;
            var player = game.Player;
            if (Revive && player.Health < player.MaxHealth * ReviveShare)
            {
                player.RestoreHealthAndFlasks();
                revives++;
                game.Director?.Telemetry?.Note("revive", revives.ToString(Inv));
            }
            var origin = player.FlatPos;
            EnemyBase nearest = null;
            float nearestSq = float.PositiveInfinity;
            int nearby = 0;
            Vector3 away = Vector3.zero;
            bool threat = false;
            foreach (var enemy in game.Enemies)
            {
                if (enemy == null || !enemy.Targetable) continue;
                Vector3 delta = enemy.FlatPos - origin;
                float sq = delta.sqrMagnitude;
                if (sq < nearestSq) { nearestSq = sq; nearest = enemy; }
                if (sq <= CrowdRadius * CrowdRadius)
                {
                    nearby++;
                    away -= delta / Mathf.Max(sq, 0.01f);
                }
                if (sq <= ThreatRadius * ThreatRadius && enemy.StateCode == 'w' && enemy.WindupProgress >= WindupReaction)
                    threat = true;
            }
            if (nearest == null) return;
            threatened = threat;
            float now = game.RunTime;
            Vector3 toward = (nearest.FlatPos - origin).normalized;
            // Aim: turn the camera toward the nearest piece (the King's swings and 공전 탄환 shoot where the view looks).
            Vector3 view = game.Rig.FlatForward;
            float turn = Vector3.SignedAngle(view, toward, Vector3.up);
            GameInput.BotLook = new Vector2(Mathf.Clamp(turn, -TurnPerSecond * Time.unscaledDeltaTime, TurnPerSecond * Time.unscaledDeltaTime), 0f);
            Vector3 move = nearestSq > StandOff * StandOff ? toward : Vector3.zero;
            if (nearby >= CrowdCount) move = away.sqrMagnitude > 0f ? away.normalized : -toward;
            if (threat && now >= nextDodge && player.CanStartAction)
            {
                move = away.sqrMagnitude > 0f ? away.normalized : -toward;
                GameInput.BotDodge = true;
                nextDodge = now + DodgeGap;
            }
            // Do not continually roll into the wall while kiting a crowd.
            float edge = GameManager.PlayableHalf - EdgeMargin;
            if (Mathf.Abs(origin.x) > edge && move.x * origin.x > 0f) move.x = -Mathf.Sign(origin.x);
            if (Mathf.Abs(origin.z) > edge && move.z * origin.z > 0f) move.z = -Mathf.Sign(origin.z);
            move = Vector3.ClampMagnitude(move, 1f);
            GameInput.BotMove = new Vector2(Vector3.Dot(move, game.Rig.FlatRight), Vector3.Dot(move, game.Rig.FlatForward));
            if (GameInput.BotDodge) return;
            if (player.ESkill != null && now >= nextSkill && !holding)
            {
                // Repeated E confirms the two aiming skills; each skill enforces its own actual cooldown.
                GameInput.BotSkill = true;
                nextSkill = now + SkillGap;
                return;
            }
            if (Tree == BuildTree.Heavy) { HeavyBuild(player, nearestSq, now); return; }
            if (Tree == BuildTree.Orbit && player.LightOverride is OrbitBullets orbit)
            {
                OrbitBuild(orbit, nearest, nearestSq, nearby, now);
                return;
            }
            if (nearby >= HeavyCount && now >= nextHeavy && player.CanStartAction)
            {
                heavyUntil = now + HeavyHold;
                nextHeavy = now + HeavyGap;
            }
            GameInput.BotHeavy = now < heavyUntil;
            GameInput.BotLight = !GameInput.BotHeavy && nearestSq <= AttackReach * AttackReach;
        }

        /// <summary>
        /// Heavy build: once it holds a heavy item, the charged rush is the main attack. Start charging once a piece is within
        /// a rush, hold until the charge is full (and on for 오버차지's extra hold), release; the light attack fills in until
        /// then and between rushes.
        /// </summary>
        void HeavyBuild(PlayerController player, float nearestSq, float now)
        {
            bool heavyKit = false;
            foreach (var id in HeavyItems) if (player.Has(id)) { heavyKit = true; break; }
            if (!holding && heavyKit && now >= nextHeavy && nearestSq <= HeavyReach * HeavyReach && player.CanStartAction)
            {
                holding = true;
                holdStart = now;
                fullAt = -1f;
            }
            if (holding)
            {
                if (player.IsCharging && player.ChargeLevel >= 1f && fullAt < 0f) fullAt = now;
                float extra = player.Has("overcharge") ? OverchargeExtra : 0f;
                bool refused = !player.IsCharging && now - holdStart > 0.3f;
                // A blow is coming: let the charge go now (the rush passes through pieces) instead of standing in it.
                if ((fullAt >= 0f && now - fullAt >= extra) || refused || threatened || now - holdStart > 4f)
                {
                    holding = false;
                    // A refused press waits a little, so the light attack gets its turn.
                    nextHeavy = now + (refused ? 1f : 0.2f);
                }
                else { GameInput.BotHeavy = true; return; }
            }
            GameInput.BotLight = nearestSq <= AttackReach * AttackReach;
        }

        /// <summary>
        /// 공전 탄환 build: hold the light fire while a piece is within the rounds' reach; a full volley when a crowd or a
        /// boss is near and enough rounds are loaded.
        /// </summary>
        void OrbitBuild(OrbitBullets orbit, EnemyBase nearest, float nearestSq, int nearby, float now)
        {
            if (!holding && orbit.VolleyReady && now >= nextHeavy && (nearby >= VolleyCrowd || nearest.IsBoss) &&
                nearestSq <= orbit.HeavyReach * orbit.HeavyReach)
            {
                holding = true;
                holdStart = now;
                nextHeavy = now + 2f;
            }
            if (holding)
            {
                if (now - holdStart < VolleyHold && !threatened) { GameInput.BotHeavy = true; return; }
                holding = false;
            }
            GameInput.BotLight = nearestSq <= orbit.Reach * orbit.Reach;
        }

        /// <summary>Which build an item belongs to (<see cref="BuildTree.Any"/> = every build can use it).</summary>
        static BuildTree TreeOf(Item item)
        {
            if (Array.IndexOf(HeavyItems, item.id) >= 0) return BuildTree.Heavy;
            if (Array.IndexOf(OrbitItems, item.id) >= 0) return BuildTree.Orbit;
            if (Array.IndexOf(LightItems, item.id) >= 0) return BuildTree.Light;
            return BuildTree.Any;
        }

        static void ClearInput()
        {
            GameInput.BotMove = GameInput.BotLook = Vector2.zero;
            GameInput.BotLight = GameInput.BotHeavy = GameInput.BotDodge = GameInput.BotSkill = false;
        }

        static void ChooseUpgrade(GameManager game)
        {
            if (game.CanConfirmUpgrades) { game.ConfirmUpgrades(); return; }
            if (game.Picked.Count >= game.PicksNeeded) return;
            // 공전 탄환 is a rare random card; the orbit build measures the runs that drew it, so its first offer carries it
            // (the first card becomes 공전 탄환, as if it had been dealt there).
            if (Tree == BuildTree.Orbit && game.Player.Items.Count == 0 && game.Offers.Count > 0 &&
                !game.Offers.Exists(o => o.id == OrbitBullets.EffectId))
                game.Offers[0] = ItemCatalog.Find(OrbitBullets.EffectId);
            // A committed build always takes its own items (the best of them), never another build's items unless nothing else
            // is offered; otherwise the old rule: mostly the best offensive card, sometimes a random one.
            int own = -1, chosen = -1, fallback = -1, candidates = 0;
            float ownBest = float.NegativeInfinity, best = float.NegativeInfinity;
            bool random = UnityEngine.Random.value < RandomPickChance;
            for (int i = 0; i < game.Offers.Count; i++)
            {
                if (game.Picked.Contains(i)) continue;
                var item = game.Offers[i];
                var tree = TreeOf(item);
                // 검무 / 오버 드라이브 / 가속 also drive the rounds, so the orbit build takes them as its own.
                if (Tree == BuildTree.Orbit && tree == BuildTree.Light) tree = BuildTree.Orbit;
                // 연쇄 번개 opens 벽력일섬 for the heavy build.
                if (Tree == BuildTree.Heavy && item.id == ChainLightning.EffectId) tree = BuildTree.Heavy;
                float score = (int)item.grade * GradeScore;
                if (item.kind == ItemKind.Keystone && item.tree != ItemTree.Survival) score += CoreScore;
                foreach (var effect in item.effects)
                    if (effect.amount > 0f && (effect.kind == UpgradeKind.AttackPower || effect.kind == UpgradeKind.Damage ||
                        effect.kind == UpgradeKind.AttackSpeed || effect.kind == UpgradeKind.CritChance || effect.kind == UpgradeKind.CritDamage))
                        score += OffenseScore;
                if (Tree != BuildTree.Any && tree != BuildTree.Any)
                {
                    if (tree == Tree && score > ownBest) { own = i; ownBest = score; }
                    fallback = i;
                    continue;
                }
                candidates++;
                if (random ? UnityEngine.Random.Range(0, candidates) == 0 : score > best)
                { chosen = i; best = score; }
            }
            if (own >= 0) chosen = own;
            if (chosen < 0) chosen = fallback;
            if (chosen >= 0) game.PickUpgrade(chosen);
            if (game.CanConfirmUpgrades) game.ConfirmUpgrades();
        }

        bool WriteSummary(int run, GameManager game, string result)
        {
            try
            {
                Directory.CreateDirectory(MusouTelemetry.Folder);
                string path = Path.Combine(MusouTelemetry.Folder, Out.Length > 0 ? $"bot_summary_{Out}.csv" : "bot_summary.csv");
                var bossTimes = new StringBuilder();
                string telemetryPath = game.Director?.Telemetry?.FilePath;
                if (!string.IsNullOrEmpty(telemetryPath) && File.Exists(telemetryPath))
                    foreach (string line in File.ReadLines(telemetryPath))
                    {
                        string[] cells = line.Split(',');
                        if (cells.Length < 27 || cells[25] != "boss_kill") continue;
                        if (bossTimes.Length > 0) bossTimes.Append('|');
                        bossTimes.Append(cells[1]).Append(':').Append(cells[26]);
                    }
                if (!File.Exists(path) || new FileInfo(path).Length == 0)
                    File.AppendAllText(path, "run,end_time,result,level,kills,items,boss_kill_times,bot_speed,revives,tree,upgrades,telemetry_file\n");
                File.AppendAllText(path, string.Join(",", run.ToString(Inv), game.RunTime.ToString("0.##", Inv), result,
                    (game.Director != null ? game.Director.Level : 0).ToString(Inv), game.Record.kills.ToString(Inv),
                    game.Player.Items.Count.ToString(Inv), Csv(bossTimes.ToString()), speed.ToString("0.##", Inv),
                    (Revive ? revives : -1).ToString(Inv), Tree.ToString().ToLowerInvariant(), Upgrades.ToString(Inv),
                    Csv(telemetryPath ?? "")) + "\n");
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogError($"[MusouBot] Could not write summary: {ex.Message}");
                return false;
            }
        }

        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
