using UnityEngine;
using UnityEngine.InputSystem;

namespace KingLastPiece
{
    /// <summary>Guided normal-mode controls in the existing practice scene; no progress is saved.</summary>
    public sealed class TutorialDirector : MonoBehaviour
    {
        enum Step { Move, Look, Sprint, Combo, Charge, Dodge, Perfect, Throw, Lock, Heal, Posture, Combat, Exit }
        const float CompletionBeat = 0.65f;
        static readonly string[] TitlesKo = { "이동", "시점", "달리기", "약공격 4연타", "강공격 차징", "구르기", "완벽한 회피", "로열 스로우", "락온", "회복약", "경직·띄우기", "실전", "훈련 종료" };
        static readonly string[] TitlesEn = { "Move", "Camera", "Sprint", "4-Hit Light Attack", "Heavy Attack Charge", "Dodge", "Perfect Dodge", "Royal Throw", "Lock-On", "Potion", "Stagger & Launch", "Combat", "Training Complete" };
        static readonly string[] InstructionsKo =
        {
            "WASD / 왼쪽 스틱으로 3m 이동하세요.",
            "마우스 / 오른쪽 스틱으로 시점을 45도 돌려 보세요.",
            "Shift / L3를 누르고 3m 달리세요.",
            "허수아비 앞에서 좌클릭·J / R1을 눌러 4연타를 모두 맞히세요. (길게 눌러도 됩니다)",
            "우클릭·K / R2를 끝까지 모은 뒤 떼어 강공격을 펼치세요.",
            "Space / B·○로 구르세요.",
            "좌클릭·J / R1 한 번으로 폰을 취약하게 만든 뒤, 공격 직전 Space / B·○로 구르세요.",
            "폰을 약공격으로 취약하게 만든 뒤 완벽한 회피 → 좌클릭·J / R1로 던지세요.",
            "Q·휠 클릭 / R3로 허수아비를 락온하세요. (튜토리얼에서 Tab은 건너뛰기)",
            "R / X·□로 회복약을 마셔 체력을 회복하세요.",
            "좌클릭·J / R1 연타로 경직·취약 상태를 만든 뒤 우클릭·K / R2로 띄우세요.",
            "배운 기술을 활용해 폰 2기를 처치하세요. 회복약 R / X·□도 활용하세요.",
            "훈련을 마쳤습니다! Enter / A·×로 일반 모드 타이틀로 돌아가세요."
        };
        static readonly string[] InstructionsEn =
        {
            "Move 3m with WASD / Left Stick.",
            "Turn the camera 45° with Mouse / Right Stick.",
            "Hold Shift / L3 and sprint 3m.",
            "At the dummy, press Left Click·J / R1 and land all 4 hits. (Holding works too)",
            "Fully charge Right Click·K / R2, then release for a Heavy Attack.",
            "Dodge with Space / B·○.",
            "Make a Pawn vulnerable with one Left Click·J / R1, then dodge with Space / B·○ just before it attacks.",
            "Make a Pawn vulnerable with Light Attacks, Perfect Dodge → throw it with Left Click·J / R1.",
            "Lock on to the dummy with Q·Wheel Click / R3. (Tab skips in the tutorial)",
            "Drink a potion with R / X·□ to restore HP.",
            "Mash Left Click·J / R1 to Stagger it, then launch with Right Click·K / R2.",
            "Defeat 2 Pawns with what you learned. Use potions (R / X·□) too.",
            "Training complete! Press Enter / A·× to return to the Normal Mode title."
        };

        GameManager game;
        PracticeArena arena;
        PlayerController player;
        EnemyBase target;
        readonly EnemyBase[] combatants = new EnemyBase[2];
        Step step;
        Vector3 lastPosition;
        Quaternion lastView;
        float distance, turn, beat = -1f, healHealth;
        int justBefore, throwsBefore, flasksBefore, comboStep, comboMask;
        bool fullCharge, vulnerable, healPrepared;
        GUIStyle titleStyle, bodyStyle, hintStyle;

