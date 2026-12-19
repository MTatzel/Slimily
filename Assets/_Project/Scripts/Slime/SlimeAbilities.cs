using UnityEngine;

public class SlimeAbilities : MonoBehaviour
{
    [Header("Metroidvania-Freischaltungen")]
    public bool canBallMode = true;
    public bool canDash = true;
    public bool canBalloonFloat = true;
    public bool canWallClimb = true;
    public bool canCeilingClimb = true;
    public bool canDoubleJump = false;
    public bool canWhipAttack = true;
    public bool canRamAttack = true;
    public bool canBlob = true;
    public bool canGrapple = false;

    // --- Laufzeit-Status ---
    public int RemainingAirJumps { get; private set; }
    public int RemainingAirDashes { get; private set; }
    public int RemainingBounceChains { get; private set; }
    public int RemainingAirBlobs { get; private set; }
    public float RemainingFloatTime { get; private set; }
    public float DashCooldownTimer { get; private set; }
    public float BallModeSwitchCooldownTimer { get; private set; }
    public float WhipAttackCooldownTimer { get; private set; }
    public float RamAttackCooldownTimer { get; private set; }
    public float BlobCooldownTimer { get; private set; }
    public float GrappleCooldownTimer { get; private set; }

    public bool IsBallMode { get; private set; }
    public bool IsDashing { get; set; }
    public bool IsBalloonFloating { get; set; }
    public bool IsRamAttacking { get; set; }

    public Vector2 LastFacingDirection { get; private set; } = Vector2.right;

    private SlimeData data;

    public void Initialize(SlimeData slimeData)
    {
        data = slimeData;
        ResetAllCharges();
    }

    public void TickTimers(float deltaTime)
    {
        if (DashCooldownTimer > 0f)
            DashCooldownTimer = Mathf.Max(0f, DashCooldownTimer - deltaTime);

        if (BallModeSwitchCooldownTimer > 0f)
            BallModeSwitchCooldownTimer = Mathf.Max(0f, BallModeSwitchCooldownTimer - deltaTime);

        if (WhipAttackCooldownTimer > 0f)
            WhipAttackCooldownTimer = Mathf.Max(0f, WhipAttackCooldownTimer - deltaTime);

        if (RamAttackCooldownTimer > 0f)
            RamAttackCooldownTimer = Mathf.Max(0f, RamAttackCooldownTimer - deltaTime);

        if (BlobCooldownTimer > 0f)
            BlobCooldownTimer = Mathf.Max(0f, BlobCooldownTimer - deltaTime);

        if (GrappleCooldownTimer > 0f)
            GrappleCooldownTimer = Mathf.Max(0f, GrappleCooldownTimer - deltaTime);
    }

    public void UpdateBallMode(bool wantsBallMode)
    {
        bool targetState = canBallMode && wantsBallMode;

        if (targetState == IsBallMode) return;
        if (BallModeSwitchCooldownTimer > 0f) return;

        IsBallMode = targetState;
        BallModeSwitchCooldownTimer = (data != null && data.ballModeSwitchCooldown >= 0f)
            ? data.ballModeSwitchCooldown
            : 0.18f;

        if (IsBallMode)
            IsBalloonFloating = false;
    }

