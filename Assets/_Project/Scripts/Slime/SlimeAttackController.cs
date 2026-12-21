using System.Collections.Generic;
using UnityEngine;

public enum SlimeAttackStyle
{
    Whip,   // 3D-Schwung-Peitsche (weiter Bogen)
    Punch,  // Elastische Schleim-Faust (gerader, wuchtiger Stoß)
    Spit    // Schleim-Kugel spucken (Fernkampf)
}

public class SlimeAttackController : MonoBehaviour
{
    private const float WhipHalfArcCos = 0.2588f; // 150° Bogen

    [Header("Aktiver Basis-Angriff (live umschaltbar!)")]
    public SlimeAttackStyle attackStyle = SlimeAttackStyle.Punch;

    [Header("Faust-Einstellungen (Punch)")]
    [SerializeField] private float punchRange = 2.1f;
    [SerializeField] private float punchRadius = 0.34f;
    [SerializeField] private float punchDuration = 0.22f;

    [Header("Faust-Wandziehen (Switch)")]
    [Tooltip("Wenn aktiv, klebt die Faust an klebbaren Wänden/Decken und zieht den Slime heran")]
    public bool pullToStickySurface = true;
    [SerializeField] private float punchExtendToWallTime = 0.055f;
    [SerializeField] private float punchPullSpeed = 24f;
    [SerializeField] private float punchMaxPullDuration = 0.35f;

    [Header("Spucken-Einstellungen (Spit)")]
    [SerializeField] private float spitSpeed = 16f;
    [SerializeField] private float spitGravity = -18f;
    [SerializeField] private float spitRadius = 0.22f;
    [SerializeField] private float spitMaxLifetime = 1.6f;

    private SlimeController controller;
    private SlimeData data;

    private bool isActive;
    private float timer;
    private float totalDuration;
    private float currentRange;
    private Vector2 attackDir;
    private float flipSign = 1f;
    private SlimeAttackStyle activeStyle;

    // Wand-Ziehen (Punch Pull)
    private bool willPullToWall;
    private bool isPulling;
    private Vector2 wallAnchorPoint;
    private Vector2 wallAnchorNormal;
    private float pullTimer;

    // Internes Projektil fürs Spucken
    private bool spitActive;
    private Vector2 spitPos;
    private Vector2 spitVel;
    private float spitTimer;

    private readonly HashSet<Collider2D> hitEnemies = new HashSet<Collider2D>();

    public bool IsActive => isActive;
    public bool IsPulling => isPulling;

    public void Initialize(SlimeController slimeController, SlimeData slimeData)
    {
        controller = slimeController;
        data = slimeData;
    }

    public void HandleInput()
    {
        if (controller == null || isActive || isPulling) return;

        if (controller.Input.HasBufferedAttack && controller.Abilities.CanUseWhipAttack())
        {
            controller.Input.ConsumeAttackBuffer();

            if (TryResolveDirection(out Vector2 dir))
                StartAttack(dir);
        }
    }

    public void Cancel()
    {
        isActive = false;
        willPullToWall = false;
        isPulling = false;
        hitEnemies.Clear();
        controller?.AttackVisual?.HideAttack();
    }

    public void Tick(float deltaTime)
    {
        Vector2 localOffset = controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero;
        controller.AttackVisual?.Tick(deltaTime, localOffset);

        TickSpitProjectile(deltaTime);

        // Phase 2: Slime wird zur klebenden Faust gezogen
        if (isPulling)
        {
            pullTimer += deltaTime;
            Vector2 origin = GetOrigin();
            controller.AttackVisual?.UpdatePunchPull(origin, wallAnchorPoint);

            float distToWall = Vector2.Distance(origin, wallAnchorPoint);
            float arriveDist = controller.Motor.GetColliderExtent(-wallAnchorNormal) + 0.14f;

            if (distToWall <= arriveDist || pullTimer >= punchMaxPullDuration)
            {
                FinishWallPull();
            }
            return;
        }

        if (!isActive) return;

        timer += deltaTime;

        // Übergang vom Ausfahren ins Heranziehen
        if (activeStyle == SlimeAttackStyle.Punch && willPullToWall && timer >= punchExtendToWallTime)
        {
            BeginWallPull();
            return;
        }

        if (timer >= totalDuration)
        {
            isActive = false;
            return;
        }

        // Aktives Trefferfenster
        if (activeStyle == SlimeAttackStyle.Whip && timer <= totalDuration * 0.65f)
            CheckWhipHits();
        else if (activeStyle == SlimeAttackStyle.Punch && timer <= totalDuration * 0.55f)
            CheckPunchHits();
    }

