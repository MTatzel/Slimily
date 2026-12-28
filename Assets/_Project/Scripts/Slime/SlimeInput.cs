using UnityEngine;
using UnityEngine.InputSystem;

public class SlimeInput : MonoBehaviour
{
    public Vector2 MoveInput { get; private set; }
    public Vector2 RawAimInput { get; private set; }

    public bool JumpPressedThisFrame { get; private set; }
    public bool JumpHeld { get; private set; }

    // Vereinte Taste: Drücken = Dash, Halten = Kugel-/Flummi-Modus
    public bool BallModePressedThisFrame { get; private set; }
    public bool BallModeHeld { get; private set; }
    public bool DashPressedThisFrame { get; private set; }

    // Hauptangriff/Peitsche & Ground Pound (Viereck/X, J, Linksklick)
    // Spucken (Kreis/B, E, Mittlere Maustaste)
    // Flummi-Ramm (R1/RB, K), Greif-Peitsche (L2/LT, Q)
    public bool AttackPressedThisFrame { get; private set; }
    public bool SpitPressedThisFrame { get; private set; }
    public bool RamPressedThisFrame { get; private set; }
    public bool WhipHookPressedThisFrame { get; private set; }

    private float stickDeadzone = 0.2f;
    private float jumpBufferDuration = 0.12f;
    private float dashBufferDuration = 0.12f;
    private float attackBufferDuration = 0.12f;
    private float spitBufferDuration = 0.12f;
    private float ramBufferDuration = 0.12f;
    private float whipHookBufferDuration = 0.12f;

    private float jumpBufferTimer;
    private float dashBufferTimer;
    private float attackBufferTimer;
    private float spitBufferTimer;
    private float ramBufferTimer;
    private float whipHookBufferTimer;

    public bool HasBufferedJump => jumpBufferTimer > 0f;
    public bool HasBufferedDash => dashBufferTimer > 0f;
    public bool HasBufferedAttack => attackBufferTimer > 0f;
    public bool HasBufferedSpit => spitBufferTimer > 0f;
    public bool HasBufferedRam => ramBufferTimer > 0f;
    public bool HasBufferedWhipHook => whipHookBufferTimer > 0f;

    public void Initialize(float deadzone, float jumpBuffer)
    {
        stickDeadzone = deadzone;
        jumpBufferDuration = jumpBuffer;
    }

    public void ConsumeJumpBuffer() => jumpBufferTimer = 0f;
    public void ConsumeDashBuffer() => dashBufferTimer = 0f;
    public void ConsumeAttackBuffer() => attackBufferTimer = 0f;
    public void ConsumeSpitBuffer() => spitBufferTimer = 0f;
    public void ConsumeRamBuffer() => ramBufferTimer = 0f;
    public void ConsumeWhipHookBuffer() => whipHookBufferTimer = 0f;

    public void ClearAllInputs()
    {
        MoveInput = Vector2.zero;
        RawAimInput = Vector2.zero;
        JumpPressedThisFrame = false;
        JumpHeld = false;
        BallModePressedThisFrame = false;
        BallModeHeld = false;
        DashPressedThisFrame = false;
        AttackPressedThisFrame = false;
        SpitPressedThisFrame = false;
        RamPressedThisFrame = false;
        WhipHookPressedThisFrame = false;
        jumpBufferTimer = 0f;
        dashBufferTimer = 0f;
        attackBufferTimer = 0f;
        spitBufferTimer = 0f;
        ramBufferTimer = 0f;
        whipHookBufferTimer = 0f;
    }

