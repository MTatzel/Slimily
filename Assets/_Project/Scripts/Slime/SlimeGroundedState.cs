using UnityEngine;

public class SlimeGroundedState : SlimeState
{
    private float currentTraverseSign = 0f;
    private Vector2 initialInputVector = Vector2.zero;
    private bool isTraversing = false;
    private float downHoldTimer = 0f;

    public SlimeGroundedState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data) { }

    public override void Enter()
    {
        Motor.IsGrounded = true;
        Abilities.ResetAllCharges();

        Vector2 normal = Motor.EffectiveSurfaceNormal;
        Vector2 tangent = Motor.IsOnOuterCorner
            ? Motor.OuterCornerDiagonalTangent
            : new Vector2(normal.y, -normal.x);

        float preservedSpeed = Vector2.Dot(Motor.Velocity, tangent);
        if (Motor.IsOnOuterCorner && Input.MoveInput.sqrMagnitude < 0.04f)
            preservedSpeed = 0f;

        Motor.Velocity = new Vector2(preservedSpeed, 0f);

        currentTraverseSign = 0f;
        initialInputVector = Vector2.zero;
        isTraversing = false;
        downHoldTimer = 0f;
    }

    public override void FrameUpdate()
    {
        if (!Motor.IsGrounded)
        {
            stateMachine.ChangeState(controller.AirborneState);
            return;
        }

        // 1. 8-Richtungen-Dash zuerst prüfen (damit ein Dash von Wand/Decke sauber auslöst)
        if (Input.HasBufferedDash && Abilities.CanUseDash())
        {
            Input.ConsumeDashBuffer();
            stateMachine.ChangeState(controller.DashState);
            return;
        }

        // 2. Schleim-Peitsche
        if (Input.HasBufferedAttack && Abilities.CanUseWhip())
        {
            Input.ConsumeAttackBuffer();
            stateMachine.ChangeState(controller.WhipState);
            return;
        }

        // 3. Kugel-Form mit Cooldown aktualisieren
        Abilities.UpdateBallMode(Input.BallModeHeld);

        Vector2 surfaceNormal = Motor.EffectiveSurfaceNormal;
        bool isOuterCorner = Motor.IsOnOuterCorner;
        bool isFloor = !isOuterCorner && surfaceNormal.y > 0.5f;
        bool isCeiling = !isOuterCorner && surfaceNormal.y < -0.5f;
        bool isWall = !isOuterCorner && Mathf.Abs(surfaceNormal.x) > 0.5f;

        // Modell A: Als Kugel sofort von Wand, Decke oder Außen-Ecke lösen
        if (Abilities.IsBallMode && !isFloor)
        {
            Motor.TriggerDetach(surfaceNormal, 0.14f);
            Motor.Velocity = surfaceNormal * 2.5f;
            stateMachine.ChangeState(controller.AirborneState);
            return;
        }

        bool isHoldingDownFromWall = isTraversing && initialInputVector.y < -0.5f;

        if (isCeiling && !isHoldingDownFromWall)
        {
            Vector2 input = Input.MoveInput;
            if (input.y <= -0.8f && Mathf.Abs(input.x) <= 0.25f)
            {
                downHoldTimer += Time.deltaTime;
                float requiredDuration = (data != null && data.ceilingDetachHoldDuration > 0f) ? data.ceilingDetachHoldDuration : 0.25f;

                if (downHoldTimer >= requiredDuration)
                {
                    downHoldTimer = 0f;
                    Motor.TriggerDetach(surfaceNormal);
                    Motor.Velocity = new Vector2(Input.MoveInput.x * Abilities.GetCurrentMoveSpeed(), -3f);
                    stateMachine.ChangeState(controller.AirborneState);
                    return;
                }
            }
            else
            {
                downHoldTimer = 0f;
            }
        }
        else
        {
            downHoldTimer = 0f;
        }

        // 4. Sprung
        if (Input.HasBufferedJump)
            ExecuteJump(surfaceNormal, isOuterCorner, isCeiling, isWall);
    }

    private void ExecuteJump(Vector2 surfaceNormal, bool isOuterCorner, bool isCeiling, bool isWall)
    {
        controller.ConsumeJumpBuffer();

        float stretch = (data != null) ? data.jumpStretchAmount : 0.16f;
        Visuals.ApplySquashAndStretch(1f - stretch * 0.7f, 1f + stretch);

        float currentSpeed = Abilities.GetCurrentMoveSpeed();

        if (isOuterCorner)
        {
            Vector2 cornerNormal = Motor.OuterCornerDiagonalNormal;
            Motor.TriggerCornerDetach(Motor.OuterCornerNormalA, Motor.OuterCornerNormalB);

            Vector2 launchDir = (cornerNormal + Vector2.up * 0.55f).normalized;
            if (Input.MoveInput.sqrMagnitude > 0.1f && Vector2.Dot(Input.MoveInput.normalized, cornerNormal) > -0.25f)
                launchDir = (launchDir + Input.MoveInput.normalized * 0.45f).normalized;

            Motor.Velocity = launchDir * data.jumpVelocity;
            stateMachine.ChangeState(controller.AirborneState);
            return;
        }

        if (Motor.IsInInnerCornerPocket && Motor.InnerCornerAdjacentNormal.sqrMagnitude > 0.1f)
        {
            Vector2 bisector = (surfaceNormal + Motor.InnerCornerAdjacentNormal).normalized;
            Motor.TriggerCornerDetach(surfaceNormal, Motor.InnerCornerAdjacentNormal);
            Motor.Velocity = (bisector + Vector2.up * 0.4f).normalized * data.jumpVelocity;
            stateMachine.ChangeState(controller.AirborneState);
            return;
        }

        Motor.TriggerDetach(surfaceNormal);

        if (isCeiling)
        {
            float airMoveX = Mathf.Abs(Input.MoveInput.x) > 0.1f ? Input.MoveInput.x * currentSpeed : Motor.Velocity.x;
            Motor.Velocity = new Vector2(airMoveX, -data.jumpVelocity * 0.55f);
        }
        else if (isWall)
        {
            float awayInput = Vector2.Dot(Input.MoveInput, surfaceNormal);
            float horizontalWeight = awayInput > 0.25f ? 0.95f : 0.72f;
            float verticalWeight = Input.MoveInput.y < -0.4f ? 0.55f : 1.15f;
            Motor.Velocity = (surfaceNormal * horizontalWeight + Vector2.up * verticalWeight).normalized * data.jumpVelocity;
        }
        else
        {
            float currentTangentSpeed = Motor.Velocity.x * surfaceNormal.y;
            float moveX = Mathf.Abs(Input.MoveInput.x) > 0.1f ? Input.MoveInput.x * currentSpeed : currentTangentSpeed;
            Motor.Velocity = new Vector2(moveX, data.jumpVelocity);
        }

        stateMachine.ChangeState(controller.AirborneState);
    }

    public override void PhysicsUpdate()
    {
        Vector2 normal = Motor.EffectiveSurfaceNormal;
        Vector2 tangent = Motor.IsOnOuterCorner
            ? Motor.OuterCornerDiagonalTangent
            : new Vector2(normal.y, -normal.x);

        Vector2 input = Input.MoveInput;
        float targetSpeed = 0f;

        if (input.sqrMagnitude < 0.04f)
        {
            isTraversing = false;
            currentTraverseSign = 0f;
            initialInputVector = Vector2.zero;
        }
        else
        {
            Vector2 normInput = input.normalized;

            if (!isTraversing)
            {
                float proj = Vector2.Dot(input, tangent);
                if (Mathf.Abs(proj) > 0.10f)
                {
                    isTraversing = true;
                    currentTraverseSign = Mathf.Sign(proj);
                    initialInputVector = normInput;
                }
            }
            else
            {
                if (Vector2.Dot(normInput, initialInputVector) < -0.35f)
                {
                    isTraversing = false;
                    currentTraverseSign = 0f;
                    initialInputVector = Vector2.zero;

                    float proj = Vector2.Dot(input, tangent);
                    if (Mathf.Abs(proj) > 0.10f)
                    {
                        isTraversing = true;
                        currentTraverseSign = Mathf.Sign(proj);
                        initialInputVector = normInput;
                    }
                }
                else if (Vector2.Dot(input, tangent) * currentTraverseSign > 0.35f)
                {
                    initialInputVector = normInput;
                }
            }

            if (isTraversing)
                targetSpeed = currentTraverseSign * Abilities.GetCurrentMoveSpeed() * Motor.CornerSpeedMultiplier;
        }

        Abilities.UpdateFacingDirection(input, tangent, currentTraverseSign);

        Vector2 vel = Motor.Velocity;
        float groundAccel = Abilities.IsBallMode && data != null && data.rollAcceleration > 1f
            ? data.rollAcceleration
            : data.groundAcceleration;

        float groundDecel = Abilities.IsBallMode && data != null && data.ballGroundDeceleration > 0.5f
            ? data.ballGroundDeceleration
            : data.groundDeceleration;

        float rate = (Mathf.Abs(targetSpeed) > 0.01f) ? groundAccel : groundDecel;
        vel.x = Mathf.MoveTowards(vel.x, targetSpeed, rate * Time.fixedDeltaTime);
        vel.y = 0f;
        Motor.Velocity = vel;
    }
}