using UnityEngine;
using UnityEngine.InputSystem;

public class SlimeInput : MonoBehaviour
{
    public Vector2 MoveInput { get; private set; }
    public Vector2 RawAimInput { get; private set; }

    public bool JumpPressedThisFrame { get; private set; }
    public bool JumpHeld { get; private set; }

    public bool SprintPressedThisFrame { get; private set; }
    public bool SprintHeld { get; private set; }

    public bool AttackPressedThisFrame { get; private set; }

    public bool BlobPressedThisFrame { get; private set; }
    public bool BlobHeld { get; private set; }
    public bool BlobReleasedThisFrame { get; private set; }

    private float stickDeadzone = 0.2f;
    private float jumpBufferDuration = 0.12f;
    private float blobBufferDuration = 0.12f;
    private float attackBufferDuration = 0.12f;

    private float jumpBufferTimer;
    private float blobBufferTimer;
    private float attackBufferTimer;

    public bool HasBufferedJump => jumpBufferTimer > 0f;
    public bool HasBufferedBlob => blobBufferTimer > 0f;
    public bool HasBufferedAttack => attackBufferTimer > 0f;

    public void Initialize(float deadzone, float jumpBuffer)
    {
        stickDeadzone = deadzone;
        jumpBufferDuration = jumpBuffer;
    }

    public void ConsumeJumpBuffer() => jumpBufferTimer = 0f;
    public void ConsumeBlobBuffer() => blobBufferTimer = 0f;
    public void ConsumeAttackBuffer() => attackBufferTimer = 0f;

    public void ClearAllInputs()
    {
        MoveInput = Vector2.zero;
        RawAimInput = Vector2.zero;
        JumpPressedThisFrame = false;
        JumpHeld = false;
        SprintPressedThisFrame = false;
        SprintHeld = false;
        AttackPressedThisFrame = false;
        BlobPressedThisFrame = false;
        BlobHeld = false;
        BlobReleasedThisFrame = false;
        jumpBufferTimer = 0f;
        blobBufferTimer = 0f;
        attackBufferTimer = 0f;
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
        bool sprintPressed = false;
        bool sprintIsHeld = false;
        bool attackPressed = false;
        bool blobPressed = false;
        bool blobIsHeld = false;
        bool blobReleased = false;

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

            // Springen / Schweben
            if (keyboard.spaceKey.wasPressedThisFrame) jumpPressed = true;
            if (keyboard.spaceKey.isPressed) jumpIsHeld = true;

            // Sprinten
            if (keyboard.leftShiftKey.wasPressedThisFrame) sprintPressed = true;
            if (keyboard.leftShiftKey.isPressed) sprintIsHeld = true;

            // Basis-Angriff (Tastatur-Only)
            if (keyboard.jKey.wasPressedThisFrame) attackPressed = true;

            // Blob & Absorbieren
            if (keyboard.eKey.wasPressedThisFrame || keyboard.kKey.wasPressedThisFrame) blobPressed = true;
            if (keyboard.eKey.isPressed || keyboard.kKey.isPressed) blobIsHeld = true;
            if (keyboard.eKey.wasReleasedThisFrame || keyboard.kKey.wasReleasedThisFrame) blobReleased = true;
        }

        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame) attackPressed = true;

            if (mouse.rightButton.wasPressedThisFrame) blobPressed = true;
            if (mouse.rightButton.isPressed) blobIsHeld = true;
            if (mouse.rightButton.wasReleasedThisFrame) blobReleased = true;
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

            // Sprung / Schweben auf Kreuz / A
            if (gamepad.buttonSouth.wasPressedThisFrame) jumpPressed = true;
            if (gamepad.buttonSouth.isPressed) jumpIsHeld = true;

            // Basis-Angriff auf Viereck / X
            if (gamepad.buttonWest.wasPressedThisFrame) attackPressed = true;

            // Sprinten auf R2 / RT
            if (gamepad.rightTrigger.wasPressedThisFrame) sprintPressed = true;
            if (gamepad.rightTrigger.isPressed) sprintIsHeld = true;

            // Blob & Absorbieren auf R1 / RB
            if (gamepad.rightShoulder.wasPressedThisFrame) blobPressed = true;
            if (gamepad.rightShoulder.isPressed) blobIsHeld = true;
            if (gamepad.rightShoulder.wasReleasedThisFrame) blobReleased = true;
        }

        input.x = Mathf.Clamp(input.x, -1f, 1f);
        input.y = Mathf.Clamp(input.y, -1f, 1f);

        if (jumpPressed) jumpBufferTimer = jumpBufferDuration;
        else if (jumpBufferTimer > 0f) jumpBufferTimer -= Time.unscaledDeltaTime;

        if (blobPressed) blobBufferTimer = blobBufferDuration;
        else if (blobBufferTimer > 0f) blobBufferTimer -= Time.unscaledDeltaTime;

        if (attackPressed) attackBufferTimer = attackBufferDuration;
        else if (attackBufferTimer > 0f) attackBufferTimer -= Time.unscaledDeltaTime;

        MoveInput = input;
        RawAimInput = rawAim;
        JumpPressedThisFrame = jumpPressed;
        JumpHeld = jumpIsHeld;
        SprintPressedThisFrame = sprintPressed;
        SprintHeld = sprintIsHeld;
        AttackPressedThisFrame = attackPressed;
        BlobPressedThisFrame = blobPressed;
        BlobHeld = blobIsHeld;
        BlobReleasedThisFrame = blobReleased;
    }
}