    public void PhysicsTick()
    {
        if (!isPulling) return;

        Vector2 toAnchor = wallAnchorPoint - GetOrigin();
        controller.Motor.Velocity = toAnchor.sqrMagnitude > 0.001f
            ? toAnchor.normalized * punchPullSpeed
            : Vector2.zero;
    }

    private void StartAttack(Vector2 dir)
    {
        attackDir = dir;
        activeStyle = attackStyle;
        flipSign = -flipSign;
        willPullToWall = false;
        isPulling = false;
        hitEnemies.Clear();

        controller.Abilities.ConsumeWhipAttack();
        Vector2 localOffset = controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero;

        if (activeStyle == SlimeAttackStyle.Spit)
        {
            LaunchSpit(GetOrigin(), dir);
            controller.Visuals.ApplySquashAndStretch(1.24f, 0.78f);
            return;
        }

        isActive = true;
        timer = 0f;

        if (activeStyle == SlimeAttackStyle.Whip)
        {
            float ext = (data != null && data.whipExtendDuration > 0.02f) ? data.whipExtendDuration : 0.14f;
            float ret = (data != null && data.whipRetractDuration > 0.02f) ? data.whipRetractDuration : 0.16f;
            totalDuration = ext + ret;
            currentRange = (data != null && data.whipAttackRange > 0.5f) ? data.whipAttackRange : 1.8f;

            controller.AttackVisual?.PlayWhip(localOffset, dir, currentRange, totalDuration, flipSign);
            CheckWhipHits();
        }
        else if (activeStyle == SlimeAttackStyle.Punch)
        {
            totalDuration = punchDuration;
            currentRange = punchRange;

            // Prüfen, ob eine Wand im Weg ist -> Faust geht nicht durch Wände!
            Vector2 origin = GetOrigin();
            LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
            RaycastHit2D wallHit = Physics2D.CircleCast(origin, 0.14f, dir, punchRange, solidMask);

            bool hitWall = wallHit.collider != null && wallHit.distance > 0.05f;
            if (hitWall)
            {
                currentRange = Mathf.Max(0.18f, wallHit.distance);
                wallAnchorPoint = wallHit.point;
                wallAnchorNormal = controller.Motor.SnapToCardinal(wallHit.normal);

                // Nur heranziehen, wenn Switch an + Oberfläche klebbar + genug Abstand
                if (pullToStickySurface && wallHit.distance > 0.35f && controller.Motor.CanAttachTo(wallHit.normal, wallHit.collider))
                {
                    willPullToWall = true;
                }
            }

            controller.AttackVisual?.PlayPunch(localOffset, dir, currentRange, totalDuration, hitWall, wallAnchorPoint, wallAnchorNormal, willPullToWall, punchExtendToWallTime);
            CheckPunchHits();
        }

        if (Mathf.Abs(dir.x) > 0.5f)
            controller.Visuals.ApplySquashAndStretch(1.22f, 0.82f);
        else
            controller.Visuals.ApplySquashAndStretch(0.82f, 1.22f);
    }

    private void BeginWallPull()
    {
        isActive = false;
        willPullToWall = false;
        isPulling = true;
        pullTimer = 0f;

        if (controller.Motor.IsGrounded)
            controller.Motor.TriggerDetach(controller.Motor.EffectiveSurfaceNormal, 0.10f);

        controller.Abilities.IsBalloonFloating = false;
        controller.StateMachine.ChangeState(controller.AirborneState);
        controller.Visuals.ApplySquashAndStretch(0.78f, 1.24f);
    }

    private void FinishWallPull()
    {
        isPulling = false;
        controller.AttackVisual?.HideAttack();

        float extent = controller.Motor.GetColliderExtent(-wallAnchorNormal);
        float skin = data != null ? data.skinWidth : 0.015f;
        Vector2 targetCenter = wallAnchorPoint + wallAnchorNormal * (extent + skin);

        controller.Motor.TeleportTo(targetCenter, true, wallAnchorNormal);
        controller.Motor.Velocity = Vector2.zero;
        controller.Abilities.ResetAllCharges();
        controller.Visuals.ApplySquashAndStretch(1.30f, 0.74f);
        controller.StateMachine.ChangeState(controller.GroundedState);
    }

    private void LaunchSpit(Vector2 origin, Vector2 dir)
    {
        spitActive = true;
        spitPos = origin + dir * 0.3f;
        Vector2 launchDir = Mathf.Abs(dir.x) > 0.5f ? (dir + Vector2.up * 0.18f).normalized : dir;
        spitVel = launchDir * spitSpeed;
        spitTimer = spitMaxLifetime;

        controller.AttackVisual?.ShowSpit(spitPos, spitRadius);
    }

