using System.Collections.Generic;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>IMGUI HUD: health/stamina with damage trail, flasks, lock-on marker, enemy and boss bars, overlays.</summary>
    public class Hud : MonoBehaviour
    {
        GUIStyle big, mid, small, label, title, fieldStyle;
        string nickname;   // results screen: the name the run goes online under
        float hpTrail = 100f, bossTrail = 1f, rollAlpha = 1f;
        readonly Dictionary<Item, int> practiceCounts = new Dictionary<Item, int>();
        readonly System.Text.StringBuilder practiceHeld = new System.Text.StringBuilder(256);
        GUIStyle practiceCountStyle;
        // Vitals' lost part hangs a moment before it drains (souls-style): last value and hold time per bar.
        float hpLast = -1f, hpHold, stTrail = -1f, stLast = -1f, stHold;
        float scale;
        // Resources are loaded once; null skins retain the original drawn fallback.
        GUIStyle skinTitlePanel, skinButtonIdle, skinButtonActive;
        GUIStyle skinFramePanel, skinLeaderboardPanel;
        bool skinLoaded;
        static Texture2D leftFade;
        // Title menu skins (horizontal bars: end caps keep their proportions, the middle stretches); null → drawn rectangles.
        Texture2D texBtnIdle, texBtnSelected, texModeSwitch, texSeparator;
        // Pixel widths of the end caps in those textures: button idle 20/20, selected 90 (brass block)/20, mode switch 75/75.
        const float BtnCap = 20f, BtnSelectedCapL = 90f, ModeSwitchCap = 75f;
        GUIStyle styleLogo, styleLogoSub, styleMenuBtn, styleMenuInfo, styleMenuHint, styleOptLabel, styleOptValue, styleOptBtn, styleOptHint, styleOptLang;
        GUIStyle styleMenuCoins, styleUpName, styleUpValue, styleUpCost, styleUpBtn, styleUpCoins, styleUpDetailName, styleUpDesc, styleUpCostBig, styleHeldHead;
        static readonly string[] TitleLabelsNormalKo = { "게임 시작", "튜토리얼", "옵션", "종료" };
        static readonly string[] TitleLabelsNormalEn = { "Start Game", "Tutorial", "Options", "Quit" };
        static readonly string[] TitleLabelsMusouOtherKo = { "무쌍 시작", "옵션", "종료" };
        static readonly string[] TitleLabelsMusouOtherEn = { "Start Musou", "Options", "Quit" };
        static readonly string[] TitleLabelsMusouKo = { "무쌍 시작", "킹 강화", "옵션", "종료" };
        static readonly string[] TitleLabelsMusouEn = { "Start Musou", "King Upgrades", "Options", "Quit" };

        void LoadSkin()
        {
            if (skinLoaded) return;
            skinLoaded = true;
            skinTitlePanel = SkinStyle("title_panel", 24);
            skinButtonIdle = SkinStyle("button_idle", 18);
            skinButtonActive = SkinStyle("button_active", 18);
            skinFramePanel = SkinStyle("frame_panel", 24);
            skinLeaderboardPanel = SkinStyle("leaderboard_panel", 20);
            texBtnIdle = Resources.Load<Texture2D>("UiSkin/title_btn_idle");
            texBtnSelected = Resources.Load<Texture2D>("UiSkin/title_btn_selected");
            texModeSwitch = Resources.Load<Texture2D>("UiSkin/title_mode_switch");
            texSeparator = Resources.Load<Texture2D>("UiSkin/title_separator");
        }

        static GUIStyle SkinStyle(string name, int corner)
        {
            var texture = Resources.Load<Texture2D>("UiSkin/" + name);
            if (texture == null) return null;
            var style = new GUIStyle(GUIStyle.none);
            style.normal.background = texture;
            int border = Mathf.Min(corner, Mathf.Min(texture.width, texture.height) / 3);
            style.border = new RectOffset(border, border, border, border);
            return style;
        }

        static void Skin(Rect r, GUIStyle style, Color fallback, float alpha = 1f)
        {
            if (style == null) { Fill(r, new Color(fallback.r, fallback.g, fallback.b, fallback.a * alpha)); return; }
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            style.Draw(r, GUIContent.none, false, false, false, false);
            GUI.color = old;
        }


        static readonly Color Gold = new Color(0.95f, 0.78f, 0.35f);
        static readonly Color Blood = new Color(0.72f, 0.08f, 0.06f);

        // ---------------------------------------------------------------- state other systems push into the HUD (무쌍)

        /// <summary>While true (오버드라이브), damage numbers are held back; they burst out together when it turns false.</summary>
        public static bool HoldPopups;
        /// <summary>치명 폭주: the screen edges glow silver-gold at this strength (0–1). Set every frame by the crit tree.</summary>
        public static float EdgeGlow;
        /// <summary>The crit chance the stats tab shows (with the crit tree's standing bonuses); null: the stat itself.</summary>
        public static System.Func<PlayerController, float> CritChanceDisplay;
        /// <summary>An effect draws its own slowed-time look (더 킹덤): no blue slow-motion tint or letterbox meanwhile.</summary>
        public static bool SuppressSlowMoTint;

        /// <summary>A stamped label over a world point (multi-hit "×12", pierce "×7"…) that pops in, floats up and fades.</summary>
        struct CountLabel
        {
            public Vector3 position;
            public string text;
            public Color color;
            public float size, time;
        }

        static readonly List<CountLabel> countLabels = new List<CountLabel>();
        const float CountLife = 1f;

        /// <summary>
        /// Shows <paramref name="text"/> stamped over <paramref name="worldPos"/> for about a second (item effects: the
        /// pieces one swing hit, the pieces a rush pierced…). <paramref name="size"/> scales it (1 = 40 px at 1080p).
        /// </summary>
        public static void ShowCount(Vector3 worldPos, string text, Color color, float size = 1f)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (countLabels.Count >= 16) countLabels.RemoveAt(0);
            countLabels.Add(new CountLabel { position = worldPos, text = text, color = color, size = size, time = Time.unscaledTime });
        }

        void Awake()
        {
            // A new scene: nothing left over from the last run's effects.
            HoldPopups = false;
            EdgeGlow = 0f;
            SuppressSlowMoTint = false;
            countLabels.Clear();
        }

        // Combo counter, E skill, damage-per-second and speed-tier state (updated in Update, drawn in OnGUI).
        int shownCombo, shatterValue;
        float comboPunchAt = -10f, comboTierAt = -10f, shatterAt = -10f;
        bool eWasReady = true;
        float eReadyAt = -10f;
        float speedFxAlpha;
        bool holdingPopups;
        float holdSince;
        readonly Queue<(float time, float dealt)> dealtSamples = new Queue<(float, float)>();
        float rollingDamage, lastDealt;

        void Update()
        {
            var g = GameManager.Instance;
            if (g == null || g.Player == null) return;
            // The HUD draws with GUI.* only (no GUILayout), so it skips the Layout event: OnGUI runs once less per frame.
            // The record-entry screen keeps it (its text field and focus) to be safe.
            useGUILayout = g.State == GameManager.GameState.RecordEntry;
            float dt = Time.unscaledDeltaTime;
            UpdateMusouHud(g);
            UpdateKingUpgradesInput(g);
            float hp = g.Player.Health;
            hpHold = hp < hpLast ? 0.55f : Mathf.Max(0f, hpHold - dt);
            hpLast = hp;
            hpTrail = hp > hpTrail ? hp : hpHold > 0f ? hpTrail : Mathf.MoveTowards(hpTrail, hp, g.Player.MaxHealth * 0.7f * dt);
            float st = g.Player.Stamina;
            if (stTrail < 0f) stTrail = st;
            stHold = st < stLast - 0.01f ? 0.35f : Mathf.Max(0f, stHold - dt);
            stLast = st;
            stTrail = st > stTrail ? st : stHold > 0f ? stTrail : Mathf.MoveTowards(stTrail, st, g.Player.MaxStamina * 0.9f * dt);

            // ←/→ switch the pause tabs — except on the options tab once a row is focused (↑/↓ from the tab bar), where they adjust it.
            bool optionsKeys = pauseTab == OptionsTab && optFocus >= 0;
            if (g.Paused && GameInput.MenuStep != 0 && !optionsKeys) pauseTab = (pauseTab + GameInput.MenuStep + PauseTabCount) % PauseTabCount;
            UpdateOptionsInput(g);

            var boss = g.Boss;
            float bf = boss != null ? boss.Health / boss.MaxHealth : 0f;
            bossTrail = bf > bossTrail ? bf : Mathf.MoveTowards(bossTrail, bf, 0.25f * dt);

            // Each piece's health trail: held a moment after a hit, then slides down to the health.
            trailGone.Clear();
            foreach (var kv in enemyTrail) if (kv.Key == null || kv.Key.IsDead) trailGone.Add(kv.Key);
            foreach (var e in trailGone) enemyTrail.Remove(e);
            foreach (var e in g.Enemies)
            {
                if (e == null || e.IsDead || e.IsBoss) continue;
                float f = e.Health / e.MaxHealth;
                if (!enemyTrail.TryGetValue(e, out float t) || f > t) t = f;
                else if (Time.time - e.LastHitTime > TrailHold) t = Mathf.MoveTowards(t, f, 0.6f * dt);
                enemyTrail[e] = t;
            }
        }

        void EnsureStyles()
        {
            scale = Screen.height / 1080f;
            if (big == null)
            {
                // Korean UI: NanumSquare Neo (regular / extra bold) for the HUD, Nanum Myeongjo for the title.
                // The faces are real weights, so no faux bold on top.
                var bold = Resources.Load<Font>("Fonts/NanumSquareNeo-dEb");
                var regular = Resources.Load<Font>("Fonts/NanumSquareNeo-bRg");
                var serif = Resources.Load<Font>("Fonts/NanumMyeongjoExtraBold");
                FontStyle heavy = bold != null ? FontStyle.Normal : FontStyle.Bold;
                big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = heavy, font = bold };
                mid = new GUIStyle(big);
                small = new GUIStyle(big) { fontStyle = FontStyle.Normal, font = regular };
                label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = heavy, font = bold };
                title = new GUIStyle(big) { font = serif ?? bold };
            }
            big.fontSize = Mathf.RoundToInt(96 * scale);
            mid.fontSize = Mathf.RoundToInt(34 * scale);
            small.fontSize = Mathf.RoundToInt(22 * scale);
            label.fontSize = Mathf.RoundToInt(20 * scale);
            title.fontSize = Mathf.RoundToInt(150 * scale);
        }

        void OnGUI()
        {
            var g = GameManager.Instance;
            if (g == null || g.Player == null) return;
            EnsureStyles();
            LoadSkin();

            switch (g.State)
            {
                case GameManager.GameState.Title:
                    DrawTitle(g);
                    return;
                case GameManager.GameState.Victory when g.IsEndless:
                    DrawResults(g);
                    return;
                case GameManager.GameState.Victory:
                case GameManager.GameState.RecordEntry:
                    DrawVictory(g);
                    return;
            }

            DrawLowHealthVignette(g.Player);
            bool musou = g.IsEndless && g.Director != null;
            if (musou) DrawScreenEdges(g);
            DrawPlayerBars(g.Player);
            if (musou) DrawEffectGauges(g.Player);
            DrawRollCharges(g);
            DrawEnemyBars(g);
            DrawBossBar(g);
            DrawLockMarker(g);
            if (g.State == GameManager.GameState.Playing && !g.Paused) DrawOrbitDirection(g);
            DrawJustDodge(g);
            if (!g.Paused) DrawBanner(g);   // the pause tabs would show it through their panels
            DrawPopups(g);
            DrawCountLabels(g);
            if (musou)
            {
                DrawCombo(g);
                DrawESkill(g.Player);
            }
            if (g.UsesRounds) DrawRound(g);
            // (no controls line on the play screen: the pause menu has the controls)
            if (g.CurrentMode == GameManager.Mode.Practice && !g.IsTutorial) DrawPracticePanel();

            if (g.State == GameManager.GameState.Dead) DrawDeath(g);
            if (g.State == GameManager.GameState.Upgrade) DrawUpgrades(g);
            if (g.Paused) DrawPause(g);
        }

        // ---------------------------------------------------------------- pieces

        /// <summary>
        /// The King's vitals, after the souls games (Elden Ring, Lies of P): long thin bars straight on the screen, no
        /// backing plate — a soft shadow and a hairline warm-metal rim, the lost part hangs as a pale trail before it
        /// drains, health beats when critical, and the flasks are one icon with their count. The bars' length follows
        /// their maximum, so upgrades visibly lengthen them.
        /// </summary>
        void DrawPlayerBars(PlayerController p)
        {
            float x = 44 * scale, y = 40 * scale;
            float hpH = 14 * scale, stH = 8 * scale, gap = 7 * scale;
            float hpW = Mathf.Clamp(p.MaxHealth * 4.2f, 300f, 640f) * scale;
            float hpFrac = p.Health / p.MaxHealth;
            float beat = hpFrac < 0.3f && !p.IsDead ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
            VitalBar(new Rect(x, y, hpW, hpH), hpFrac, hpTrail / p.MaxHealth,
                Color.Lerp(new Color(0.62f, 0.07f, 0.07f), new Color(0.88f, 0.17f, 0.12f), beat));
            float below = y + hpH;
            // (the bars speak for themselves: no numbers on the play screen)

            // Stamina (pulses amber when nearly empty) — not in the 무쌍 mode, which has none.
            if (p.UsesStamina)
            {
                float stW = Mathf.Clamp(p.MaxStamina * 2.6f, 220f, 480f) * scale;
                float st = p.Stamina / p.MaxStamina;
                float pulse = st < 0.25f ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f) : 0f;
                VitalBar(new Rect(x, below + gap, stW, stH), st, Mathf.Max(stTrail, 0f) / p.MaxStamina,
                    Color.Lerp(new Color(0.27f, 0.56f, 0.30f), new Color(0.88f, 0.58f, 0.18f), pulse));
                below += gap + stH;
            }

            // Royal Flasks: one flask and how many are left (the 무쌍 mode has none).
            if (!p.UsesFlasks) return;
            var flask = new Rect(x, below + 14 * scale, 22 * scale, 30 * scale);
            DrawVial(flask, p.Flasks > 0);
            label.fontSize = Px(22f * scale);
            Text(new Rect(flask.xMax + 10 * scale, flask.y, 60 * scale, flask.height), p.Flasks.ToString(), label,
                p.Flasks > 0 ? new Color(0.96f, 0.92f, 0.82f) : new Color(0.55f, 0.53f, 0.5f));
        }

        /// <summary>
        /// Roll charges float just under the King so they stay in view mid-fight: gold-rimmed diamonds, a recharging
        /// one grows from the middle. They fade back when all charges are full and the King isn't fighting.
        /// </summary>
        void DrawRollCharges(GameManager g)
        {
            var p = g.Player;
            if (p.IsDead) return;
            Vector3 sp = g.Rig.Cam.WorldToScreenPoint(p.transform.position);
            if (sp.z < 0f) return;
            bool full = p.DodgeCharges >= p.MaxDodges;
            float target = full ? 0.45f : 1f;
            rollAlpha = Mathf.MoveTowards(rollAlpha, target, Time.unscaledDeltaTime * 3f);

            float ds = 9 * scale, gap = 24 * scale;
            float cx = sp.x - (p.MaxDodges - 1) * gap / 2f;
            float cy = Screen.height - sp.y + 34 * scale;
            for (int i = 0; i < p.MaxDodges; i++)
            {
                var c = new Vector2(cx + i * gap, cy);
                Diamond(c, ds + 3 * scale, new Color(0f, 0f, 0f, 0.6f * rollAlpha));
                Diamond(c, ds + 2 * scale, new Color(Gold.r, Gold.g, Gold.b, 0.95f * rollAlpha));
                Diamond(c, ds, new Color(0.04f, 0.05f, 0.08f, 0.95f * rollAlpha));
                if (i < p.DodgeCharges) Diamond(c, ds - 2 * scale, new Color(0.55f, 0.88f, 1f, rollAlpha));
                else if (i == p.DodgeCharges)
                    Diamond(c, (ds - 2 * scale) * p.DodgeRechargeProgress, new Color(0.3f, 0.5f, 0.65f, rollAlpha));
            }
        }

        // ---------------------------------------------------------------- styled primitives

        /// <summary>A souls-style vital: soft shadow, hairline rim, dark well, pale trail of what was just lost, flat fill
        /// with a faint top sheen and a darker base.</summary>
        void VitalBar(Rect r, float frac, float trail, Color fill)
        {
            frac = Mathf.Clamp01(frac);
            trail = Mathf.Clamp01(Mathf.Max(trail, frac));
            float px = Mathf.Max(1f, scale);
            Fill(new Rect(r.x - 3 * px, r.y - 3 * px, r.width + 6 * px, r.height + 6 * px), new Color(0f, 0f, 0f, 0.35f));
            Fill(new Rect(r.x - px, r.y - px, r.width + 2 * px, r.height + 2 * px), new Color(0.64f, 0.58f, 0.47f, 0.6f));
            Fill(r, new Color(0.035f, 0.03f, 0.03f, 0.9f));
            if (trail > frac) Fill(new Rect(r.x + r.width * frac, r.y, r.width * (trail - frac), r.height), new Color(0.93f, 0.82f, 0.58f, 0.85f));
            if (frac <= 0f) return;
            var f = new Rect(r.x, r.y, r.width * frac, r.height);
            Fill(f, fill);
            float sheen = Mathf.Max(px, r.height * 0.3f), base_ = Mathf.Max(px, r.height * 0.25f);
            Fill(new Rect(f.x, f.y, f.width, sheen), new Color(1f, 1f, 1f, 0.13f));
            Fill(new Rect(f.x, f.yMax - base_, f.width, base_), new Color(0f, 0f, 0f, 0.22f));
        }

        static void Frame(Rect r, float t, Color c)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y + t, t, r.height - 2 * t), c);
            Fill(new Rect(r.xMax - t, r.y + t, t, r.height - 2 * t), c);
        }

        static void Diamond(Vector2 center, float half, Color c)
        {
            if (half <= 0.5f) return;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);
            Fill(new Rect(center.x - half, center.y - half, half * 2f, half * 2f), c);
            GUI.matrix = m;
        }

        // Generated icon (Resources/UiIcons): the flask under the bars. Without it the HUD draws its own vial.
        static Texture2D flaskIcon;
        static bool iconsLoaded;

        static void LoadIcons()
        {
            if (iconsLoaded) return;
            iconsLoaded = true;
            flaskIcon = Resources.Load<Texture2D>("UiIcons/flask");
        }

        void DrawVial(Rect r, bool full)
        {
            LoadIcons();
            if (flaskIcon != null)
            {
                // The flask picture (square, a little wider than the old vial); an empty slot is a dim ghost of it.
                float s = r.height * 1.15f;
                var sq = new Rect(r.center.x - s / 2f, r.center.y - s / 2f, s, s);
                var old = GUI.color;
                GUI.color = full ? Color.white : new Color(0.35f, 0.35f, 0.38f, 0.45f);
                GUI.DrawTexture(sq, flaskIcon, ScaleMode.ScaleToFit);
                GUI.color = old;
                return;
            }
            var glass = new Color(0.05f, 0.05f, 0.07f, 0.9f);
            var rim = new Color(Gold.r, Gold.g, Gold.b, 0.85f);
            float neckW = r.width * 0.45f, neckH = r.height * 0.22f;
            var neck = new Rect(r.center.x - neckW / 2f, r.y, neckW, neckH);
            var body = new Rect(r.x, r.y + neckH, r.width, r.height - neckH);
            Fill(new Rect(body.x - 1.5f * scale, body.y - 1.5f * scale, body.width + 3 * scale, body.height + 3 * scale), rim);
            Fill(new Rect(neck.x - 1.5f * scale, neck.y - 1.5f * scale, neck.width + 3 * scale, neck.height + 1.5f * scale), rim);
            Fill(body, glass);
            Fill(neck, glass);
            if (!full) return;
            var liquid = new Rect(body.x + 2 * scale, body.y + body.height * 0.2f, body.width - 4 * scale, body.height * 0.8f - 2 * scale);
            Fill(liquid, new Color(0.95f, 0.65f, 0.18f));
            Fill(new Rect(liquid.x, liquid.y, liquid.width * 0.35f, liquid.height), new Color(1f, 0.9f, 0.6f, 0.6f));
        }

        // ---------------------------------------------------------------- enemy and boss bars
        // Flat and plain so the state changes read at a glance: a crimson health bar on a dark backing (a hit flashes the
        // lost part white before it slides away), and a thin gold posture line above it, with no backing of its own, that
        // fills out from the middle as the posture is worn down (blinking when nearly full). Full means exposed: the posture line turns solid white and the open mark appears (white corner brackets
        // with hairline cracks, and a cracked white diamond over them, popping in when the posture is spent). Broken: the
        // posture line flashes, shatters into falling pieces and is gone for as long as the piece stays stunned. The boss
        // has a crowned name plate.

        static readonly Color BarBack = new Color(0f, 0f, 0f, 0.6f);
        static readonly Color HealthFill = new Color(0.78f, 0.1f, 0.08f);
        static readonly Color HealthShine = new Color(1f, 0.55f, 0.5f, 0.3f);
        static readonly Color HealthTrail = new Color(1f, 0.86f, 0.7f, 0.55f);
        static readonly Color PostureFill = new Color(0.95f, 0.78f, 0.35f);
        static readonly Color OpenDark = new Color(0.06f, 0.06f, 0.08f, 0.9f);
        const float ShatterLife = 1.1f, OpenPop = 0.3f, TrailHold = 0.3f, HitFlash = 0.15f;
        readonly Dictionary<EnemyBase, float> enemyTrail = new Dictionary<EnemyBase, float>();
        readonly List<EnemyBase> trailGone = new List<EnemyBase>();

        /// <param name="flash">1 right after a hit, fading to 0: the lost part shows white.</param>
        void DrawHealthBar(Rect r, float frac, float trail, float flash)
        {
            frac = Mathf.Clamp01(frac);
            trail = Mathf.Clamp01(Mathf.Max(trail, frac));
            float b = Mathf.Max(1f, scale);
            Fill(new Rect(r.x - b, r.y - b, r.width + 2f * b, r.height + 2f * b), BarBack);
            if (trail > frac + 0.002f)
                Fill(new Rect(r.x + r.width * frac, r.y, r.width * (trail - frac), r.height), Color.Lerp(HealthTrail, Color.white, flash));
            if (frac <= 0.002f) return;
            Fill(new Rect(r.x, r.y, r.width * frac, r.height), HealthFill);
            Fill(new Rect(r.x, r.y, r.width * frac, Mathf.Max(1f, r.height * 0.3f)), HealthShine);
        }

        static float FlashSince(float hitTime) => Mathf.Clamp01(1f - (Time.time - hitTime) / HitFlash);

        /// <summary>The posture line (see the section note). Draws nothing once broken, apart from the shatter.</summary>
        void DrawPostureBar(Rect r, EnemyBase e)
        {
            float now = Time.unscaledTime;
            bool exposed = e.IsExposed, broken = e.IsStunned && !exposed;
            float age = now - e.PostureBrokeAt;
            if (age >= 0f && age < ShatterLife) Shatter(r, age);
            if (broken) return;
            if (exposed)
            {
                Fill(r, new Color(1f, 1f, 1f, 0.8f + 0.2f * Mathf.Sin(now * 12f)));
                return;
            }
            // Posture damage taken: grows out from the middle; full means exposed.
            float f = 1f - e.PostureRemaining;
            if (f <= 0.002f) return;
            float a = f >= 0.75f ? 0.55f + 0.45f * Mathf.Sin(now * 14f) : 1f;
            Fill(new Rect(r.x + r.width * (0.5f - f / 2f), r.y, r.width * f, r.height), new Color(PostureFill.r, PostureFill.g, PostureFill.b, a));
        }

        /// <summary>A hairline from <paramref name="a"/> to <paramref name="b"/>.</summary>
        static void Line(Vector2 a, Vector2 b, float t, Color c)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - t / 2f, len, t), c);
            GUI.matrix = m;
        }

        /// <summary>
        /// The exposed mark around <paramref name="block"/> (the health and posture bars): white corner brackets, each with a
        /// short crack running off its corner, and a cracked diamond above, all pulsing; for <see cref="OpenPop"/> s after the
        /// posture is spent they snap in from larger with an expanding diamond ring.
        /// </summary>
        void DrawOpenMark(Rect block, float size, float exposedAt)
        {
            float now = Time.unscaledTime, age = now - exposedAt;
            float pop = age >= 0f && age < OpenPop ? 1f - age / OpenPop : 0f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(now * 10f);
            float pad = (4f + 2f * pulse + 14f * pop * pop) * scale;
            var frame = new Rect(block.x - pad, block.y - pad, block.width + 2f * pad, block.height + 2f * pad);
            var white = new Color(1f, 1f, 1f, 0.7f + 0.3f * pulse);
            float th = Mathf.Max(1.5f, 2f * scale), hair = Mathf.Max(1f, 1.2f * scale);
            Brackets(frame, Mathf.Min(frame.height, size * 1.6f), th, white);
            // A hairline crack off each corner: out diagonally, then a short kink.
            float k = size * 0.9f;
            CornerCrack(new Vector2(frame.x, frame.y), new Vector2(-1f, -1f), k, hair, white);
            CornerCrack(new Vector2(frame.xMax, frame.y), new Vector2(1f, -1f), k, hair, white);
            CornerCrack(new Vector2(frame.x, frame.yMax), new Vector2(-1f, 1f), k, hair, white);
            CornerCrack(new Vector2(frame.xMax, frame.yMax), new Vector2(1f, 1f), k, hair, white);

            var c = new Vector2(block.center.x, frame.y - size * 1.5f);
            float s = size * (1f + 0.2f * pulse + 1.2f * pop * pop);
            if (pop > 0f) DiamondRing(c, size * (1.5f + 4f * (1f - pop)), th, new Color(1f, 1f, 1f, pop));
            Diamond(c, s + 2f * scale, OpenDark);
            Diamond(c, s, Color.white);
            Diamond(c, s * 0.55f, OpenDark);
            Diamond(c, s * 0.3f, Color.white);
            // A crack across the diamond, top-left to bottom-right, with a branch.
            float crack = Mathf.Max(1f, 1.4f * scale);
            Vector2 p0 = c + new Vector2(-0.45f, -0.55f) * s, p1 = c + new Vector2(-0.05f, -0.1f) * s,
                    p2 = c + new Vector2(-0.2f, 0.2f) * s, p3 = c + new Vector2(0.5f, 0.5f) * s, p4 = c + new Vector2(0.35f, -0.25f) * s;
            Line(p0, p1, crack, OpenDark);
            Line(p1, p2, crack, OpenDark);
            Line(p2, p3, crack, OpenDark);
            Line(p1, p4, crack, OpenDark);
        }

        static void CornerCrack(Vector2 corner, Vector2 dir, float len, float t, Color c)
        {
            Vector2 mid = corner + new Vector2(dir.x * 0.55f, dir.y * 0.4f) * len;
            Vector2 end = mid + new Vector2(dir.x * 0.2f, dir.y * 0.55f) * len;
            Line(corner, mid, t, c);
            Line(mid, end, t, c);
        }

        static void Brackets(Rect r, float len, float t, Color c)
        {
            Fill(new Rect(r.x, r.y, len, t), c); Fill(new Rect(r.x, r.y, t, len), c);
            Fill(new Rect(r.xMax - len, r.y, len, t), c); Fill(new Rect(r.xMax - t, r.y, t, len), c);
            Fill(new Rect(r.x, r.yMax - t, len, t), c); Fill(new Rect(r.x, r.yMax - len, t, len), c);
            Fill(new Rect(r.xMax - len, r.yMax - t, len, t), c); Fill(new Rect(r.xMax - t, r.yMax - len, t, len), c);
        }

        /// <summary>A hollow diamond: four rotated strips.</summary>
        static void DiamondRing(Vector2 center, float half, float t, Color c)
        {
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);
            float side = half * 1.414f;
            Frame(new Rect(center.x - side / 2f, center.y - side / 2f, side, side), t, c);
            GUI.matrix = m;
        }

        /// <summary>
        /// The posture line breaking <paramref name="age"/> seconds ago: a white flash, then the line splits into pieces that
        /// burst outward from the middle, spin and fall away.
        /// </summary>
        void Shatter(Rect bar, float age)
        {
            if (Event.current.type != EventType.Repaint) return;
            float b = 3f * scale;
            if (age < 0.15f) Fill(new Rect(bar.x - b, bar.y - b, bar.width + 2f * b, bar.height + 2f * b), new Color(1f, 1f, 1f, 0.9f * (1f - age / 0.15f)));
            const int N = 10;
            float fade = 1f - Mathf.Clamp01((age - ShatterLife * 0.55f) / (ShatterLife * 0.45f));
            float gravity = bar.height * 90f + 600f * scale;
            float segW = bar.width / N, h = Mathf.Max(bar.height, 3f * scale);
            var m = GUI.matrix;
            for (int i = 0; i < N; i++)
            {
                float u = (i + 0.5f) / N - 0.5f;   // -0.5 … 0.5 from the middle
                float h1 = Hash(i, 1), h2 = Hash(i, 2), h3 = Hash(i, 3);
                var v = new Vector2(u * bar.width * (1.2f + 1.2f * h1), -(bar.height * 6f + 160f * scale) * (0.6f + 0.8f * h2));
                var c = new Vector2(bar.x + segW * (i + 0.5f) + v.x * age, bar.center.y + v.y * age + 0.5f * gravity * age * age);
                GUIUtility.RotateAroundPivot((h3 - 0.5f) * 1100f * age, c);
                Fill(new Rect(c.x - segW * 0.45f, c.y - h * 0.5f, segW * 0.9f, h), new Color(1f, 1f, 1f, fade));
                GUI.matrix = m;
            }
        }

        static float Hash(int i, int salt)
        {
            float x = Mathf.Sin(i * 12.9898f + salt * 78.233f) * 43758.547f;
            return x - Mathf.Floor(x);
        }

        // The crown glyph of the boss name plate, from the system's symbol font (Windows: Segoe UI Symbol); left out without it.
        static Font chessFont;
        static bool chessFontLoaded;
        GUIStyle chessStyle;

        static Font ChessFont
        {
            get
            {
                if (chessFontLoaded) return chessFont;
                chessFontLoaded = true;
                chessFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Symbol", "Arial Unicode MS", "DejaVu Sans", "Noto Sans Symbols2" }, 64);
                return chessFont;
            }
        }

        /// <summary>A chess glyph filling <paramref name="r"/> (with the HUD's drop shadow).</summary>
        void ChessIcon(Rect r, string glyph, Color c)
        {
            var font = ChessFont;
            if (font == null || !font.HasCharacter(glyph[0])) return;
            chessStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, font = font, padding = new RectOffset(), clipping = TextClipping.Overflow };
            chessStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(r.height * 0.95f));
            Text(r, glyph, chessStyle, c);
        }

        void DrawEnemyBars(GameManager g)
        {
            var cam = g.Rig.Cam;
            foreach (var e in g.Enemies)
            {
                if (e == null || e.IsDead || e.IsBoss) continue;
                bool recent = Time.time - e.LastHitTime < 4f;
                bool open = e.ShowsPosture && e.IsExposed;   // an exposed piece always shows its mark
                if (!recent && !open && g.Player.LockTarget != e) continue;
                Vector3 sp = cam.WorldToScreenPoint(e.transform.position + Vector3.up * 2.3f);
                if (sp.z < 0f) continue;
                float w = 110 * scale, ph = 4 * scale, hh = 8 * scale, gap = 3 * scale;
                float x = sp.x - w / 2, hy = Screen.height - sp.y, py = hy - ph - gap;
                float frac = e.Health / e.MaxHealth;
                float trail = enemyTrail.TryGetValue(e, out float t) ? t : frac;
                DrawHealthBar(new Rect(x, hy, w, hh), frac, trail, FlashSince(e.LastHitTime));
                if (!e.ShowsPosture) continue;
                DrawPostureBar(new Rect(x, py, w, ph), e);
                if (open) DrawOpenMark(new Rect(x, py, w, hy + hh - py), 7 * scale, e.ExposedAt);
            }
        }

        void DrawBossBar(GameManager g)
        {
            var boss = g.Boss;
            if (boss == null) return;
            float w = 900 * scale, hh = 18 * scale, ph = 7 * scale, gap = 5 * scale;
            float x = (Screen.width - w) / 2f, hy = Screen.height - 100 * scale, py = hy - ph - gap;
            bool shows = boss.ShowsPosture;

            // Name plate: a crown glyph, the name, and a gold rule under them ending in a small diamond.
            var name = Sized(ref styleBossName, label, 22, label.alignment);
            // Upper-cased only when the name changes (it was a new string every OnGUI pass).
            string source = boss.DisplayName;
            if (source != bossTitleSource) { bossTitleSource = source; bossTitleUpper = source?.ToUpperInvariant(); }
            string title = bossTitleUpper;
            float ny = (shows ? py : hy) - 40 * scale, icon = 26 * scale;
            ChessIcon(new Rect(x, ny, icon, 32 * scale), "\u265B", Gold);
            if (title != bossTitle) { bossTitle = title; bossTitleWidth = name.CalcSize(new GUIContent(title)).x; bossTitleSize = name.fontSize; }
            else if (bossTitleSize != name.fontSize) { bossTitleSize = name.fontSize; bossTitleWidth = name.CalcSize(new GUIContent(title)).x; }
            float tx = x + icon + 6 * scale, tw = bossTitleWidth;
            Text(new Rect(tx, ny, w, 32 * scale), title, name, Gold);
            float rule = ny + 32 * scale, ruleEnd = tx + tw + 24 * scale;
            Fill(new Rect(x, rule, ruleEnd - x, Mathf.Max(1f, 1.5f * scale)), new Color(Gold.r, Gold.g, Gold.b, 0.8f));
            Diamond(new Vector2(ruleEnd, rule + 0.75f * scale), 3.5f * scale, Gold);

            DrawHealthBar(new Rect(x, hy, w, hh), boss.Health / boss.MaxHealth, bossTrail, FlashSince(boss.LastHitTime));
            for (int i = 1; i < 4; i++)
                Fill(new Rect(x + w * i / 4f, hy, Mathf.Max(1f, scale), hh), new Color(0f, 0f, 0f, 0.45f));
            if (!shows) return;
            DrawPostureBar(new Rect(x, py, w, ph), boss);
            if (boss.IsExposed) DrawOpenMark(new Rect(x, py, w, hy + hh - py), 11 * scale, boss.ExposedAt);
        }

        void DrawLockMarker(GameManager g)
        {
            var t = g.Player.LockTarget;
            if (t == null) return;
            Vector3 sp = g.Rig.Cam.WorldToScreenPoint(t.transform.position + Vector3.up * (t.IsBoss ? 1.8f : 1.1f));
            if (sp.z < 0f) return;
            float s = 12 * scale;
            var r = new Rect(sp.x - s / 2, Screen.height - sp.y - s / 2, s, s);
            Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(0, 0, 0, 0.6f));
            Fill(r, new Color(1f, 0.95f, 0.85f));
        }

        void DrawBanner(GameManager g)
        {
            if (string.IsNullOrEmpty(g.Banner)) return;
            float age = Time.unscaledTime - g.BannerTime;
            if (age > 3f) return;
            float a = Mathf.Clamp01(age / 0.4f) * Mathf.Clamp01((3f - age) / 0.6f);
            var r = new Rect(0, Screen.height * 0.22f, Screen.width, 60 * scale);
            Fill(new Rect(0, r.y - 10 * scale, Screen.width, r.height + 20 * scale), new Color(0, 0, 0, 0.45f * a));
            // Upper-cased once per banner, not on every OnGUI pass while it shows.
            if (g.Banner != bannerSource) { bannerSource = g.Banner; bannerUpper = g.Banner.ToUpperInvariant(); }
            Text(r, bannerUpper, mid, new Color(Gold.r, Gold.g, Gold.b, a));
        }

        void DrawRound(GameManager g)
        {
            if (g.IsEndless && g.Director != null) { DrawMusouTop(g.Director); return; }
            var r = new Rect(0, 18 * scale, Screen.width, 30 * scale);
            string round = g.IsEndless
                ? Loc.En ? $"Round {g.Round}     Board {BoardSlots.Size}×{BoardSlots.Size}" : $"{g.Round} 라운드     체스판 {BoardSlots.Size}×{BoardSlots.Size}"
                : Loc.En ? $"Round {g.WaveIndex + 1} / {g.WaveCount}" : $"{g.WaveIndex + 1} / {g.WaveCount} 라운드";
            Text(r, round, small, new Color(0.9f, 0.85f, 0.7f, 0.85f));
        }

        /// <summary>
        /// 무쌍: the experience bar across the top edge with the level, and the clock (time survived) under it.
        /// </summary>
        void DrawMusouTop(MusouDirector d)
        {
            float W = Screen.width, bh = 10 * scale;
            Fill(new Rect(0, 0, W, bh), new Color(0f, 0f, 0f, 0.65f));
            Fill(new Rect(0, 0, W * Mathf.Clamp01(d.Xp / Mathf.Max(1f, d.XpNeeded)), bh), new Color(0.35f, 0.75f, 1f, 0.95f));
            if (d.Level != topLevel) { topLevel = d.Level; topLevelText = $"Lv {d.Level}"; }
            int sec = Mathf.FloorToInt(d.Elapsed);
            if (sec != topSecond) { topSecond = sec; topTimeText = BestRecord.FormatTime(d.Elapsed); }
            Text(new Rect(0, bh + 2 * scale, W - 18 * scale, 26 * scale), topLevelText,
                Sized(ref styleTopLevel, label, 20, TextAnchor.MiddleRight), new Color(0.75f, 0.9f, 1f));
            Text(new Rect(0, bh + 6 * scale, W, 46 * scale), topTimeText,
                Sized(ref styleTopTime, mid, 40, mid.alignment), new Color(1f, 0.95f, 0.85f));
        }

        // Per-frame HUD strings and styles, rebuilt only when what they show changes (no garbage per frame).
        GUIStyle styleBossName, styleTopLevel, styleTopTime;
        string bossTitle, bossTitleSource, bossTitleUpper, bannerSource, bannerUpper, topLevelText, topTimeText;
        float bossTitleWidth;
        int bossTitleSize = -1, topLevel = -1, topSecond = -1;

        void DrawPopups(GameManager g)
        {
            if (g.IsEndless) { DrawMusouPopups(g); return; }
            var cam = g.Rig.Cam;
            var style = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(22 * scale) };
            foreach (var p in g.Popups)
            {
                float age = Time.unscaledTime - p.time;
                if (age > 0.9f) continue;
                Vector3 sp = cam.WorldToScreenPoint(p.position + Vector3.up * age * 0.8f);
                if (sp.z < 0f) continue;
                float a = Mathf.Clamp01((0.9f - age) / 0.3f);
                if (p.crit)
                {
                    // Critical: bigger, hot orange-red, with a little pop at the start.
                    float pop = 1f + 0.35f * Mathf.Clamp01(1f - age / 0.15f);
                    var crit = new GUIStyle(style) { fontSize = Mathf.RoundToInt(34 * scale * pop) };
                    Text(new Rect(sp.x - 100 * scale, Screen.height - sp.y - 26 * scale, 200 * scale, 44 * scale),
                        Mathf.RoundToInt(p.amount).ToString(), crit, new Color(1f, 0.45f, 0.15f, a));
                    continue;
                }
                Text(new Rect(sp.x - 60 * scale, Screen.height - sp.y - 15 * scale, 120 * scale, 30 * scale),
                    Mathf.RoundToInt(p.amount).ToString(), style, new Color(1f, 0.9f, 0.6f, a));
            }
        }

        // ---------------------------------------------------------------- 무쌍 combat HUD (design doc §4.1, §5.1, §7.1, §9)

        GUIStyle popStyle, popTagStyle, countStyle, comboStyle, comboSmall, eStyle, gaugeStyle;
        struct PopupLayout
        {
            public int amount, fontSize, tagTier;
            public string text, tag;
            public float width;
            public bool measured;
        }
        readonly List<PopupLayout> popupLayouts = new List<PopupLayout>();
        readonly GUIContent popupContent = new GUIContent();

        static readonly Color Outline = new Color(0.03f, 0.02f, 0.02f, 0.85f);

        /// <summary>무쌍 crit popups share the item tree's silver-to-gold ramp.</summary>
        static Color CritColor(int tier) => CritWorldFx.TierColor(tier);
        static Color WithA(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);
        /// <summary>Font pixel size rounded to even numbers (fewer dynamic font sizes while numbers pop).</summary>
        static int Px(float px) => Mathf.Max(8, Mathf.RoundToInt(px * 0.5f) * 2);

        /// <summary>
        /// 무쌍 non-crit damage numbers take their colour from how big the blow is next to the King's ordinary hit at the
        /// moment (<see cref="PopReferenceDamage"/> × attack power × (1 + damage), so the scale keeps its meaning all run):
        /// up to ×1 the usual cream, then yellow (×2), orange (×4), red (×8) and hot pink from ×16 [제안 - 개발 기본값].
        /// Crits keep the crit tree's silver-to-gold ramp.
        /// </summary>
        const float PopReferenceDamage = 20f;
        float popRefHit = 1f;
        static readonly Color[] StrengthRamp =
        {
            new Color(1f, 0.9f, 0.6f), new Color(1f, 0.85f, 0.3f), new Color(1f, 0.58f, 0.18f),
            new Color(1f, 0.28f, 0.16f), new Color(1f, 0.3f, 0.62f),
        };
        static Color StrengthColor(float ratio)
        {
            float u = Mathf.Clamp(Mathf.Log(Mathf.Max(1f, ratio), 2f), 0f, StrengthRamp.Length - 1);
            int i = Mathf.Min(StrengthRamp.Length - 2, Mathf.FloorToInt(u));
            return Color.Lerp(StrengthRamp[i], StrengthRamp[i + 1], u - i);
        }

        /// <summary>Text with a four-way outline under it.</summary>
        static void Outlined(Rect r, string text, GUIStyle style, Color c, Color outline, float w)
        {
            style.normal.textColor = outline;
            GUI.Label(new Rect(r.x - w, r.y, r.width, r.height), text, style);
            GUI.Label(new Rect(r.x + w, r.y, r.width, r.height), text, style);
            GUI.Label(new Rect(r.x, r.y - w, r.width, r.height), text, style);
            GUI.Label(new Rect(r.x, r.y + w, r.width, r.height), text, style);
            style.normal.textColor = c;
            GUI.Label(r, text, style);
        }

        /// <summary>A stat shown as a percentage, with the value it acts at in play when that differs (attack speed and range above 100%: <see cref="PlayerStats.Diminished"/>).</summary>
        static string StatWithApplied(float v)
        {
            int shown = Mathf.RoundToInt(v * 100f), applied = Mathf.RoundToInt(PlayerStats.Diminished(v) * 100f);
            return applied == shown ? $"{shown}%" : Loc.T($"{shown}%   (적용 {applied}%)", $"{shown}%   (in play {applied}%)");
        }

        /// <summary>Attack speed tier (§4.1): 0 under 150%, 1 150–200, 2 200–250, 3 250–300, 4 from 300%.</summary>
        static int SpeedTier(PlayerController p)
        {
            float s = p.EffectiveStats.attackSpeed;
            return s >= 3f ? 4 : s >= 2.5f ? 3 : s >= 2f ? 2 : s >= 1.5f ? 1 : 0;
        }

        /// <summary>Combo rank (§4.1, see <see cref="PlayerController.ComboTierAt"/>): D at 50 hits through SSS at 5,000.</summary>
        static int ComboTier(int n) => PlayerController.ComboTier(n);
        static readonly string[] ComboRanks = { "", "D", "C", "B", "A", "S", "S+", "SS", "SS+", "SSS" };
        static readonly Color[] ComboColors =
        {
            new Color(0.95f, 0.93f, 0.88f), new Color(0.45f, 0.95f, 1f), new Color(0.55f, 1f, 0.6f), new Color(1f, 0.82f, 0.3f),
            new Color(1f, 0.55f, 0.15f), new Color(1f, 0.28f, 0.2f), new Color(1f, 0.3f, 0.85f), new Color(0.7f, 0.4f, 1f),
            new Color(1f, 0.92f, 0.55f), new Color(1f, 1f, 1f),
        };
        /// <summary>The combo rank's colour (0 = no rank), shared with the King's combo aura (<see cref="ComboAura"/>).</summary>
        public static Color ComboColor(int tier) => ComboColors[Mathf.Clamp(tier, 0, ComboColors.Length - 1)];
        /// <summary>The combo number grows with the tier, but never past ×1.9.</summary>
        static float ComboScale(int tier) => Mathf.Min(1.9f, 1f + 0.1f * tier);

        /// <summary>
        /// 무쌍 per-frame HUD state: held popups released together, the combo's punches / tier-ups / shatter, the E skill
        /// coming ready, the damage of the last second and the speed-tier screen edges.
        /// </summary>
        void UpdateMusouHud(GameManager g)
        {
            var p = g.Player;
            float now = Time.unscaledTime;

            // 오버드라이브: the numbers held back burst out together (a hair apart) when it ends.
            if (HoldPopups && !holdingPopups) { holdingPopups = true; holdSince = now; }
            else if (!HoldPopups && holdingPopups)
            {
                holdingPopups = false;
                int n = 0;
                for (int i = 0; i < g.Popups.Count; i++)
                {
                    var pp = g.Popups[i];
                    if (pp.time < holdSince) continue;
                    pp.time = now + 0.012f * n++;
                    g.Popups[i] = pp;
                }
            }
            if (!g.IsEndless || g.Director == null || g.Paused || g.State != GameManager.GameState.Playing) return;

            int combo = p.ComboCounter;
            if (combo > shownCombo)
            {
                comboPunchAt = now;
                if (ComboTier(combo) > ComboTier(shownCombo)) comboTierAt = now;
            }
            // A blow halves the combo (or it drains to nothing): that drop shatters the old number; the drain's small
            // per-frame steps don't.
            else if (combo < shownCombo && shownCombo >= 10 && (combo == 0 || combo <= shownCombo / 2 + 1))
            { shatterValue = shownCombo; shatterAt = now; }
            shownCombo = combo;

            var skill = p.ESkill;
            bool ready = skill == null || skill.Ready;
            if (ready && !eWasReady) eReadyAt = now;
            eWasReady = ready;

            // Damage dealt over the last second (the run record's running total, sampled every frame).
            float dealt = g.Record.damageDealt;
            if (dealt < lastDealt) dealtSamples.Clear();
            lastDealt = dealt;
            dealtSamples.Enqueue((now, dealt));
            while (dealtSamples.Count > 1 && dealtSamples.Peek().time < now - 1f) dealtSamples.Dequeue();
            rollingDamage = Mathf.Max(0f, dealt - dealtSamples.Peek().dealt);

            // Speed tiers 2+ streak the screen edges while the King keeps hitting.
            float target = SpeedTier(p) >= 2 && combo > 0 ? 1f : 0f;
            speedFxAlpha = Mathf.MoveTowards(speedFxAlpha, target, Time.unscaledDeltaTime * 3f);
        }

        /// <summary>
        /// 무쌍 damage numbers. Size grows with the damage (×0.85 at 10 → ×2 at 1000, §5.1); 300+ is stamped in with a thick
        /// red outline and a shake. Crits by <see cref="GameManager.DamagePopup.critTier"/> (§7.1): 1 gold, 2 orange "×2",
        /// 3 red "×3", 4+ purple "×N" in a cracked glass border — each extra crit is its own popup, lifted a line per tier so
        /// one target's sequence stacks upward. From speed tier 1 the plain numbers are small and flow down (§4.1).
        /// Numbers held during 오버드라이브 (<see cref="HoldPopups"/>) are hidden until released.
        /// </summary>
        void DrawMusouPopups(GameManager g)
        {
            // Only Repaint draws anything (GUI.Label, Fill and Line all return early on other events), so the Layout and
            // input passes skip the whole loop; the layout cache below is refreshed on the next Repaint.
            if (Event.current.type != EventType.Repaint) return;
            var cam = g.Rig.Cam;
            popStyle ??= new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            popTagStyle ??= new GUIStyle(label) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            bool waterfall = SpeedTier(g.Player) >= 1;
            float now = Time.unscaledTime;
            // The King's ordinary hit right now: a number's colour reads how big it is next to that.
            var st = g.Player.EffectiveStats;
            popRefHit = Mathf.Max(1f, PopReferenceDamage * Mathf.Max(0.1f, st.attackPower) * (1f + st.damage));
            while (popupLayouts.Count < g.Popups.Count) popupLayouts.Add(default);
            if (popupLayouts.Count > g.Popups.Count)
                popupLayouts.RemoveRange(g.Popups.Count, popupLayouts.Count - g.Popups.Count);
            for (int popupIndex = 0; popupIndex < g.Popups.Count; popupIndex++)
            {
                var p = g.Popups[popupIndex];
                if (holdingPopups && p.time >= holdSince) continue;
                float age = now - p.time;
                if (age < 0f || age > 0.9f) continue;
                int tier = p.critTier;
                bool flow = waterfall && tier == 0;
                Vector3 sp = cam.WorldToScreenPoint(p.position + Vector3.up * (flow ? -age * 1.2f : age * 0.8f));
                if (sp.z < 0f) continue;
                float a = Mathf.Clamp01((0.9f - age) / 0.3f);
                float size = Mathf.Lerp(0.85f, 2f, Mathf.Clamp01(Mathf.Log10(Mathf.Max(1f, p.amount) / 10f) / 2f));
                if (flow) size *= 0.75f;
                bool heavy = p.amount >= 300f;
                float stamp = heavy && age < 0.08f ? Mathf.Lerp(1.4f, 1f, age / 0.08f) : 1f;
                float pop = tier > 0 ? 1f + 0.35f * Mathf.Clamp01(1f - age / 0.15f) : 1f;
                float px = (tier > 0 ? 34f : 22f) * scale * size * stamp * pop;
                float x = sp.x, y = Screen.height - sp.y;
                if (heavy && age < 0.15f)
                {
                    int f = Mathf.FloorToInt(now * 60f) % 997;
                    float k = (1f - age / 0.15f) * 3f * scale;
                    x += (Hash(f, 3) - 0.5f) * 2f * k;
                    y += (Hash(f, 4) - 0.5f) * 2f * k;
                }
                if (tier >= 2) y -= (tier - 1) * 30f * scale;
                popStyle.fontSize = Px(px);
                var layout = popupLayouts[popupIndex];
                int amount = Mathf.RoundToInt(p.amount);
                if (layout.text == null || layout.amount != amount)
                {
                    layout.amount = amount;
                    layout.text = amount.ToString();
                    layout.measured = false;
                }
                string text = layout.text;
                var r = new Rect(x - 200 * scale, y - px * 0.7f, 400 * scale, px * 1.4f);
                Color c = tier == 0 ? WithA(StrengthColor(p.amount / popRefHit), a) : WithA(CritColor(tier), a);
                Color outline = heavy ? new Color(0.85f, 0.05f, 0.03f, a) : WithA(Outline, a);
                float tw = 0f;
                if (tier >= 2)
                {
                    if (!layout.measured || layout.fontSize != popStyle.fontSize)
                    {
                        popupContent.text = text;
                        layout.width = popStyle.CalcSize(popupContent).x;
                        layout.fontSize = popStyle.fontSize;
                        layout.measured = true;
                    }
                    tw = layout.width;
                }
                popupLayouts[popupIndex] = layout;
                if (tier >= 4)
                {
                    // Cracked glass: a pale frame with hairline cracks off its corners, a violet pane behind the number.
                    var box = new Rect(x - tw / 2f - 12 * scale, y - px * 0.55f, tw + 24 * scale, px * 1.1f);
                    Fill(box, new Color(0.2f, 0.06f, 0.32f, 0.5f * a));
                    var glass = new Color(0.88f, 0.82f, 1f, 0.9f * a);
                    Frame(box, Mathf.Max(1f, 2f * scale), glass);
                    float hair = Mathf.Max(1f, 1.2f * scale), crack = px * 0.35f;
                    CornerCrack(new Vector2(box.x, box.y), new Vector2(-1f, -1f), crack, hair, glass);
                    CornerCrack(new Vector2(box.xMax, box.yMax), new Vector2(1f, 1f), crack, hair, glass);
                    Line(new Vector2(box.x + box.width * 0.3f, box.y), new Vector2(box.x + box.width * 0.42f, box.y + box.height * 0.45f), hair, glass);
                }
                Outlined(r, text, popStyle, c, outline, (heavy ? 3f : 1.5f) * scale);
                if (tier >= 2)
                {
                    popTagStyle.fontSize = Px(px * 0.62f);
                    if (layout.tag == null || layout.tagTier != tier)
                    {
                        layout.tag = "×" + tier;
                        layout.tagTier = tier;
                        popupLayouts[popupIndex] = layout;
                    }
                    Outlined(new Rect(x + tw / 2f + 4 * scale, y - px * 0.5f, 160 * scale, px), layout.tag, popTagStyle, c, WithA(Outline, a), 1.5f * scale);
                }
            }
        }

        /// <summary>The stamped labels of <see cref="ShowCount"/>: pop in at ×1.6, float up, fade over the last 0.3 s.</summary>
        void DrawCountLabels(GameManager g)
        {
            if (countLabels.Count == 0) return;
            var cam = g.Rig.Cam;
            countStyle ??= new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            float now = Time.unscaledTime;
            for (int i = countLabels.Count - 1; i >= 0; i--)
            {
                var c = countLabels[i];
                float age = now - c.time;
                if (age > CountLife || age < 0f) { if (age > CountLife) countLabels.RemoveAt(i); continue; }
                Vector3 sp = cam.WorldToScreenPoint(c.position + Vector3.up * (1.6f + age * 0.7f));
                if (sp.z < 0f) continue;
                float pop = age < 0.1f ? Mathf.Lerp(1.6f, 1f, age / 0.1f) : 1f;
                float a = Mathf.Clamp01((CountLife - age) / 0.3f);
                float px = 40f * scale * c.size * pop;
                countStyle.fontSize = Px(px);
                var r = new Rect(sp.x - 200 * scale, Screen.height - sp.y - px * 0.7f, 400 * scale, px * 1.4f);
                Outlined(r, c.text, countStyle, WithA(c.color, a), WithA(Outline, a), 2.5f * scale);
            }
        }

        /// <summary>
        /// Screen edges: 치명 폭주's pulsing silver-gold glow (<see cref="EdgeGlow"/>), and from speed tier 2 (attack speed
        /// 200%+) streaks rushing out at the edges while the King keeps hitting — denser per tier, with a cool smear from
        /// tier 3 (§4.1 "가장자리 모션 블러"; the desaturation and lens effects are the speed tree's post-processing).
        /// </summary>
        void DrawScreenEdges(GameManager g)
        {
            if (Event.current.type != EventType.Repaint || g.Paused) return;
            float W = Screen.width, H = Screen.height;
            if (EdgeGlow > 0.01f)
            {
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 9f);
                var old = GUI.color;
                GUI.color = WithA(CritWorldFx.Gold, 0.6f * EdgeGlow * pulse);
                GUI.DrawTexture(new Rect(-W * 0.05f, -H * 0.05f, W * 1.1f, H * 1.1f), Vignette, ScaleMode.StretchToFill, true);
                GUI.color = WithA(CritWorldFx.Silver, 0.45f * EdgeGlow * pulse);
                GUI.DrawTexture(new Rect(-W * 0.25f, -H * 0.25f, W * 1.5f, H * 1.5f), Vignette, ScaleMode.StretchToFill, true);
                GUI.color = old;
            }
            DrawSpeedBurst(W, H);
            if (speedFxAlpha <= 0.01f) return;
            int tier = SpeedTier(g.Player);
            if (tier >= 3)
            {
                var old = GUI.color;
                GUI.color = new Color(0.55f, 0.62f, 0.7f, (tier >= 4 ? 0.32f : 0.22f) * speedFxAlpha);
                GUI.DrawTexture(new Rect(-W * 0.08f, -H * 0.08f, W * 1.16f, H * 1.16f), Vignette, ScaleMode.StretchToFill, true);
                GUI.color = old;
            }
            int n = tier >= 4 ? 46 : tier == 3 ? 34 : 22;
            int frame = Mathf.FloorToInt(Time.unscaledTime * 20f) % 1000;   // a fresh set twenty times a second
            var center = new Vector2(W / 2f, H / 2f);
            float alpha = speedFxAlpha * (0.1f + 0.06f * tier);
            for (int i = 0; i < n; i++)
            {
                int seed = i + frame * 97;
                float h1 = Hash(seed, 11), h2 = Hash(seed, 12), h3 = Hash(seed, 13);
                float ang = h1 * Mathf.PI * 2f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var from = center + new Vector2(dir.x * W, dir.y * H) * (0.36f + 0.12f * h2);
                float len = (90f + 220f * h3) * scale * (0.6f + 0.2f * tier);
                Line(from, from + dir * len, (1.5f + 2.5f * h3) * scale, new Color(0.85f, 0.95f, 1f, alpha * (0.5f + 0.5f * h2)));
            }
        }

        static float speedBurstUntil = -1f, speedBurstLength = 1f;

        /// <summary>A short burst of cyan speed lines rushing out at the screen edges (가속 reaching its top), for
        /// <paramref name="seconds"/> of unscaled time.</summary>
        public static void SpeedBurst(float seconds)
        {
            speedBurstLength = Mathf.Max(0.05f, seconds);
            speedBurstUntil = Time.unscaledTime + speedBurstLength;
        }

        void DrawSpeedBurst(float W, float H)
        {
            float left = speedBurstUntil - Time.unscaledTime;
            if (left <= 0f) return;
            float k = left / speedBurstLength;   // 1 -> 0
            int frame = Mathf.FloorToInt(Time.unscaledTime * 30f) % 1000;
            var center = new Vector2(W / 2f, H / 2f);
            for (int i = 0; i < 40; i++)
            {
                int seed = i + frame * 131 + 7000;
                float h1 = Hash(seed, 21), h2 = Hash(seed, 22), h3 = Hash(seed, 23);
                float ang = h1 * Mathf.PI * 2f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var from = center + new Vector2(dir.x * W, dir.y * H) * (0.32f + 0.12f * h2);
                float len = (140f + 260f * h3) * scale;
                Line(from, from + dir * len, (2f + 3f * h3) * scale, new Color(0.45f, 1f, 1f, 0.55f * k * (0.5f + 0.5f * h2)));
            }
        }

        GUIStyle styleOrbitRefuse;
        static readonly string OrbitRefuseKo = $"강공격: 탄 {OrbitBullets.MinVolley}발 필요";
        static readonly string OrbitRefuseEn = $"Heavy Attack: need {OrbitBullets.MinVolley} rounds";

        /// <summary>
        /// 공전 탄환 aim: only where the shot goes — a dashed line projected along the board from the King to the shot's reach,
        /// fading with distance, and a small crosshair at the screen centre (on the lock target when locked) that closes in
        /// as the charge builds. While charging, streaks rush in from the screen edges and the edges darken toward the charge
        /// colour.
        /// </summary>
        void DrawOrbitDirection(GameManager g)
        {
            var orbit = g.Player.LightOverride as OrbitBullets;
            if (orbit == null || BlackHoleSkill.Aiming || g.Rig == null || g.Rig.Cam == null ||
                Event.current.type != EventType.Repaint) return;
            float W = Screen.width, H = Screen.height;
            float focus = orbit.IsCharging ? orbit.Focus : 0f;
            Color tint = Color.white;   // the weapon's effects are all white
            if (orbit.IsCharging) DrawChargeRush(focus, tint, W, H);
            // The crosshair sits where the rounds go: on the locked piece, else on the aim line's end.
            Vector3 end = DrawShotLine(g, orbit, tint, focus);
            var aim = new Vector2(W * 0.5f, H * 0.5f);
            Vector3 sp = g.Rig.Cam.WorldToScreenPoint(orbit.LockedAim ? g.Player.LockTarget.FlatPos + Vector3.up : end);
            if (sp.z > 0f) aim = new Vector2(sp.x, H - sp.y);
            bool full = focus >= 1f;
            var c = WithA(tint, 0.85f);
            float gap = Mathf.Lerp(11f, 4f, focus) * scale, arm = 7f * scale, w = (full ? 2.5f : 2f) * scale;
            Line(aim + Vector2.left * (gap + arm), aim + Vector2.left * gap, w, c);
            Line(aim + Vector2.right * gap, aim + Vector2.right * (gap + arm), w, c);
            Line(aim + Vector2.up * (gap + arm), aim + Vector2.up * gap, w, c);
            Line(aim + Vector2.down * gap, aim + Vector2.down * (gap + arm), w, c);
            Line(aim + Vector2.left * scale, aim + Vector2.right * scale, 2f * scale, c);
            // A refused volley (fewer than OrbitBullets.MinVolley rounds): a short note under the crosshair.
            float refused = Time.time - orbit.RefusedAt;
            if (refused < 0.9f)
            {
                float a = Mathf.Clamp01((0.9f - refused) / 0.3f);
                Text(new Rect(aim.x - 120f * scale, aim.y + 18f * scale, 240f * scale, 24f * scale),
                    Loc.T(OrbitRefuseKo, OrbitRefuseEn), Sized(ref styleOrbitRefuse, label, 16, TextAnchor.MiddleCenter),
                    new Color(1f, 0.55f, 0.5f, a));
            }
        }

        /// <summary>
        /// The shot's line, drawn at the rounds' flight height (<see cref="OrbitBullets.ShotHeight"/>) so a round in flight
        /// sits on it: dashes from just ahead of the King to exactly where a round stops (its reach, or the board's edge);
        /// brighter and wider while charging. Returns that end point (the crosshair goes there).
        /// </summary>
        Vector3 DrawShotLine(GameManager g, OrbitBullets orbit, Color tint, float focus)
        {
            var cam = g.Rig.Cam;
            Vector3 dir = orbit.AimDirection();
            Vector3 king = g.Player.FlatPos;
            Vector3 up = Vector3.up * orbit.ShotHeight;
            float start = 0.8f * g.Player.ModelScale, reach = orbit.AimReach, half = GameManager.PlayableHalf + 1f;
            // A round also stops at the board's edge.
            float tx = Mathf.Abs(dir.x) > 1e-4f ? ((dir.x > 0f ? half : -half) - king.x) / dir.x : float.MaxValue;
            float tz = Mathf.Abs(dir.z) > 1e-4f ? ((dir.z > 0f ? half : -half) - king.z) / dir.z : float.MaxValue;
            reach = Mathf.Max(0f, Mathf.Min(reach, Mathf.Min(tx, tz)));
            Vector3 end = king + dir * reach + up;
            if (reach <= start) return end;
            const int Dashes = 12;
            float step = (reach - start) / Dashes;
            float width = Mathf.Lerp(2.5f, 4f, focus) * scale;
            var c = WithA(tint, 0.6f + 0.35f * focus);
            for (int i = 0; i < Dashes; i++)
            {
                // The last dash runs all the way to the end point.
                float a0 = start + step * i, a1 = i == Dashes - 1 ? reach : start + step * (i + 0.6f);
                Vector3 sa = cam.WorldToScreenPoint(king + dir * a0 + up), sb = cam.WorldToScreenPoint(king + dir * a1 + up);
                if (sa.z <= 0f || sb.z <= 0f) continue;
                Line(new Vector2(sa.x, Screen.height - sa.y), new Vector2(sb.x, Screen.height - sb.y), width, c);
            }
            return end;
        }

        /// <summary>The charge's rush: streaks pouring in from the edges toward the centre, denser and faster as it fills.</summary>
        void DrawChargeRush(float focus, Color tint, float W, float H)
        {
            var old = GUI.color;
            GUI.color = WithA(Color.Lerp(Color.black, tint, 0.35f), 0.18f + 0.22f * focus);
            GUI.DrawTexture(new Rect(-W * 0.05f, -H * 0.05f, W * 1.1f, H * 1.1f), Vignette, ScaleMode.StretchToFill, true);
            GUI.color = old;
            var center = new Vector2(W * 0.5f, H * 0.5f);
            float reach = 0.5f * Mathf.Sqrt(W * W + H * H);
            int n = Mathf.RoundToInt(Mathf.Lerp(14f, 40f, focus));
            float speed = Mathf.Lerp(1.6f, 3.4f, focus);
            for (int i = 0; i < n; i++)
            {
                float h1 = Hash(i, 31), h2 = Hash(i, 32), h3 = Hash(i, 33);
                float ang = h1 * Mathf.PI * 2f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float phase = Mathf.Repeat(Time.unscaledTime * speed * (0.7f + 0.6f * h2) + h3, 1f);
                // Inward from beyond the corner to about 45% of the way: the middle of the screen stays clear.
                float r = reach * Mathf.Lerp(1.05f, 0.45f, phase);
                float len = (70f + 150f * h2) * scale * (0.6f + 0.6f * focus);
                float a = Mathf.Sin(phase * Mathf.PI) * (0.12f + 0.3f * focus);
                var from = center + new Vector2(dir.x * W, dir.y * H) * (r / reach) * 0.62f;
                Line(from, from + dir * len, (1.2f + 1.8f * h3) * scale, WithA(Color.Lerp(tint, Color.white, 0.5f), a));
            }
        }

        /// <summary>
        /// Held effects' gauges (<see cref="ItemEffect.HudGauge"/>: 오버드라이브, 기 저금통, 치명 콤보…), one row each under
        /// the health panel: the effect's label in its colour over a thin bar.
        /// </summary>
        void DrawEffectGauges(PlayerController p)
        {
            var list = p.Hub.Effects;
            if (list.Count == 0) return;
            gaugeStyle ??= new GUIStyle(label) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            gaugeStyle.fontSize = Px(16f * scale);
            float x = 34 * scale, y = 190 * scale, w = 230 * scale, h = 8 * scale, line = 34 * scale;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].HudGauge(out float f, out string text, out Color c)) continue;
                Fill(new Rect(x - 8 * scale, y - 3 * scale, w + 16 * scale, line - 4 * scale), new Color(0f, 0f, 0f, 0.35f));
                Text(new Rect(x, y, w, 18 * scale), text ?? "", gaugeStyle, c);
                var bar = new Rect(x, y + 19 * scale, w, h);
                float fill = Mathf.Clamp01(f);
                Fill(new Rect(bar.x - 1f, bar.y - 1f, bar.width + 2f, bar.height + 2f), new Color(0f, 0f, 0f, 0.8f));
                Fill(new Rect(bar.x, bar.y, bar.width * fill, bar.height), c);
                Fill(new Rect(bar.x, bar.y, bar.width * fill, bar.height * 0.4f), new Color(1f, 1f, 1f, 0.25f));
                y += line;
            }
        }

        /// <summary>
        /// Right side (§4.1): the combo (<see cref="PlayerController.ComboCounter"/>) as a big number that punches on every
        /// hit, grows and changes colour at each threshold, shows the current letter rank, and shatters when it breaks
        /// from 10+. Under it, recent damage from speed tier 1.
        /// </summary>
        void DrawCombo(GameManager g)
        {
            float now = Time.unscaledTime, W = Screen.width, H = Screen.height;
            comboStyle ??= new GUIStyle(big) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Overflow };
            comboSmall ??= new GUIStyle(label) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Overflow };
            float right = W - 56 * scale, cy = H * 0.36f, boxW = 520 * scale;
            int n = shownCombo;
            if (n >= 2)
            {
                int tier = ComboTier(n);
                Color c = ComboColors[tier];
                float punch = 1f + 0.18f * Mathf.Clamp01(1f - (now - comboPunchAt) / 0.1f);
                float px = 70f * ComboScale(tier) * punch * scale;
                comboStyle.fontSize = Px(px);
                var r = new Rect(right - boxW, cy - px * 0.65f, boxW, px * 1.3f);
                float tierAge = now - comboTierAt;
                Color num = tier > 0 && tierAge < 0.25f ? Color.Lerp(Color.white, c, tierAge / 0.25f) : c;
                if (n != comboTextValue) { comboTextValue = n; comboText = n.ToString(); }
                Outlined(r, comboText, comboStyle, num, Outline, 2.5f * scale);
                comboSmall.fontSize = Px(18f * scale);
                float y2 = cy + 70f * ComboScale(tier) * scale * 0.55f;
                Text(new Rect(right - boxW, y2, boxW, 22 * scale), Loc.T("콤보", "Combo"), comboSmall, new Color(c.r, c.g, c.b, 0.8f));
                if (tier > 0)
                {
                    float tp = tierAge < 0.3f ? Mathf.Lerp(1.7f, 1f, tierAge / 0.3f) : 1f;
                    comboSmall.fontSize = Px(32f * scale * tp);
                    Outlined(new Rect(right - boxW, y2 + 22 * scale, boxW, 42 * scale), ComboRanks[tier],
                        comboSmall, c, Outline, 2f * scale);
                    // The combo's bonus (무쌍): attack power, attack speed and experience; half of it as range and move speed.
                    float bonus = g.Player != null ? g.Player.ComboBonus : 0f;
                    if (bonus > 0f)
                    {
                        comboSmall.fontSize = Px(16f * scale);
                        if (bonus != comboBonusValue || comboBonusVersion != Loc.Version)
                        {
                            comboBonusValue = bonus;
                            comboBonusVersion = Loc.Version;
                            if (Loc.En)
                            {
                                comboBonusText = $"Attack · Attack Speed · XP +{Mathf.RoundToInt(bonus * 100f)}%";
                                comboBonusText2 = $"Attack Range · Move Speed +{bonus * 100f * PlayerController.ComboReachShare:0.#}%";
                            }
                            else
                            {
                                comboBonusText = $"공격력·공격 속도·경험치 +{Mathf.RoundToInt(bonus * 100f)}%";
                                comboBonusText2 = $"공격 범위·이동 속도 +{bonus * 100f * PlayerController.ComboReachShare:0.#}%";
                            }
                        }
                        Text(new Rect(right - boxW, y2 + 66 * scale, boxW, 22 * scale), comboBonusText, comboSmall,
                            new Color(c.r, c.g, c.b, 0.85f));
                        Text(new Rect(right - boxW, y2 + 88 * scale, boxW, 22 * scale),
                            comboBonusText2, comboSmall, new Color(c.r, c.g, c.b, 0.85f));
                    }
                }
            }
            float shatterAge = now - shatterAt;
            if (shatterAge >= 0f && shatterAge < 0.8f) DrawComboShatter(right, cy, boxW, shatterAge);

            float py = cy + 150 * scale;

            if (SpeedTier(g.Player) >= 1 && rollingDamage >= 1f)
            {
                comboSmall.fontSize = Px(16f * scale);
                Text(new Rect(right - 400 * scale, py, 400 * scale, 22 * scale), Loc.T("초당 피해", "DPS"), comboSmall, new Color(1f, 1f, 1f, 0.6f));
                comboSmall.fontSize = Px(36f * scale);
                int dps = Mathf.RoundToInt(rollingDamage);
                if (dps != dpsValue) { dpsValue = dps; dpsText = dps.ToString("N0"); }
                Outlined(new Rect(right - 400 * scale, py + 22 * scale, 400 * scale, 44 * scale), dpsText,
                    comboSmall, new Color(1f, 0.9f, 0.6f), Outline, 2f * scale);
            }
        }

        // DrawCombo's strings, rebuilt only when their numbers change (the bonus lines also on a language change).
        int comboTextValue = -1, dpsValue = -1, shatterTextValue = -1, eCooldownValue = -1, comboBonusVersion = -1;
        float comboBonusValue = -1f;
        string comboText, comboBonusText, comboBonusText2, dpsText, shatterText, eCooldownText;
        readonly GUIContent measureContent = new GUIContent();

        /// <summary>The combo breaking: a crack, the number splits into two halves that part and fall, shards fly off.</summary>
        void DrawComboShatter(float right, float cy, float boxW, float age)
        {
            int tier = ComboTier(shatterValue);
            Color c = ComboColors[tier];
            float a = 1f - Mathf.Clamp01(age / 0.8f);
            float px = 70f * ComboScale(tier) * scale;
            comboStyle.fontSize = Px(px);
            float h = px * 1.3f;
            var r = new Rect(right - boxW, cy - h / 2f, boxW, h);
            if (shatterValue != shatterTextValue) { shatterTextValue = shatterValue; shatterText = shatterValue.ToString(); }
            string text = shatterText;
            measureContent.text = text;
            float tw = comboStyle.CalcSize(measureContent).x;
            float fall = 900f * scale * age * age, spread = 70f * scale * age;
            GUI.BeginGroup(new Rect(r.x - spread * 0.4f, r.y - spread * 0.5f + fall * 0.6f, boxW, h / 2f));
            Outlined(new Rect(0f, 0f, boxW, h), text, comboStyle, WithA(c, a), WithA(Outline, a), 2.5f * scale);
            GUI.EndGroup();
            GUI.BeginGroup(new Rect(r.x + spread * 0.5f, r.y + h / 2f + spread * 0.3f + fall, boxW, h / 2f));
            Outlined(new Rect(0f, -h / 2f, boxW, h), text, comboStyle, WithA(c, a), WithA(Outline, a), 2.5f * scale);
            GUI.EndGroup();
            if (age < 0.12f)
            {
                float ca = 1f - age / 0.12f;
                Line(new Vector2(right - tw - 8 * scale, cy - 4 * scale), new Vector2(right - tw * 0.45f, cy + 5 * scale), 3f * scale, new Color(1f, 1f, 1f, ca));
                Line(new Vector2(right - tw * 0.45f, cy + 5 * scale), new Vector2(right + 8 * scale, cy - 3 * scale), 3f * scale, new Color(1f, 1f, 1f, ca));
            }
            for (int i = 0; i < 12; i++)
            {
                float h1 = Hash(i, 21), h2 = Hash(i, 22), h3 = Hash(i, 23);
                var v = new Vector2((h1 - 0.5f) * 520f, -(160f + 320f * h2)) * scale;
                var p = new Vector2(right - tw * (0.1f + 0.8f * h3), cy) + v * age + new Vector2(0f, 800f * scale * age * age);
                Diamond(p, (3f + 4f * h2) * scale * (0.4f + 0.6f * a), WithA(Color.Lerp(c, Color.white, 0.5f), a));
            }
        }

        Item eItem;
        ESkillEffect eItemOf;

        /// <summary>
        /// Bottom centre (§9): the held E skill — its item picture on a round plate, a cooldown ring filling clockwise
        /// (<see cref="ESkillEffect.CooldownProgress"/>) with the seconds left, a gold rim and a pop + ring when it comes
        /// ready, and the key badge.
        /// </summary>
        void DrawESkill(PlayerController p)
        {
            var skill = p.ESkill;
            if (skill == null) return;
            if (eItemOf != skill)
            {
                eItemOf = skill;
                eItem = null;
                for (int i = p.Items.Count - 1; i >= 0 && eItem == null; i--)
                    if (p.Items[i].effectId == skill.Id || (p.Items[i].kind == ItemKind.ESkill && p.Items[i].id == skill.Id)) eItem = p.Items[i];
            }
            float now = Time.unscaledTime;
            bool ready = skill.Ready;
            float readyAge = now - eReadyAt;
            float R = 32f * scale * (ready && readyAge < 0.25f ? 1f + 0.25f * (1f - readyAge / 0.25f) : 1f);
            var c = new Vector2(Screen.width / 2f, Screen.height - 44f * scale);   // just under the boss bar (its bottom is 82 px up)
            var dim = new Color(0.35f, 0.32f, 0.28f);
            Disc(c, R + 6f * scale, new Color(0f, 0f, 0f, 0.75f));
            Disc(c, R + 1f * scale, ready ? Gold : dim);
            Disc(c, R - 1f * scale, new Color(0.04f, 0.04f, 0.05f, 0.95f));
            float side = R * 1.3f;
            var icon = new Rect(c.x - side / 2f, c.y - side / 2f, side, side);
            if (eItem != null && eItem.Icon != null)
            {
                var old = GUI.color;
                GUI.color = ready ? Color.white : new Color(0.42f, 0.42f, 0.45f, 1f);
                GUI.DrawTexture(icon, eItem.Icon, ScaleMode.ScaleToFit);
                GUI.color = old;
            }
            else Diamond(c, R * 0.42f, ready ? Gold : dim);
            Arc(c, R + 3f * scale, 4f * scale, skill.CooldownProgress, ready ? Gold : new Color(0.55f, 0.85f, 1f), new Color(0.1f, 0.1f, 0.12f, 0.9f));
            eStyle ??= new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            if (!ready)
            {
                eStyle.fontSize = Px(26f * scale);
                int left = Mathf.CeilToInt(skill.CooldownLeft);
                if (left != eCooldownValue) { eCooldownValue = left; eCooldownText = left.ToString(); }
                Outlined(new Rect(c.x - R, c.y - R, 2f * R, 2f * R), eCooldownText, eStyle, Color.white, Outline, 2f * scale);
            }
            else
            {
                float glow = 0.25f + 0.2f * Mathf.Sin(now * 4f);
                Arc(c, R + 8f * scale, 2f * scale, 1f, new Color(Gold.r, Gold.g, Gold.b, glow), Color.clear);
                if (readyAge >= 0f && readyAge < 0.45f)
                    Arc(c, R + 6f * scale + 34f * scale * readyAge / 0.45f, 3f * scale, 1f, new Color(1f, 0.95f, 0.75f, 1f - readyAge / 0.45f), Color.clear);
            }
            // Key badge, lower right of the plate.
            var kb = new Rect(c.x + R * 0.5f, c.y + R * 0.2f, 24 * scale, 24 * scale);
            Fill(kb, new Color(0.05f, 0.045f, 0.05f, 0.95f));
            Frame(kb, Mathf.Max(1f, 1.5f * scale), ready ? Gold : dim);
            eStyle.fontSize = Px(15f * scale);
            Text(kb, "E", eStyle, ready ? new Color(1f, 0.95f, 0.85f) : new Color(0.7f, 0.68f, 0.64f));
        }

        static Texture2D disc;

        /// <summary>A filled anti-aliased circle.</summary>
        static void Disc(Vector2 center, float radius, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (disc == null)
            {
                const int N = 64;
                disc = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Disc" };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x + 0.5f - N / 2f, dy = y + 0.5f - N / 2f;
                    float a = Mathf.Clamp01(N / 2f - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
                disc.SetPixels32(px);
                disc.Apply();
            }
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), disc, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        /// <summary>A ring of short segments clockwise from the top: the first <paramref name="frac"/> lit, the rest <paramref name="off"/>.</summary>
        static void Arc(Vector2 center, float radius, float thick, float frac, Color on, Color off)
        {
            if (Event.current.type != EventType.Repaint) return;
            const int N = 48;
            float seg = 2f * Mathf.PI * radius / N * 1.08f;
            var m = GUI.matrix;
            for (int i = 0; i < N; i++)
            {
                float t = (i + 0.5f) / N;
                bool lit = t <= frac;
                if (!lit && off.a <= 0f) continue;
                float ang = -90f + 360f * t;
                var p = center + new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad)) * radius;
                GUIUtility.RotateAroundPivot(ang + 90f, p);
                Fill(new Rect(p.x - seg / 2f, p.y - thick / 2f, seg, thick), lit ? on : off);
                GUI.matrix = m;
            }
        }

        /// <summary>
        /// Practice ▸ T: every item as an icon (grouped by grade), click to give it to the King right away; the King's
        /// stats beside it. Hover an icon for what it does. Reset forgets every item; the base switches between the
        /// classic King and the endless mode's weak starting King.
        /// </summary>
        void DrawItemTestPanel(PracticeArena arena, PlayerController p)
        {
            var e = Event.current;
            Vector2 mouse = e.mousePosition;
            float pw = 1560 * scale, ph = 820 * scale;
            var panel = new Rect((Screen.width - pw) / 2f, (Screen.height - ph) / 2f, pw, ph);
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.45f));
            Fill(new Rect(panel.x - 2 * scale, panel.y - 2 * scale, panel.width + 4 * scale, panel.height + 4 * scale), new Color(Gold.r, Gold.g, Gold.b, 0.8f));
            Fill(panel, new Color(0.05f, 0.045f, 0.05f, 0.97f));
            Text(new Rect(panel.x + 20 * scale, panel.y + 12 * scale, 600 * scale, 40 * scale), Loc.T("아이템 테스트  —  클릭하면 바로 적용", "Item Test  —  click to apply instantly"), label, Gold);

            // Buttons: reset, base, close.
            bool Button(Rect r, string text)
            {
                bool hot = r.Contains(mouse);
                Fill(r, hot ? new Color(Gold.r, Gold.g, Gold.b, 0.9f) : new Color(1f, 1f, 1f, 0.1f));
                Text(r, text, new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(17 * scale) },
                    hot ? new Color(0.08f, 0.06f, 0.05f) : new Color(0.9f, 0.88f, 0.8f));
                if (e.type == EventType.MouseDown && hot) { e.Use(); return true; }
                return false;
            }
            float bw = 200 * scale, bh = 40 * scale, by = panel.y + 12 * scale;
            if (Button(new Rect(panel.xMax - 3 * (bw + 12 * scale), by, bw, bh), Loc.T("아이템 초기화", "Reset Items"))) arena.ResetItems();
            if (Button(new Rect(panel.xMax - 2 * (bw + 12 * scale), by, bw, bh),
                    arena.EndlessBase ? Loc.T("기본: 무쌍 모드 시작", "Base: Musou start") : Loc.T("기본: 일반 모드", "Base: Normal Mode"))) arena.ToggleBase();
            if (Button(new Rect(panel.xMax - (bw + 12 * scale), by, bw, bh), Loc.T("닫기  (T)", "Close  (T)"))) arena.ToggleItemPanel();

            // The items, a row per grade (wrapping), with how many the King holds.
            float cell = 66 * scale, icon = 54 * scale, gx = panel.x + 20 * scale, gw = 860 * scale;
            float y = panel.y + 66 * scale;
            int cols = Mathf.FloorToInt(gw / cell);
            Item hover = null;
            var counts = practiceCounts;
            counts.Clear();
            foreach (var it in p.Items) counts[it] = counts.TryGetValue(it, out int c) ? c + 1 : 1;
            practiceCountStyle ??= new GUIStyle(small) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
            practiceCountStyle.fontSize = Mathf.RoundToInt(14 * scale);
            var countStyle = practiceCountStyle;
            for (int g = 0; g < 4; g++)
            {
                var grade = (UpgradeGrade)g;
                Color gc = GradeColor(grade);
                Text(new Rect(gx, y, 200 * scale, 24 * scale), Upgrades.GradeName(grade), new GUIStyle(small) { fontSize = Mathf.RoundToInt(16 * scale), fontStyle = FontStyle.Bold },
                    gc);
                y += 26 * scale;
                int i = 0;
                foreach (var it in ItemCatalog.All)
                {
                    if (it.grade != grade) continue;
                    var r = new Rect(gx + (i % cols) * cell, y + (i / cols) * cell, icon, icon);
                    bool usable = ItemCatalog.Offerable(it, p);
                    bool hot = r.Contains(mouse);
                    if (hot) hover = it;
                    Fill(new Rect(r.x - 2 * scale, r.y - 2 * scale, r.width + 4 * scale, r.height + 4 * scale),
                        hot ? Color.white : it.IsSpecial ? Gold : new Color(gc.r * 0.8f, gc.g * 0.8f, gc.b * 0.8f));
                    Fill(r, new Color(0.02f, 0.02f, 0.025f));
                    var old = GUI.color;
                    GUI.color = usable ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                    if (it.Icon != null) GUI.DrawTexture(r, it.Icon, ScaleMode.ScaleToFit);
                    GUI.color = old;
                    if (counts.TryGetValue(it, out int n))
                        Text(new Rect(r.x, r.y, r.width - 3 * scale, r.height - 1 * scale), it.IsSpecial ? Loc.T("보유", "Held") : $"×{n}", countStyle, new Color(1f, 0.95f, 0.6f));
                    if (hot && e.type == EventType.MouseDown) { if (usable) arena.GiveItem(it); e.Use(); }
                    i++;
                }
                y += Mathf.CeilToInt(i / (float)cols) * cell + 6 * scale;
            }
            var held = practiceHeld;
            held.Clear();
            held.Append(Loc.T("보유 조합  ", "Held build  "));
            if (p.Items.Count == 0) held.Append(Loc.T("없음", "None"));
            else
                for (int i = 0; i < p.Items.Count; i++)
                {
                    if (i > 0) held.Append(" · ");
                    held.Append(p.Items[i].name);
                }
            Text(new Rect(gx, panel.yMax - 64 * scale, gw, 52 * scale), held.ToString(),
                new GUIStyle(small) { alignment = TextAnchor.UpperLeft, wordWrap = true, fontSize = Mathf.RoundToInt(16 * scale) }, Gold);

            // The King's stats on the right.
            DrawStats(p, new Rect(panel.x + gw + 50 * scale, panel.y + 66 * scale, panel.xMax - (panel.x + gw + 70 * scale), 0f));

            if (hover != null)
            {
                string reason = p.Items.Contains(hover) ? Loc.T("이미 보유", "Already held") :
                    ItemCatalog.HoldsCore(p, ItemCatalog.CoreOf(hover)) ? Loc.T("같은 버튼 핵심 보유", "Holds a core on the same button") :
                    !ItemCatalog.Offerable(hover, p) ? Loc.T("현재 조합에 획득 불가", "Not obtainable with this build") :
                    hover.kind == ItemKind.ESkill && p.ESkill != null ? Loc.T("E 스킬 교체", "Replaces the E skill") : Loc.T("장착 가능", "Can equip");
                DrawTooltip(ItemSummary(hover, p) + "\n" + reason, mouse);
            }
        }

        /// <summary>An item's name, grade and what it does (effects with before → after, or a special's description).</summary>
        static string ItemSummary(Item it, PlayerController p)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"[{it.GradeName}{(it.IsSpecial ? Loc.T(" · 특수", " · Special") : "")}] {it.name}\n");
            if (it.IsSpecial) sb.Append(it.desc);
            else
                foreach (var fx in it.effects)
                    sb.Append($"{Upgrades.Def(fx.kind).title} {Upgrades.Arrows(fx)}   {Upgrades.Preview(p.Stats, fx)}\n");
            return sb.ToString().TrimEnd();
        }

        void DrawPracticePanel()
        {
            var arena = PracticeArena.Instance;
            if (arena == null) return;
            if (arena.AreaMenuOpen)
            {
                DrawAreaMenu(arena);
                return;
            }
            if (arena.ItemPanelOpen)
            {
                DrawItemTestPanel(arena, GameManager.Instance.Player);
                return;
            }
            var g = GameManager.Instance;
            if (arena.Current == PracticeArena.Area.Motion) DrawMotionLabels(arena, g);

            bool en = Loc.En;
            string OnOff(bool on) => on ? Loc.T("켜짐", "On") : Loc.T("꺼짐", "Off");
            var rows = new System.Collections.Generic.List<string>();
            switch (arena.Current)
            {
                case PracticeArena.Area.Sparring:
                    rows.Add(Loc.T("1-5   폰 / 나이트 / 비숍 / 룩 / 퀸 소환", "1-5   Spawn Pawn / Knight / Bishop / Rook / Queen"));
                    rows.Add(en ? $"E     Spawn: {(arena.SpawnDark ? "Dark" : "Normal")}" : $"E     소환: {(arena.SpawnDark ? "다크" : "일반")}");
                    rows.Add(Loc.T("X     기물 제거", "X     Remove pieces"));
                    break;
                case PracticeArena.Area.Boss:
                    rows.Add(Loc.T("6     체스메가트론 다시 소환     8  2페이즈", "6     Respawn Chess Megatron     8  Phase 2"));
                    rows.Add(en ? $"7     Boss next pattern: {arena.MegatronPatternName}" : $"7     보스 다음 패턴: {arena.MegatronPatternName}");
                    rows.Add(en ? $"F1-F4 Ranged Counter: {AttackStyles.RangedCounters[arena.BossRangedPreviewIndex].Title} (default #2)"
                        : $"F1-F4 원거리 반격: {AttackStyles.RangedCounters[arena.BossRangedPreviewIndex].Title} (기본 2안)");
                    rows.Add(en ? $"F5-F8 Close Counter: {AttackStyles.CloseCounters[arena.BossClosePreviewIndex >= 0 ? arena.BossClosePreviewIndex : 2].Title} (default #3)"
                        : $"F5-F8 근거리 반격: {AttackStyles.CloseCounters[arena.BossClosePreviewIndex >= 0 ? arena.BossClosePreviewIndex : 2].Title} (기본 3안)");
                    break;
                case PracticeArena.Area.Items:
                    rows.Add(Loc.T("T 아이템 창   1-5 적 소환   X 적 제거", "T Item panel   1-5 Spawn enemies   X Remove enemies"));
                    rows.Add(Loc.T("우클릭 공전탄환 차징", "Right-click: charge Orbiting Rounds"));
                    rows.Add(en ? $"F5-F7 Build presets (melee/rounds/heavy)   F8 at {arena.PresetMinute} min"
                        : $"F5-F7 빌드 프리셋 (근접/탄환/강공격)   F8 시점 {arena.PresetMinute}분");
                    if (arena.PresetLabel.Length > 0) rows.Add($"      {arena.PresetLabel}");
                    rows.Add(en ? $"R Reset DPS meter   {PracticeArena.MeterSeconds}s avg {arena.MeterDps:0}/s · peak {arena.MeterPeak:0}"
                        : $"R 화력 측정 초기화   {PracticeArena.MeterSeconds}초 평균 {arena.MeterDps:0}/초 · 최고 {arena.MeterPeak:0}");
                    rows.Add(en ? $"      Total {arena.MeterTotal:0} / {arena.MeterSecondsRunning:0}s (all targets)"
                        : $"      누적 {arena.MeterTotal:0} / {arena.MeterSecondsRunning:0}초 (모든 대상 합)");
                    break;
                case PracticeArena.Area.Motion:
                    rows.Add(Loc.T("1-3   모션 선택     우클릭/K  강공격", "1-3   Pick motion     Right-click/K  Heavy Attack"));
                    rows.Add($"{PracticeArena.MotionNames[arena.MotionIndex]}: {PracticeArena.MotionDetails[arena.MotionIndex]}");
                    break;
            }
            rows.Add(Loc.T("C     구역 초기화", "C     Reset area"));
            rows.Add(en ? $"G     Invincible: {OnOff(arena.Invincible)}" : $"G     무적: {OnOff(arena.Invincible)}");
            rows.Add(en ? $"I     Infinite Stamina: {OnOff(arena.InfiniteStamina)}" : $"I     무한 기력: {OnOff(arena.InfiniteStamina)}");
            rows.Add(en ? $"H     Hit stop: {OnOff(g.HitStopEnabled)}" : $"H     히트스톱: {OnOff(g.HitStopEnabled)}");
            rows.Add(en ? $"V     Show board slots: {OnOff(arena.SlotViewOn)}" : $"V     체스판 슬롯 표시: {OnOff(arena.SlotViewOn)}");

            float w = 520 * scale, x = Screen.width - w - 24 * scale, y = 24 * scale, line = 26 * scale;
            Fill(new Rect(x, y, w, (rows.Count + 2.8f) * line + 16 * scale), new Color(0f, 0f, 0f, 0.6f));
            x += 14 * scale;
            y += 8 * scale;
            Text(new Rect(x, y, w, line), en ? $"Training Ground  —  {PracticeArena.AreaNames[(int)arena.Current]}" : $"훈련소  —  {PracticeArena.AreaNames[(int)arena.Current]}", label, Gold);
            y += line * 1.2f;
            var row = new GUIStyle(label) { fontStyle = FontStyle.Normal };
            Text(new Rect(x, y, w, line), Loc.T("B     구역 이동", "B     Change area"), row, new Color(1f, 0.92f, 0.65f));
            y += line * 1.4f;
            foreach (var r in rows)
            {
                Text(new Rect(x, y, w, line), r, row, new Color(0.85f, 0.82f, 0.75f));
                y += line;
            }
        }

        /// <summary>Training ground ▸ B: a card per area; click one (or press its number) to travel there.</summary>
        void DrawAreaMenu(PracticeArena arena)
        {
            var e = Event.current;
            Vector2 mouse = e.mousePosition;
            int n = PracticeArena.AreaNames.Length;
            float cw = 520 * scale, ch = 92 * scale, gap = 14 * scale;
            float ph = 90 * scale + n * (ch + gap) + 40 * scale, pw = cw + 60 * scale;
            var panel = new Rect((Screen.width - pw) / 2f, (Screen.height - ph) / 2f, pw, ph);
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.5f));
            Fill(new Rect(panel.x - 2 * scale, panel.y - 2 * scale, panel.width + 4 * scale, panel.height + 4 * scale), new Color(Gold.r, Gold.g, Gold.b, 0.8f));
            Fill(panel, new Color(0.05f, 0.045f, 0.05f, 0.97f));
            Text(new Rect(panel.x, panel.y + 16 * scale, panel.width, 40 * scale), Loc.T("훈련소  —  어디로 갈까요?", "Training Ground  —  Where to?"), mid, Gold);

            var nameStyle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(26 * scale) };
            var lineStyle = new GUIStyle(small) { fontSize = Mathf.RoundToInt(17 * scale) };
            float y = panel.y + 80 * scale;
            for (int i = 0; i < n; i++)
            {
                var card = new Rect(panel.x + 30 * scale, y, cw, ch);
                bool here = (int)arena.Current == i, hot = card.Contains(mouse);
                Fill(card, hot ? new Color(0.20f, 0.15f, 0.07f, 0.95f) : new Color(1f, 1f, 1f, 0.06f));
                Frame(card, Mathf.Max(1f, (hot || here ? 2.5f : 1.5f) * scale), new Color(Gold.r, Gold.g, Gold.b, hot || here ? 1f : 0.35f));
                Text(new Rect(card.x + 20 * scale, card.y + 12 * scale, cw - 40 * scale, 36 * scale),
                    $"{i + 1}   {PracticeArena.AreaNames[i]}{(here ? Loc.T("   · 현재 위치", "   · You are here") : "")}", nameStyle, hot ? new Color(1f, 0.95f, 0.85f) : new Color(0.85f, 0.82f, 0.75f));
                Text(new Rect(card.x + 52 * scale, card.y + 52 * scale, cw - 72 * scale, 28 * scale), PracticeArena.AreaLines[i], lineStyle,
                    new Color(Gold.r, Gold.g, Gold.b, hot ? 1f : 0.7f));
                if (hot && e.type == EventType.MouseDown) { arena.GoTo((PracticeArena.Area)i); e.Use(); return; }
                y += ch + gap;
            }
            Text(new Rect(panel.x, panel.yMax - 36 * scale, panel.width, 28 * scale), Loc.T("클릭 또는 숫자키로 이동      B  닫기", "Click or press a number to go      B  Close"), lineStyle,
                new Color(1f, 1f, 1f, 0.5f));
        }

        /// <summary>The comparison area: each motion's name over its spot, the chosen one in gold.</summary>
        void DrawMotionLabels(PracticeArena arena, GameManager g)
        {
            if (g.Rig == null || g.Rig.Cam == null) return;
            var style = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(24 * scale) };
            for (int i = 0; i < PracticeArena.MotionNames.Length; i++)
            {
                Vector3 sp = g.Rig.Cam.WorldToScreenPoint(PracticeArena.MotionStation(i) + new Vector3(0f, 3.4f, 2f));
                if (sp.z < 0f) continue;
                var r = new Rect(sp.x - 160 * scale, Screen.height - sp.y - 18 * scale, 320 * scale, 36 * scale);
                Fill(r, new Color(0f, 0f, 0f, 0.6f));
                bool on = arena.MotionIndex == i;
                Text(r, PracticeArena.MotionNames[i] + (on ? Loc.T("  ◀ 킹", "  ◀ King") : ""), style, on ? new Color(1f, 0.85f, 0.45f) : Color.white);
            }
        }

        void DrawJustDodge(GameManager g)
        {
            if (!g.SlowMoActive || SuppressSlowMoTint) return;
            // 무쌍: a blink of slow motion on a huge blow (power feedback, ~0.1 s) is not a perfect dodge — no tint for it.
            if (g.IsEndless && g.SlowMoLength < 0.5f) return;
            // Cool tint + letterbox while time is slowed.
            float a = Mathf.Clamp01(g.SlowMoRemaining / 0.3f);
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.25f, 0.45f, 0.8f, 0.12f * a));
            float bar = 50 * scale * a;
            Fill(new Rect(0, 0, Screen.width, bar), new Color(0, 0, 0, 0.8f));
            Fill(new Rect(0, Screen.height - bar, Screen.width, bar), new Color(0, 0, 0, 0.8f));
        }

        static readonly Color Ember = new Color(1f, 0.45f, 0.2f);   // 무쌍 accent (the normal mode's is Gold)

        GUIStyle Sized(ref GUIStyle cache, GUIStyle basis, float px, TextAnchor anchor)
        {
            cache ??= new GUIStyle(basis);
            cache.alignment = anchor;
            cache.fontSize = Mathf.RoundToInt(px * scale);
            return cache;
        }

        /// <summary>A bar texture whose end caps (texture pixels) keep their proportions at the rect's height; the middle stretches.</summary>
        static void Bar(Rect r, Texture2D tex, float capL, float capR, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            float s = r.height / tex.height, w = tex.width;
            float l = capL * s, rr = capR * s;
            var old = GUI.color;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(new Rect(r.x, r.y, l, r.height), tex, new Rect(0f, 0f, capL / w, 1f));
            GUI.DrawTextureWithTexCoords(new Rect(r.x + l, r.y, r.width - l - rr, r.height), tex, new Rect(capL / w, 0f, 1f - (capL + capR) / w, 1f));
            GUI.DrawTextureWithTexCoords(new Rect(r.xMax - rr, r.y, rr, r.height), tex, new Rect(1f - capR / w, 0f, capR / w, 1f));
            GUI.color = old;
        }

        /// <summary>
        /// Title (laid out at 1080p and scaled by the screen height, hit area = drawn rectangle): the logo top left, the ranking top
        /// right, and in the bottom-left column 게임 시작 / 옵션 / 종료, a separator and the mode switch, over the selected mode's
        /// backdrop (see <see cref="TitleTableau"/>). The mode changes the accent colour and the tint. ←/→ the mode, ↑/↓ the
        /// button, Enter / Start presses it.
        /// </summary>
        void DrawTitle(GameManager g)
        {
            float W = Screen.width, H = Screen.height;
            var e = Event.current;
            // The scene's own mode, not the pending choice: on the frame a switch starts the old title keeps its look
            // (that frame is photographed for the slide).
            bool musou = g.IsEndless;
            Color accent = musou ? Ember : Gold;
            Color skinTint = musou ? new Color(1f, 0.58f, 0.46f) : Color.white;
            bool live = !g.TitleOptions && !g.TitleUpgrades;   // a window over the title takes the mouse
            float fade = Mathf.Clamp01(g.StateTime / 1.0f);
            skinTint.a = fade;

            if (e.type == EventType.Repaint)
            {
                // The mode's tint over the scene, a dark fade from the left edge behind the menu, and a soft vignette.
                Fill(new Rect(0f, 0f, W, H), musou ? new Color(0.9f, 0.3f, 0.08f, 0.10f) : new Color(0.2f, 0.4f, 0.85f, 0.10f));
                if (leftFade == null)
                {
                    // Opaque at the left edge, clear at the right: one smooth ramp (no strip seams).
                    const int N = 128;
                    leftFade = new Texture2D(N, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "LeftFade" };
                    var px = new Color32[N];
                    for (int i = 0; i < N; i++) { float t = i / (N - 1f); px[i] = new Color32(255, 255, 255, (byte)(255f * (1f - t) * (1f - t))); }
                    leftFade.SetPixels32(px);
                    leftFade.Apply();
                }
                var fadeOld = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(new Rect(0f, 0f, W * 0.5f, H), leftFade, ScaleMode.StretchToFill, true);
                GUI.color = fadeOld;
                var old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(-W * 0.1f, -H * 0.1f, W * 1.2f, H * 1.2f), Vignette, ScaleMode.StretchToFill, true);
                GUI.color = old;
            }

            var ivory = new Color(0.95f, 0.92f, 0.85f, fade);
            float M = 96 * scale, colW = 400 * scale;

            // Logo block, left aligned.
            Text(new Rect(M, 84 * scale, 900 * scale, 130 * scale), "K I N G", Sized(ref styleLogo, title, 110, TextAnchor.MiddleLeft), ivory);
            Text(new Rect(M + 4 * scale, 84 * scale + 124 * scale, 700 * scale, 40 * scale), Loc.T("마 지 막   기 물", "L A S T   P I E C E"),
                Sized(ref styleLogoSub, mid, 30, TextAnchor.MiddleLeft), new Color(accent.r, accent.g, accent.b, fade));

            // Column, bottom up: mode switch (64), 28 gap, 종료 / 옵션 / (무쌍: 킹 강화) / 게임 시작 (60 each, 10 apart); bottom edge 96
            // above the screen bottom.
            int buttons = g.TitleButtons;
            float bh = 60 * scale, gap = 10 * scale, swH = 64 * scale, sepGap = 28 * scale;
            float swY = H - M - swH;
            float quitY = swY - sepGap - bh;
            float startY = quitY - (buttons - 1) * (bh + gap);

            // The selected mode: one line about it and the best run, just above 게임 시작.
            bool en = Loc.En;
            string desc = musou
                ? Loc.T("20분  ·  끝없는 흑색 군대  ·  20:00 체스메가트론을 쓰러뜨려라", "20 min  ·  An endless Black Army  ·  Defeat Chess Megatron at 20:00")
                : Loc.T("10 라운드  ·  흑색 군대를 무너뜨려라", "10 Rounds  ·  Crush the Black Army");
            string best = musou
                ? BestRecord.Exists
                    ? BestRecord.Cleared
                        ? en ? $"Best  Cleared {BestRecord.FormatTime(BestRecord.Time)}  ·  Level {BestRecord.Level}  ·  Captures {BestRecord.Kills}"
                            : $"최고 기록  클리어 {BestRecord.FormatTime(BestRecord.Time)}  ·  레벨 {BestRecord.Level}  ·  포획 {BestRecord.Kills}"
                        : en ? $"Best  Survived {BestRecord.FormatTime(BestRecord.Time)}  ·  Level {BestRecord.Level}  ·  Captures {BestRecord.Kills}"
                            : $"최고 기록  {BestRecord.FormatTime(BestRecord.Time)} 생존  ·  레벨 {BestRecord.Level}  ·  포획 {BestRecord.Kills}"
                    : Loc.T("최고 기록  아직 없음", "Best  None yet")
                : NormalRecord.Exists
                    ? en ? $"Best  {NormalRecord.Deaths} deaths  ·  {BestRecord.FormatTime(NormalRecord.Time)}"
                        : $"최고 기록  사망 {NormalRecord.Deaths}회  ·  {BestRecord.FormatTime(NormalRecord.Time)}"
                    : Loc.T("최고 기록  아직 없음", "Best  None yet");
            var infoStyle = Sized(ref styleMenuInfo, small, 16, TextAnchor.MiddleLeft);
            Text(new Rect(M, startY - 58 * scale, colW + 200 * scale, 24 * scale), desc, infoStyle, new Color(0.82f, 0.79f, 0.72f, fade));
            Text(new Rect(M, startY - 34 * scale, colW + 200 * scale, 24 * scale), best, infoStyle, new Color(accent.r, accent.g, accent.b, 0.95f * fade));

            // Buttons: hover (mouse moved) and ↑/↓ move the focus, click or Enter presses.
            string[] labels = g.TitleHasTutorial ? (en ? TitleLabelsNormalEn : TitleLabelsNormalKo)
                : g.TitleHasUpgrades ? (en ? TitleLabelsMusouEn : TitleLabelsMusouKo)
                : en ? TitleLabelsMusouOtherEn : TitleLabelsMusouOtherKo;
            bool moved = e.type == EventType.Repaint && (e.mousePosition - lastMouse).sqrMagnitude > 1f;
            if (e.type == EventType.Repaint) lastMouse = e.mousePosition;
            var btnStyle = Sized(ref styleMenuBtn, mid, 26, TextAnchor.MiddleLeft);
            for (int i = 0; i < labels.Length; i++)
            {
                var b = new Rect(M, startY + i * (bh + gap), colW, bh);
                if (live)
                {
                    if (moved && b.Contains(e.mousePosition) && g.TitleFocus != i) { g.TitleFocus = i; Sfx.Play("UI_Hover"); }
                    if (e.type == EventType.MouseDown && e.button == 0 && b.Contains(e.mousePosition))
                    {
                        e.Use();
                        g.PressTitleButton(i);
                        return;
                    }
                }
                bool on = g.TitleFocus == i;
                if (on && texBtnSelected != null) Bar(b, texBtnSelected, BtnSelectedCapL, BtnCap, skinTint);
                else if (!on && texBtnIdle != null) Bar(b, texBtnIdle, BtnCap, BtnCap, skinTint);
                else
                {
                    Fill(b, on ? new Color(0.17f, 0.14f, 0.1f, 0.92f * fade) : new Color(0.05f, 0.055f, 0.07f, 0.85f * fade));
                    Frame(b, Mathf.Max(1f, (on ? 2.5f : 1.5f) * scale), new Color(accent.r, accent.g, accent.b, (on ? 1f : 0.35f) * fade));
                    if (on) Fill(new Rect(b.x, b.y, 14 * scale, b.height), new Color(accent.r, accent.g, accent.b, fade));
                }
                Text(new Rect(b.x + 52 * scale, b.y, b.width - 52 * scale, b.height), labels[i], btnStyle,
                    on ? new Color(1f, 0.95f, 0.85f, fade) : new Color(0.8f, 0.77f, 0.7f, fade));
                if (g.TitleHasUpgrades && i == 1)
                    Text(new Rect(b.x, b.y, b.width - 24 * scale, b.height), en ? $"Coins {MetaProgress.Coins:N0}" : $"코인 {MetaProgress.Coins:N0}", Sized(ref styleMenuCoins, small, 17, TextAnchor.MiddleRight),
                        new Color(1f, 0.85f, 0.4f, fade));
            }

            // Separator in the gap above the mode switch (the whole picture at the column width: same proportions).
            float sepBottom = quitY + bh;
            if (texSeparator != null)
            {
                float sh = Mathf.Min(sepGap, colW * texSeparator.height / texSeparator.width);
                if (e.type == EventType.Repaint)
                {
                    var old = GUI.color;
                    GUI.color = skinTint;
                    GUI.DrawTexture(new Rect(M, sepBottom + (sepGap - sh) / 2f, colW, sh), texSeparator, ScaleMode.StretchToFill, true);
                    GUI.color = old;
                }
            }
            else Fill(new Rect(M, sepBottom + sepGap / 2f, colW, Mathf.Max(1f, 2 * scale)), new Color(accent.r, accent.g, accent.b, 0.5f * fade));

            // Mode switch: click toggles (←/→ in GameManager).
            var sw = new Rect(M, swY, colW, swH);
            if (live && e.type == EventType.MouseDown && e.button == 0 && sw.Contains(e.mousePosition))
            {
                g.TitleChoice = 1 - g.TitleChoice;
                Sfx.Play("UI_Hover");
                e.Use();
                return;
            }
            if (texModeSwitch != null) Bar(sw, texModeSwitch, ModeSwitchCap, ModeSwitchCap, skinTint);
            else
            {
                Fill(sw, new Color(0.05f, 0.055f, 0.07f, 0.88f * fade));
                Frame(sw, Mathf.Max(1f, 2f * scale), new Color(accent.r, accent.g, accent.b, 0.7f * fade));
            }
            string modeName = musou ? Loc.T("무쌍 모드", "Musou Mode") : Loc.T("일반 모드", "Normal Mode");
            var swStyle = Sized(ref styleOptBtn, mid, 24, TextAnchor.MiddleCenter);
            Text(sw, texModeSwitch != null ? modeName : $"<   {modeName}   >", swStyle, new Color(accent.r, accent.g, accent.b, fade));

            // Hint, bottom right.
            Text(new Rect(W - M - 760 * scale, H - M - 28 * scale, 760 * scale, 28 * scale), Loc.T("↑ ↓  선택      ← →  모드      ENTER / START  시작", "↑ ↓  Select      ← →  Mode      ENTER / START  Start"),
                Sized(ref styleMenuHint, small, 18, TextAnchor.MiddleRight), new Color(1f, 1f, 1f, 0.5f * fade));

            DrawOnlineRanking(OnlineBoard.For(musou), musou, new Rect(W - (96 + 380) * scale, 84 * scale, 380 * scale, 0f), fade);

            if (g.TitleOptions) DrawTitleOptions(g);
            if (g.TitleUpgrades) DrawKingUpgrades(g);
        }

        // ---------------------------------------------------------------- king upgrades (무쌍 title ▸ 킹 강화, design doc §15.2)

        int upFocus;          // focused tile (MetaProgress.Count: the close button)
        int upDetail;         // tile shown in the detail panel (the last focused one)
        bool upOpen;
        int upFlashRow = -1;
        float upFlashAt = -10f;
        Vector2 upLastMouse;
        bool upFlashOk;

        const int UpCols = 5;
        int UpTiles => MetaProgress.Count;
        int UpClose => MetaProgress.Count;

        void BuyKingUpgrade(int tile)
        {
            bool ok = MetaProgress.Buy((MetaProgress.Upgrade)tile);
            upFlashRow = tile;
            upFlashAt = Time.unscaledTime;
            upFlashOk = ok;
            Sfx.Play(ok ? "UI_Title_Start" : "UI_Back");
        }

        void CloseKingUpgrades(GameManager g)
        {
            Sfx.Play("UI_Back");
            g.TitleUpgrades = false;
        }

        void FocusUpgrade(int i)
        {
            if (i == upFocus) return;
            upFocus = i;
            if (i < UpTiles) upDetail = i;
            Sfx.Play("UI_Hover");
        }

        /// <summary>
        /// Keyboard / pad for 킹 강화: arrows walk the tile grid (↓ past the last row, or ↑ from the first, reaches 닫기),
        /// Enter / A buys the focused tile's next rank (or closes on 닫기), Esc / B closes.
        /// </summary>
        void UpdateKingUpgradesInput(GameManager g)
        {
            if (g.State != GameManager.GameState.Title || !g.TitleUpgrades) { upOpen = false; return; }
            if (!upOpen) { upOpen = true; upFocus = upDetail = 0; return; }   // the press that opened it does nothing more
            if (GameInput.Back) { CloseKingUpgrades(g); return; }
            int h = GameInput.MenuStep, v = GameInput.MenuVStep;
            if (upFocus == UpClose)
            {
                if (v != 0) FocusUpgrade(upDetail);
            }
            else if (h != 0)
            {
                int row = upFocus / UpCols, rowStart = row * UpCols, rowLen = Mathf.Min(UpCols, UpTiles - rowStart);
                FocusUpgrade(rowStart + (upFocus - rowStart + h + rowLen) % rowLen);
            }
            else if (v != 0)
            {
                int next = upFocus + v * UpCols;
                int lastRow = (UpTiles - 1) / UpCols;
                if (next < 0) next = UpClose;                                         // ↑ from the top row: 닫기
                else if (next >= UpTiles) next = upFocus / UpCols < lastRow ? UpTiles - 1 : UpClose;
                FocusUpgrade(next);
            }
            if (GameInput.Confirm)
            {
                if (upFocus == UpClose) CloseKingUpgrades(g);
                else BuyKingUpgrade(upFocus);
            }
        }

        /// <summary>
        /// 킹 강화 (§15.2), laid out like a survivors-style power-up shop: coins top right, a grid of upgrade tiles (name,
        /// icon from Resources/UpgradeIcons, rank pips), and below it a detail panel for the focused tile — big icon, name,
        /// what it does, current → next bonus, the next rank's cost and the 강화 button — then 닫기. Mouse: a click selects a
        /// tile (hovering only highlights it, so the selection survives the trip across other tiles to the 강화 button),
        /// double-click or 강화 buys. Keys and pad: see <see cref="UpdateKingUpgradesInput"/>. Bought ranks apply from the
        /// next run.
        /// </summary>
        void DrawKingUpgrades(GameManager g)
        {
            float W = Screen.width, H = Screen.height;
            var e = Event.current;
            Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.62f));
            float pw = 1180 * scale, ph = 1000 * scale;
            var panel = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
            Skin(panel, skinFramePanel, new Color(0.025f, 0.03f, 0.04f, 0.94f));
            Text(new Rect(0, panel.y + 34 * scale, W, 50 * scale), Loc.T("킹 강화", "King Upgrades"), mid, Color.white);
            Text(new Rect(0, panel.y + 84 * scale, W, 26 * scale), Loc.T("방향키  선택      Enter / A  강화      Esc / B  닫기      강화는 다음 무쌍부터 적용됩니다",
                    "Arrows  Select      Enter / A  Upgrade      Esc / B  Close      Upgrades apply from your next Musou run"),
                Sized(ref styleOptHint, small, 15, TextAnchor.MiddleCenter), new Color(1f, 1f, 1f, 0.45f));

            // Coins held, top right.
            int coins = MetaProgress.Coins;
            var coinStyle = Sized(ref styleUpCoins, label, 24, TextAnchor.MiddleRight);
            var coinRect = new Rect(panel.xMax - 380 * scale, panel.y + 40 * scale, 320 * scale, 40 * scale);
            Text(coinRect, $"{coins:N0}", coinStyle, new Color(1f, 0.86f, 0.42f));
            float cw = coinStyle.CalcSize(new GUIContent($"{coins:N0}")).x;
            CoinDisc(new Vector2(coinRect.xMax - cw - 20 * scale, coinRect.center.y), 11 * scale);
            Text(new Rect(coinRect.x - 200 * scale, coinRect.y, coinRect.xMax - cw - 36 * scale - (coinRect.x - 200 * scale), coinRect.height), Loc.T("보유 코인", "Coins"),
                Sized(ref styleUpCost, small, 18, TextAnchor.MiddleRight), new Color(0.85f, 0.82f, 0.75f));

            // Its own last mouse position: the title under it has already taken this frame's.
            bool moved = e.type == EventType.Repaint && (e.mousePosition - upLastMouse).sqrMagnitude > 1f;
            if (e.type == EventType.Repaint) upLastMouse = e.mousePosition;
            float now = Time.unscaledTime;

            // ---- tile grid
            float tw = 196 * scale, th = 168 * scale, gap = 16 * scale;
            float gridW = UpCols * tw + (UpCols - 1) * gap;
            float gx = panel.center.x - gridW / 2f, gy = panel.y + 126 * scale;
            int rows = (UpTiles + UpCols - 1) / UpCols;
            var tileName = Sized(ref styleUpName, label, 18, TextAnchor.MiddleCenter);
            for (int i = 0; i < UpTiles; i++)
            {
                var u = (MetaProgress.Upgrade)i;
                var def = MetaProgress.Defs[i];
                int rank = MetaProgress.Rank(u), cost = MetaProgress.Cost(u);
                bool maxed = cost < 0, afford = !maxed && coins >= cost;
                int col = i % UpCols, row = i / UpCols;
                // A short last row is centred under the full ones.
                int inRow = Mathf.Min(UpCols, UpTiles - row * UpCols);
                float rowX = panel.center.x - (inRow * tw + (inRow - 1) * gap) / 2f;
                var tile = new Rect(rowX + col * (tw + gap), gy + row * (th + gap), tw, th);
                bool hover = tile.Contains(e.mousePosition);
                if (e.type == EventType.MouseDown && e.button == 0 && tile.Contains(e.mousePosition))
                {
                    e.Use();
                    FocusUpgrade(i);
                    if (e.clickCount >= 2) BuyKingUpgrade(i);
                }
                bool on = upFocus == i;
                Fill(tile, maxed ? new Color(0.2f, 0.15f, 0.05f, 0.92f) : on ? new Color(0.13f, 0.11f, 0.07f, 0.95f)
                    : hover ? new Color(0.085f, 0.085f, 0.085f, 0.94f) : new Color(0.055f, 0.06f, 0.07f, 0.92f));
                Frame(tile, (on ? 3f : 1.5f) * scale, on ? Gold : maxed ? new Color(Gold.r, Gold.g, Gold.b, 0.65f)
                    : new Color(1f, 1f, 1f, hover ? 0.42f : 0.16f));
                float flash = upFlashRow == i ? Mathf.Clamp01(1f - (now - upFlashAt) / 0.45f) : 0f;
                if (flash > 0f) Fill(tile, upFlashOk ? new Color(1f, 0.85f, 0.4f, 0.4f * flash) : new Color(0.9f, 0.15f, 0.1f, 0.35f * flash));

                Text(new Rect(tile.x, tile.y + 6 * scale, tile.width, 28 * scale), def.name, tileName,
                    maxed || afford ? Gold : new Color(0.8f, 0.76f, 0.68f));
                float isz = 92 * scale;
                var iconRect = new Rect(tile.center.x - isz / 2f, tile.y + 38 * scale, isz, isz);
                var icon = MetaProgress.Icon(u);
                if (icon != null && e.type == EventType.Repaint)
                    GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit, true, 0f, afford || maxed ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f), 0f, 6f * scale);
                RankPips(new Vector2(tile.center.x, tile.yMax - 20 * scale), def.maxRank, rank, 14 * scale, 5 * scale);
                if (maxed) Text(new Rect(tile.xMax - 58 * scale, tile.y + 38 * scale, 50 * scale, 22 * scale), "MAX",
                    Sized(ref styleUpBtn, label, 15, TextAnchor.MiddleCenter), new Color(1f, 0.86f, 0.42f));
            }

            // ---- detail panel (the focused tile, or the last one when 닫기 is focused)
            var du = (MetaProgress.Upgrade)upDetail;
            var dd = MetaProgress.Defs[upDetail];
            int dRank = MetaProgress.Rank(du), dCost = MetaProgress.Cost(du);
            bool dMax = dCost < 0, dAfford = !dMax && coins >= dCost;
            var detail = new Rect(gx, gy + rows * th + (rows - 1) * gap + 22 * scale, gridW, 196 * scale);
            Fill(detail, new Color(0.04f, 0.045f, 0.055f, 0.95f));
            Frame(detail, 2f * scale, new Color(Gold.r, Gold.g, Gold.b, 0.55f));
            float dflash = upFlashRow == upDetail ? Mathf.Clamp01(1f - (now - upFlashAt) / 0.45f) : 0f;
            if (dflash > 0f) Fill(detail, upFlashOk ? new Color(1f, 0.85f, 0.4f, 0.18f * dflash) : new Color(0.9f, 0.15f, 0.1f, 0.18f * dflash));
            var bigIcon = new Rect(detail.x + 22 * scale, detail.y + 22 * scale, 152 * scale, 152 * scale);
            var dIcon = MetaProgress.Icon(du);
            if (dIcon != null && e.type == EventType.Repaint) GUI.DrawTexture(bigIcon, dIcon, ScaleMode.ScaleToFit, true, 0f, Color.white, 0f, 8f * scale);
            float tx = bigIcon.xMax + 26 * scale, textW = detail.xMax - 300 * scale - tx;
            Text(new Rect(tx, detail.y + 16 * scale, textW, 40 * scale), dd.name, Sized(ref styleUpDetailName, label, 30, TextAnchor.MiddleLeft), Gold);
            RankPips(new Vector2(tx + dd.maxRank * 11 * scale, detail.y + 72 * scale), dd.maxRank, dRank, 18 * scale, 6 * scale);
            var descStyle = Sized(ref styleUpDesc, small, 19, TextAnchor.UpperLeft);
            descStyle.wordWrap = true;
            Text(new Rect(tx, detail.y + 92 * scale, textW, 54 * scale), dd.desc ?? "", descStyle, new Color(0.92f, 0.89f, 0.82f));
            string values = dMax ? (Loc.En ? $"{MetaProgress.Format(du, dRank)}   (max rank)" : $"{MetaProgress.Format(du, dRank)}   (최대 단계)")
                : $"{MetaProgress.Format(du, dRank)}   →   {MetaProgress.Format(du, dRank + 1)}";
            Text(new Rect(tx, detail.y + 148 * scale, textW, 32 * scale), values, Sized(ref styleUpValue, label, 22, TextAnchor.MiddleLeft),
                dMax ? new Color(1f, 0.86f, 0.42f) : new Color(0.55f, 0.95f, 0.55f));

            // Cost and the 강화 button, right side of the detail panel.
            var costRect = new Rect(detail.xMax - 270 * scale, detail.y + 34 * scale, 240 * scale, 40 * scale);
            var costStyle = Sized(ref styleUpCostBig, label, 26, TextAnchor.MiddleRight);
            string costText = dMax ? "—" : $"{dCost:N0}";
            Text(costRect, costText, costStyle, dMax ? new Color(1f, 1f, 1f, 0.4f) : dAfford ? new Color(1f, 0.86f, 0.42f) : new Color(1f, 0.45f, 0.38f));
            if (!dMax) CoinDisc(new Vector2(costRect.xMax - costStyle.CalcSize(new GUIContent(costText)).x - 20 * scale, costRect.center.y), 12 * scale);
            var buy = new Rect(detail.xMax - 270 * scale, detail.yMax - 92 * scale, 240 * scale, 66 * scale);
            if (e.type == EventType.MouseDown && e.button == 0 && buy.Contains(e.mousePosition)) { e.Use(); BuyKingUpgrade(upDetail); }
            bool bHotBuy = dAfford && (buy.Contains(e.mousePosition) || upFocus == upDetail);
            Skin(buy, bHotBuy ? skinButtonActive : skinButtonIdle,
                dAfford ? (bHotBuy ? new Color(0.36f, 0.27f, 0.1f) : new Color(0.24f, 0.18f, 0.07f)) : new Color(0.08f, 0.08f, 0.08f));
            Text(buy, dMax ? Loc.T("최대", "MAX") : dAfford ? Loc.T("강화", "Upgrade") : Loc.T("코인 부족", "Not enough coins"), Sized(ref styleOptBtn, mid, 24, TextAnchor.MiddleCenter),
                dAfford ? new Color(1f, 0.95f, 0.85f) : new Color(1f, 1f, 1f, 0.35f));

            // ---- 닫기
            var b = new Rect(panel.center.x - 140 * scale, detail.yMax + 20 * scale, 280 * scale, 54 * scale);
            if (moved && b.Contains(e.mousePosition)) FocusUpgrade(UpClose);
            if (e.type == EventType.MouseDown && e.button == 0 && b.Contains(e.mousePosition)) { e.Use(); CloseKingUpgrades(g); return; }
            bool bHot = b.Contains(e.mousePosition) || upFocus == UpClose;
            Skin(b, bHot ? skinButtonActive : skinButtonIdle, bHot ? new Color(0.24f, 0.18f, 0.08f, 0.95f) : new Color(0.06f, 0.055f, 0.06f, 0.95f));
            Text(b, Loc.T("닫기", "Close"), Sized(ref styleOptBtn, mid, 24, TextAnchor.MiddleCenter), new Color(1f, 0.95f, 0.85f));
        }

        /// <summary>A gold coin mark.</summary>
        static void CoinDisc(Vector2 c, float r)
        {
            Disc(c, r, new Color(0.55f, 0.38f, 0.08f));
            Disc(c, r * 0.82f, new Color(1f, 0.82f, 0.32f));
        }

        /// <summary>Rank pips centred on <paramref name="center"/>: gold squares for the ranks bought, hollow for the rest.</summary>
        static void RankPips(Vector2 center, int max, int rank, float size, float gap)
        {
            float w = max * size + (max - 1) * gap, x = center.x - w / 2f;
            for (int k = 0; k < max; k++)
            {
                var r = new Rect(x + k * (size + gap), center.y - size / 2f, size, size);
                Fill(r, new Color(Gold.r * 0.75f, Gold.g * 0.75f, Gold.b * 0.75f, 0.95f));
                float inset = Mathf.Max(1.5f, size * 0.16f);
                Fill(new Rect(r.x + inset, r.y + inset, r.width - 2 * inset, r.height - 2 * inset),
                    k < rank ? new Color(1f, 0.86f, 0.42f) : new Color(0.06f, 0.055f, 0.06f));
            }
        }

        // ---------------------------------------------------------------- options (title ▸ 옵션, pause ▸ 옵션 tab)

        const int OptionsTab = 3;
        const int OptionRows = 6, CloseRow = 6, FrameRateRow = 4, LanguageRow = 5;
        static readonly string[] OptionNamesKo = { "마우스 감도", "마스터 볼륨", "음악 볼륨", "효과음 볼륨", "프레임 제한", "언어" };
        static readonly string[] OptionNamesEn = { "Mouse Sensitivity", "Master Volume", "Music Volume", "SFX Volume", "Frame Rate Cap", "Language" };
        int optFocus = -1, dragRow = -1;   // focused row (-1: the pause tab bar); the slider being dragged
        bool optionsOpen;

        /// <summary>The 프레임 제한 row's value is its index into <see cref="GameSettings.FrameRateChoices"/>.</summary>
        static int FrameRateStops => GameSettings.FrameRateChoices.Length - 1;
        /// <summary>The 언어 row's value is the <see cref="Language"/>: Korean (0) or English (1).</summary>
        const int LanguageStops = 1;

        /// <summary>A stepped row's last stop (one stop per choice: 프레임 제한, 언어); 0 for the continuous sliders.</summary>
        static int Stops(int i) => i == FrameRateRow ? FrameRateStops : i == LanguageRow ? LanguageStops : 0;

        static float OptionGet(int i) => i switch
        {
            0 => GameSettings.MouseSensitivity,
            1 => GameSettings.MasterVolume,
            2 => GameSettings.MusicVolume,
            3 => GameSettings.SfxVolume,
            FrameRateRow => System.Array.IndexOf(GameSettings.FrameRateChoices, GameSettings.FrameRateCap),
            _ => (int)GameSettings.Language,
        };

        static void OptionSet(int i, float v)
        {
            switch (i)
            {
                case 0: GameSettings.MouseSensitivity = v; break;
                case 1: GameSettings.MasterVolume = v; break;
                case 2: GameSettings.MusicVolume = v; break;
                case 3: GameSettings.SfxVolume = v; break;
                case FrameRateRow: GameSettings.FrameRateCap = GameSettings.FrameRateChoices[Mathf.Clamp(Mathf.RoundToInt(v), 0, FrameRateStops)]; break;
                default: GameSettings.Language = (Language)Mathf.Clamp(Mathf.RoundToInt(v), 0, LanguageStops); break;
            }
        }

        static float OptionToT(int i, float v) => i == 0 ? Mathf.InverseLerp(GameSettings.SensitivityMin, GameSettings.SensitivityMax, v)
            : Stops(i) > 0 ? v / Stops(i) : v;

        static float Snap(int i, float v) => i == 0 ? Mathf.Round(v / 0.05f) * 0.05f
            : Stops(i) > 0 ? Mathf.Clamp(Mathf.Round(v), 0f, Stops(i)) : Mathf.Round(v * 100f) / 100f;

        static float TToOption(int i, float t) => Snap(i, i == 0 ? Mathf.Lerp(GameSettings.SensitivityMin, GameSettings.SensitivityMax, t)
            : Stops(i) > 0 ? t * Stops(i) : t);

        static string OptionText(int i, float v)
        {
            if (i == 0) return $"{v:0.00}x";
            // Each language is named in itself, whatever the current language.
            if (i == LanguageRow) return Mathf.RoundToInt(v) == (int)Language.English ? "English" : "한국어";
            if (i != FrameRateRow) return $"{Mathf.RoundToInt(v * 100f)}%";
            int fps = GameSettings.FrameRateChoices[Mathf.Clamp(Mathf.RoundToInt(v), 0, FrameRateStops)];
            return fps > 0 ? $"{fps} FPS" : Loc.T("무제한", "No cap");
        }

        void AdjustOption(int i, int dir)
        {
            OptionSet(i, Snap(i, OptionGet(i) + dir * (i == 0 ? 0.1f : Stops(i) > 0 ? 1f : 0.05f)));
            GameSettings.Flush();
            Sfx.Play("UI_Hover");
        }

        void CloseOptions(GameManager g)
        {
            GameSettings.Flush();
            dragRow = -1;
            Sfx.Play("UI_Back");
            if (g.State == GameManager.GameState.Title) g.TitleOptions = false;
            else pauseTab = 0;
        }

        /// <summary>
        /// Keyboard / pad for the options (Update: wasPressedThisFrame): ↑/↓ the row, ←/→ the value, Enter on 닫기 (and Esc / B
        /// on the title) closes. In the pause menu the focus starts on the tab bar, where ←/→ switch tabs as usual.
        /// </summary>
        void UpdateOptionsInput(GameManager g)
        {
            bool title = g.State == GameManager.GameState.Title && g.TitleOptions;
            bool pause = g.Paused && pauseTab == OptionsTab;
            if (!title && !pause) { optionsOpen = false; dragRow = -1; return; }
            if (!optionsOpen) { optionsOpen = true; optFocus = title ? 0 : -1; }

            if (title && GameInput.Back) { CloseOptions(g); return; }
            int v = GameInput.MenuVStep;
            if (v != 0)
            {
                optFocus = title ? (optFocus + v + OptionRows + 1) % (OptionRows + 1) : Mathf.Clamp(optFocus + v, -1, CloseRow);
                Sfx.Play("UI_Hover");
            }
            int h = GameInput.MenuStep;
            if (h != 0 && optFocus >= 0 && optFocus < OptionRows) AdjustOption(optFocus, h);
            if (optFocus == CloseRow && GameInput.Confirm) CloseOptions(g);
        }

        void DrawTitleOptions(GameManager g)
        {
            float W = Screen.width, H = Screen.height;
            Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.62f));
            float pw = 850 * scale, ph = 784 * scale;
            var panel = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
            Skin(panel, skinFramePanel, new Color(0.025f, 0.03f, 0.04f, 0.94f));
            Text(new Rect(0, panel.y + 40 * scale, W, 50 * scale), Loc.T("옵션", "Options"), mid, Color.white);
            Text(new Rect(0, panel.y + 94 * scale, W, 26 * scale), Loc.T("↑ ↓  항목      ← →  조정      Esc / B  닫기", "↑ ↓  Item      ← →  Adjust      Esc / B  Close"),
                Sized(ref styleOptHint, small, 15, TextAnchor.MiddleCenter), new Color(1f, 1f, 1f, 0.45f));
            DrawOptions(new Rect((W - 760 * scale) / 2f, panel.y + 140 * scale, 760 * scale, 0f));
        }

        /// <summary>
        /// The options rows — 마우스 감도 (0.2×–3×), the master / music / effects volumes (0–100 %) and 프레임 제한 (30 / 60 / 120 /
        /// 144 / 240 FPS / 무제한, one stop per choice) as sliders, 언어 as two buttons (한국어 | English, the chosen one lit),
        /// then 닫기. Mouse: press and drag on a slider (the drag follows the mouse outside the track until release), click a
        /// language; keys: see <see cref="UpdateOptionsInput"/>. Used by the title window and the pause menu's 옵션 tab.
        /// </summary>
        void DrawOptions(Rect area)
        {
            var g = GameManager.Instance;
            var e = Event.current;
            var nameStyle = Sized(ref styleOptLabel, label, 22, TextAnchor.MiddleLeft);
            var valueStyle = Sized(ref styleOptValue, small, 22, TextAnchor.MiddleRight);
            float rowH = 64 * scale, pitch = 72 * scale;
            for (int i = 0; i < OptionRows; i++)
            {
                var row = new Rect(area.x, area.y + i * pitch, area.width, rowH);
                if (optFocus == i) Fill(row, new Color(Gold.r, Gold.g, Gold.b, 0.16f));
                else if (i % 2 == 0) Fill(row, new Color(1f, 1f, 1f, 0.04f));
                Text(new Rect(row.x + 24 * scale, row.y, 230 * scale, row.height), (Loc.En ? OptionNamesEn : OptionNamesKo)[i], nameStyle, Gold);

                if (i == LanguageRow)
                {
                    DrawLanguageButtons(row, e);
                    continue;
                }
                var valueRect = new Rect(row.xMax - 24 * scale - 96 * scale, row.y, 96 * scale, row.height);
                float trackX = row.x + 270 * scale;
                var track = new Rect(trackX, row.center.y - 8 * scale, valueRect.x - 20 * scale - trackX, 16 * scale);
                var hit = new Rect(track.x - 8 * scale, row.y, track.width + 16 * scale, row.height);

                if (e.type == EventType.MouseDown && e.button == 0 && hit.Contains(e.mousePosition)) { dragRow = i; optFocus = i; }
                if (dragRow == i && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
                {
                    OptionSet(i, TToOption(i, Mathf.Clamp01((e.mousePosition.x - track.x) / track.width)));
                    e.Use();
                }
                if (dragRow == i && e.rawType == EventType.MouseUp) { dragRow = -1; GameSettings.Flush(); }

                float value = OptionGet(i), t = OptionToT(i, value);
                Fill(track, new Color(0.05f, 0.045f, 0.05f, 0.95f));
                Fill(new Rect(track.x, track.y, track.width * t, track.height), new Color(Gold.r * 0.9f, Gold.g * 0.9f, Gold.b * 0.9f, 0.95f));
                Fill(new Rect(track.x, track.y, track.width * t, track.height * 0.42f), new Color(1f, 0.95f, 0.8f, 0.3f));
                Frame(track, Mathf.Max(1f, 1.5f * scale), new Color(Gold.r, Gold.g, Gold.b, 0.5f));
                if (i == 0)
                {
                    float dx = track.x + track.width * OptionToT(0, GameSettings.SensitivityDefault);   // the 1× mark
                    Fill(new Rect(dx - scale, track.y - 5 * scale, Mathf.Max(1f, 2 * scale), track.height + 10 * scale), new Color(1f, 1f, 1f, 0.4f));
                }
                else if (Stops(i) > 0)
                {
                    int stops = Stops(i);
                    for (int s = 0; s <= stops; s++)   // one mark per choice
                    {
                        float dx = track.x + track.width * s / stops;
                        Fill(new Rect(dx - scale, track.y - 5 * scale, Mathf.Max(1f, 2 * scale), track.height + 10 * scale), new Color(1f, 1f, 1f, 0.4f));
                    }
                }
                var knob = new Rect(track.x + track.width * t - 6 * scale, track.center.y - 15 * scale, 12 * scale, 30 * scale);
                Fill(new Rect(knob.x - 2 * scale, knob.y - 2 * scale, knob.width + 4 * scale, knob.height + 4 * scale), new Color(0f, 0f, 0f, 0.8f));
                Fill(knob, dragRow == i || optFocus == i ? new Color(1f, 0.95f, 0.8f) : new Color(0.93f, 0.9f, 0.83f));

                Text(valueRect, OptionText(i, value), valueStyle, new Color(0.93f, 0.9f, 0.83f));
            }

            var b = new Rect(area.center.x - 140 * scale, area.y + OptionRows * pitch + 24 * scale, 280 * scale, 56 * scale);
            if (e.type == EventType.MouseDown && e.button == 0 && b.Contains(e.mousePosition)) { e.Use(); CloseOptions(g); return; }
            bool hot = b.Contains(e.mousePosition) || optFocus == CloseRow;
            Skin(b, hot ? skinButtonActive : skinButtonIdle,
                hot ? new Color(0.24f, 0.18f, 0.08f, 0.95f) : new Color(0.06f, 0.055f, 0.06f, 0.95f));
            Text(b, Loc.T("닫기", "Close"), Sized(ref styleOptBtn, mid, 24, TextAnchor.MiddleCenter), new Color(1f, 0.95f, 0.85f));
        }

        /// <summary>The 언어 row's two buttons, each language named in itself; a click (or ←/→ on the row) switches.</summary>
        void DrawLanguageButtons(Rect row, Event e)
        {
            float bw = 180 * scale, bh = 46 * scale, gap = 14 * scale;
            float x = row.xMax - 24 * scale - (bw * 2f + gap);
            var style = Sized(ref styleOptLang, small, 21, TextAnchor.MiddleCenter);
            for (int k = 0; k < 2; k++)
            {
                var lang = (Language)k;
                var b = new Rect(x + k * (bw + gap), row.center.y - bh / 2f, bw, bh);
                bool chosen = GameSettings.Language == lang;
                bool hot = b.Contains(e.mousePosition);
                if (e.type == EventType.MouseDown && e.button == 0 && hot)
                {
                    e.Use();
                    optFocus = LanguageRow;
                    if (!chosen)
                    {
                        GameSettings.Language = lang;
                        GameSettings.Flush();
                        Sfx.Play("UI_Confirm");
                    }
                }
                Skin(b, chosen ? skinButtonActive : skinButtonIdle,
                    chosen ? new Color(0.24f, 0.18f, 0.08f, 0.95f) : hot ? new Color(0.12f, 0.1f, 0.08f, 0.95f) : new Color(0.06f, 0.055f, 0.06f, 0.95f));
                Text(b, k == 0 ? "한국어" : "English", style, chosen ? new Color(1f, 0.95f, 0.85f) : new Color(0.75f, 0.72f, 0.66f));
            }
        }

        /// <summary>
        /// 무쌍 mode's end of run: "체크메이트" (or "승리!" when the 체스메가트론 fell), then the play record (time survived,
        /// level, damage dealt and taken…, the coins earned and held) and a confirm button back to the title.
        /// </summary>
        void DrawResults(GameManager g)
        {
            float a = Mathf.Clamp01((g.StateTime - 0.6f) / 0.8f);
            float W = Screen.width, H = Screen.height;
            bool won = g.State == GameManager.GameState.Victory;
            var d = g.Director;
            float survived = d != null ? d.Elapsed : g.RunTime;
            Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, 0.72f * a));
            Skin(new Rect((W - 720 * scale) / 2f, H * 0.035f, 720 * scale, 860 * scale),
                skinTitlePanel, new Color(0f, 0f, 0f, 0.55f), a);
            bool en = Loc.En;
            Text(new Rect(0, H * 0.07f, W, 120 * scale), won ? Loc.T("승리!", "VICTORY!") : g.Retreated ? Loc.T("후퇴", "RETREAT") : Loc.T("체크메이트", "CHECKMATE"), big,
                won ? new Color(Gold.r, Gold.g, Gold.b, a) : g.Retreated ? new Color(0.85f, 0.8f, 0.7f, a) : new Color(0.78f, 0.07f, 0.05f, a));
            string head = won ? Loc.T("체스메가트론을 쓰러뜨렸다", "Chess Megatron has fallen")
                : g.Retreated ? Loc.T("도중에 물러났다 (기록 미반영, 코인 정산)", "Retreated mid-run (not ranked, coins kept)")
                : Loc.T("왕이 쓰러졌다", "The King has fallen");
            string sub = g.NewBest ? (en ? $"{head}  ·  New record!" : $"{head}  ·  신기록!")
                : BestRecord.Cleared
                    ? en ? $"{head}  ·  Best: cleared {BestRecord.FormatTime(BestRecord.Time)} (Level {BestRecord.Level})"
                        : $"{head}  ·  최고 기록 클리어 {BestRecord.FormatTime(BestRecord.Time)} (레벨 {BestRecord.Level})"
                : en ? $"{head}  ·  Best {BestRecord.FormatTime(BestRecord.Time)} (Level {BestRecord.Level})"
                    : $"{head}  ·  최고 기록 {BestRecord.FormatTime(BestRecord.Time)} (레벨 {BestRecord.Level})";
            float glow = g.NewBest ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f) : 1f;
            Text(new Rect(0, H * 0.07f + 112 * scale, W, 36 * scale), sub, small, new Color(Gold.r, Gold.g, Gold.b, a * glow));
            if (g.StateTime < 1.2f) return;

            var r = g.Record;
            var p = g.Player;
            DrawTable(new Rect((W - 640 * scale) / 2f, H * 0.07f + 168 * scale, 640 * scale, 0f), new[]
            {
                (Loc.T("생존 시간", "Time Survived"), $"{BestRecord.FormatTime(survived)}  /  {BestRecord.FormatTime(MusouDirector.Duration)}"),
                (Loc.T("레벨", "Level"), $"{(d != null ? d.Level : 1)}"),
                (Loc.T("입힌 피해", "Damage Dealt"), en ? $"{Mathf.RoundToInt(r.damageDealt):N0}   (top hit {Mathf.RoundToInt(r.biggestHit)})"
                    : $"{Mathf.RoundToInt(r.damageDealt):N0}   (최대 한 방 {Mathf.RoundToInt(r.biggestHit)})"),
                (Loc.T("받은 피해", "Damage Taken"), $"{Mathf.RoundToInt(r.damageTaken):N0}"),
                (Loc.T("포획한 기물", "Pieces Captured"), en ? $"{r.kills}   (Dark {r.darkKills})" : $"{r.kills}   (다크 기물 {r.darkKills})"),
                (Loc.T("치명타", "Crits"), en ? $"{r.crits}" : $"{r.crits}회"),
                (Loc.T("완벽한 회피  ·  로열 스로", "Perfect Dodges  ·  Throws"), en ? $"{p.JustDodgeCount}  ·  {p.ThrowCount}" : $"{p.JustDodgeCount}회  ·  {p.ThrowCount}회"),
                (Loc.T("획득 코인", "Coins Earned"), en ? $"+{g.CoinsEarned:N0}   (total {MetaProgress.Coins:N0})" : $"+{g.CoinsEarned:N0}   (보유 {MetaProgress.Coins:N0})"),
                (Loc.T("획득한 아이템", "Items Taken"), en ? $"{r.upgrades}" : $"{r.upgrades}개"),
            }, 260 * scale);

            float fy = H * 0.07f + (168 + 9 * 40 + 84) * scale;
            if (g.Retreated) DrawBackToTitle(g, fy, a);   // a run left mid-way is settled, not ranked
            else DrawSubmit(g, fy, a);
        }

        /// <summary>A retreat's results: one confirm back to the title (no nickname, nothing sent to the ranking).</summary>
        void DrawBackToTitle(GameManager g, float fy, float a)
        {
            float W = Screen.width;
            var e = Event.current;
            bool ready = g.StateTime > 1.8f;
            var b = new Rect((W - 300 * scale) / 2f, fy + 68 * scale, 300 * scale, 58 * scale);
            bool click = e.type == EventType.MouseDown && b.Contains(e.mousePosition);
            bool key = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            bool padConfirm = e.type == EventType.Repaint && GameInput.Confirm;
            if (ready && (click || key || padConfirm))
            {
                g.BackToTitle();
                if (e.type != EventType.Repaint) e.Use();
            }
            Skin(b, ready ? skinButtonActive : skinButtonIdle, new Color(0.22f, 0.16f, 0.07f), a);
            Text(b, Loc.T("타이틀로", "To Title"), new GUIStyle(mid) { fontSize = Mathf.RoundToInt(26 * scale) },
                new Color(1f, 0.95f, 0.85f, (ready ? 1f : 0.4f) * a));
        }

        /// <summary>
        /// Nickname for the online ranking, then confirm → the run is sent to its mode's ranking and the title comes back
        /// (the 무쌍 results, the normal mode's victory or unfinished challenge).
        /// </summary>
        void DrawSubmit(GameManager g, float fy, float a)
        {
            float W = Screen.width;
            var e = Event.current;
            bool ready = g.StateTime > 1.8f && !g.Submitting;
            nickname ??= OnlineBoard.SavedName;
            var nameLabel = new GUIStyle(label) { fontSize = Mathf.RoundToInt(20 * scale), alignment = TextAnchor.MiddleRight };
            var field = new Rect(W / 2f - 120 * scale, fy, 300 * scale, 46 * scale);
            Text(new Rect(field.x - 190 * scale, fy, 176 * scale, 46 * scale), Loc.T("닉네임", "Nickname"), nameLabel, Gold);
            Skin(new Rect(field.x - 2 * scale, field.y - 2 * scale, field.width + 4 * scale, field.height + 4 * scale),
                skinButtonIdle, new Color(0.04f, 0.035f, 0.04f, 0.95f), a);
            fieldStyle ??= new GUIStyle(GUI.skin.textField) { font = small.font, alignment = TextAnchor.MiddleLeft };
            fieldStyle.fontSize = Mathf.RoundToInt(22 * scale);
            fieldStyle.normal.textColor = fieldStyle.focused.textColor = fieldStyle.hover.textColor = new Color(1f, 0.96f, 0.88f);
            fieldStyle.normal.background = fieldStyle.focused.background = fieldStyle.hover.background = null;
            fieldStyle.padding = new RectOffset(Mathf.RoundToInt(12 * scale), 0, 0, 0);
            Input.imeCompositionMode = IMECompositionMode.On;   // Korean names
            // Enter inside the field confirms too.
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            GUI.SetNextControlName("Nickname");
            if (!g.Submitting) nickname = GUI.TextField(field, nickname, 12, fieldStyle);
            else GUI.Label(field, nickname, fieldStyle);
            if (ready && g.StateTime < 2.2f) GUI.FocusControl("Nickname");

            var b = new Rect((W - 300 * scale) / 2f, fy + 68 * scale, 300 * scale, 58 * scale);
            bool click = e.type == EventType.MouseDown && b.Contains(e.mousePosition);
            bool padConfirm = e.type == EventType.Repaint && GameInput.Confirm;   // gamepad A / Start (keys come as events)
            if (ready && (click || enter || padConfirm))
            {
                g.SubmitRun(nickname);
                if (e.type != EventType.Repaint) e.Use();
            }
            Skin(b, ready ? skinButtonActive : skinButtonIdle, new Color(0.22f, 0.16f, 0.07f), a);
            Text(b, g.Submitting ? Loc.T("기록 전송 중…", "Sending…") : Loc.T("확인", "Confirm"), new GUIStyle(mid) { fontSize = Mathf.RoundToInt(26 * scale) },
                new Color(1f, 0.95f, 0.85f, (ready || g.Submitting ? 1f : 0.4f) * a));
            Text(new Rect(0, b.yMax + 10 * scale, W, 26 * scale), Loc.T("닉네임을 입력하고 확인  —  온라인 순위에 기록하고 타이틀로",
                    "Enter a nickname and confirm  —  posts to the online ranking, then back to title"),
                new GUIStyle(small) { fontSize = Mathf.RoundToInt(15 * scale) }, new Color(1f, 1f, 1f, 0.45f * a));
        }

        /// <summary>
        /// Title side panel: the selected mode's online top 10 and this player's own rank (UGS Leaderboards) — 무쌍 by the
        /// time survived and the level; normal clears by deaths and time, challenges by round and captures.
        /// </summary>
        void DrawOnlineRanking(OnlineBoard board, bool musou, Rect area, float fade)
        {
            if (board.State == OnlineBoard.Status.Idle) board.Refresh();
            bool english = Loc.En;
            string Score(OnlineBoard.Entry en) => musou
                ? english ? $"{BestRecord.FormatTime(en.time)}  Captures {(en.value >= 0 ? en.value.ToString() : "-")}"
                    : $"{BestRecord.FormatTime(en.time)}  포획 {(en.value >= 0 ? en.value.ToString() : "-")}"
                : en.challenge ? english ? $"Round {en.round} · Captures {en.kills}" : $"{en.round}라운드 도달 · 포획 {en.kills}"
                : english ? $"Deaths {en.value}  {BestRecord.FormatTime(en.time)}" : $"사망 {en.value}  {BestRecord.FormatTime(en.time)}";
            float line = 30 * scale;
            int rows = Mathf.Max(6, board.Top.Count);
            var r = new Rect(area.x, area.y, area.width, 58 * scale + rows * line + 54 * scale);
            Skin(r, skinLeaderboardPanel, new Color(0f, 0f, 0f, 0.55f), fade);
            Text(new Rect(r.x, r.y + 10 * scale, r.width, 36 * scale), musou ? Loc.T("무쌍 모드  온라인 순위", "Musou Mode  Online Ranking") : Loc.T("일반 모드  온라인 순위", "Normal Mode  Online Ranking"),
                new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(20 * scale) }, new Color(Gold.r, Gold.g, Gold.b, fade));
            var row = new GUIStyle(small) { fontSize = Mathf.RoundToInt(17 * scale), alignment = TextAnchor.MiddleLeft };
            var right = new GUIStyle(row) { alignment = TextAnchor.MiddleRight };
            float y = r.y + 54 * scale;
            var dim = new Color(0.85f, 0.82f, 0.75f, fade);
            switch (board.State)
            {
                case OnlineBoard.Status.Idle:
                case OnlineBoard.Status.Loading:
                    Text(new Rect(r.x, y, r.width, line), Loc.T("불러오는 중…", "Loading…"), new GUIStyle(row) { alignment = TextAnchor.MiddleCenter }, dim);
                    break;
                case OnlineBoard.Status.Unavailable:
                    Text(new Rect(r.x, y, r.width, line), Loc.T("온라인 순위를 불러올 수 없습니다", "Online ranking unavailable"), new GUIStyle(row) { alignment = TextAnchor.MiddleCenter }, dim);
                    break;
                default:
                    if (board.Top.Count == 0)
                        Text(new Rect(r.x, y, r.width, line), Loc.T("아직 기록이 없습니다", "No records yet"), new GUIStyle(row) { alignment = TextAnchor.MiddleCenter }, dim);
                    foreach (var en in board.Top)
                    {
                        var c = en.mine ? new Color(1f, 0.85f, 0.45f, fade) : dim;
                        if (en.mine) Fill(new Rect(r.x + 6 * scale, y, r.width - 12 * scale, line), new Color(Gold.r, Gold.g, Gold.b, 0.12f * fade));
                        Text(new Rect(r.x + 16 * scale, y, 44 * scale, line), $"{en.rank}", row, c);
                        Text(new Rect(r.x + 58 * scale, y, r.width * 0.5f, line), en.name, row, c);
                        Text(new Rect(r.x, y, r.width - 16 * scale, line), Score(en), right, c);
                        y += line;
                    }
                    break;
            }
            float my = r.yMax - 40 * scale;
            Fill(new Rect(r.x + 12 * scale, my - 4 * scale, r.width - 24 * scale, 1 * scale), new Color(Gold.r, Gold.g, Gold.b, 0.4f * fade));
            string mine = board.Mine.HasValue
                ? english ? $"My rank  #{board.Mine.Value.rank}  ·  {Score(board.Mine.Value)}" : $"내 순위  {board.Mine.Value.rank}위  ·  {Score(board.Mine.Value)}"
                : board.State == OnlineBoard.Status.Ready ? Loc.T("내 순위  기록 없음", "My rank  No record") : "";
            Text(new Rect(r.x, my, r.width, 32 * scale), mine, new GUIStyle(row) { alignment = TextAnchor.MiddleCenter }, new Color(1f, 0.9f, 0.6f, fade));
        }

        Vector2 deathMouse;

        void DrawDeath(GameManager g)
        {
            if (g.IsEndless) { DrawResults(g); return; }
            float a = Mathf.Clamp01((g.StateTime - 0.6f) / 1.0f);
            float bandH = g.CurrentMode == GameManager.Mode.Game ? 320 * scale : 200 * scale;
            Skin(new Rect((Screen.width - 720 * scale) / 2f, (Screen.height - bandH) / 2f, 720 * scale, bandH),
                skinFramePanel, new Color(0, 0, 0, 0.75f), a);
            Text(new Rect(0, (Screen.height - bandH) / 2f, Screen.width, 150 * scale), Loc.T("체크메이트", "CHECKMATE"), big,
                new Color(0.75f, 0.06f, 0.04f, a));
            if (g.CurrentMode != GameManager.Mode.Game || g.StateTime <= 1.8f) return;
            var e = Event.current;
            bool moved = deathMouse != e.mousePosition;
            deathMouse = e.mousePosition;
            for (int i = 0; i < 2; i++)
            {
                var b = new Rect(Screen.width / 2f + (i == 0 ? -300 : 20) * scale,
                    Screen.height / 2f + 20 * scale, 280 * scale, 58 * scale);
                bool hover = b.Contains(e.mousePosition);
                if (hover && moved && g.DeathFocus != i) { g.DeathFocus = i; Sfx.Play("UI_Hover"); }
                if (hover && e.type == EventType.MouseDown && e.button == 0)
                {
                    e.Use();
                    g.PressDeathButton(i);
                    return;
                }
                bool hot = g.DeathFocus == i;
                Skin(b, hot ? skinButtonActive : skinButtonIdle,
                    hot ? new Color(0.24f, 0.18f, 0.08f, 0.95f) : new Color(0.06f, 0.055f, 0.06f, 0.95f), a);
                Text(b, i == 0 ? Loc.T("재도전", "Retry") : Loc.T("메인 메뉴로", "Main Menu"), mid, new Color(1f, 0.95f, 0.85f, a));
            }
            Text(new Rect(0, Screen.height / 2f + 90 * scale, Screen.width, 30 * scale),
                Loc.T("방향키  선택     Enter / A  확인", "Arrows  Select     Enter / A  Confirm"), small, new Color(0.85f, 0.8f, 0.75f, a));
        }

        /// <summary>
        /// Normal victory or unfinished challenge: the run's stats and the shared nickname/submit controls.
        /// Challenges may also leave without submitting; a challenge that went further than any before says so (신기록).
        /// </summary>
        void DrawVictory(GameManager g)
        {
            bool challenge = g.State == GameManager.GameState.RecordEntry;
            float a = Mathf.Clamp01((g.StateTime - 0.3f) / 0.8f);
            float W = Screen.width, H = Screen.height;
            Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, 0.66f * a));
            Skin(new Rect((W - 720 * scale) / 2f, H * 0.035f, 720 * scale, (challenge ? 920 : 820) * scale),
                skinTitlePanel, new Color(0f, 0f, 0f, 0.55f), a);
            bool en = Loc.En;
            Text(new Rect(0, H * 0.07f, W, 120 * scale), challenge ? Loc.T("기록 작성", "RUN RECORD") : Loc.T("승리!", "VICTORY!"), big, new Color(Gold.r, Gold.g, Gold.b, a));
            string sub = challenge ? (g.NewBest ? Loc.T("도전 기록  ·  신기록!", "Challenge record  ·  New record!")
                    : Loc.T("도전 기록  ·  다음에는 더 멀리", "Challenge record  ·  Go further next time"))
                : g.NewBest ? Loc.T("흑색 군대를 무너뜨렸다  ·  신기록!", "The Black Army is crushed  ·  New record!")
                : en ? $"The Black Army is crushed  ·  Best: {NormalRecord.Deaths} deaths ({BestRecord.FormatTime(NormalRecord.Time)})"
                    : $"흑색 군대를 무너뜨렸다  ·  최고 기록 사망 {NormalRecord.Deaths}회 ({BestRecord.FormatTime(NormalRecord.Time)})";
            float glow = g.NewBest ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f) : 1f;
            Text(new Rect(0, H * 0.07f + 112 * scale, W, 36 * scale), sub, small, new Color(Gold.r, Gold.g, Gold.b, a * glow));
            if (g.StateTime < 1.2f) return;

            var r = g.Record;
            var p = g.Player;
            var rows = new System.Collections.Generic.List<(string, string)>(8);
            if (challenge) rows.Add((Loc.T("도달 라운드", "Round Reached"), $"{g.WaveIndex + 1} / {g.WaveCount}"));
            rows.Add((challenge ? Loc.T("플레이 시간", "Play Time") : Loc.T("클리어 시간", "Clear Time"), BestRecord.FormatTime(g.RunTime)));
            rows.Add((Loc.T("사망", "Deaths"), en ? $"{g.Deaths}" : $"{g.Deaths}회"));
            rows.Add((Loc.T("입힌 피해", "Damage Dealt"), en ? $"{Mathf.RoundToInt(r.damageDealt):N0}   (top hit {Mathf.RoundToInt(r.biggestHit)})"
                : $"{Mathf.RoundToInt(r.damageDealt):N0}   (최대 한 방 {Mathf.RoundToInt(r.biggestHit)})"));
            rows.Add((Loc.T("받은 피해", "Damage Taken"), $"{Mathf.RoundToInt(r.damageTaken):N0}"));
            rows.Add((Loc.T("포획한 기물", "Pieces Captured"), en ? $"{r.kills}   (Dark {r.darkKills})" : $"{r.kills}   (다크 기물 {r.darkKills})"));
            rows.Add((Loc.T("완벽한 회피  ·  로열 스로", "Perfect Dodges  ·  Throws"), en ? $"{p.JustDodgeCount}  ·  {p.ThrowCount}" : $"{p.JustDodgeCount}회  ·  {p.ThrowCount}회"));
            rows.Add((Loc.T("사용한 회복약", "Flasks Used"), en ? $"{r.flasksUsed}" : $"{r.flasksUsed}개"));
            DrawTable(new Rect((W - 640 * scale) / 2f, H * 0.07f + 168 * scale, 640 * scale, 0f), rows.ToArray(), 260 * scale);
            float fy = H * 0.07f + (168 + rows.Count * 40 + 84) * scale;
            DrawSubmit(g, fy, a);
            if (!challenge) return;
            var leave = new Rect((W - 380 * scale) / 2f, fy + 180 * scale, 380 * scale, 48 * scale);
            var e = Event.current;
            bool hot = leave.Contains(e.mousePosition);
            if (!g.Submitting && e.type == EventType.MouseDown && e.button == 0 && hot)
            {
                e.Use();
                g.BackToTitle();
                return;
            }
            Skin(leave, hot && !g.Submitting ? skinButtonActive : skinButtonIdle, new Color(0.06f, 0.055f, 0.06f, 0.95f), a);
            Text(leave, Loc.T("기록하지 않고 나가기  ·  Esc / B", "Leave without recording  ·  Esc / B"), small, new Color(1f, 0.95f, 0.85f, (g.Submitting ? 0.4f : 1f) * a));
        }

        // ---------------------------------------------------------------- pause (tabs: game / stats / controls / options)

        int pauseTab;
        /// <summary>Pause screen tab: 0 game, 1 stats, 2 controls, 3 options.</summary>
        public int PauseTab { get => pauseTab; set => pauseTab = value; }
        Vector2 lastMouse;
        static readonly string[] PauseTabsKo = { "게임", "능력치", "조작법", "옵션" };
        static readonly string[] PauseTabsEn = { "Game", "Stats", "Controls", "Options" };
        static int PauseTabCount => PauseTabsKo.Length;

        void DrawPause(GameManager g)
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.62f));
            Skin(new Rect((Screen.width - 850 * scale) / 2f, Screen.height * 0.025f, 850 * scale, 800 * scale),
                skinFramePanel, new Color(0.025f, 0.03f, 0.04f, 0.94f));

            // Tab bar: click, ←/→ (A/D) or the pad's shoulders (keys handled in Update).
            float tw = 190 * scale, th = 46 * scale, tx = (Screen.width - tw * PauseTabCount) / 2f, ty = Screen.height * 0.13f;
            Text(new Rect(0, ty - 64 * scale, Screen.width, 50 * scale), Loc.T("일시정지", "Paused"), mid, Color.white);
            string[] tabs = Loc.En ? PauseTabsEn : PauseTabsKo;
            for (int i = 0; i < tabs.Length; i++)
            {
                var r = new Rect(tx + i * tw, ty, tw - 8 * scale, th);
                if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition)) { pauseTab = i; Event.current.Use(); }
                bool on = i == pauseTab;
                Skin(r, on ? skinButtonActive : skinButtonIdle, on ? Gold : new Color(0.1f, 0.1f, 0.12f, 0.9f));
                Text(r, tabs[i], small, on ? new Color(1f, 0.94f, 0.82f) : new Color(0.85f, 0.82f, 0.75f));
            }
            Text(new Rect(0, ty + th + 6 * scale, Screen.width, 26 * scale),
                pauseTab == OptionsTab
                    ? Loc.T("↑ ↓  항목      ← →  조정 (맨 위에서 ↑  탭 전환)      Esc / Start  계속하기", "↑ ↓  Item      ← →  Adjust (↑ at the top: tabs)      Esc / Start  Resume")
                    : Loc.T("← / →  탭 전환      Esc / Start  계속하기", "← / →  Switch tab      Esc / Start  Resume"),
                new GUIStyle(small) { fontSize = Mathf.RoundToInt(15 * scale) }, new Color(1f, 1f, 1f, 0.45f));

            var area = new Rect((Screen.width - 760 * scale) / 2f, ty + th + 50 * scale, 760 * scale, 0f);
            if (pauseTab == 0) DrawPauseGame(g, area);
            else if (pauseTab == 1) DrawStats(g.Player, area);
            else if (pauseTab == 2) DrawControls(area);
            else DrawOptions(area);
        }

        void DrawPauseGame(GameManager g, Rect area)
        {
            bool en = Loc.En;
            string where = g.IsEndless
                ? en ? $"Musou Mode  ·  {BestRecord.FormatTime(g.Director != null ? g.Director.Elapsed : 0f)}  ·  Level {(g.Director != null ? g.Director.Level : 1)}"
                    : $"무쌍 모드  ·  {BestRecord.FormatTime(g.Director != null ? g.Director.Elapsed : 0f)}  ·  레벨 {(g.Director != null ? g.Director.Level : 1)}"
                : g.UsesRounds ? en ? $"Round {g.WaveIndex + 1} / {g.WaveCount}" : $"{g.WaveIndex + 1} / {g.WaveCount} 라운드"
                : Loc.T("연습장", "Training Ground");
            Text(new Rect(0, area.y + 60 * scale, Screen.width, 40 * scale), where, small, new Color(Gold.r, Gold.g, Gold.b));
            int m = Mathf.FloorToInt(g.RunTime / 60f), s = Mathf.FloorToInt(g.RunTime % 60f);
            float buttonY = area.y + 260 * scale;
            Item heldHover = null;
            if (g.IsEndless)
            {
                // 무쌍: the items held as icons (hover one for what it does).
                float bottom = DrawHeldItems(g.Player, new Rect(area.x, area.y + 112 * scale, area.width, 0f), out heldHover);
                buttonY = Mathf.Max(buttonY, bottom + 28 * scale);
            }
            else
            {
                if (g.UsesRounds)
                    Text(new Rect(0, area.y + 104 * scale, Screen.width, 36 * scale),
                        en ? $"Run time {m:00}:{s:00}     Deaths {g.Deaths}" : $"진행 시간 {m:00}:{s:00}     사망 {g.Deaths}회", small,
                        new Color(0.85f, 0.82f, 0.75f));
                Text(new Rect(0, area.y + 190 * scale, Screen.width, 36 * scale), Loc.T("능력치와 조작법은 위의 탭에서 볼 수 있습니다", "Stats and controls are in the tabs above"), small,
                    new Color(1f, 1f, 1f, 0.5f));
            }
            if (g.UsesRounds || g.IsTutorial) DrawPauseQuitButton(g, buttonY);
            // The hovered item's description goes on top of everything else (the quit button included).
            if (heldHover != null) DrawTooltip(ItemSummary(heldHover), DebugMouse ?? Event.current.mousePosition);
        }

        /// <summary>Back to the main menu (the run is abandoned, nothing recorded).</summary>
        void DrawPauseQuitButton(GameManager g, float buttonY)
        {
            var e = Event.current;
            var b = new Rect((Screen.width - 280 * scale) / 2f, buttonY, 280 * scale, 56 * scale);
            bool hot = b.Contains(e.mousePosition);
            if (e.type == EventType.MouseDown && hot) { g.QuitToTitle(); e.Use(); return; }
            Skin(b, hot ? skinButtonActive : skinButtonIdle,
                hot ? new Color(0.24f, 0.18f, 0.08f, 0.95f) : new Color(0.06f, 0.055f, 0.06f, 0.95f));
            Text(b, g.IsTutorial ? Loc.T("튜토리얼 나가기", "Leave Tutorial") : Loc.T("메인 메뉴로", "Main Menu"), new GUIStyle(mid) { fontSize = Mathf.RoundToInt(24 * scale) }, new Color(1f, 0.95f, 0.85f));
            Text(new Rect(0, b.yMax + 8 * scale, Screen.width, 26 * scale),
                g.IsEndless ? Loc.T("지금까지의 코인을 정산합니다 (최고 기록 미반영)   ·   M 키", "Coins so far are kept (not ranked)   ·   M key") : Loc.T("M 키", "M key"),
                new GUIStyle(small) { fontSize = Mathf.RoundToInt(15 * scale) }, new Color(1f, 1f, 1f, 0.45f));
        }

        /// <summary>
        /// 무쌍 pause ▸ 게임: the items held as icons on grade-coloured plates, oldest first; hovering one shows its name,
        /// grade, kind and what it does. Returns the bottom of what was drawn.
        /// </summary>
        float DrawHeldItems(PlayerController p, Rect area, out Item hover)
        {
            hover = null;
            int n = p.Items.Count;
            Text(new Rect(area.x, area.y, area.width, 30 * scale),
                n == 0 ? Loc.T("보유 아이템 없음", "No items held") : Loc.En ? $"Items held  {n}" : $"보유 아이템  {n}개",
                Sized(ref styleHeldHead, label, 20, TextAnchor.MiddleCenter), Gold);
            float y0 = area.y + 40 * scale;
            if (n == 0)
            {
                Text(new Rect(area.x, y0, area.width, 30 * scale), Loc.T("레벨이 오를 때마다 아이템 카드에서 하나를 고릅니다", "Each level up, pick one item from the cards"), small, new Color(1f, 1f, 1f, 0.5f));
                return y0 + 30 * scale;
            }
            float icon = 58 * scale, gap = 10 * scale;
            int cols = Mathf.Max(1, Mathf.FloorToInt((area.width + gap) / (icon + gap)));
            int rows = (n + cols - 1) / cols;
            Vector2 mouse = DebugMouse ?? Event.current.mousePosition;
            for (int i = 0; i < n; i++)
            {
                var it = p.Items[i];
                int row = i / cols, inRow = Mathf.Min(cols, n - row * cols);
                float rowX = area.center.x - (inRow * icon + (inRow - 1) * gap) / 2f;
                var plate = new Rect(rowX + (i % cols) * (icon + gap), y0 + row * (icon + gap), icon, icon);
                Color gc = GradeColor(it.grade);
                bool hot = plate.Contains(mouse);
                if (hot) hover = it;
                float edge = (hot ? 3f : 2f) * scale;
                Fill(new Rect(plate.x - edge, plate.y - edge, plate.width + 2 * edge, plate.height + 2 * edge), hot ? Color.Lerp(gc, Color.white, 0.4f) : gc);
                Fill(plate, new Color(0.02f, 0.02f, 0.025f));
                if (it.Icon != null) GUI.DrawTexture(plate, it.Icon, ScaleMode.ScaleToFit);
                else Diamond(plate.center, 12f * scale, gc);
            }
            return y0 + rows * (icon + gap) - gap;
        }

        /// <summary>A held item in a few lines: name, grade · kind, then what it does (or its stat changes).</summary>
        static string ItemSummary(Item it)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(it.name).Append('\n').Append(it.GradeName).Append("  ·  ").Append(KindName(it.kind));
            if (it.IsSpecial && !string.IsNullOrEmpty(it.desc)) sb.Append('\n').Append(it.desc);
            foreach (var fx in it.effects)
                sb.Append('\n').Append(Upgrades.Def(fx.kind).title).Append(' ').Append(fx.amount >= 0f ? "+" : "−")
                    .Append(Upgrades.Format(fx.kind, Mathf.Abs(fx.amount)));
            return sb.ToString();
        }

        /// <summary>A gold-ruled panel of name/value rows.</summary>
        void DrawTable(Rect area, (string name, string value)[] rows, float nameWidth)
        {
            var full = new (string, string, string)[rows.Length];
            for (int i = 0; i < rows.Length; i++) full[i] = (rows[i].name, rows[i].value, null);
            DrawTable(area, full, nameWidth);
        }

        /// <summary>
        /// A gold-ruled panel of name/value rows; a row with a description shows it in a box by the mouse while hovered.
        /// </summary>
        void DrawTable(Rect area, (string name, string value, string desc)[] rows, float nameWidth)
        {
            float line = (rows.Length > 14 ? 32 : rows.Length > 12 ? 35 : 40) * scale;
            var r = new Rect(area.x, area.y, area.width, rows.Length * line + 60 * scale);
            Skin(r, skinFramePanel, new Color(0f, 0f, 0f, 0.55f));
            var name = new GUIStyle(label) { fontSize = Mathf.RoundToInt(20 * scale) };
            var value = new GUIStyle(small) { fontSize = Mathf.RoundToInt(20 * scale), alignment = TextAnchor.MiddleRight };
            Vector2 mouse = DebugMouse ?? Event.current.mousePosition;
            string hover = null;
            float y = r.y + 30 * scale;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = new Rect(r.x + 8 * scale, y, r.width - 16 * scale, line);
                bool hot = rows[i].desc != null && row.Contains(mouse);
                if (hot) { hover = rows[i].desc; Fill(row, new Color(Gold.r, Gold.g, Gold.b, 0.16f)); }
                else if (i % 2 == 0) Fill(row, new Color(1f, 1f, 1f, 0.04f));
                Text(new Rect(r.x + 24 * scale, y, nameWidth, line), rows[i].name, name, Gold);
                Text(new Rect(r.x + 24 * scale, y, r.width - 48 * scale, line), rows[i].value, value, new Color(0.93f, 0.9f, 0.83f));
                y += line;
            }
            if (hover != null) DrawTooltip(hover, mouse);
        }

        /// <summary>Lab: stands in for the mouse position over the stats rows (null: the real mouse).</summary>
        public static Vector2? DebugMouse;

        /// <summary>A small dark box with a wrapped description next to the mouse (kept on screen).</summary>
        void DrawTooltip(string text, Vector2 at)
        {
            var style = new GUIStyle(small) { fontSize = Mathf.RoundToInt(18 * scale), alignment = TextAnchor.UpperLeft, wordWrap = true };
            float w = 430 * scale, pad = 14 * scale;
            float h = style.CalcHeight(new GUIContent(text), w - 2 * pad) + 2 * pad;
            var box = new Rect(at.x + 18 * scale, at.y + 14 * scale, w, h);
            if (box.xMax > Screen.width - 8) box.x = at.x - w - 18 * scale;
            if (box.yMax > Screen.height - 8) box.y = Screen.height - 8 - h;
            Fill(new Rect(box.x - 2 * scale, box.y - 2 * scale, box.width + 4 * scale, box.height + 4 * scale), new Color(Gold.r, Gold.g, Gold.b, 0.8f));
            Fill(box, new Color(0.04f, 0.035f, 0.04f, 0.97f));
            Text(new Rect(box.x + pad, box.y + pad, w - 2 * pad, h - 2 * pad), text, style, new Color(0.95f, 0.92f, 0.85f));
        }

        static string D(UpgradeKind k) => Upgrades.Def(k).desc;

        /// <summary>
        /// The King's stats (pause ▸ 능력치); hover a row for what it does. 무쌍 lists the fourteen stats of the design doc
        /// (§1.1) in its order, with the values in use this frame (<see cref="PlayerController.EffectiveStats"/>: the held
        /// effects' bonuses included), then the E skill; the normal mode keeps its own rows (stamina and flasks).
        /// </summary>
        void DrawStats(PlayerController p, Rect area)
        {
            bool musou = !p.UsesStamina && !p.UsesFlasks;
            var s = musou ? p.EffectiveStats : p.Stats;
            float dmgCut = 1f - s.DamageTaken(100f) / 100f;
            bool en = Loc.En;
            string defense = en ? $"{Mathf.RoundToInt(s.defense)}   (damage taken {(dmgCut >= 0f ? "−" : "+")}{Mathf.RoundToInt(Mathf.Abs(dmgCut) * 100f)}%)"
                : $"{Mathf.RoundToInt(s.defense)}   (받는 피해 {(dmgCut >= 0f ? "−" : "+")}{Mathf.RoundToInt(Mathf.Abs(dmgCut) * 100f)}%)";
            string damage = en ? $"{(s.damage >= 0f ? "+" : "−")}{Mathf.RoundToInt(Mathf.Abs(s.damage) * 100f)}%   (final damage ×{s.DamageMultiplier:0.00})"
                : $"{(s.damage >= 0f ? "+" : "−")}{Mathf.RoundToInt(Mathf.Abs(s.damage) * 100f)}%   (최종 피해 ×{s.DamageMultiplier:0.00})";
            List<(string, string, string)> rows;
            if (musou)
            {
                float crit = CritChanceDisplay != null ? CritChanceDisplay(p) : s.critChance;
                string eSkill = HeldESkillName(p);
                string eDesc = null;
                foreach (var it in p.Items) if (it.kind == ItemKind.ESkill) eDesc = it.desc;
                rows = new List<(string, string, string)>
                {
                    (Loc.T("공격력", "Attack"), $"{Mathf.RoundToInt(s.attackPower * 100f)}%", D(UpgradeKind.AttackPower)),
                    (Loc.T("데미지", "Damage"), damage, D(UpgradeKind.Damage)),
                    (Loc.T("공격 속도", "Attack Speed"), StatWithApplied(s.attackSpeed), D(UpgradeKind.AttackSpeed)),
                    (Loc.T("공격 범위", "Attack Range"), StatWithApplied(s.attackRange), D(UpgradeKind.AttackRange)),
                    (Loc.T("치명 확률", "Crit Chance"), $"{Mathf.RoundToInt(crit * 100f)}%", D(UpgradeKind.CritChance)),
                    (Loc.T("치명 피해", "Crit Damage"), $"{Mathf.RoundToInt(s.critDamage * 100f)}%", D(UpgradeKind.CritDamage)),
                    (Loc.T("최대 체력", "Max HP"), $"{Mathf.RoundToInt(p.MaxHealth)}", D(UpgradeKind.MaxHealth)),
                    (Loc.T("방어력", "Defense"), defense, D(UpgradeKind.Defense)),
                    (Loc.T("체력 재생", "HP Regen"), en ? $"{Upgrades.Format(UpgradeKind.HealthRegen, s.healthRegen)}/s" : $"초당 {Upgrades.Format(UpgradeKind.HealthRegen, s.healthRegen)}",
                        D(UpgradeKind.HealthRegen)),
                    (Loc.T("이동 속도", "Move Speed"), $"{Mathf.RoundToInt(s.moveSpeed * 100f)}%", D(UpgradeKind.MoveSpeed)),
                    (Loc.T("회피 횟수", "Dodges"), en ? $"{p.MaxDodges}" : $"{p.MaxDodges}회", D(UpgradeKind.MaxDodges)),
                    (Loc.T("회피 충전 속도", "Dodge Recharge"), en ? $"{Mathf.RoundToInt(s.dodgeRecharge * 100f)}%   ({p.DodgeRechargeTime:0.00}s each)"
                        : $"{Mathf.RoundToInt(s.dodgeRecharge * 100f)}%   (1회 {p.DodgeRechargeTime:0.00}초)", D(UpgradeKind.DodgeRecharge)),
                    (Loc.T("경험치 획득량", "XP Gain"), Upgrades.Format(UpgradeKind.XpGain, s.xpGain), D(UpgradeKind.XpGain)),
                    (Loc.T("E 스킬", "E Skill"), eSkill ?? Loc.T("없음", "None"), eDesc ?? Loc.T("E 스킬 아이템을 얻으면 E 키(패드 Y)로 씁니다. 한 번에 하나만 가질 수 있습니다.",
                        "Get an E skill item to use it with E (pad Y). You can hold only one at a time.")),
                };
            }
            else
            {
                rows = new List<(string, string, string)>
                {
                    (Loc.T("공격력", "Attack"), $"{Mathf.RoundToInt(s.attackPower * 100f)}%", D(UpgradeKind.AttackPower)),
                    (Loc.T("데미지", "Damage"), damage, D(UpgradeKind.Damage)),
                    (Loc.T("공격 속도", "Attack Speed"), StatWithApplied(s.attackSpeed), D(UpgradeKind.AttackSpeed)),
                    (Loc.T("공격 범위", "Attack Range"), StatWithApplied(s.attackRange), D(UpgradeKind.AttackRange)),
                    (Loc.T("치명타", "Crit"), en ? $"Chance {Mathf.RoundToInt(s.critChance * 100f)}%   ·   Damage {Mathf.RoundToInt(s.critDamage * 100f)}%"
                        : $"확률 {Mathf.RoundToInt(s.critChance * 100f)}%   ·   피해 {Mathf.RoundToInt(s.critDamage * 100f)}%",
                        D(UpgradeKind.CritChance) + "\n" + D(UpgradeKind.CritDamage)),
                    (Loc.T("최대 체력", "Max HP"), $"{Mathf.RoundToInt(p.MaxHealth)}", D(UpgradeKind.MaxHealth)),
                    (Loc.T("방어력", "Defense"), defense, D(UpgradeKind.Defense)),
                    (Loc.T("회복약", "Flasks"), en ? $"{p.Flasks} / {p.MaxFlasks}   ·   Heals {Mathf.RoundToInt(s.healAmount)}"
                        : $"{p.Flasks} / {p.MaxFlasks}개   ·   회복량 {Mathf.RoundToInt(s.healAmount)}", D(UpgradeKind.Flask) + "\n" + D(UpgradeKind.HealAmount)),
                    (Loc.T("흡혈", "Life Steal"), en ? $"Heals {Mathf.RoundToInt(s.lifeSteal)} per kill" : $"처치마다 {Mathf.RoundToInt(s.lifeSteal)} 회복", D(UpgradeKind.LifeSteal)),
                    (Loc.T("기력", "Stamina"), en ? $"Max {Mathf.RoundToInt(p.MaxStamina)}   ·   Regen {Mathf.RoundToInt(s.staminaRegen * 100f)}%"
                        : $"최대 {Mathf.RoundToInt(p.MaxStamina)}   ·   회복 속도 {Mathf.RoundToInt(s.staminaRegen * 100f)}%",
                        D(UpgradeKind.MaxStamina) + "\n" + D(UpgradeKind.StaminaRegen)),
                    (Loc.T("공격당 기력 소모", "Stamina per Attack"),
                        en ? $"Light {p.LightAttackCost:0.#}   ·   Heavy charge {p.HeavyChargeDrain:0.#}/s   (−{Mathf.RoundToInt(s.attackCostCut * 100f)}%)"
                            : $"일반공격 {p.LightAttackCost:0.#}   ·   강공격 차징 초당 {p.HeavyChargeDrain:0.#}   (−{Mathf.RoundToInt(s.attackCostCut * 100f)}%)",
                        D(UpgradeKind.AttackCost)),
                    (Loc.T("이동 속도", "Move Speed"), $"{Mathf.RoundToInt(s.moveSpeed * 100f)}%", D(UpgradeKind.MoveSpeed)),
                    (Loc.T("회피", "Dodge"), en ? $"{p.MaxDodges}   ·   {p.DodgeRechargeTime:0.00}s recharge each" : $"{p.MaxDodges}회   ·   1회 충전 {p.DodgeRechargeTime:0.00}초",
                        D(UpgradeKind.MaxDodges) + "\n" + D(UpgradeKind.DodgeRecharge)),
                };
            }
            DrawTable(area, rows.ToArray(), area.width * 0.36f);
        }

        /// <summary>How to play (pause ▸ 조작법): keyboard and mouse, then the gamepad.</summary>
        void DrawControls(Rect area)
        {
            (string action, string keys)[] rows =
            {
                (Loc.T("이동", "Move"), Loc.T("W A S D          왼쪽 스틱", "W A S D          Left stick")),
                (Loc.T("카메라", "Camera"), Loc.T("마우스          오른쪽 스틱", "Mouse          Right stick")),
                (Loc.T("달리기", "Sprint"), Loc.T("Shift (누르고 있기)          L3", "Shift (hold)          L3")),
                (Loc.T("일반공격 · 콤보", "Light Attack · Combo"), Loc.T("좌클릭 / J (누르고 있으면 연속)          R1", "Left-click / J (hold to chain)          R1")),
                (Loc.T("강공격 · 돌진 베기", "Heavy Attack · Rush Slash"), Loc.T("우클릭 / K 누르고 모았다 떼기          R2", "Right-click / K hold, then release          R2")),
                (Loc.T("회피 (무적 구르기)", "Dodge (invincible roll)"), "Space          B"),
                (Loc.T("락온", "Lock-on"), Loc.T("Q / Tab / 휠 클릭          R3", "Q / Tab / Wheel click          R3")),
                GameManager.Instance != null && GameManager.Instance.IsEndless
                    ? (Loc.T("E 스킬", "E Skill"), Loc.T("E (누르고 있기 · 떼기)          Y", "E (hold · release)          Y"))
                    : (Loc.T("회복약", "Flask"), "R          X"),
                (Loc.T("일시정지", "Pause"), "Esc          Start"),
            };
            DrawTable(area, rows, area.width * 0.36f);
            float y = area.y + rows.Length * 40 * scale + 46 * scale;
            var tip = new GUIStyle(small) { fontSize = Mathf.RoundToInt(18 * scale) };
            Text(new Rect(0, y, Screen.width, 30 * scale), Loc.T("공격이 닿기 직전에 구르면  완벽한 회피  →  느려진 시간 속에서 좌클릭:  로열 스로 (퀸에게는 도약 반격)",
                    "Roll as a hit lands:  Perfect Dodge  →  left-click in slow-mo:  Royal Throw (Queen: leaping Counter)"),
                tip, new Color(0.6f, 0.9f, 1f, 0.9f));
            Text(new Rect(0, y + 32 * scale, Screen.width, 30 * scale), Balance.TwoStageOn(GameManager.Instance != null ? GameManager.Instance.CurrentMode : GameManager.Mode.Game)
                    ? Loc.T("체간(금색 바)이 다 닳으면 취약  —  강공격이나 반격으로 파괴하면 기절, 공중 콤보",
                        "Spent Posture (gold bar) leaves it open  —  break it with a Heavy Attack or Counter: stun, air combo")
                    : Loc.T("적의 경직 게이지가 다 차면 기절  —  강공격으로 띄워 공중 콤보", "A full Stagger gauge stuns the enemy  —  launch it with a Heavy Attack for an air combo"),
                tip, new Color(0.85f, 0.82f, 0.75f, 0.85f));
        }

        // ---------------------------------------------------------------- round-end items (endless)

        /// <summary>Item grade colours: common grey, rare blue, epic violet, legendary orange-gold.</summary>
        static Color GradeColor(UpgradeGrade g) => g switch
        {
            UpgradeGrade.Rare => new Color(0.36f, 0.62f, 1f),
            UpgradeGrade.Epic => new Color(0.74f, 0.42f, 1f),
            UpgradeGrade.Legendary => new Color(1f, 0.62f, 0.12f),
            _ => new Color(0.7f, 0.68f, 0.64f),
        };

        static readonly Color Gain = new Color(0.55f, 0.95f, 0.5f), Loss = new Color(1f, 0.42f, 0.36f);
        GUIStyle styleCardBadge, styleCardDesc, styleCardSwap;

        static string KindName(ItemKind k) => k switch
        {
            ItemKind.Keystone => Loc.T("핵심", "Core"),
            ItemKind.Effect => Loc.T("효과", "Effect"),
            ItemKind.ESkill => Loc.T("E 스킬", "E Skill"),
            _ => Loc.T("능력치", "Stat"),
        };

        /// <summary>Kind badge colours: keystone gold, effect amber, E skill cyan, stat items grey.</summary>
        static Color KindColor(ItemKind k) => k switch
        {
            ItemKind.Keystone => new Color(1f, 0.82f, 0.35f),
            ItemKind.Effect => new Color(0.98f, 0.62f, 0.3f),
            ItemKind.ESkill => new Color(0.45f, 0.9f, 1f),
            _ => new Color(0.72f, 0.7f, 0.66f),
        };

        /// <summary>The name of the E skill item the King holds (the one a new E skill card would replace), or null.</summary>
        static string HeldESkillName(PlayerController p)
        {
            for (int i = p.Items.Count - 1; i >= 0; i--)
                if (p.Items[i].kind == ItemKind.ESkill) return p.Items[i].name;
            return null;
        }

        /// <summary>
        /// Three item cards: click (or 1–3, or ←/→ and Enter) to choose one — another card switches, the same card again
        /// cancels; the confirm button keeps it for good and starts the next round. Each card: picture, grade, name and
        /// its stat steps (▲ gains, ▼ drawbacks) with the before → after values.
        /// </summary>
        void DrawUpgrades(GameManager g)
        {
            var p = g.Player;
            float a = Mathf.Clamp01(g.StateTime / 0.35f);
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.6f * a));
            bool en = Loc.En;
            string head = !g.IsEndless || g.Director == null ? (en ? $"Round {g.Round} Clear" : $"{g.Round} 라운드 클리어")
                : g.PicksNeeded > 1 ? Loc.T("여왕 격파  ·  보스 보상", "Queen defeated  ·  Boss reward")
                : en ? $"Level {g.Director.Level - g.Director.PendingLevels} reached!" : $"레벨 {g.Director.Level - g.Director.PendingLevels} 달성!";
            Text(new Rect(0, Screen.height * 0.1f, Screen.width, 50 * scale), head, mid, new Color(Gold.r, Gold.g, Gold.b, a));
            Text(new Rect(0, Screen.height * 0.1f + 52 * scale, Screen.width, 34 * scale),
                g.PicksNeeded > 1
                    ? en ? $"Boss reward: pick {g.PicksNeeded} items  ({g.Picked.Count} / {g.PicksNeeded})   —   click a card again to cancel"
                        : $"보스 보상: 아이템 {g.PicksNeeded}개를 고르세요  ({g.Picked.Count} / {g.PicksNeeded})   —   같은 카드를 다시 누르면 취소"
                    : Loc.T("아이템 하나를 고르세요   —   다른 카드를 누르면 바꾸고, 같은 카드를 다시 누르면 취소",
                        "Pick one item   —   click another card to switch, the same card again to cancel"), small, new Color(0.9f, 0.88f, 0.8f, a));

            int n = g.Offers.Count;
            float cw = (n > 3 ? 270 : 300) * scale, ch = 410 * scale, gap = (n > 3 ? 22 : 30) * scale;
            float x0 = (Screen.width - (n * cw + (n - 1) * gap)) / 2f, y0 = Screen.height * 0.1f + 110 * scale;
            var title = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(26 * scale), wordWrap = true };
            var info = new GUIStyle(small) { fontSize = Mathf.RoundToInt(19 * scale) };
            var fxName = new GUIStyle(small) { fontSize = Mathf.RoundToInt(18 * scale), alignment = TextAnchor.MiddleLeft };
            var fxValue = new GUIStyle(small) { fontSize = Mathf.RoundToInt(17 * scale), alignment = TextAnchor.MiddleRight };
            var e = Event.current;
            // Hover follows the mouse only when it moves, so the keys / pad can steer the cursor too.
            bool mouseMoved = e.type == EventType.Repaint && (e.mousePosition - lastMouse).sqrMagnitude > 1f;
            if (e.type == EventType.Repaint) lastMouse = e.mousePosition;
            for (int i = 0; i < n; i++)
            {
                var r = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                bool picked = g.Picked.Contains(i);
                if (mouseMoved && r.Contains(e.mousePosition)) g.OfferCursor = i;
                if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { g.PickUpgrade(i); e.Use(); }
                bool hot = g.OfferCursor == i;
                r.y -= picked ? 18 * scale : hot ? 8 * scale : 0f;

                var item = g.Offers[i];
                Color gc = GradeColor(item.grade);
                // Keep the grade accent and selection visible without painting over the frame artwork.
                if (skinFramePanel != null)
                {
                    Skin(r, skinFramePanel, Color.clear, a);
                    Fill(new Rect(r.x + 12 * scale, r.y + 28 * scale, r.width - 24 * scale, 3 * scale),
                        picked ? new Color(Gold.r, Gold.g, Gold.b, a) : new Color(gc.r, gc.g, gc.b, a * (hot ? 0.9f : 0.55f)));
                }
                else
                {
                    Fill(new Rect(r.x - 3 * scale, r.y - 3 * scale, r.width + 6 * scale, r.height + 6 * scale),
                        picked ? new Color(Gold.r, Gold.g, Gold.b, a) : hot ? new Color(Mathf.Lerp(gc.r, 1f, 0.45f), Mathf.Lerp(gc.g, 1f, 0.45f), Mathf.Lerp(gc.b, 1f, 0.45f), a)
                            : new Color(gc.r * 0.75f, gc.g * 0.75f, gc.b * 0.75f, a));
                    Fill(r, picked ? new Color(0.22f, 0.17f, 0.08f, 0.97f * a) : new Color(0.06f + gc.r * 0.05f, 0.055f + gc.g * 0.05f, 0.06f + gc.b * 0.05f, 0.97f * a));
                    Fill(new Rect(r.x, r.y, r.width, 6 * scale), new Color(gc.r, gc.g, gc.b, a));
                    for (int k = 0; k < 4; k++)
                        Fill(new Rect(r.x, r.y + (6 + k * 10) * scale, r.width, 10 * scale), new Color(gc.r, gc.g, gc.b, (0.16f - k * 0.04f) * a));
                }
                bool keystone = item.kind == ItemKind.Keystone;
                if (keystone)
                {
                    // Keystone (one per run): a pulsing gold double frame and a warm glow from the top.
                    float kp = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 5f);
                    float t = Mathf.Max(1.5f, 2.5f * scale);
                    Frame(new Rect(r.x - 7 * scale, r.y - 7 * scale, r.width + 14 * scale, r.height + 14 * scale), t, new Color(1f, 0.82f, 0.35f, kp * a));
                    Frame(new Rect(r.x - 2 * scale, r.y - 2 * scale, r.width + 4 * scale, r.height + 4 * scale), t, new Color(1f, 0.95f, 0.75f, (0.5f + 0.5f * kp) * a));
                    for (int k = 0; k < 6; k++)
                        Fill(new Rect(r.x, r.y + k * 14 * scale, r.width, 14 * scale), new Color(1f, 0.75f, 0.25f, (0.14f - k * 0.022f) * kp * a));
                }
                // Kind badge, top left: 키스톤 / 효과 / 능력치 / E 스킬 (+ 교체 when an E skill would replace the held one).
                var badgeStyle = Sized(ref styleCardBadge, label, 15, TextAnchor.MiddleCenter);
                string kindName = KindName(item.kind);
                float bw = badgeStyle.CalcSize(new GUIContent(kindName)).x + 18 * scale;
                var tag = new Rect(r.x + 10 * scale, r.y + 14 * scale, bw, 26 * scale);
                Fill(tag, WithA(KindColor(item.kind), a));
                Text(tag, kindName, badgeStyle, new Color(0.08f, 0.06f, 0.04f, a));
                bool replaces = item.kind == ItemKind.ESkill && p.ESkill != null;
                if (replaces)
                {
                    var swap = new Rect(tag.xMax + 6 * scale, tag.y, 54 * scale, tag.height);
                    Fill(swap, new Color(0.05f, 0.05f, 0.06f, 0.95f * a));
                    Frame(swap, Mathf.Max(1f, 1.5f * scale), WithA(KindColor(ItemKind.ESkill), a));
                    Text(swap, Loc.T("교체", "Swap"), badgeStyle, WithA(KindColor(ItemKind.ESkill), a));
                }

                Text(new Rect(r.x + 4 * scale, r.yMax - 34 * scale, 34 * scale, 30 * scale), (i + 1).ToString(), info, new Color(1f, 1f, 1f, 0.4f * a));
                Text(new Rect(r.x, r.y + 14 * scale, r.width - 12 * scale, 30 * scale), item.GradeName,
                    new GUIStyle(info) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold }, new Color(gc.r, gc.g, gc.b, a));

                // The item's picture on a grade-tinted plate.
                float isz = 112 * scale;
                var plate = new Rect(r.center.x - isz / 2f, r.y + 46 * scale, isz, isz);
                Fill(new Rect(plate.x - 2 * scale, plate.y - 2 * scale, plate.width + 4 * scale, plate.height + 4 * scale), new Color(gc.r * 0.6f, gc.g * 0.6f, gc.b * 0.6f, a));
                Fill(plate, new Color(0.02f, 0.02f, 0.025f, a));
                if (item.Icon != null)
                {
                    var old = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, a);
                    GUI.DrawTexture(plate, item.Icon, ScaleMode.ScaleToFit);
                    GUI.color = old;
                }
                else Diamond(plate.center, 22f * scale, new Color(gc.r, gc.g, gc.b, 0.5f * a));

                Text(new Rect(r.x + 10 * scale, plate.yMax + 8 * scale, r.width - 20 * scale, 40 * scale), item.name, title, new Color(Gold.r, Gold.g, Gold.b, a));

                // Stat steps: ▲ gains in green, ▼ drawbacks in red, with the value before → after.
                float fy = plate.yMax + 58 * scale, lh = 27 * scale;
                if (item.IsSpecial)
                {
                    var descStyle = Sized(ref styleCardDesc, small, 17, TextAnchor.UpperCenter);
                    descStyle.wordWrap = true;
                    float dw = r.width - 32 * scale;
                    // Shrink the text (17 → 12 px) until it fits above the stat lines: the five-card boss chest has narrow cards.
                    var content = new GUIContent(item.desc ?? "");
                    float room = r.yMax - fy - 40 * scale - item.effects.Length * lh;
                    int size = 17;
                    float dh = descStyle.CalcHeight(content, dw);
                    while (dh > room && size > 12)
                    {
                        descStyle.fontSize = Mathf.RoundToInt(--size * scale);
                        dh = descStyle.CalcHeight(content, dw);
                    }
                    dh = Mathf.Min(dh, room);
                    Text(new Rect(r.x + 16 * scale, fy, dw, dh), item.desc ?? "", descStyle, new Color(0.92f, 0.89f, 0.82f, a));
                    fy += dh + 6 * scale;
                }
                foreach (var fx in item.effects)
                {
                    var c = fx.IsGain ? Gain : Loss;
                    var row = new Rect(r.x + 16 * scale, fy, r.width - 32 * scale, lh);
                    Text(row, $"{Upgrades.Def(fx.kind).title}  {Upgrades.Arrows(fx)}", fxName, new Color(c.r, c.g, c.b, a));
                    Text(row, Upgrades.Preview(p.Stats, fx), fxValue, new Color(0.8f, 0.78f, 0.72f, a));
                    fy += lh;
                }
                if (replaces && !picked)
                {
                    string held = HeldESkillName(p);
                    Text(new Rect(r.x + 8 * scale, r.yMax - 36 * scale, r.width - 16 * scale, 30 * scale),
                        held != null ? (en ? $"Swaps: {held}" : $"교체: {held}") : Loc.T("교체", "Swap"),
                        Sized(ref styleCardSwap, small, 16, TextAnchor.MiddleCenter), WithA(KindColor(ItemKind.ESkill), a));
                }
                if (picked)
                    Text(new Rect(r.x, r.yMax - 36 * scale, r.width, 30 * scale), Loc.T("선택됨", "Selected"),
                        new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(19 * scale) }, new Color(Gold.r, Gold.g, Gold.b, a));
            }

            // Confirm button: unlocks with an item chosen.
            bool ready = g.CanConfirmUpgrades;
            var b = new Rect((Screen.width - 300 * scale) / 2f, y0 + ch + 34 * scale, 300 * scale, 62 * scale);
            if (mouseMoved && b.Contains(e.mousePosition)) g.OfferCursor = g.ConfirmSlot;
            if (e.type == EventType.MouseDown && b.Contains(e.mousePosition)) { g.ConfirmUpgrades(); e.Use(); }
            bool bHot = g.OfferCursor == g.ConfirmSlot;
            Skin(b, ready ? skinButtonActive : skinButtonIdle,
                ready ? (bHot ? new Color(0.36f, 0.27f, 0.1f) : new Color(0.24f, 0.18f, 0.07f)) : new Color(0.08f, 0.08f, 0.08f),
                a);
            Text(b, Loc.T("확인", "Confirm"), new GUIStyle(mid) { fontSize = Mathf.RoundToInt(28 * scale) },
                ready ? new Color(1f, 0.95f, 0.85f, a) : new Color(1f, 1f, 1f, 0.3f * a));
            // Reroll button (킹 강화 ▸ 리롤): right of confirm, with the rerolls left this run.
            if (g.ShowsReroll)
            {
                bool can = g.CanReroll;
                var rb = new Rect(b.xMax + 24 * scale, b.y + 6 * scale, 200 * scale, b.height - 12 * scale);
                if (mouseMoved && rb.Contains(e.mousePosition)) g.OfferCursor = g.RerollSlot;
                if (e.type == EventType.MouseDown && rb.Contains(e.mousePosition)) { g.RerollUpgrades(); e.Use(); }
                bool rHot = g.OfferCursor == g.RerollSlot;
                Skin(rb, can && rHot ? skinButtonActive : skinButtonIdle,
                    can ? (rHot ? new Color(0.36f, 0.27f, 0.1f) : new Color(0.16f, 0.13f, 0.08f)) : new Color(0.08f, 0.08f, 0.08f), a);
                Text(rb, en ? $"Reroll  {g.RerollsLeft}/{MetaProgress.RerollsPerRun}" : $"리롤  {g.RerollsLeft}/{MetaProgress.RerollsPerRun}", new GUIStyle(mid) { fontSize = Mathf.RoundToInt(22 * scale) },
                    can ? new Color(1f, 0.95f, 0.85f, a) : new Color(1f, 1f, 1f, 0.3f * a));
            }
            Text(new Rect(0, b.yMax + 10 * scale, Screen.width, 26 * scale),
                g.ShowsReroll
                    ? en ? $"Click  ·  keys 1–{n}  ·  ← → and Enter  ·  R / X Reroll" : $"클릭  ·  숫자 1–{n}  ·  ← → 와 Enter  ·  R / X 리롤"
                    : en ? $"Click  ·  keys 1–{n}  ·  ← → and Enter" : $"클릭  ·  숫자 1–{n}  ·  ← → 와 Enter",
                new GUIStyle(small) { fontSize = Mathf.RoundToInt(15 * scale) }, new Color(1f, 1f, 1f, 0.4f * a));
        }

        // ---------------------------------------------------------------- primitives

        // ---------------------------------------------------------------- low health

        static Texture2D vignette;

        /// <summary>Radial mask: clear in the middle, opaque at the edges (soft falloff).</summary>
        static Texture2D Vignette
        {
            get
            {
                if (vignette != null) return vignette;
                const int N = 128;
                vignette = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Vignette" };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.41421f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 1f, d));
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
                vignette.SetPixels32(px);
                vignette.Apply();
                return vignette;
            }
        }

        LowHealthFx lowHealth;

        /// <summary>Low health is shown by URP post-processing (<see cref="LowHealthFx"/>), not drawn here: just make sure it runs.</summary>
        void DrawLowHealthVignette(PlayerController p)
        {
            if (lowHealth == null && !TryGetComponent(out lowHealth)) lowHealth = gameObject.AddComponent<LowHealthFx>();
        }

        static void Fill(Rect r, Color c)
        {
            var prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prev;
        }

        static void Text(Rect r, string text, GUIStyle style, Color c)
        {
            var shadow = new Rect(r.x + 2, r.y + 2, r.width, r.height);
            style.normal.textColor = new Color(0, 0, 0, c.a * 0.8f);
            GUI.Label(shadow, text, style);
            style.normal.textColor = c;
            GUI.Label(r, text, style);
        }
    }
}
