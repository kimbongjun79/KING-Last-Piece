using UnityEngine;
using UnityEngine.InputSystem;

namespace KingLastPiece
{
    /// <summary>
    /// Thin wrapper over the Input System devices (keyboard/mouse + gamepad).
    /// Souls-style layout: R1 light, R2 heavy, B/Circle dodge, R3 lock-on, X/Square flask.
    /// </summary>
    public static class GameInput
    {
        // Automation shares the real input path, including item-specific hold/release handling.
        public static bool BotEnabled;
        public static Vector2 BotMove;
        /// <summary>Automation's camera turn this frame (degrees, like <see cref="Look"/>).</summary>
        public static Vector2 BotLook;
        public static bool BotLight, BotHeavy, BotDodge, BotSkill;
        static bool BotActive => BotEnabled && GameManager.Instance != null && GameManager.Instance.IsEndless;
        public static Vector2 Move
        {
            get
            {
                if (BotActive) return BotMove;
                Vector2 v = Vector2.zero;
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1f;
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1f;
                }
                var gp = Gamepad.current;
                if (gp != null)
                {
                    Vector2 s = gp.leftStick.ReadValue();
                    if (s.sqrMagnitude > v.sqrMagnitude) v = s;
                }
                return Vector2.ClampMagnitude(v, 1f);
            }
        }

        /// <summary>Camera look delta in degrees for this frame.</summary>
        public static Vector2 Look
        {
            get
            {
                if (BotActive) return BotLook;
                Vector2 v = Vector2.zero;
                var m = Mouse.current;
                if (m != null && Cursor.lockState == CursorLockMode.Locked)
                    v += m.delta.ReadValue() * (0.12f * GameSettings.MouseSensitivity);
                var gp = Gamepad.current;
                if (gp != null)
                    v += gp.rightStick.ReadValue() * (160f * Time.unscaledDeltaTime);
                return v;
            }
        }

        public static bool LightAttack =>
            BotActive ? BotLight :
            (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
            (Keyboard.current != null && Keyboard.current.jKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.rightShoulder.wasPressedThisFrame);

        /// <summary>Light attack button held down (holding keeps the combo going).</summary>
        public static bool LightHeld =>
            BotActive ? BotLight :
            (Mouse.current != null && Mouse.current.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked) ||
            (Keyboard.current != null && Keyboard.current.jKey.isPressed) ||
            (Gamepad.current != null && Gamepad.current.rightShoulder.isPressed);

        /// <summary>Heavy attack button held down (holding repeats the heavy).</summary>
        public static bool HeavyHeld =>
            BotActive ? BotHeavy :
            (Mouse.current != null && Mouse.current.rightButton.isPressed && Cursor.lockState == CursorLockMode.Locked) ||
            (Keyboard.current != null && Keyboard.current.kKey.isPressed) ||
            (Gamepad.current != null && Gamepad.current.rightTrigger.isPressed);

        public static bool HeavyAttack =>
            BotActive ? BotHeavy :
            (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) ||
            (Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.rightTrigger.wasPressedThisFrame);

        /// <summary>Sprint button held (Shift / L3).</summary>
        public static bool SprintHeld =>
            (Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed)) ||
            (Gamepad.current != null && Gamepad.current.leftStickButton.isPressed);

        public static bool Dodge =>
            BotActive ? BotDodge :
            (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);

        public static bool LockOn =>
            (Keyboard.current != null && (Keyboard.current.qKey.wasPressedThisFrame ||
                (Keyboard.current.tabKey.wasPressedThisFrame && (GameManager.Instance == null || !GameManager.Instance.IsTutorial)))) ||
            (Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.rightStickButton.wasPressedThisFrame);

        public static bool Heal =>
            BotActive ? false :
            (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);

        /// <summary>Item cards (무쌍): reroll the offer — R or the pad's X / Square (West), pressed this frame.</summary>
        public static bool Reroll =>
            (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);

        /// <summary>E skill (무쌍): E key or the pad's Y / Triangle (North), pressed this frame.</summary>
        public static bool ESkillPressed =>
            BotActive ? BotSkill :
            (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame);

        /// <summary>E skill button held down.</summary>
        public static bool ESkillHeld =>
            BotActive ? BotSkill :
            (Keyboard.current != null && Keyboard.current.eKey.isPressed) ||
            (Gamepad.current != null && Gamepad.current.buttonNorth.isPressed);

        /// <summary>E skill button let go this frame.</summary>
        public static bool ESkillReleased =>
            BotActive ? false :
            (Keyboard.current != null && Keyboard.current.eKey.wasReleasedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonNorth.wasReleasedThisFrame);

        public static bool Confirm =>
            (Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame));

        /// <summary>Number key 1–9 pressed this frame (top row or keypad), or 0.</summary>
        public static int NumberPressed
        {
            get
            {
                var kb = Keyboard.current;
                if (kb == null) return 0;
                for (int i = 1; i <= 9; i++)
                    if (kb[Key.Digit1 + (i - 1)].wasPressedThisFrame || kb[Key.Numpad1 + (i - 1)].wasPressedThisFrame) return i;
                return 0;
            }
        }

        /// <summary>Menu left/right this frame: −1, +1 or 0 (A/D, arrows, d-pad, shoulders).</summary>
        public static int MenuStep
        {
            get
            {
                var kb = Keyboard.current;
                var gp = Gamepad.current;
                if ((kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)) ||
                    (gp != null && (gp.dpad.left.wasPressedThisFrame || gp.leftShoulder.wasPressedThisFrame))) return -1;
                if ((kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)) ||
                    (gp != null && (gp.dpad.right.wasPressedThisFrame || gp.rightShoulder.wasPressedThisFrame))) return 1;
                return 0;
            }
        }

        /// <summary>Menu up/down this frame: −1 (up), +1 (down) or 0 (W/S, arrows, d-pad).</summary>
        public static int MenuVStep
        {
            get
            {
                var kb = Keyboard.current;
                var gp = Gamepad.current;
                if ((kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)) ||
                    (gp != null && gp.dpad.up.wasPressedThisFrame)) return -1;
                if ((kb != null && (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)) ||
                    (gp != null && gp.dpad.down.wasPressedThisFrame)) return 1;
                return 0;
            }
        }

        /// <summary>Closes a menu window: Esc or the pad's B / Circle.</summary>
        public static bool Back =>
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);

        /// <summary>Pause menu ▸ main menu: M or the pad's Select / View.</summary>
        public static bool MainMenu =>
            (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.selectButton.wasPressedThisFrame);

        public static bool Pause =>
            BotActive ? false :
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
    }
}