    private void TickSpitProjectile(float deltaTime)
    {
        if (!spitActive) return;

        spitTimer -= deltaTime;
        if (spitTimer <= 0f)
        {
            EndSpit();
            return;
        }

        spitVel.y += spitGravity * deltaTime;
        Vector2 step = spitVel * deltaTime;
        float dist = step.magnitude;

        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;

        RaycastHit2D hit = Physics2D.CircleCast(spitPos, spitRadius, step.normalized, dist, solidMask | enemyMask);
        if (hit.collider != null && hit.collider.gameObject != controller.gameObject)
        {
            bool isEnemy = enemyMask.value != 0 && ((1 << hit.collider.gameObject.layer) & enemyMask.value) != 0;
            if (isEnemy)
            {
                int damage = (data != null && data.whipAttackDamage > 0) ? data.whipAttackDamage : 1;
                hit.collider.GetComponentInParent<IDamageable>()?.TakeDamage(damage, step.normalized);
            }

            controller.AttackVisual?.SpawnSpitSplash(hit.point, hit.normal);
            EndSpit();
            return;
        }

        spitPos += step;
        controller.AttackVisual?.UpdateSpit(spitPos, spitVel);
    }

    private void EndSpit()
    {
        spitActive = false;
        controller.AttackVisual?.HideSpit();
    }

    private void CheckWhipHits()
    {
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        if (enemyMask.value == 0) return;

        Vector2 origin = GetOrigin();
        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        int damage = (data != null && data.whipAttackDamage > 0) ? data.whipAttackDamage : 1;

        Collider2D[] hits = Physics2D.OverlapCircleAll(origin, currentRange, enemyMask);
        bool hitAnythingNew = false;

        foreach (var col in hits)
        {
            if (col == null || col.gameObject == controller.gameObject || hitEnemies.Contains(col))
                continue;

            Vector2 closest = col.ClosestPoint(origin);
            Vector2 toTarget = closest - origin;
            float dist = toTarget.magnitude;

            if (dist > 0.05f && Vector2.Dot(toTarget / dist, attackDir) < WhipHalfArcCos)
                continue;

            RaycastHit2D wallBlock = Physics2D.Linecast(origin, closest, solidMask);
            if (wallBlock.collider != null && wallBlock.collider != col)
                continue;

            hitEnemies.Add(col);
            hitAnythingNew = true;
            col.GetComponentInParent<IDamageable>()?.TakeDamage(damage, attackDir);
        }

        if (hitAnythingNew) ApplyHitRecoil();
    }

    private void CheckPunchHits()
    {
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        if (enemyMask.value == 0) return;

        Vector2 origin = GetOrigin();
        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        int damage = (data != null && data.whipAttackDamage > 0) ? data.whipAttackDamage : 1;

        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin, punchRadius, attackDir, currentRange, enemyMask);
        bool hitAnythingNew = false;

        foreach (var hit in hits)
        {
            Collider2D col = hit.collider;
            if (col == null || col.gameObject == controller.gameObject || hitEnemies.Contains(col))
                continue;

            RaycastHit2D wallBlock = Physics2D.Linecast(origin, hit.point, solidMask);
            if (wallBlock.collider != null && wallBlock.collider != col)
                continue;

            hitEnemies.Add(col);
            hitAnythingNew = true;
            col.GetComponentInParent<IDamageable>()?.TakeDamage(damage, attackDir);
        }

        if (hitAnythingNew)
        {
            // Gegner getroffen -> nicht stattdessen an eine Wand dahinter ziehen
            willPullToWall = false;
            ApplyHitRecoil();
        }
    }

    private void ApplyHitRecoil()
    {
        if (!controller.Motor.IsGrounded && attackDir.y < -0.5f)
        {
            float pogoVel = (data != null && data.whipPogoUpVelocity > 1f) ? data.whipPogoUpVelocity : 13.5f;
            controller.Motor.Velocity = new Vector2(controller.Motor.Velocity.x, pogoVel);
            controller.Abilities.ResetAllCharges();
            controller.Visuals.ApplySquashAndStretch(0.8f, 1.24f);
            return;
        }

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
            resolvedDir = Mathf.Abs(aim.y) > Mathf.Abs(aim.x)
                ? new Vector2(0f, Mathf.Sign(aim.y))
                : new Vector2(Mathf.Sign(aim.x), 0f);
        }
        else
        {
            Vector2 facing = controller.Abilities.LastFacingDirection;
            resolvedDir = Mathf.Abs(facing.y) > Mathf.Abs(facing.x)
                ? new Vector2(0f, Mathf.Sign(facing.y))
                : new Vector2(facing.x >= 0f ? 1f : -1f, 0f);
        }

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