    public void SyncBallModeDuringDash(bool wantsBallMode)
    {
        IsBallMode = canBallMode && wantsBallMode;
        if (IsBallMode)
            IsBalloonFloating = false;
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

    public bool CanAttachToSurface(Vector2 surfaceNormal)
    {
        if (IsBallMode)
            return surfaceNormal.y > 0.5f;

        if (surfaceNormal.y > 0.5f) return true;
        if (Mathf.Abs(surfaceNormal.x) > 0.5f) return canWallClimb;
        if (surfaceNormal.y < -0.5f) return canCeilingClimb;
        return true;
    }

    public void ResetAllCharges()
    {
        ResetMovementCharges();
        RemainingAirBlobs = 1;
    }

    public void RefreshChargesAfterBlobSwap()
    {
        ResetMovementCharges();
        RemainingAirBlobs = 0;
    }

    private void ResetMovementCharges()
    {
        int maxJumps = (data != null) ? Mathf.Max(1, data.maxAirJumps) : 1;
        int maxDashes = (data != null) ? Mathf.Max(1, data.maxAirDashes) : 1;
        int maxChains = (data != null) ? Mathf.Max(0, data.maxElasticBounceChains) : 2;
        float maxFloat = (data != null && data.maxFloatDuration > 0f) ? data.maxFloatDuration : 1.25f;

        RemainingAirJumps = maxJumps;
        RemainingAirDashes = maxDashes;
        RemainingBounceChains = maxChains;
        RemainingFloatTime = maxFloat;
        IsBalloonFloating = false;
    }

    public float GetCurrentMoveSpeed()
    {
        if (data == null) return 7.5f;
        if (IsBallMode && canBallMode)
            return data.rollSpeed > data.moveSpeed ? data.rollSpeed : data.moveSpeed * 1.35f;
        return data.moveSpeed;
    }

    // --- Dash ---
    public bool CanUseDash() => canDash && RemainingAirDashes > 0 && DashCooldownTimer <= 0f;

    public void ConsumeDash()
    {
        RemainingAirDashes = Mathf.Max(0, RemainingAirDashes - 1);
        DashCooldownTimer = (data != null && data.dashCooldown >= 0f) ? data.dashCooldown : 0.14f;
    }

    public void NotifyElasticBounce()
    {
        if (data != null && data.resetDashOnElasticBounce && RemainingBounceChains > 0)
        {
            RemainingBounceChains--;
            RemainingAirDashes = Mathf.Max(RemainingAirDashes, 1);
            DashCooldownTimer = 0.05f;
        }
    }

    // --- Doppelsprung ---
    public bool CanUseDoubleJump() => canDoubleJump && !IsBallMode && RemainingAirJumps > 0;
    public void ConsumeDoubleJump() => RemainingAirJumps = Mathf.Max(0, RemainingAirJumps - 1);

    // --- Ballon-Schweben ---
    public bool CanUseBalloonFloat() => canBalloonFloat && !IsBallMode && RemainingFloatTime > 0f;

    public void ConsumeFloatTime(float deltaTime)
    {
        RemainingFloatTime = Mathf.Max(0f, RemainingFloatTime - deltaTime);
        if (RemainingFloatTime <= 0f)
            IsBalloonFloating = false;
    }

    // --- Peitsche (Normal-Angriff) ---
    public bool CanUseWhipAttack() => canWhipAttack && WhipAttackCooldownTimer <= 0f;

    public void ConsumeWhipAttack()
    {
        WhipAttackCooldownTimer = (data != null && data.whipAttackCooldown >= 0f) ? data.whipAttackCooldown : 0.24f;
    }

    // --- Flummi-Ramm-Angriff ---
    public bool CanUseRamAttack() => canRamAttack && RamAttackCooldownTimer <= 0f;

    public void ConsumeRamAttack()
    {
        RamAttackCooldownTimer = (data != null && data.ramAttackCooldown >= 0f) ? data.ramAttackCooldown : 0.22f;
    }

    // --- Schleim-Blob ---
    public bool CanUseBlob(bool isGrounded) => canBlob && BlobCooldownTimer <= 0f && (isGrounded || RemainingAirBlobs > 0);

    public void ConsumeBlobShot(bool isGrounded)
    {
        BlobCooldownTimer = (data != null && data.blobCooldown >= 0f) ? data.blobCooldown : 0.2f;
        if (!isGrounded)
            RemainingAirBlobs = Mathf.Max(0, RemainingAirBlobs - 1);
    }

    // --- Greifhaken (vorbereitet / inaktiv) ---
    public bool CanUseGrapple() => canGrapple && GrappleCooldownTimer <= 0f;

    public void ConsumeGrapple()
    {
        GrappleCooldownTimer = (data != null && data.grappleCooldown >= 0f) ? data.grappleCooldown : 0.22f;
    }
}