    public void ReadInput(bool blockInput = false)
    {
        if (blockInput)
        {
            ClearAllInputs();
            return;
        }

        Vector2 input = Vector2.zero;
        Vector2 rawAim = Vector2.zero;
        bool jumpPressed = false;
        bool jumpIsHeld = false;
        bool dashBallPressed = false;
        bool dashBallHeld = false;
        bool attackPressed = false;
        bool spitPressed = false;
        bool ramPressed = false;
        bool whipHookPressed = false;

        // --- 1. TASTATUR & MAUS ---
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1f;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1f;

            if (input.sqrMagnitude > 0.01f)
                rawAim = input.normalized;

            if (keyboard.spaceKey.wasPressedThisFrame) jumpPressed = true;
            if (keyboard.spaceKey.isPressed) jumpIsHeld = true;

            if (keyboard.leftShiftKey.wasPressedThisFrame) dashBallPressed = true;
            if (keyboard.leftShiftKey.isPressed) dashBallHeld = true;

            if (keyboard.jKey.wasPressedThisFrame) attackPressed = true;
            if (keyboard.eKey.wasPressedThisFrame) spitPressed = true;
            if (keyboard.kKey.wasPressedThisFrame) ramPressed = true;
            if (keyboard.qKey.wasPressedThisFrame) whipHookPressed = true;
        }

        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame) attackPressed = true;
            if (mouse.middleButton.wasPressedThisFrame) spitPressed = true;

            if (mouse.rightButton.wasPressedThisFrame) dashBallPressed = true;
            if (mouse.rightButton.isPressed) dashBallHeld = true;
        }

        // --- 2. GAMEPAD ---
        var gamepad = Gamepad.current;
        if (gamepad != null)
        {
            Vector2 stick = Vector2.zero;
            Vector2 rawStick = gamepad.leftStick.ReadValue();

            if (rawStick.magnitude >= stickDeadzone)
            {
                rawAim = rawStick.normalized;

                Vector2 stickDir = rawStick.normalized;
                float stickMag = Mathf.Clamp01((rawStick.magnitude - stickDeadzone) / (1f - stickDeadzone));

                if (Mathf.Abs(stickDir.x) > 0.7f)
                    stick = new Vector2(Mathf.Sign(stickDir.x) * stickMag, 0f);
                else if (Mathf.Abs(stickDir.y) > 0.7f)
                    stick = new Vector2(0f, Mathf.Sign(stickDir.y) * stickMag);
                else
                    stick = stickDir * stickMag;
            }

            Vector2 dpad = gamepad.dpad.ReadValue();
            if (dpad.sqrMagnitude > 0.1f)
            {
                input += dpad;
                rawAim = dpad.normalized;
            }
            else if (stick.sqrMagnitude > 0.01f)
            {
                input += stick;
            }

            // Sprung / Schweben: Kreuz / A
            if (gamepad.buttonSouth.wasPressedThisFrame) jumpPressed = true;
            if (gamepad.buttonSouth.isPressed) jumpIsHeld = true;

            // Hauptangriff (Schleim-Peitsche / Ground Pound): Viereck / X
            if (gamepad.buttonWest.wasPressedThisFrame) attackPressed = true;

            // Spucken: Kreis / B
            if (gamepad.buttonEast.wasPressedThisFrame) spitPressed = true;

            // Flummi-Ramm-Angriff: R1 / RB
            if (gamepad.rightShoulder.wasPressedThisFrame) ramPressed = true;

            // Greif-Peitsche: L2 / LT
            if (gamepad.leftTrigger.wasPressedThisFrame) whipHookPressed = true;

            // Dash + Flummi-Modus: R2 / RT
            if (gamepad.rightTrigger.wasPressedThisFrame) dashBallPressed = true;
            if (gamepad.rightTrigger.isPressed) dashBallHeld = true;
        }

        input.x = Mathf.Clamp(input.x, -1f, 1f);
        input.y = Mathf.Clamp(input.y, -1f, 1f);

        if (jumpPressed) jumpBufferTimer = jumpBufferDuration;
        else if (jumpBufferTimer > 0f) jumpBufferTimer -= Time.unscaledDeltaTime;

        if (dashBallPressed) dashBufferTimer = dashBufferDuration;
        else if (dashBufferTimer > 0f) dashBufferTimer -= Time.unscaledDeltaTime;

        if (attackPressed) attackBufferTimer = attackBufferDuration;
        else if (attackBufferTimer > 0f) attackBufferTimer -= Time.unscaledDeltaTime;

        if (spitPressed) spitBufferTimer = spitBufferDuration;
        else if (spitBufferTimer > 0f) spitBufferTimer -= Time.unscaledDeltaTime;

        if (ramPressed) ramBufferTimer = ramBufferDuration;
        else if (ramBufferTimer > 0f) ramBufferTimer -= Time.unscaledDeltaTime;

        if (whipHookPressed) whipHookBufferTimer = whipHookBufferDuration;
        else if (whipHookBufferTimer > 0f) whipHookBufferTimer -= Time.unscaledDeltaTime;

        MoveInput = input;
        RawAimInput = rawAim;
        JumpPressedThisFrame = jumpPressed;
        JumpHeld = jumpIsHeld;
        BallModePressedThisFrame = dashBallPressed;
        BallModeHeld = dashBallHeld;
        DashPressedThisFrame = dashBallPressed;
        AttackPressedThisFrame = attackPressed;
        SpitPressedThisFrame = spitPressed;
        RamPressedThisFrame = ramPressed;
        WhipHookPressedThisFrame = whipHookPressed;
    }
}