        void Start()
        {
            arena = GetComponent<PracticeArena>();
            game = GameManager.Instance;
            player = game.Player;
            player.OnComboStep += ComboStarted;
            Begin(Step.Move);
        }

        void OnDestroy()
        {
            if (player != null) player.OnComboStep -= ComboStarted;
        }

        void ComboStarted(int index, int count)
        {
            if (step != Step.Combo) return;
            comboStep = index;
            if (index == 1) comboMask = 0;
        }

        void Begin(Step next)
        {
            step = next;
            beat = -1f;
            distance = turn = 0f;
            comboStep = comboMask = 0;
            fullCharge = vulnerable = false;
            // Keep the perfect-dodge target and its slow-motion opportunity for the throw lesson.
            if (step != Step.Throw)
            {
                bool dummy = step == Step.Combo || step == Step.Charge || step == Step.Lock || step == Step.Posture;
                int pawns = step == Step.Perfect ? 1 : step == Step.Combat ? 2 : 0;
                target = arena.PrepareTutorial(dummy, pawns);
            }
            if (step == Step.Perfect) PrepareThrowTarget();
            player.GodMode = step != Step.Combat;
            if (step == Step.Combat)
            {
                int i = 0;
                foreach (var enemy in game.Enemies)
                    if (enemy != null && !enemy.IsDead && i < combatants.Length) combatants[i++] = enemy;
            }
            healPrepared = false;
            justBefore = player.JustDodgeCount;
            // A throw during the perfect-dodge completion beat still counts in the next lesson.
            if (step != Step.Throw) throwsBefore = player.ThrowCount;
            flasksBefore = player.Flasks;
            healHealth = player.Health;
            lastPosition = player.FlatPos;
            lastView = game.Rig.transform.rotation;
        }

        void LateUpdate()
        {
            if (game == null || game.Paused || game.State != GameManager.GameState.Playing) return;
            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
            {
                Advance();
                return;
            }
            if (beat >= 0f)
            {
                beat -= Time.unscaledDeltaTime;
                if (beat <= 0f) Advance();
                return;
            }
            if (step == Step.Heal && !healPrepared && !player.IsInvulnerable)
            {
                player.GodMode = false;
                bool hurt = player.TakeHit(player.MaxHealth * 0.35f, 0f, player.FlatPos + Vector3.forward);
                player.GodMode = true;
                if (hurt)
                {
                    healPrepared = true;
                    healHealth = player.Health;
                    flasksBefore = player.Flasks;
                }
            }
            float moved = Vector3.Distance(lastPosition, player.FlatPos);
            lastPosition = player.FlatPos;
            if (step == Step.Move && GameInput.Move.sqrMagnitude > 0.01f) distance += moved;
            if (step == Step.Sprint && player.IsSprinting) distance += moved;
            Quaternion view = game.Rig.transform.rotation;
            if (step == Step.Look) turn += Quaternion.Angle(lastView, view);
            lastView = view;
            if (step == Step.Combo && player.IsAttacking && player.CurrentAttack != null && !player.CurrentAttack.heavy && player.SwingHits > 0 && comboStep >= 1 && comboStep <= 4)
                comboMask |= 1 << (comboStep - 1);
            if (step == Step.Charge && player.IsCharging && player.ChargeLevel >= 0.99f) fullCharge = true;
            if (step == Step.Posture && target != null)
            {
                var posture = target.GetComponent<StaggerController>();
                if (target.IsExposed || (posture != null && posture.Vulnerable)) vulnerable = true;
            }
            bool complete = step switch
            {
                Step.Move => distance >= 3f,
                Step.Look => turn >= 45f,
                Step.Sprint => distance >= 3f,
                Step.Combo => comboMask == 15,
                Step.Charge => fullCharge && player.IsAttacking && player.CurrentAttack != null && player.CurrentAttack.heavy,
                Step.Dodge => player.IsDodging,
                Step.Perfect => player.JustDodgeCount > justBefore,
                Step.Throw => player.ThrowCount > throwsBefore,
                Step.Lock => player.LockTarget != null,
                Step.Heal => healPrepared && player.Flasks < flasksBefore && player.Health > healHealth && player.IsIdle,
                Step.Posture => vulnerable && target != null && target.IsAirborne,
                Step.Combat => (combatants[0] == null || combatants[0].IsDead) && (combatants[1] == null || combatants[1].IsDead),
                _ => false
            };
            if (complete)
            {
                beat = CompletionBeat;
                Sfx.Play("UI_Confirm");
            }
            else if (step == Step.Exit && GameInput.Confirm) game.QuitToTitle();
            else if ((step == Step.Combo || step == Step.Charge || step == Step.Posture || step == Step.Lock || step == Step.Perfect || step == Step.Throw) && (target == null || target.IsDead) && !player.IsCountering)
            {
                // Real opponents can be killed before a lesson succeeds; reset that lesson for another attempt.
                Step retry = step;
                target = arena.PrepareTutorial(retry != Step.Perfect && retry != Step.Throw, retry == Step.Perfect || retry == Step.Throw ? 1 : 0);
                if (retry == Step.Perfect || retry == Step.Throw) PrepareThrowTarget();
                if (retry == Step.Combo) comboMask = 0;
                if (retry == Step.Posture) vulnerable = false;
            }
        }

