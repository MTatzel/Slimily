using UnityEngine;

public class SlimeAirborneState : SlimeState
{
    private bool jumpCutApplied = false;
    private bool isPogoRise = false;

    public SlimeAirborneState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data) { }

    public void SkipNextJumpCut()
    {
        isPogoRise = true;
    }

    public override void Enter()
    {
        jumpCutApplied = isPogoRise;
        Abilities.IsBalloonFloating = false;
    }

    public override void Exit()
    {
        Abilities.IsBalloonFloating = false;
        isPogoRise = false;
    }

    public override void FrameUpdate()
    {
        // Kugel-Form in der Luft mit Cooldown aktualisieren
        Abilities.UpdateBallMode(Input.BallModeHeld);

        // 1. 8-Richtungen-Dash in der Luft
        if (Input.HasBufferedDash && Abilities.CanUseDash())
        {
            Input.ConsumeDashBuffer();
            stateMachine.ChangeState(controller.DashState);
            return;
        }

        // 2. Schleim-Peitsche in der Luft
        if (Input.HasBufferedAttack && Abilities.CanUseWhip())
        {
            Input.ConsumeAttackBuffer();
            stateMachine.ChangeState(controller.WhipState);
            return;
        }

        // 3. Coyote-Time-Sprung
        if (Input.HasBufferedJump && controller.HasCoyoteTime)
        {
            controller.ConsumeJumpBuffer();
            ExecuteAirJump(data.jumpVelocity);
            return;
        }

        // 4. Doppelsprung (im Flummi-Modus gesperrt)
        if (Input.HasBufferedJump && Abilities.CanUseDoubleJump())
        {
            controller.ConsumeJumpBuffer();
            Abilities.ConsumeDoubleJump();
            float dblJumpVel = (data != null && data.doubleJumpVelocity > 1f) ? data.doubleJumpVelocity : 12.5f;
            ExecuteAirJump(dblJumpVel);
            return;
        }

        // 5. Sanfte Dämpfung bei frühem Loslassen der Sprungtaste
        if (!jumpCutApplied && !Input.JumpHeld && Motor.Velocity.y > data.jumpVelocity * 0.5f)
        {
            float cutMultiplier = (data != null && data.jumpCutMultiplier > 0.5f) ? data.jumpCutMultiplier : 0.85f;
            Motor.Velocity = new Vector2(Motor.Velocity.x, Motor.Velocity.y * cutMultiplier);
            jumpCutApplied = true;
        }

        Abilities.UpdateFacingDirection(Input.MoveInput, Vector2.right, 0f);
    }

    private void ExecuteAirJump(float verticalVelocity)
    {
        float stretch = (data != null) ? data.jumpStretchAmount : 0.16f;
        Visuals.ApplySquashAndStretch(1f - stretch * 0.8f, 1f + stretch * 1.1f);

        float moveX = Mathf.Abs(Input.MoveInput.x) > 0.1f ? Input.MoveInput.x * data.moveSpeed : Motor.Velocity.x;
        Motor.Velocity = new Vector2(moveX, verticalVelocity);
        jumpCutApplied = false;
        isPogoRise = false;
        Abilities.IsBalloonFloating = false;
    }

    public override void PhysicsUpdate()
    {
        float apexThreshold = (data != null && data.apexVelocityThreshold > 0.1f) ? data.apexVelocityThreshold : 2.5f;
        bool isNearApex = Mathf.Abs(Motor.Velocity.y) <= apexThreshold;

        bool wantsToFloat = Input.JumpHeld && Motor.Velocity.y <= 0.35f && Abilities.CanUseBalloonFloat();

        if (wantsToFloat)
        {
            Abilities.IsBalloonFloating = true;
            Abilities.ConsumeFloatTime(Time.fixedDeltaTime);

            float targetFloatFall = (data != null && data.floatFallSpeed >= 0f) ? -data.floatFallSpeed : -0.6f;
            float brakeRate = (data != null && data.floatBrakeAcceleration > 1f) ? data.floatBrakeAcceleration : 85f;

            Vector2 floatVel = Motor.Velocity;
            floatVel.y = Mathf.MoveTowards(floatVel.y, targetFloatFall, brakeRate * Time.fixedDeltaTime);
            Motor.Velocity = floatVel;
        }
        else
        {
            Abilities.IsBalloonFloating = false;

            if (Motor.Velocity.y <= 0f)
                isPogoRise = false;

            float gravMult = 1f;
            if (Motor.Velocity.y > 0f && !Input.JumpHeld && !isPogoRise)
                gravMult = (data != null && data.lowJumpGravityMultiplier > 1f) ? data.lowJumpGravityMultiplier : 1.75f;
            else if (isNearApex && (Input.JumpHeld || isPogoRise) && data != null && data.apexGravityMultiplier > 0.1f)
                gravMult = data.apexGravityMultiplier;

            Vector2 vel = Motor.Velocity;
            vel.y += (data.gravity * gravMult) * Time.fixedDeltaTime;
            vel.y = Mathf.Max(vel.y, -data.maxFallSpeed);
            Motor.Velocity = vel;
        }

        // Im Flummi-Modus stark reduzierte Luftkontrolle, damit Abprall-Winkel zählen
        float baseAirAccel = Abilities.IsBallMode && data != null && data.ballAirAcceleration >= 0f
            ? data.ballAirAcceleration
            : data.airAcceleration;

        float baseAirDecel = Abilities.IsBallMode && data != null && data.ballAirDeceleration >= 0f
            ? data.ballAirDeceleration
            : ((data != null && data.airDeceleration >= 0f) ? data.airDeceleration : 5f);

        float airBoost = (!Abilities.IsBallMode && (isNearApex || Abilities.IsBalloonFloating) && data != null && data.apexAirAccelerationMultiplier > 0.5f)
            ? data.apexAirAccelerationMultiplier
            : 1f;

        ApplyHorizontalMovement(baseAirAccel * airBoost, baseAirDecel, data.moveSpeed);
    }
}