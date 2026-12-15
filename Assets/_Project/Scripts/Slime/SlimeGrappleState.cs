using UnityEngine;

public class SlimeWhipState : SlimeState
{
    private enum WhipPhase
    {
        Extending,
        RetractingMiss,
        PullingToSurface,
        PullingToEnemy,
        EnemyHitstop
    }

    private WhipPhase phase;
    private Vector2 aimDirection;
    private Vector2 whipDirection;
    private Vector2 targetPoint;
    private float targetDistance;
    private float currentLength;
    private float phaseTimer;

    private bool hitEnemy;
    private bool hitSurface;
    private Collider2D enemyCollider;
    private IDamageable enemyDamageable;

    public bool IsPulling => phase == WhipPhase.PullingToSurface || phase == WhipPhase.PullingToEnemy;
    public bool WasGroundedOnEnter { get; private set; }

    public SlimeWhipState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data) { }

    public override void Enter()
    {
        Abilities.IsBalloonFloating = false;
        Abilities.IsWhipBallVisual = false;

        WasGroundedOnEnter = Motor.IsGrounded;
        aimDirection = Get4WayAimDirection();
        whipDirection = aimDirection;

        phase = WhipPhase.Extending;
        currentLength = 0f;
        phaseTimer = 0f;
        hitEnemy = false;
        hitSurface = false;
        enemyCollider = null;
        enemyDamageable = null;

        EvaluateTarget();

        Motor.Velocity = Vector2.zero;
        controller.WhipVisual?.Show(GetOrigin(), GetOrigin());
    }

    public override void Exit()
    {
        Abilities.ConsumeWhip();
        Abilities.IsWhipBallVisual = false;
        controller.SetAttackInvincibility(false);
        controller.WhipVisual?.Hide();
    }

    public override void FrameUpdate()
    {
        phaseTimer += Time.deltaTime;
        Vector2 origin = GetOrigin();

        switch (phase)
        {
            case WhipPhase.Extending:
            {
                float extendSpeed = (data != null && data.whipExtendSpeed > 1f) ? data.whipExtendSpeed : 42f;
                currentLength = Mathf.MoveTowards(currentLength, targetDistance, extendSpeed * Time.deltaTime);
                controller.WhipVisual?.UpdateLine(origin, origin + whipDirection * currentLength);

                if (currentLength >= targetDistance - 0.01f)
                    OnReachTarget();
                break;
            }

            case WhipPhase.RetractingMiss:
            {
                float retractSpeed = (data != null && data.whipRetractSpeed > 1f) ? data.whipRetractSpeed : 48f;
                currentLength = Mathf.MoveTowards(currentLength, 0f, retractSpeed * Time.deltaTime);
                controller.WhipVisual?.UpdateLine(origin, origin + whipDirection * currentLength);

                if (currentLength <= 0.02f)
                {
                    if (WasGroundedOnEnter && Motor.IsGrounded)
                        stateMachine.ChangeState(controller.GroundedState);
                    else
                        stateMachine.ChangeState(controller.AirborneState);
                }
                break;
            }

            case WhipPhase.PullingToSurface:
            {
                controller.WhipVisual?.UpdateLine(origin, targetPoint);

                // Optionaler Sprung-Abbruch während des Heranziehens
                if (phaseTimer > 0.05f && Input.HasBufferedJump)
                {
                    controller.ConsumeJumpBuffer();
                    float jumpVel = data != null ? data.jumpVelocity : 13.5f;
                    Motor.Velocity = new Vector2(Motor.Velocity.x * 0.65f, jumpVel);
                    stateMachine.ChangeState(controller.AirborneState);
                    return;
                }

                float maxPull = (data != null && data.whipMaxPullDuration > 0.1f) ? data.whipMaxPullDuration : 0.45f;
                if (phaseTimer >= maxPull || Vector2.Distance(origin, targetPoint) <= 0.35f)
                {
                    stateMachine.ChangeState(controller.AirborneState);
                }
                break;
            }

            case WhipPhase.PullingToEnemy:
            {
                if (enemyCollider == null)
                {
                    stateMachine.ChangeState(controller.AirborneState);
                    return;
                }

                Vector2 enemyCenter = enemyCollider.bounds.center;
                controller.WhipVisual?.UpdateLine(origin, enemyCenter);

                Vector2 closestPoint = enemyCollider.ClosestPoint(origin);
                float distToSurface = Vector2.Distance(origin, closestPoint);
                float hitRadius = (Motor.BoxCollider != null ? Motor.BoxCollider.size.x * 0.5f : 0.35f) + 0.15f;

                if (distToSurface <= hitRadius)
                {
                    ExecuteEnemyImpact(origin, enemyCenter);
                    return;
                }

                float maxPull = (data != null && data.whipMaxPullDuration > 0.1f) ? data.whipMaxPullDuration : 0.45f;
                if (phaseTimer >= maxPull)
                {
                    stateMachine.ChangeState(controller.AirborneState);
                }
                break;
            }

            case WhipPhase.EnemyHitstop:
            {
                float hitstop = (data != null && data.whipHitstopDuration >= 0f) ? data.whipHitstopDuration : 0.055f;
                if (phaseTimer >= hitstop)
                    ExecuteEnemyRebound();
                break;
            }
        }
    }

    public override void PhysicsUpdate()
    {
        if (phase == WhipPhase.PullingToSurface)
        {
            Vector2 toTarget = targetPoint - GetOrigin();
            float pullSpeed = (data != null && data.whipPullSpeed > 1f) ? data.whipPullSpeed : 22f;
            Motor.Velocity = toTarget.sqrMagnitude > 0.001f ? toTarget.normalized * pullSpeed : Vector2.zero;
        }
        else if (phase == WhipPhase.PullingToEnemy && enemyCollider != null)
        {
            Vector2 toEnemy = (Vector2)enemyCollider.bounds.center - GetOrigin();
            float enemyPullSpeed = (data != null && data.whipEnemyPullSpeed > 1f) ? data.whipEnemyPullSpeed : 26f;
            Motor.Velocity = toEnemy.sqrMagnitude > 0.001f ? toEnemy.normalized * enemyPullSpeed : Vector2.zero;
        }
        else
        {
            Motor.Velocity = Vector2.zero;
        }
    }

    private void EvaluateTarget()
    {
        Vector2 origin = GetOrigin();
        float range = (data != null && data.whipRange > 0.5f) ? data.whipRange : 5.5f;
        float wallRadius = (data != null && data.whipCastRadius > 0.02f) ? data.whipCastRadius : 0.22f;
        float enemyAssistRadius = (data != null && data.whipEnemyAssistRadius > 0.05f) ? data.whipEnemyAssistRadius : 0.75f;

        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;

        // 1. Zuerst großzügig nach Gegnern in Zielrichtung suchen (Aim-Assist)
        RaycastHit2D[] enemyHits = Physics2D.CircleCastAll(origin, enemyAssistRadius, whipDirection, range, enemyMask);
        Collider2D bestEnemy = null;
        IDamageable bestDamageable = null;
        float bestEnemyScore = float.MaxValue;

        foreach (var hit in enemyHits)
        {
            if (hit.collider == null || hit.collider.gameObject == controller.gameObject)
                continue;

            Vector2 enemyCenter = hit.collider.bounds.center;
            Vector2 toEnemy = enemyCenter - origin;
            float dist = toEnemy.magnitude;

            // Gegner muss wirklich vor uns in der gewählten Richtung liegen (nicht hinter uns)
            if (dist > range + 0.35f || Vector2.Dot(toEnemy.normalized, whipDirection) < 0.55f)
                continue;

            // Keine Wand zwischen Slime und Gegner?
            RaycastHit2D wallBlock = Physics2D.Linecast(origin, enemyCenter, solidMask);
            if (wallBlock.collider != null && wallBlock.collider != hit.collider)
                continue;

            // Bevorzugt Gegner, die möglichst nah an der exakten Ziellinie & nah dran sind
            float perpOffset = Mathf.Abs(Vector2.Dot(toEnemy, new Vector2(-whipDirection.y, whipDirection.x)));
            float score = dist + perpOffset * 1.5f;

            if (score < bestEnemyScore)
            {
                bestEnemyScore = score;
                bestEnemy = hit.collider;
                bestDamageable = hit.collider.GetComponentInParent<IDamageable>();
            }
        }

        if (bestEnemy != null)
        {
            hitEnemy = true;
            enemyCollider = bestEnemy;
            enemyDamageable = bestDamageable;
            targetPoint = bestEnemy.bounds.center;

            // Peitschen-Richtung für das Ausfahren leicht auf den Gegner einschnappen
            Vector2 toTarget = targetPoint - origin;
            if (toTarget.sqrMagnitude > 0.001f)
                whipDirection = toTarget.normalized;

            targetDistance = Mathf.Max(0.1f, toTarget.magnitude);
            return;
        }

        // 2. Kein Gegner im Zielkorridor -> präzise nach Wänden/Flächen suchen
        RaycastHit2D[] wallHits = Physics2D.CircleCastAll(origin, wallRadius, whipDirection, range, solidMask);
        float closestDist = range;
        RaycastHit2D bestWall = default;
        bool foundWall = false;

        foreach (var hit in wallHits)
        {
            if (hit.collider == null || hit.collider.gameObject == controller.gameObject)
                continue;

            if (hit.distance <= 0.02f && Vector2.Dot(hit.normal, whipDirection) > -0.25f)
                continue;

            if (hit.distance < closestDist)
            {
                closestDist = hit.distance;
                bestWall = hit;
                foundWall = true;
            }
        }

        if (!foundWall)
        {
            targetDistance = range;
            targetPoint = origin + whipDirection * range;
            return;
        }

        bool isSticky = !Motor.IsNonStickyCollider(bestWall.collider);
        hitSurface = isSticky && bestWall.distance > 0.35f;
        targetPoint = bestWall.point;
        targetDistance = Mathf.Max(0.1f, bestWall.distance);
    }

    private void OnReachTarget()
    {
        phaseTimer = 0f;

        if (hitEnemy && enemyCollider != null)
        {
            if (Motor.IsGrounded)
                Motor.TriggerDetach(Motor.EffectiveSurfaceNormal, 0.12f);

            // Visueller Flummi-Modus + Schutz vor Kontakt-Schaden beim Heranziehen
            Abilities.IsWhipBallVisual = true;
            controller.SetAttackInvincibility(true);

            phase = WhipPhase.PullingToEnemy;
            Visuals.ApplySquashAndStretch(0.8f, 1.2f);
        }
        else if (hitSurface)
        {
            if (Motor.IsGrounded)
                Motor.TriggerDetach(Motor.EffectiveSurfaceNormal, 0.12f);

            phase = WhipPhase.PullingToSurface;
            Visuals.ApplySquashAndStretch(0.85f, 1.18f);
        }
        else
        {
            phase = WhipPhase.RetractingMiss;
        }
    }

    private void ExecuteEnemyImpact(Vector2 origin, Vector2 enemyCenter)
    {
        Vector2 impactDir = (enemyCenter - origin).sqrMagnitude > 0.001f
            ? (enemyCenter - origin).normalized
            : whipDirection;

        int damage = (data != null && data.whipDamage > 0) ? data.whipDamage : 1;
        enemyDamageable?.TakeDamage(damage, impactDir);

        Motor.Velocity = Vector2.zero;
        Visuals.ApplySquashAndStretch(1.38f, 0.68f);
        controller.WhipVisual?.Hide();

        phase = WhipPhase.EnemyHitstop;
        phaseTimer = 0f;
    }

    private void ExecuteEnemyRebound()
    {
        float backSpeed = (data != null && data.whipReboundBackSpeed > 0f) ? data.whipReboundBackSpeed : 8.5f;
        float upVel = (data != null && data.whipReboundUpVelocity > 0f) ? data.whipReboundUpVelocity : 8.0f;
        float pogoVel = (data != null && data.whipPogoUpVelocity > 0f) ? data.whipPogoUpVelocity : 14.5f;
        float graceTime = (data != null && data.whipPostHitInvincibility > 0f) ? data.whipPostHitInvincibility : 0.25f;

        Vector2 reboundVel;
        bool isPogo = false;

        if (Mathf.Abs(aimDirection.x) > 0.5f)
        {
            // Seitlicher Treffer -> flacher Rückprall-Bogen nach hinten/oben
            reboundVel = new Vector2(-aimDirection.x * backSpeed, upVel);
        }
        else if (aimDirection.y < -0.5f)
        {
            // Treffer nach unten (Pogo) -> eigener, hoher Bounce
            float moveX = Input.MoveInput.x * (data != null ? data.moveSpeed * 0.65f : 4.5f);
            reboundVel = new Vector2(moveX, pogoVel);
            isPogo = true;
        }
        else
        {
            // Treffer nach oben -> sanfter Rückprall nach unten
            float moveX = Input.MoveInput.x * (data != null ? data.moveSpeed * 0.5f : 3.5f);
            reboundVel = new Vector2(moveX, -upVel * 0.35f);
        }

        // Luft-Fähigkeiten (Dash/Schweben) bei Treffer auffrischen
        Abilities.ResetAllCharges();
        controller.GrantPostAttackInvincibility(graceTime);

        Motor.Velocity = reboundVel;
        Visuals.ApplySquashAndStretch(0.75f, 1.28f);

        if (isPogo)
            controller.AirborneState.SkipNextJumpCut();

        stateMachine.ChangeState(controller.AirborneState);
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

        // Wenn am Boden/Wand/Decke direkt IN die eigene Haftfläche gezielt wird -> entlang der Blickrichtung ausweichen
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