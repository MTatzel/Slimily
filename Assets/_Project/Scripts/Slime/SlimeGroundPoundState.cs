using System.Collections.Generic;
using UnityEngine;

public class SlimeGroundPoundState : SlimeState
{
    private enum Phase { Windup, Diving, Impact }

    private const float WindupDuration = 0.13f;
    private const float DiveSpeed = 28f;
    private const float ImpactRecoveryDuration = 0.14f;
    private const float ImpactDamageRadius = 1.35f;
    private const int PoundDamage = 2;
    private const float EnemyBounceUpVelocity = 14.5f;

    private Phase currentPhase;
    private float phaseTimer;
    private readonly HashSet<Collider2D> hitEnemies = new HashSet<Collider2D>();

    public SlimeGroundPoundState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data) { }

    public override void Enter()
    {
        Abilities.IsGroundPounding = true;
        Abilities.IsBalloonFloating = false;
        currentPhase = Phase.Windup;
        phaseTimer = WindupDuration;
        hitEnemies.Clear();

        Motor.Velocity = Vector2.zero;
        controller.GrantAttackInvincibility(WindupDuration + 0.35f);
        Visuals.ApplySquashAndStretch(1.28f, 0.74f);
        controller.AttackVisual?.SetGroundPoundVisual(true, GetOrigin(), false);
    }

    public override void Exit()
    {
        Abilities.IsGroundPounding = false;
        controller.AttackVisual?.SetGroundPoundVisual(false, Vector2.zero, false);
        hitEnemies.Clear();
    }

    public override void FrameUpdate()
    {
        phaseTimer -= Time.deltaTime;

        if (currentPhase == Phase.Windup)
        {
            controller.AttackVisual?.SetGroundPoundVisual(true, GetOrigin(), false);
            if (phaseTimer <= 0f)
            {
                currentPhase = Phase.Diving;
                Visuals.ApplySquashAndStretch(0.72f, 1.34f);
            }
        }
        else if (currentPhase == Phase.Diving)
        {
            controller.AttackVisual?.SetGroundPoundVisual(true, GetOrigin(), true);
        }
        else if (currentPhase == Phase.Impact)
        {
            if (phaseTimer <= 0f)
            {
                stateMachine.ChangeState(controller.GroundedState);
            }
        }
    }

    public override void PhysicsUpdate()
    {
        if (currentPhase == Phase.Windup || currentPhase == Phase.Impact)
        {
            Motor.Velocity = Vector2.zero;
            return;
        }

        Motor.Velocity = new Vector2(0f, -DiveSpeed);
        CheckDiveEnemyHits();
    }

    public void OnHitGround(Vector2 landedNormal)
    {
        if (currentPhase == Phase.Impact) return;

        currentPhase = Phase.Impact;
        phaseTimer = ImpactRecoveryDuration;
        Motor.Velocity = Vector2.zero;

        controller.AttackVisual?.SetGroundPoundVisual(false, Vector2.zero, false);

        Vector2 origin = GetOrigin();
        Vector2 impactPoint = origin - landedNormal * Motor.GetColliderExtent(-landedNormal);
        controller.AttackVisual?.SpawnSplash(impactPoint, landedNormal);

        Visuals.ApplySquashAndStretch(1.48f, 0.56f);
        DealImpactAreaDamage(impactPoint);
    }

    private void CheckDiveEnemyHits()
    {
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        if (enemyMask.value == 0) return;

        Vector2 origin = GetOrigin();
        Vector2 checkPos = origin + Vector2.down * 0.35f;
        Vector2 boxSize = Motor.BoxCollider.size + new Vector2(0.18f, 0.35f);

        Collider2D[] hits = Physics2D.OverlapBoxAll(checkPos, boxSize, 0f, enemyMask);
        bool bounced = false;

        foreach (var col in hits)
        {
            if (col == null || col.gameObject == controller.gameObject || hitEnemies.Contains(col))
                continue;

            hitEnemies.Add(col);
            col.GetComponentInParent<IDamageable>()?.TakeDamage(PoundDamage, Vector2.down);
            controller.AttackVisual?.SpawnSplash(col.ClosestPoint(origin), Vector2.up);
            bounced = true;
        }

        if (bounced)
        {
            // Sofortiger Pogo-Bounce zurück in die Luft
            controller.GrantAttackInvincibility(0.32f);
            Abilities.ResetAllCharges();

            float bounceVel = (data != null && data.whipPogoUpVelocity > 1f)
                ? Mathf.Max(EnemyBounceUpVelocity, data.whipPogoUpVelocity)
                : EnemyBounceUpVelocity;

            float moveX = Input.MoveInput.x * (data != null ? data.moveSpeed * 0.75f : 5.5f);
            Motor.Velocity = new Vector2(moveX, bounceVel);
            Visuals.ApplySquashAndStretch(0.74f, 1.32f);
            stateMachine.ChangeState(controller.AirborneState);
        }
    }

    private void DealImpactAreaDamage(Vector2 impactPoint)
    {
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        if (enemyMask.value == 0) return;

        Collider2D[] hits = Physics2D.OverlapCircleAll(impactPoint, ImpactDamageRadius, enemyMask);
        foreach (var col in hits)
        {
            if (col == null || col.gameObject == controller.gameObject || hitEnemies.Contains(col))
                continue;

            hitEnemies.Add(col);
            Vector2 dir = ((Vector2)col.bounds.center - impactPoint).normalized;
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;
            col.GetComponentInParent<IDamageable>()?.TakeDamage(PoundDamage, dir);
        }
    }

    private Vector2 GetOrigin()
    {
        return (Vector2)controller.transform.position
             + (Motor.BoxCollider != null ? Motor.BoxCollider.offset : Vector2.zero);
    }
}