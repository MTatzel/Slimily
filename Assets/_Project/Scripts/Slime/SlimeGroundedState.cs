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

        // Sprint-Status aktualisieren
        Abilities.IsSprinting = Abilities.canSprint && Input.SprintHeld;

        if (!Abilities.IsSprinting)
            Abilities.CancelSprintBurst();

        // Variante 2 (BurstThenHold): Kurzer Antritt beim Drücken von Sprint am Boden
        if (Input.SprintPressedThisFrame && Abilities.CanTriggerSprintBurst())
        {
            Vector2 normal = Motor.EffectiveSurfaceNormal;
            Vector2 tangent = Motor.IsOnOuterCorner
                ? Motor.OuterCornerDiagonalTangent
                : new Vector2(normal.y, -normal.x);

            float burstSign = 0f;
            if (isTraversing && Mathf.Abs(currentTraverseSign) > 0.01f)
            {
                burstSign = currentTraverseSign;
            }
            else if (Input.MoveInput.sqrMagnitude > 0.04f)
            {
                float proj = Vector2.Dot(Input.MoveInput, tangent);
                if (Mathf.Abs(proj) > 0.1f) burstSign = Mathf.Sign(proj);
            }
            else
            {
                float facingProj = Vector2.Dot(Abilities.LastFacingDirection, tangent);
                if (Mathf.Abs(facingProj) > 0.1f) burstSign = Mathf.Sign(facingProj);
            }

            if (Mathf.Abs(burstSign) > 0.01f)
            {
                Abilities.TriggerSprintBurst();
                Motor.Velocity = new Vector2(burstSign * Abilities.GetCurrentMoveSpeed(), 0f);
                Visuals.ApplySquashAndStretch(1.22f, 0.82f);
            }
        }

        Vector2 surfaceNormal = Motor.EffectiveSurfaceNormal;
        bool isOuterCorner = Motor.IsOnOuterCorner;
        bool isCeiling = !isOuterCorner && surfaceNormal.y < -0.5f;
        bool isWall = !isOuterCorner && Mathf.Abs(surfaceNormal.x) > 0.5f;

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
        float groundAccel = Abilities.IsSprinting && data != null && data.sprintAcceleration > 1f
            ? data.sprintAcceleration
            : data.groundAcceleration;

        float accel = (Mathf.Abs(targetSpeed) > 0.01f) ? groundAccel : data.groundDeceleration;
        vel.x = Mathf.MoveTowards(vel.x, targetSpeed, accel * Time.fixedDeltaTime);
        vel.y = 0f;
        Motor.Velocity = vel;
    }
}