        void PrepareThrowTarget()
        {
            if (target == null) return;
            var posture = target.GetComponent<StaggerController>();
            if (posture == null) return;
            // One real light hit opens a generous rehearsal window; the final combat uses untouched pawns.
            posture.Profile.maxGauge = 4f;
            posture.Profile.exposedDuration = 20f;
        }

        void Advance()
        {
            if (step == Step.Exit) { game.QuitToTitle(); return; }
            Begin((Step)((int)step + 1));
        }

        void OnGUI()
        {
            if (game == null || game.Paused || game.State != GameManager.GameState.Playing) return;
            float scale = Screen.height / 1080f;
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft };
                bodyStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
                hintStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
            }
            titleStyle.fontSize = Mathf.RoundToInt(26f * scale);
            bodyStyle.fontSize = Mathf.RoundToInt(20f * scale);
            hintStyle.fontSize = Mathf.RoundToInt(16f * scale);
            float width = 760f * scale;
            float x = Mathf.Max((Screen.width - width) * 0.5f, 400f * scale);
            width = Mathf.Min(width, Screen.width - x - 20f * scale);
            var panel = new Rect(x, 70f * scale, width, 180f * scale);
            Color previous = GUI.color;
            GUI.color = new Color(0.025f, 0.03f, 0.04f, 0.94f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = new Color(0.8f, 0.65f, 0.3f, 0.9f);
            float border = Mathf.Max(1f, scale);
            GUI.DrawTexture(new Rect(panel.x, panel.y, panel.width, border), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(panel.x, panel.yMax - border, panel.width, border), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(panel.x, panel.y, border, panel.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(panel.xMax - border, panel.y, border, panel.height), Texture2D.whiteTexture);
            GUI.color = previous;
            bool en = Loc.En;
            string[] titles = en ? TitlesEn : TitlesKo;
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 10f * scale, width - 36f * scale, 38f * scale), en
                ? $"Tutorial  {(int)step + 1}/{titles.Length}  ·  {titles[(int)step]}" + (beat >= 0f ? "  Done!" : "")
                : $"튜토리얼  {(int)step + 1}/{titles.Length}  ·  {titles[(int)step]}" + (beat >= 0f ? "  완료!" : ""), titleStyle);
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 56f * scale, width - 36f * scale, 64f * scale), (en ? InstructionsEn : InstructionsKo)[(int)step], bodyStyle);
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 132f * scale, width - 36f * scale, 40f * scale), en
                ? "Tab  Skip step    ·    Esc / Start  Pause    ·    Pause → Exit tutorial"
                : "Tab  단계 건너뛰기    ·    Esc / Start  일시정지    ·    일시정지 → 튜토리얼 나가기", hintStyle);
        }
    }
}
