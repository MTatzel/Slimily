using System.Collections.Generic;
using UnityEngine;

public class SlimeWhipAttack : MonoBehaviour
{
    private const float HalfArcCos = 0.2588f; // cos(75°) -> entspricht exakt 150° Halbkreis

    private SlimeController controller;
    private SlimeData data;

    private bool isActive;
    private float timer;
    private float totalDuration;
    private float attackRange;
    private Vector2 attackDir;
    private float flipSign = 1f;

    private readonly HashSet<Collider2D> hitEnemies = new HashSet<Collider2D>();

    public bool IsActive => isActive;

    public void Initialize(SlimeController slimeController, SlimeData slimeData)
    {
        controller = slimeController;
        data = slimeData;
    }

    public void HandleInput()
    {
        if (controller == null || isActive) return;

        if (controller.Input.HasBufferedAttack && controller.Abilities.CanUseWhipAttack())
        {
            controller.Input.ConsumeAttackBuffer();

            if (TryResolveDirection(out Vector2 dir))
                StartSlash(dir);
        }
    }

    public void Cancel()
    {
        isActive = false;
        hitEnemies.Clear();
        controller?.SlashVisual?.Hide();
    }

    public void Tick(float deltaTime)
    {
        Vector2 localOffset = controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero;
        controller.SlashVisual?.Tick(deltaTime, localOffset);

        if (!isActive) return;

        timer += deltaTime;
        if (timer >= totalDuration)
        {
            isActive = false;
            return;
        }

        // Aktives Trefferfenster während der ersten 65 % des Schwungs
        if (timer <= totalDuration * 0.65f)
            CheckArcEnemyHits();
    }

    private void StartSlash(Vector2 dir)
    {
        isActive = true;
        timer = 0f;
        attackDir = dir;
        flipSign = -flipSign;
        hitEnemies.Clear();

        float ext = (data != null && data.whipExtendDuration > 0.02f) ? data.whipExtendDuration : 0.08f;
        float ret = (data != null && data.whipRetractDuration > 0.02f) ? data.whipRetractDuration : 0.08f;
        totalDuration = ext + ret;
        attackRange = (data != null && data.whipAttackRange > 0.5f) ? data.whipAttackRange : 2.2f;

        controller.Abilities.ConsumeWhipAttack();

        Vector2 localOffset = controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero;
        Color slashColor = data != null ? data.whipColor : new Color(1f, 0.55f, 0.78f, 0.95f);
        controller.SlashVisual?.Play(localOffset, dir, attackRange, totalDuration, slashColor, flipSign);

        // Sofort im ersten Frame prüfen, damit sich der Schlag super direkt anfühlt
        CheckArcEnemyHits();

        if (Mathf.Abs(dir.x) > 0.5f)
            controller.Visuals.ApplySquashAndStretch(1.18f, 0.86f);
        else
            controller.Visuals.ApplySquashAndStretch(0.86f, 1.18f);
    }

    private void CheckArcEnemyHits()
    {
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        if (enemyMask.value == 0) return;

        Vector2 origin = GetOrigin();
        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        int damage = (data != null && data.whipAttackDamage > 0) ? data.whipAttackDamage : 1;

        Collider2D[] hits = Physics2D.OverlapCircleAll(origin, attackRange, enemyMask);
        bool hitAnythingNew = false;

        foreach (var col in hits)
        {
            if (col == null || col.gameObject == controller.gameObject)
                continue;

            if (hitEnemies.Contains(col))
                continue;

            Vector2 closest = col.ClosestPoint(origin);
            Vector2 toTarget = closest - origin;
            float dist = toTarget.magnitude;

            // Prüfen, ob der Gegner im 150°-Halbkreis vor dem Slime liegt
            if (dist > 0.05f && Vector2.Dot(toTarget / dist, attackDir) < HalfArcCos)
                continue;

            // Keine Wand zwischen Slime und Gegner?
            RaycastHit2D wallBlock = Physics2D.Linecast(origin, closest, solidMask);
            if (wallBlock.collider != null && wallBlock.collider != col)
                continue;

            hitEnemies.Add(col);
            hitAnythingNew = true;

            IDamageable damageable = col.GetComponentInParent<IDamageable>();
            damageable?.TakeDamage(damage, attackDir);
        }

        if (hitAnythingNew)
            ApplyHitRecoil();
    }

    private void ApplyHitRecoil()
    {
        // Pogo-Bounce bei Treffer nach unten in der Luft
        if (!controller.Motor.IsGrounded && attackDir.y < -0.5f)
        {
            float pogoVel = (data != null && data.whipPogoUpVelocity > 1f) ? data.whipPogoUpVelocity : 13.5f;
            controller.Motor.Velocity = new Vector2(controller.Motor.Velocity.x, pogoVel);
            controller.Abilities.ResetAllCharges();
            controller.Visuals.ApplySquashAndStretch(0.8f, 1.24f);
            return;
        }

        // Leichter seitlicher Rückstoß (nicht an Wand/Decke)
        if (Mathf.Abs(attackDir.x) > 0.5f && (!controller.Motor.IsGrounded || controller.Motor.EffectiveSurfaceNormal.y > 0.5f))
        {
            float recoil = (data != null && data.whipSideRecoilSpeed >= 0f) ? data.whipSideRecoilSpeed : 3.5f;
            controller.Motor.Velocity = new Vector2(-attackDir.x * recoil, controller.Motor.Velocity.y);
        }
    }

    private bool TryResolveDirection(out Vector2 resolvedDir)
    {
        Vector2 aim = controller.Input.RawAimInput;
        if (aim.sqrMagnitude > 0.04f)
        {
            if (Mathf.Abs(aim.y) > Mathf.Abs(aim.x))
                resolvedDir = new Vector2(0f, Mathf.Sign(aim.y));
            else
                resolvedDir = new Vector2(Mathf.Sign(aim.x), 0f);
        }
        else
        {
            Vector2 facing = controller.Abilities.LastFacingDirection;
            if (Mathf.Abs(facing.y) > Mathf.Abs(facing.x))
                resolvedDir = new Vector2(0f, Mathf.Sign(facing.y));
            else
                resolvedDir = new Vector2(facing.x >= 0f ? 1f : -1f, 0f);
        }

        // Direkt IN die eigene Haftfläche -> nichts passiert
        if (controller.Motor.IsGrounded)
        {
            Vector2 normal = controller.Motor.SnapToCardinal(controller.Motor.EffectiveSurfaceNormal);
            if (Vector2.Dot(resolvedDir, normal) < -0.5f)
                return false;
        }

        return true;
    }

    private Vector2 GetOrigin()
    {
        return (Vector2)controller.transform.position
             + (controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero);
    }
}