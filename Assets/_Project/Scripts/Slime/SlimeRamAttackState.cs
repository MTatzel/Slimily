using UnityEngine;

public class SlimeRamAttackState : SlimeState
{
    private Vector2 attackDir;
    private float attackTimer;
    private bool stayGrounded;
    private bool startedOnFloor;
    private bool hasHitEnemy;

    public bool StayGrounded => stayGrounded;

    public SlimeRamAttackState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data) { }

    public bool TryResolveDirection(out Vector2 resolvedDir, out bool shouldStayGrounded)
    {
        resolvedDir = GetRaw4WayDirection();
        shouldStayGrounded = false;

        if (!Motor.IsGrounded)
            return true;

        Vector2 normal = Motor.SnapToCardinal(Motor.EffectiveSurfaceNormal);
        float dot = Vector2.Dot(resolvedDir, normal);

        // 1. Direkt IN die eigene Haftfläche -> nichts passiert
        if (dot < -0.5f)
            return false;

        // 2. Entlang der Haftfläche -> Kontakt behalten
        if (Mathf.Abs(dot) < 0.25f)
        {
            shouldStayGrounded = true;
            return true;
        }

        // 3. Am Boden nach oben erlaubt, an Wand/Decke nicht ablösen
        if (normal.y > 0.5f)
        {
            shouldStayGrounded = false;
            return true;
        }

        return false;
    }

    public void Prepare(Vector2 dir, bool keepGrounded)
    {
        attackDir = dir;
        stayGrounded = keepGrounded;
        startedOnFloor = Motor.IsGrounded && Motor.EffectiveSurfaceNormal.y > 0.5f;
    }

    public override void Enter()
    {
        Abilities.IsRamAttacking = true;
        Abilities.IsBalloonFloating = false;
        hasHitEnemy = false;

        float duration = (data != null && data.ramAttackDuration > 0.02f) ? data.ramAttackDuration : 0.13f;
        float speed = (data != null && data.ramAttackSpeed > 1f) ? data.ramAttackSpeed : 16.5f;
        attackTimer = duration;

        controller.GrantAttackInvincibility(duration + 0.06f);

        if (stayGrounded)
        {
            Vector2 normal = Motor.SnapToCardinal(Motor.EffectiveSurfaceNormal);
            Vector2 tangent = new Vector2(normal.y, -normal.x);
            float tangentSign = Mathf.Sign(Vector2.Dot(attackDir, tangent));
            Motor.Velocity = new Vector2(tangentSign * speed, 0f);
        }
        else
        {
            if (Motor.IsGrounded)
                Motor.TriggerDetach(Motor.EffectiveSurfaceNormal, 0.12f);

            Motor.Velocity = attackDir * speed;
        }

        ApplyRamStretch(attackDir);
    }

    public override void Exit()
    {
        Abilities.IsRamAttacking = false;
        Abilities.ConsumeRamAttack();
    }

    public override void FrameUpdate()
    {
        attackTimer -= Time.deltaTime;
        if (attackTimer <= 0f)
        {
            FinishMiss();
        }
    }

    public override void PhysicsUpdate()
    {
        if (hasHitEnemy) return;

        if (CheckEnemyHit())
            return;

        if (Motor.HitWall || Motor.HitSurface)
        {
            HandleSurfaceBounce();
            return;
        }

        float speed = (data != null && data.ramAttackSpeed > 1f) ? data.ramAttackSpeed : 16.5f;
        if (stayGrounded)
        {
            if (!Motor.IsGrounded)
            {
                stayGrounded = false;
                Motor.Velocity = attackDir * speed;
            }
            else
            {
                Vector2 normal = Motor.SnapToCardinal(Motor.EffectiveSurfaceNormal);
                Vector2 tangent = new Vector2(normal.y, -normal.x);
                float tangentSign = Mathf.Sign(Vector2.Dot(attackDir, tangent));
                Motor.Velocity = new Vector2(tangentSign * speed, 0f);
            }
        }
        else
        {
            Motor.Velocity = attackDir * speed;
        }
    }

    private bool CheckEnemyHit()
    {
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        if (enemyMask.value == 0) return false;

        Vector2 center = (Vector2)controller.transform.position + Motor.BoxCollider.offset;
        Vector2 boxSize = Motor.BoxCollider.size + Vector2.one * 0.18f;
        Vector2 checkCenter = center + attackDir * 0.18f;

        Collider2D hit = Physics2D.OverlapBox(checkCenter, boxSize, 0f, enemyMask);
        if (hit == null || hit.gameObject == controller.gameObject)
            return false;

        hasHitEnemy = true;

        int damage = (data != null && data.ramAttackDamage > 0) ? data.ramAttackDamage : 1;
        IDamageable damageable = hit.GetComponentInParent<IDamageable>();
        damageable?.TakeDamage(damage, attackDir);

        float grace = (data != null && data.ramPostHitInvincibility > 0f) ? data.ramPostHitInvincibility : 0.25f;
        controller.GrantAttackInvincibility(grace);

        float backSpeed = (data != null && data.ramEnemyBounceBackSpeed > 0f) ? data.ramEnemyBounceBackSpeed : 5.0f;
        float upVel = (data != null && data.ramEnemyBounceUpVelocity > 0f) ? data.ramEnemyBounceUpVelocity : 11.5f;
        float pogoVel = (data != null && data.ramEnemyPogoUpVelocity > 0f) ? data.ramEnemyPogoUpVelocity : 14.0f;

        // An Wand oder Decke: Kontakt behalten!
        if (stayGrounded && !startedOnFloor && Motor.IsGrounded)
        {
            Motor.Velocity = -attackDir * (backSpeed * 0.65f);
            Visuals.ApplySquashAndStretch(1.32f, 0.72f);
            stateMachine.ChangeState(controller.GroundedState);
            return true;
        }

        if (Motor.IsGrounded)
            Motor.TriggerDetach(Motor.EffectiveSurfaceNormal, 0.12f);

        Vector2 rebound;
        if (attackDir.y < -0.5f)
        {
            float moveX = Input.MoveInput.x * (data != null ? data.moveSpeed * 0.7f : 5f);
            rebound = new Vector2(moveX, pogoVel);
        }
        else if (attackDir.y > 0.5f)
        {
            float moveX = Input.MoveInput.x * (data != null ? data.moveSpeed * 0.5f : 3.5f);
            rebound = new Vector2(moveX, -upVel * 0.35f);
        }
        else
        {
            rebound = new Vector2(-attackDir.x * backSpeed, upVel);
            controller.AirborneState.ApplyReboundControlLock(0.16f);
        }

        Abilities.ResetAllCharges();
        Motor.Velocity = rebound;
        Visuals.ApplySquashAndStretch(1.32f, 0.72f);
        stateMachine.ChangeState(controller.AirborneState);
        return true;
    }

    private void HandleSurfaceBounce()
    {
        float wallBounce = (data != null && data.ramWallBounceSpeed > 0f) ? data.ramWallBounceSpeed : 8.0f;

        // Nur wenn wir wirklich an einer Wand/Decke gestartet sind: Kontakt behalten
        if (stayGrounded && !startedOnFloor && Motor.IsGrounded)
        {
            Visuals.ApplySquashAndStretch(0.72f, 1.32f);
            Motor.Velocity = Vector2.zero;
            stateMachine.ChangeState(controller.GroundedState);
            return;
        }

        // Von Wand, Boden oder Decke sauber abstoßen
        Vector2 detachNormal = Motor.LastHitNormal.sqrMagnitude > 0.1f ? Motor.LastHitNormal : -attackDir;
        Motor.TriggerDetach(detachNormal, 0.15f);

        if (Mathf.Abs(attackDir.x) > 0.5f)
        {
            // Wand getroffen -> weg von der Wand + nach oben
            Visuals.ApplySquashAndStretch(0.72f, 1.32f);
            Motor.Velocity = new Vector2(-attackDir.x * wallBounce, wallBounce * 1.15f);
            controller.AirborneState.ApplyReboundControlLock(0.16f);
        }
        else if (attackDir.y < -0.5f)
        {
            // Boden getroffen -> nach oben abprallen
            Visuals.ApplySquashAndStretch(1.32f, 0.72f);
            float moveX = Input.MoveInput.x * (data != null ? data.moveSpeed * 0.6f : 4.5f);
            Motor.Velocity = new Vector2(moveX, wallBounce * 1.35f);
        }
        else
        {
            // Decke getroffen -> nach unten abprallen
            Visuals.ApplySquashAndStretch(1.32f, 0.72f);
            float moveX = Input.MoveInput.x * (data != null ? data.moveSpeed * 0.6f : 4.5f);
            Motor.Velocity = new Vector2(moveX, -wallBounce);
        }

        stateMachine.ChangeState(controller.AirborneState);
    }

    private void FinishMiss()
    {
        float endSpeed = (data != null && data.ramAttackEndSpeed >= 0f) ? data.ramAttackEndSpeed : 4.5f;

        if (stayGrounded && Motor.IsGrounded)
        {
            Motor.Velocity = attackDir * endSpeed;
            stateMachine.ChangeState(controller.GroundedState);
        }
        else
        {
            Motor.Velocity = attackDir * endSpeed;
            stateMachine.ChangeState(controller.AirborneState);
        }
    }

    private Vector2 GetRaw4WayDirection()
    {
        Vector2 aim = Input.RawAimInput;
        if (aim.sqrMagnitude > 0.04f)
        {
            if (Mathf.Abs(aim.y) > Mathf.Abs(aim.x))
                return new Vector2(0f, Mathf.Sign(aim.y));
            return new Vector2(Mathf.Sign(aim.x), 0f);
        }

        Vector2 facing = Abilities.LastFacingDirection;
        if (Mathf.Abs(facing.y) > Mathf.Abs(facing.x))
            return new Vector2(0f, Mathf.Sign(facing.y));
        return new Vector2(facing.x >= 0f ? 1f : -1f, 0f);
    }

    private void ApplyRamStretch(Vector2 dir)
    {
        if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.y))
            Visuals.ApplySquashAndStretch(1.28f, 0.75f);
        else
            Visuals.ApplySquashAndStretch(0.75f, 1.28f);
    }
}