using UnityEngine;

public class SlimeAbilities : MonoBehaviour
{
    [Header("Metroidvania-Freischaltungen")]
    public bool canSprint = true;
    public bool canThrowBlob = true;
    public bool canBalloonFloat = true;
    public bool canWallClimb = false;
    public bool canDoubleJump = false;
    public bool canCeilingClimb = false;

    // --- Laufzeit-Status ---
    public int RemainingAirJumps { get; private set; }
    public float RemainingFloatTime { get; private set; }
    public bool IsBalloonFloating { get; set; }
    public bool HasUsedBlobReset { get; private set; }

    public bool IsSprinting { get; set; }
    public float SprintBurstTimer { get; private set; }
    public float SprintBurstCooldownTimer { get; private set; }
    public bool IsInSprintBurst => SprintBurstTimer > 0f;

    public Vector2 LastFacingDirection { get; private set; } = Vector2.right;

    private SlimeData data;

    public void Initialize(SlimeData slimeData)
    {
        data = slimeData;
        ResetAllCharges();
    }

    public void TickTimers(float deltaTime)
    {
        if (SprintBurstTimer > 0f)
            SprintBurstTimer = Mathf.Max(0f, SprintBurstTimer - deltaTime);

        if (SprintBurstCooldownTimer > 0f)
            SprintBurstCooldownTimer = Mathf.Max(0f, SprintBurstCooldownTimer - deltaTime);
    }

    public void UpdateFacingDirection(Vector2 moveInput, Vector2 currentTangent, float currentTraverseSign)
    {
        if (Mathf.Abs(currentTraverseSign) > 0.01f)
        {
            Vector2 dir = (currentTangent * Mathf.Sign(currentTraverseSign)).normalized;
            if (dir.sqrMagnitude > 0.1f)
                LastFacingDirection = dir;
        }
        else if (Mathf.Abs(moveInput.x) > 0.15f)
        {
            LastFacingDirection = new Vector2(Mathf.Sign(moveInput.x), 0f);
        }
    }

    /// <summary>
    /// Prüft anhand der Flächen-Normale, ob der Slime sich an dieser Fläche festkleben darf.
    /// </summary>
    public bool CanAttachToSurface(Vector2 surfaceNormal)
    {
        if (surfaceNormal.y > 0.5f) return true;                     // Boden: immer erlaubt
        if (Mathf.Abs(surfaceNormal.x) > 0.5f) return canWallClimb;  // Wand: erst nach Upgrade
        if (surfaceNormal.y < -0.5f) return canCeilingClimb;         // Decke: erst nach Upgrade
        return true;
    }

    public void ResetAllCharges()
    {
        RefreshAirChargesFromBlob();
        HasUsedBlobReset = false;
    }

    public void RefreshAirChargesFromBlob()
    {
        int maxJumps = (data != null) ? Mathf.Max(1, data.maxAirJumps) : 1;
        float maxFloat = (data != null && data.maxFloatDuration > 0f) ? data.maxFloatDuration : 1.25f;

        RemainingAirJumps = maxJumps;
        RemainingFloatTime = maxFloat;
        IsBalloonFloating = false;
    }

    // --- Sprint ---
    public bool CanTriggerSprintBurst()
    {
        return canSprint
            && data != null
            && data.sprintMode == SprintMode.BurstThenHold
            && SprintBurstCooldownTimer <= 0f;
    }

    public void TriggerSprintBurst()
    {
        if (data == null) return;
        SprintBurstTimer = Mathf.Max(0.05f, data.sprintBurstDuration);
        SprintBurstCooldownTimer = Mathf.Max(SprintBurstTimer, data.sprintBurstCooldown);
    }

    public void CancelSprintBurst()
    {
        SprintBurstTimer = 0f;
    }

    public float GetCurrentMoveSpeed()
    {
        if (data == null) return 8f;

        float baseSprint = data.sprintSpeed > data.moveSpeed ? data.sprintSpeed : data.moveSpeed * 1.4f;

        if (IsInSprintBurst)
            return baseSprint * Mathf.Max(1f, data.sprintBurstSpeedMultiplier);

        if (IsSprinting)
            return baseSprint;

        return data.moveSpeed;
    }

    // --- Anti-Sequence-Break: 1x Klebe-Sprung-Reset pro Bodenkontakt ---
    public bool CanUseBlobReset() => !HasUsedBlobReset;
    public void ConsumeBlobReset() => HasUsedBlobReset = true;

    // --- Doppelsprung ---
    public bool CanUseDoubleJump() => canDoubleJump && RemainingAirJumps > 0;
    public void ConsumeDoubleJump() => RemainingAirJumps = Mathf.Max(0, RemainingAirJumps - 1);

    // --- Ballon-Schweben ---
    public bool CanUseBalloonFloat() => canBalloonFloat && RemainingFloatTime > 0f;

    public void ConsumeFloatTime(float deltaTime)
    {
        RemainingFloatTime = Mathf.Max(0f, RemainingFloatTime - deltaTime);
        if (RemainingFloatTime <= 0f)
            IsBalloonFloating = false;
    }
}