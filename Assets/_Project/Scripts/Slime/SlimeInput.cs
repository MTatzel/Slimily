using UnityEngine;
using UnityEngine.InputSystem;

public class SlimeInput : MonoBehaviour
{
    public Vector2 MoveInput { get; private set; }
    public bool JumpPressedThisFrame { get; private set; }
    public bool JumpHeld { get; private set; }

    // Vorbereitung für Sprint 1 (Blob werfen / zurückrufen)
    public bool BlobPressedThisFrame { get; private set; }
    public bool BlobHeld { get; private set; }

    private float stickDeadzone = 0.2f;
    private float jumpBufferDuration = 0.12f;
    private float blobBufferDuration = 0.12f;

    private float jumpBufferTimer;
    private float blobBufferTimer;

    public bool HasBufferedJump => jumpBufferTimer > 0f;
    public bool HasBufferedBlob => blobBufferTimer > 0f;

    public void Initialize(float deadzone, float jumpBuffer)
    {
        stickDeadzone = deadzone;
        jumpBufferDuration = jumpBuffer;
    }

    public void ConsumeJumpBuffer() => jumpBufferTimer = 0f;
    public void ConsumeBlobBuffer() => blobBufferTimer = 0f;

    public void ClearAllInputs()
    {
        MoveInput = Vector2.zero;
        JumpPressedThisFrame = false;
        JumpHeld = false;
        BlobPressedThisFrame = false;
        BlobHeld = false;
        jumpBufferTimer = 0f;
        blobBufferTimer = 0f;
    }

    public void ReadInput(bool blockInput = false)
    {
        if (blockInput)
        {
            ClearAllInputs();
            return;
        }

        Vector2 input = Vector2.zero;
        bool jumpPressed = false;
        bool jumpIsHeld = false;
        bool blobPressed = false;
        bool blobIsHeld = false;

        // --- 1. TASTATUR & MAUS ---
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1f;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1f;

            if (keyboard.spaceKey.wasPressedThisFrame) jumpPressed = true;
            if (keyboard.spaceKey.isPressed) jumpIsHeld = true;

            if (keyboard.eKey.wasPressedThisFrame || keyboard.leftShiftKey.wasPressedThisFrame) blobPressed = true;
            if (keyboard.eKey.isPressed || keyboard.leftShiftKey.isPressed) blobIsHeld = true;
        }

        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.rightButton.wasPressedThisFrame) blobPressed = true;
            if (mouse.rightButton.isPressed) blobIsHeld = true;
        }

        // --- 2. GAMEPAD ---
        var gamepad = Gamepad.current;
        if (gamepad != null)
        {
            Vector2 stick = Vector2.zero;
            Vector2 rawStick = gamepad.leftStick.ReadValue();

            if (rawStick.magnitude >= stickDeadzone)
            {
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
                input += dpad;
            else if (stick.sqrMagnitude > 0.01f)
                input += stick;

            // Sprung / Schweben auf Kreuz (Button South)
            if (gamepad.buttonSouth.wasPressedThisFrame) jumpPressed = true;
            if (gamepad.buttonSouth.isPressed) jumpIsHeld = true;

            // Blob-Wurf auf Viereck (Button West) oder R1/R2
            if (gamepad.buttonWest.wasPressedThisFrame || gamepad.rightShoulder.wasPressedThisFrame || gamepad.rightTrigger.wasPressedThisFrame)
                blobPressed = true;
            if (gamepad.buttonWest.isPressed || gamepad.rightShoulder.isPressed || gamepad.rightTrigger.isPressed)
                blobIsHeld = true;
        }

        input.x = Mathf.Clamp(input.x, -1f, 1f);
        input.y = Mathf.Clamp(input.y, -1f, 1f);

        if (jumpPressed) jumpBufferTimer = jumpBufferDuration;
        else if (jumpBufferTimer > 0f) jumpBufferTimer -= Time.deltaTime;

        if (blobPressed) blobBufferTimer = blobBufferDuration;
        else if (blobBufferTimer > 0f) blobBufferTimer -= Time.deltaTime;

        MoveInput = input;
        JumpPressedThisFrame = jumpPressed;
        JumpHeld = jumpIsHeld;
        BlobPressedThisFrame = blobPressed;
        BlobHeld = blobIsHeld;
    }
}