using UnityEngine;

public class SlimeAbilities : MonoBehaviour
{
    [Header("Metroidvania-Freischaltungen")]
    public bool canBallMode = true;
    public bool canDash = true;
    public bool canBalloonFloat = true;
    public bool infiniteBalloonFloat = true;
    public bool canWallClimb = true;
    public bool canCeilingClimb = true;
    public bool canDoubleJump = false;
    public bool canSlashAttack = true;
    public bool canSpitAttack = true;
    public bool canWhipHook = true;
    public bool canGroundPound = true;
    public bool canRamAttack = true;

    // --- Laufzeit-Status ---
    public int RemainingAirJumps { get; private set; }
    public int RemainingAirDashes { get; private set; }
    public int RemainingBounceChains { get; private set; }
    public int RemainingAirHookPulls { get; private set; }
    public float RemainingFloatTime { get; private set; }
    public float DashCooldownTimer { get; private set; }
    public float BallModeSwitchCooldownTimer { get; private set; }
    public float SlashCooldownTimer { get; private set; }
    public float SpitCooldownTimer { get; private set; }
    public float WhipHookCooldownTimer { get; private set; }
    public float RamAttackCooldownTimer { get; private set; }

    public bool IsBallMode { get; private set; }
    public bool IsDashing { get; set; }
    public bool IsBalloonFloating { get; set; }
    public bool FloatNeedsReactivation { get; private set; }
    public bool IsRamAttacking { get; set; }
    public bool IsGroundPounding { get; set; }

    // Zentrale Sperr-Prüfung für Full-Commitment-Moves
    public bool IsInCommitmentMove => IsGroundPounding || IsRamAttacking || IsDashing;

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

        if (SlashCooldownTimer > 0f)
            SlashCooldownTimer = Mathf.Max(0f, SlashCooldownTimer - deltaTime);

        if (SpitCooldownTimer > 0f)
            SpitCooldownTimer = Mathf.Max(0f, SpitCooldownTimer - deltaTime);

        if (WhipHookCooldownTimer > 0f)
            WhipHookCooldownTimer = Mathf.Max(0f, WhipHookCooldownTimer - deltaTime);

        if (RamAttackCooldownTimer > 0f)
            RamAttackCooldownTimer = Mathf.Max(0f, RamAttackCooldownTimer - deltaTime);
    }

    public void UpdateBallMode(bool wantsBallMode)
    {
        if (IsGroundPounding || IsRamAttacking) return;

        bool targetState = canBallMode && wantsBallMode;

        if (targetState == IsBallMode) return;
        if (BallModeSwitchCooldownTimer > 0f) return;

        IsBallMode = targetState;
        BallModeSwitchCooldownTimer = (data != null && data.ballModeSwitchCooldown >= 0f)
            ? data.ballModeSwitchCooldown
            : 0.18f;

        if (IsBallMode)
            CancelBalloonFloat(true);
    }

    public void SyncBallModeDuringDash(bool wantsBallMode)
    {
        IsBallMode = canBallMode && wantsBallMode;
        if (IsBallMode)
            CancelBalloonFloat(true);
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
        int maxJumps = (data != null) ? Mathf.Max(1, data.maxAirJumps) : 1;
        int maxDashes = (data != null) ? Mathf.Max(1, data.maxAirDashes) : 1;
        int maxChains = (data != null) ? Mathf.Max(0, data.maxElasticBounceChains) : 2;
        float maxFloat = (data != null && data.maxFloatDuration > 0f) ? data.maxFloatDuration : 1.25f;

        RemainingAirJumps = maxJumps;
        RemainingAirDashes = maxDashes;
        RemainingBounceChains = maxChains;
        RemainingAirHookPulls = 1;
        RemainingFloatTime = maxFloat;
        IsBalloonFloating = false;
        FloatNeedsReactivation = false;
    }

    public float GetCurrentMoveSpeed()
    {
        if (data == null) return 7.5f;
        if (IsBallMode && canBallMode)
            return data.rollSpeed > data.moveSpeed ? data.rollSpeed : data.moveSpeed * 1.35f;
        return data.moveSpeed;
    }

    // --- Dash ---
    public bool CanUseDash() => canDash && !IsGroundPounding && !IsRamAttacking && RemainingAirDashes > 0 && DashCooldownTimer <= 0f;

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
    public bool CanUseDoubleJump() => canDoubleJump && !IsBallMode && !IsInCommitmentMove && RemainingAirJumps > 0;
    public void ConsumeDoubleJump() => RemainingAirJumps = Mathf.Max(0, RemainingAirJumps - 1);

    // --- Ballon-Schweben (Silksong-Style: unendlich, aber Aktion bricht es ab) ---
    public bool CanUseBalloonFloat()
    {
        if (!canBalloonFloat || IsBallMode || IsInCommitmentMove || FloatNeedsReactivation)
            return false;

        return infiniteBalloonFloat || RemainingFloatTime > 0f;
    }

    public void CancelBalloonFloat(bool requireReactivation = true)
    {
        if (IsBalloonFloating && requireReactivation)
            FloatNeedsReactivation = true;

        IsBalloonFloating = false;
    }

    public void ClearFloatReactivation()
    {
        FloatNeedsReactivation = false;
    }

    public void ConsumeFloatTime(float deltaTime)
    {
        if (infiniteBalloonFloat) return;

        RemainingFloatTime = Mathf.Max(0f, RemainingFloatTime - deltaTime);
        if (RemainingFloatTime <= 0f)
            IsBalloonFloating = false;
    }

    // --- Schleim-Peitsche / Sichel (Hauptangriff) ---
    public bool CanUseSlashAttack() => canSlashAttack && !IsBallMode && !IsInCommitmentMove && SlashCooldownTimer <= 0f;

    public void ConsumeSlashAttack()
    {
        SlashCooldownTimer = (data != null && data.whipAttackCooldown >= 0f) ? data.whipAttackCooldown : 0.22f;
    }

    // --- Spucken (Sekundärangriff) ---
    public bool CanUseSpitAttack() => canSpitAttack && !IsBallMode && !IsInCommitmentMove && SpitCooldownTimer <= 0f;

    public void ConsumeSpitAttack()
    {
        SpitCooldownTimer = (data != null && data.whipAttackCooldown >= 0f) ? data.whipAttackCooldown : 0.22f;
    }

    // --- Greif-Peitsche (L2 / Q) ---
    public bool CanUseWhipHook() => canWhipHook && !IsBallMode && !IsInCommitmentMove && WhipHookCooldownTimer <= 0f;

    public void ConsumeWhipHook()
    {
        WhipHookCooldownTimer = (data != null && data.grappleCooldown >= 0f) ? data.grappleCooldown : 0.24f;
    }

    public bool CanUseAirHookPull() => RemainingAirHookPulls > 0;

    public void ConsumeAirHookPull()
    {
        RemainingAirHookPulls = Mathf.Max(0, RemainingAirHookPulls - 1);
    }

    // --- Flummi-Ramm-Angriff ---
    public bool CanUseRamAttack() => canRamAttack && !IsGroundPounding && !IsDashing && RamAttackCooldownTimer <= 0f;

    public void ConsumeRamAttack()
    {
        RamAttackCooldownTimer = (data != null && data.ramAttackCooldown >= 0f) ? data.ramAttackCooldown : 0.22f;
    }
    
    public void RequireFloatReactivation()
    {
        FloatNeedsReactivation = true;
        IsBalloonFloating = false;
    }
}