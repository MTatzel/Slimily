using UnityEngine;

public class SlimeGrappleState : SlimeState
{
    private enum GrapplePhase
    {
        Extending,
        RetractingMiss,
        PullingToTarget
    }

    private GrapplePhase phase;
    private Vector2 grappleDirection;
    private Vector2 targetPoint;
    private float targetDistance;
    private float currentLength;
    private float phaseTimer;
    private bool hitTarget;

    public bool IsPulling => phase == GrapplePhase.PullingToTarget;
    public bool WasGroundedOnEnter { get; private set; }

    public SlimeGrappleState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data) { }

    public override void Enter()
    {
        Abilities.IsBalloonFloating = false;
        WasGroundedOnEnter = Motor.IsGrounded;
        grappleDirection = Get4WayAimDirection();

        phase = GrapplePhase.Extending;
        currentLength = 0f;
        phaseTimer = 0f;
        hitTarget = false;

        EvaluateTarget();

        Motor.Velocity = Vector2.zero;
        controller.GrappleVisual?.Show(GetOrigin(), GetOrigin());
    }

    public override void Exit()
    {
        Abilities.ConsumeGrapple();
        controller.GrappleVisual?.Hide();
    }

    public override void FrameUpdate()
    {
        phaseTimer += Time.deltaTime;
        Vector2 origin = GetOrigin();

        switch (phase)
        {
            case GrapplePhase.Extending:
            {
                float extendSpeed = (data != null && data.grappleExtendSpeed > 1f) ? data.grappleExtendSpeed : 42f;
                currentLength = Mathf.MoveTowards(currentLength, targetDistance, extendSpeed * Time.deltaTime);
                controller.GrappleVisual?.UpdateLine(origin, origin + grappleDirection * currentLength);

                if (currentLength >= targetDistance - 0.01f)
                    OnReachTarget();
                break;
            }

            case GrapplePhase.RetractingMiss:
            {
                float retractSpeed = (data != null && data.grappleRetractSpeed > 1f) ? data.grappleRetractSpeed : 48f;
                currentLength = Mathf.MoveTowards(currentLength, 0f, retractSpeed * Time.deltaTime);
                controller.GrappleVisual?.UpdateLine(origin, origin + grappleDirection * currentLength);

                if (currentLength <= 0.02f)
                {
                    if (WasGroundedOnEnter && Motor.IsGrounded)
                        stateMachine.ChangeState(controller.GroundedState);
                    else
                        stateMachine.ChangeState(controller.AirborneState);
                }
                break;
            }

            case GrapplePhase.PullingToTarget:
            {
                controller.GrappleVisual?.UpdateLine(origin, targetPoint);

                // Optionaler Sprung-Abbruch während des Heranziehens
                if (phaseTimer > 0.05f && Input.HasBufferedJump)
                {
                    controller.ConsumeJumpBuffer();
                    float jumpVel = data != null ? data.jumpVelocity : 13.5f;
                    Motor.Velocity = new Vector2(Motor.Velocity.x * 0.65f, jumpVel);
                    stateMachine.ChangeState(controller.AirborneState);
                    return;
                }

                float maxPull = (data != null && data.grappleMaxPullDuration > 0.1f) ? data.grappleMaxPullDuration : 0.45f;
                if (phaseTimer >= maxPull || Vector2.Distance(origin, targetPoint) <= 0.35f)
                {
                    stateMachine.ChangeState(controller.AirborneState);
                }
                break;
            }
        }
    }

    public override void PhysicsUpdate()
    {
        if (phase == GrapplePhase.PullingToTarget)
        {
            Vector2 toTarget = targetPoint - GetOrigin();
            float pullSpeed = (data != null && data.grapplePullSpeed > 1f) ? data.grapplePullSpeed : 22f;
            Motor.Velocity = toTarget.sqrMagnitude > 0.001f ? toTarget.normalized * pullSpeed : Vector2.zero;
        }
        else
        {
            Motor.Velocity = Vector2.zero;
        }
    }

    private void EvaluateTarget()
    {
        Vector2 origin = GetOrigin();
        float range = (data != null && data.grappleRange > 0.5f) ? data.grappleRange : 5.5f;
        float castRadius = (data != null && data.grappleCastRadius > 0.02f) ? data.grappleCastRadius : 0.22f;

        LayerMask grappleMask = data != null ? data.grappleLayer : 0;
        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        LayerMask combinedMask = grappleMask | solidMask;

        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin, castRadius, grappleDirection, range, combinedMask);
        float closestDist = range;
        RaycastHit2D bestHit = default;
        bool foundHit = false;

        foreach (var hit in hits)
        {
            if (hit.collider == null || hit.collider.gameObject == controller.gameObject)
                continue;

            if (hit.distance <= 0.02f && Vector2.Dot(hit.normal, grappleDirection) > -0.25f)
                continue;

            if (hit.distance < closestDist)
            {
                closestDist = hit.distance;
                bestHit = hit;
                foundHit = true;
            }
        }

        if (!foundHit)
        {
            targetDistance = range;
            targetPoint = origin + grappleDirection * range;
            return;
        }

        bool isGrappleObject = grappleMask.value != 0 && ((1 << bestHit.collider.gameObject.layer) & grappleMask.value) != 0;
        hitTarget = isGrappleObject && bestHit.distance > 0.35f;
        targetPoint = bestHit.point;
        targetDistance = Mathf.Max(0.1f, bestHit.distance);
    }

    private void OnReachTarget()
    {
        phaseTimer = 0f;

        if (hitTarget)
        {
            if (Motor.IsGrounded)
                Motor.TriggerDetach(Motor.EffectiveSurfaceNormal, 0.12f);

            phase = GrapplePhase.PullingToTarget;
            Visuals.ApplySquashAndStretch(0.85f, 1.18f);
        }
        else
        {
            phase = GrapplePhase.RetractingMiss;
        }
    }

    private Vector2 Get4WayAimDirection()
    {
        Vector2 aim = Input.RawAimInput;
        Vector2 dir;

        if (aim.sqrMagnitude > 0.04f)
        {
            if (Mathf.Abs(aim.y) > Mathf.Abs(aim.x))
                dir = new Vector2(0f, Mathf.Sign(aim.y));
            else
                dir = new Vector2(Mathf.Sign(aim.x), 0f);
        }
        else
        {
            Vector2 facing = Abilities.LastFacingDirection;
            if (Mathf.Abs(facing.y) > Mathf.Abs(facing.x))
                dir = new Vector2(0f, Mathf.Sign(facing.y));
            else
                dir = new Vector2(facing.x >= 0f ? 1f : -1f, 0f);
        }

        if (Motor.IsGrounded && Vector2.Dot(dir, Motor.EffectiveSurfaceNormal) < -0.5f)
        {
            Vector2 n = Motor.SnapToCardinal(Motor.EffectiveSurfaceNormal);
            if (Mathf.Abs(n.y) > 0.5f)
                dir = new Vector2(Abilities.LastFacingDirection.x >= 0f ? 1f : -1f, 0f);
            else
                dir = new Vector2(0f, Abilities.LastFacingDirection.y >= 0f ? 1f : -1f);
        }

        return dir;
    }

    private Vector2 GetOrigin()
    {
        return (Vector2)controller.transform.position + (Motor.BoxCollider != null ? Motor.BoxCollider.offset : Vector2.zero);
    }
}