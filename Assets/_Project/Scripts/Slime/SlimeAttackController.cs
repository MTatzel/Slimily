using System.Collections.Generic;
using UnityEngine;

public class SlimeAttackController : MonoBehaviour
{
    private const float SlashHalfArcCos = 0.22f; // ~155° Bogen

    private enum SpitState { Inactive, Flying, Resting, Returning }
    private enum HookTargetType { None, StickyWall, Enemy, AirPull, NonStickyWall }

    private struct SpitDroplet
    {
        public SpitState state;
        public Vector2 pos;
        public Vector2 vel;
        public Vector2 surfaceNormal;
        public float timer;
        public float restAge;
        public bool hasBounced;
        public bool hitEnemy;
    }

    [Header("Abgelöste Schleim-Peitsche (Hauptangriff – Viereck / J)")]
    [SerializeField] private float slashRange = 1.65f;
    [SerializeField] private float slashDuration = 0.34f;
    [SerializeField] private int slashDamage = 1;
    [SerializeField] private float slashSideRecoil = 3.2f;

    [Header("Spucken (Kreis / B / E)")]
    [SerializeField] private int maxSpitAmmo = 4;
    [SerializeField] private float massLossPerShot = 0.10f;
    [SerializeField] private float spitTangentSpeed = 9.5f;
    [SerializeField] private float spitSurfaceLiftBoost = 5.2f;
    [SerializeField] private float spitNormalSpeed = 11.5f;
    [SerializeField] private float spitGravity = -24f;
    [SerializeField] private float spitRadius = 0.20f;
    [SerializeField] private int spitDamage = 1;

    [Header("Spucken – Rückfluss (Mini-Slime-Tropfen)")]
    [SerializeField] private float dropletRestDuration = 0.65f;
    [SerializeField] private float dropletReturnSpeed = 15f;
    [SerializeField] private float dropletPickupRadius = 0.72f;
    [SerializeField] private float dropletMaxFlightTime = 1.6f;

    [Header("Greif-Peitsche (L2 / Q)")]
    [SerializeField] private float hookRange = 3.2f;
    [SerializeField] private float hookRadius = 0.34f;
    [SerializeField] private float hookDuration = 0.26f;
    [SerializeField] private float hookWindupDuration = 0.06f;
    [SerializeField] private float hookWindupPullStrength = 0.26f;
    [SerializeField] private float hookExtendToTargetTime = 0.055f;
    [Range(0f, 0.4f)]
    [SerializeField] private float hookHitVelocityDamping = 0.12f;
    [SerializeField] private float hookPullSpeed = 24f;
    [SerializeField] private float hookMaxPullDuration = 0.38f;

    [Header("Greif-Peitsche – Luft-Zug & Nicht-Klebbar")]
    [SerializeField] private float airPullEndSpeed = 11.5f;
    [SerializeField] private float nonStickyBounceSpeed = 4.5f;

    [Header("Greif-Peitsche – Gegner-Vault (Silksong-Style)")]
    [SerializeField] private int hookEnemyDamage = 1;
    [SerializeField] private float enemyVaultUpVelocity = 13.5f;
    [SerializeField] private float enemyVaultForwardSpeed = 7.5f;
    [SerializeField] private float enemyVaultInvincibility = 0.35f;

    private SlimeController controller;
    private SlimeData data;
    private SlimeMetaballBody metaballBody;

    // Abgelöste Schleim-Peitsche (Slash)
    private bool isSlashActive;
    private float slashTimer;
    private Vector2 slashDir;
    private float slashFlipSign = 1f;
    private readonly HashSet<Collider2D> slashHitEnemies = new HashSet<Collider2D>();

    // Spuck-Pool
    private SpitDroplet[] droplets;
    private int activeDropletCount;

    // Greif-Peitsche (L2 / Q)
    private bool isHookActive;
    private bool isHookWindingUp;
    private float hookWindupTimer;
    private float hookTimer;
    private float currentHookRange;
    private Vector2 hookDir;

    private HookTargetType hookTargetType = HookTargetType.None;
    private bool willPullToTarget;
    private bool isPulling;
    private Collider2D hookedEnemyCollider;
    private Vector2 hookAnchorPoint;
    private Vector2 hookAnchorNormal;
    private float pullTimer;

    public bool IsActive => isHookActive || isHookWindingUp || isSlashActive;
    public bool IsPulling => isPulling;
    public bool ControlsPhysics => isPulling || (isHookActive && willPullToTarget);
    public float MassScaleMultiplier => Mathf.Clamp(1f - activeDropletCount * massLossPerShot, 0.58f, 1f);

    public void Initialize(SlimeController slimeController, SlimeData slimeData)
    {
        controller = slimeController;
        data = slimeData;
        metaballBody = controller.GetComponentInChildren<SlimeMetaballBody>();

        int poolSize = Mathf.Max(1, maxSpitAmmo);
        droplets = new SpitDroplet[poolSize];
    }

    public void HandleInput()
    {
        if (controller == null) return;

        // 1. Greif-Peitsche (L2 / LT / Q)
        if (!isHookActive && !isHookWindingUp && !isPulling &&
            controller.Input.HasBufferedWhipHook && controller.Abilities.CanUseWhipHook())
        {
            controller.Input.ConsumeWhipHookBuffer();
            if (TryResolve4WayDirection(out Vector2 dir))
                StartWhipHook(dir);
            return;
        }

        // 2. Hauptangriff: Abgelöste Schleim-Peitsche (Viereck / X / J / Linksklick)
        if (!isSlashActive && !isPulling && !isHookWindingUp &&
            controller.Input.HasBufferedAttack && controller.Abilities.CanUseSlashAttack())
        {
            if (TryResolve4WayDirection(out Vector2 dir))
            {
                controller.Input.ConsumeAttackBuffer();
                StartSlash(dir);
                return;
            }
        }

        // 3. Spucken (Kreis / B / E / Mittlere Maustaste)
        if (!isPulling && !isHookWindingUp &&
            controller.Input.HasBufferedSpit && controller.Abilities.CanUseSpitAttack())
        {
            if (TryResolveSurface3WayDirection(out Vector2 spitDir, out Vector2 surfaceNormal, out bool isNormalShot) && HasFreeSpitSlot())
            {
                controller.Input.ConsumeSpitBuffer();
                LaunchSpit(spitDir, surfaceNormal, isNormalShot);
            }
        }
    }

    public void Cancel()
    {
        isSlashActive = false;
        slashHitEnemies.Clear();
        isHookActive = false;
        isHookWindingUp = false;
        willPullToTarget = false;
        isPulling = false;
        hookTargetType = HookTargetType.None;
        hookedEnemyCollider = null;
        metaballBody?.ClearMidWindup();
        controller?.AttackVisual?.HideSlash();
        controller?.AttackVisual?.HideHook();
    }

    public void ClearAllDroplets()
    {
        if (droplets == null) return;
        for (int i = 0; i < droplets.Length; i++)
        {
            droplets[i].state = SpitState.Inactive;
            controller?.AttackVisual?.SyncSpitDroplet(i, false, Vector2.zero, Vector2.zero, Vector2.up, 0f, false, false, 0f);
        }
        activeDropletCount = 0;
    }

    public void Tick(float deltaTime)
    {
        Vector2 localOffset = controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero;
        controller.AttackVisual?.Tick(deltaTime, localOffset);

        TickSlash(deltaTime);
        TickSpitDroplets(deltaTime);
        TickWhipHook(deltaTime);
    }

    public void PhysicsTick()
    {
        if (isHookActive && willPullToTarget)
        {
            controller.Motor.Velocity = Vector2.Lerp(controller.Motor.Velocity, Vector2.zero, 14f * Time.fixedDeltaTime);
            return;
        }

        if (!isPulling) return;

        if (hookTargetType == HookTargetType.Enemy && hookedEnemyCollider != null)
            hookAnchorPoint = hookedEnemyCollider.bounds.center;

        Vector2 toAnchor = hookAnchorPoint - GetOrigin();
        controller.Motor.Velocity = toAnchor.sqrMagnitude > 0.001f
            ? toAnchor.normalized * hookPullSpeed
            : Vector2.zero;
    }

    // =========================================================================
    // ABGELÖSTE SCHLEIM-PEITSCHE (HAUPTANGRIFF)
    // =========================================================================

    private void StartSlash(Vector2 dir)
    {
        isSlashActive = true;
        slashTimer = 0f;
        slashDir = dir.normalized;
        slashFlipSign = -slashFlipSign;
        slashHitEnemies.Clear();

        controller.Abilities.ConsumeSlashAttack();

        Vector2 localOffset = controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero;
        controller.AttackVisual?.PlaySlash(localOffset, slashDir, slashRange, slashDuration, slashFlipSign);

        float dirStretch = Mathf.Abs(slashDir.y) > 0.5f ? 0.24f : -0.20f;
        metaballBody?.TriggerDirectionalImpulse(slashDir, 7.8f, dirStretch);
        CheckSlashHits();
    }

    private void TickSlash(float deltaTime)
    {
        if (!isSlashActive) return;

        slashTimer += deltaTime;

        if (slashTimer <= slashDuration * 0.60f)
            CheckSlashHits();

        if (slashTimer >= slashDuration)
        {
            isSlashActive = false;
            metaballBody?.TriggerDirectionalImpulse(-slashDir, 3.8f, -0.18f);
        }
    }

    private void CheckSlashHits()
    {
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;
        if (enemyMask.value == 0) return;

        Vector2 origin = GetOrigin();
        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;

        Collider2D[] hits = Physics2D.OverlapCircleAll(origin + slashDir * 0.25f, slashRange + 0.15f, enemyMask);
        bool hitNew = false;

        foreach (var col in hits)
        {
            if (col == null || col.gameObject == controller.gameObject || slashHitEnemies.Contains(col))
                continue;

            Vector2 closest = col.ClosestPoint(origin);
            Vector2 toTarget = closest - origin;
            float dist = toTarget.magnitude;

            if (dist > 0.08f && Vector2.Dot(toTarget / dist, slashDir) < SlashHalfArcCos)
                continue;

            RaycastHit2D wallBlock = Physics2D.Linecast(origin, closest, solidMask);
            if (wallBlock.collider != null && wallBlock.collider != col)
                continue;

            slashHitEnemies.Add(col);
            hitNew = true;
            col.GetComponentInParent<IDamageable>()?.TakeDamage(slashDamage, slashDir);
            controller.AttackVisual?.SpawnSplash(closest, -slashDir);
        }

        if (hitNew)
        {
            if (!controller.Motor.IsGrounded && slashDir.y < -0.5f)
            {
                float pogoVel = (data != null && data.whipPogoUpVelocity > 1f) ? data.whipPogoUpVelocity : 13.5f;
                controller.Motor.Velocity = new Vector2(controller.Motor.Velocity.x, pogoVel);
                controller.Abilities.ResetAllCharges();
                controller.Visuals.ApplySquashAndStretch(0.8f, 1.24f);
            }
            else if (Mathf.Abs(slashDir.x) > 0.5f && (!controller.Motor.IsGrounded || controller.Motor.EffectiveSurfaceNormal.y > 0.5f))
            {
                controller.Motor.Velocity = new Vector2(-slashDir.x * slashSideRecoil, controller.Motor.Velocity.y);
            }
        }
    }

    // =========================================================================
    // SPUCKEN (SEKUNDÄR – KREIS / B / E)
    // =========================================================================

    private bool HasFreeSpitSlot()
    {
        if (droplets == null) return false;
        for (int i = 0; i < droplets.Length; i++)
            if (droplets[i].state == SpitState.Inactive) return true;
        return false;
    }

    private void LaunchSpit(Vector2 dir, Vector2 surfaceNormal, bool isNormalShot)
    {
        int slot = -1;
        for (int i = 0; i < droplets.Length; i++)
        {
            if (droplets[i].state == SpitState.Inactive) { slot = i; break; }
        }
        if (slot < 0) return;

        controller.Abilities.ConsumeSpitAttack();

        Vector2 origin = GetOrigin();
        Vector2 spawnPos = origin + dir * 0.26f + surfaceNormal * 0.22f;

        Vector2 vel;
        if (isNormalShot)
            vel = surfaceNormal * spitNormalSpeed;
        else if (surfaceNormal.y > 0.5f)
            vel = dir * spitTangentSpeed + Vector2.up * spitSurfaceLiftBoost;
        else
            vel = dir * spitTangentSpeed;

        droplets[slot] = new SpitDroplet
        {
            state = SpitState.Flying,
            pos = spawnPos,
            vel = vel,
            surfaceNormal = surfaceNormal,
            timer = dropletMaxFlightTime,
            restAge = 0f,
            hasBounced = false,
            hitEnemy = false
        };

        RecountActiveDroplets();

        metaballBody?.TriggerDirectionalImpulse(-dir, 4.5f, -0.22f);
        controller.AttackVisual?.SyncSpitDroplet(slot, true, spawnPos, vel, surfaceNormal, spitRadius, false, false, 0f);
    }

    private void TickSpitDroplets(float deltaTime)
    {
        if (droplets == null) return;

        Vector2 playerOrigin = GetOrigin();
        LayerMask groundMask = data != null ? data.groundLayer : Physics2D.AllLayers;
        LayerMask nonStickyMask = data != null ? data.nonStickyLayer : 0;
        LayerMask solidMask = groundMask | nonStickyMask;
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;

        for (int i = 0; i < droplets.Length; i++)
        {
            if (droplets[i].state == SpitState.Inactive) continue;

            if (droplets[i].state == SpitState.Flying)
            {
                droplets[i].timer -= deltaTime;
                droplets[i].vel.y += spitGravity * deltaTime;

                Vector2 step = droplets[i].vel * deltaTime;
                float dist = step.magnitude;

                if (dist > 0.0001f)
                {
                    RaycastHit2D hit = Physics2D.CircleCast(droplets[i].pos, spitRadius, step / dist, dist, solidMask | enemyMask);
                    if (hit.collider != null && hit.collider.gameObject != controller.gameObject)
                    {
                        bool isEnemy = enemyMask.value != 0 && ((1 << hit.collider.gameObject.layer) & enemyMask.value) != 0;
                        bool isNonSticky = nonStickyMask.value != 0 && ((1 << hit.collider.gameObject.layer) & nonStickyMask.value) != 0;

                        if (isEnemy && !droplets[i].hitEnemy)
                        {
                            droplets[i].hitEnemy = true;
                            hit.collider.GetComponentInParent<IDamageable>()?.TakeDamage(spitDamage, step.normalized);
                            controller.AttackVisual?.SpawnSplash(hit.point, hit.normal);

                            droplets[i].pos = hit.point + hit.normal * (spitRadius + 0.04f);
                            droplets[i].vel = Vector2.zero;
                            droplets[i].state = SpitState.Returning;
                            droplets[i].timer = 2.0f;
                        }
                        else if (isNonSticky && !droplets[i].hasBounced)
                        {
                            droplets[i].hasBounced = true;
                            droplets[i].pos = hit.point + hit.normal * (spitRadius + 0.02f);
                            droplets[i].vel = Vector2.Reflect(droplets[i].vel, hit.normal) * 0.72f;
                            controller.AttackVisual?.SpawnSplash(hit.point, hit.normal);
                        }
                        else
                        {
                            Vector2 hitNorm = hit.normal.sqrMagnitude > 0.01f ? hit.normal.normalized : Vector2.up;
                            droplets[i].pos = hit.point + hitNorm * 0.04f;
                            droplets[i].surfaceNormal = hitNorm;
                            droplets[i].vel = Vector2.zero;
                            droplets[i].state = SpitState.Resting;
                            droplets[i].timer = dropletRestDuration;
                            droplets[i].restAge = 0f;
                            controller.AttackVisual?.SpawnSplash(hit.point, hitNorm);
                        }
                    }
                    else
                    {
                        droplets[i].pos += step;
                    }
                }

                if (droplets[i].state == SpitState.Flying && droplets[i].timer <= 0f)
                {
                    droplets[i].state = SpitState.Returning;
                    droplets[i].timer = 2.0f;
                }
            }
            else if (droplets[i].state == SpitState.Resting)
            {
                droplets[i].timer -= deltaTime;
                droplets[i].restAge += deltaTime;

                if (Vector2.Distance(droplets[i].pos, playerOrigin) <= dropletPickupRadius)
                {
                    AbsorbDroplet(i);
                    continue;
                }

                if (droplets[i].timer <= 0f)
                {
                    droplets[i].state = SpitState.Returning;
                    droplets[i].timer = 2.5f;
                }
            }
            else if (droplets[i].state == SpitState.Returning)
            {
                droplets[i].timer -= deltaTime;
                Vector2 toPlayer = playerOrigin - droplets[i].pos;
                float distToPlayer = toPlayer.magnitude;

                if (distToPlayer <= dropletPickupRadius || droplets[i].timer <= 0f)
                {
                    AbsorbDroplet(i);
                    continue;
                }

                Vector2 moveDir = toPlayer / distToPlayer;
                droplets[i].vel = moveDir * dropletReturnSpeed;
                droplets[i].pos += droplets[i].vel * deltaTime;
            }

            bool isResting = droplets[i].state == SpitState.Resting;
            bool isReturning = droplets[i].state == SpitState.Returning;
            controller.AttackVisual?.SyncSpitDroplet(
                i, true, droplets[i].pos, droplets[i].vel, droplets[i].surfaceNormal,
                spitRadius, isResting, isReturning, droplets[i].restAge);
        }
    }

    private void AbsorbDroplet(int index)
    {
        droplets[index].state = SpitState.Inactive;
        controller.AttackVisual?.SyncSpitDroplet(index, false, Vector2.zero, Vector2.zero, Vector2.up, 0f, false, false, 0f);
        RecountActiveDroplets();
        controller.Visuals.ApplySquashAndStretch(1.10f, 0.92f);
    }

    private void RecountActiveDroplets()
    {
        int count = 0;
        for (int i = 0; i < droplets.Length; i++)
            if (droplets[i].state != SpitState.Inactive) count++;
        activeDropletCount = count;
    }

    private bool TryResolveSurface3WayDirection(out Vector2 resolvedDir, out Vector2 surfaceNormal, out bool isNormalShot)
    {
        resolvedDir = Vector2.right;
        isNormalShot = false;

        if (!controller.Motor.IsGrounded)
        {
            surfaceNormal = Vector2.up;
        }
        else if (controller.Motor.IsOnOuterCorner)
        {
            surfaceNormal = controller.Motor.OuterCornerProgress < 0.5f
                ? controller.Motor.OuterCornerNormalA
                : controller.Motor.OuterCornerNormalB;
            surfaceNormal = controller.Motor.SnapToCardinal(surfaceNormal);
        }
        else
        {
            surfaceNormal = controller.Motor.SnapToCardinal(controller.Motor.EffectiveSurfaceNormal);
        }

        Vector2 tangent = new Vector2(surfaceNormal.y, -surfaceNormal.x);
        Vector2 aim = controller.Input.RawAimInput;

        if (aim.sqrMagnitude > 0.04f)
        {
            float normalDot = Vector2.Dot(aim, surfaceNormal);
            float tangentDot = Vector2.Dot(aim, tangent);

            if (Mathf.Abs(normalDot) > Mathf.Abs(tangentDot))
            {
                if (normalDot < 0f)
                    return false;

                resolvedDir = surfaceNormal;
                isNormalShot = true;
                return true;
            }
            else
            {
                resolvedDir = tangent * Mathf.Sign(tangentDot);
                isNormalShot = false;
                return true;
            }
        }

        Vector2 facing = controller.Abilities.LastFacingDirection;
        float facingTangent = Vector2.Dot(facing, tangent);
        float sign = Mathf.Abs(facingTangent) > 0.05f ? Mathf.Sign(facingTangent) : 1f;
        resolvedDir = tangent * sign;
        isNormalShot = false;
        return true;
    }

    // =========================================================================
    // GREIF-PEITSCHE (L2 / Q) – WAND, GEGNER-VAULT & ELASTISCHER LUFT-ZUG
    // =========================================================================

    private void StartWhipHook(Vector2 dir)
    {
        hookDir = dir;
        willPullToTarget = false;
        isPulling = false;
        hookTargetType = HookTargetType.None;
        hookedEnemyCollider = null;

        controller.Abilities.ConsumeWhipHook();

        if (hookWindupDuration > 0.005f)
        {
            isHookWindingUp = true;
            hookWindupTimer = 0f;
        }
        else
        {
            LaunchWhipHook();
        }
    }

    private void LaunchWhipHook()
    {
        isHookActive = true;
        hookTimer = 0f;
        currentHookRange = hookRange;

        Vector2 localOffset = controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero;
        Vector2 origin = GetOrigin();
        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        LayerMask enemyMask = data != null ? data.enemyLayer : 0;

        RaycastHit2D wallHit = Physics2D.CircleCast(origin, 0.14f, hookDir, hookRange, solidMask);
        float maxEnemyDist = wallHit.collider != null ? wallHit.distance : hookRange;

        RaycastHit2D enemyHit = enemyMask.value != 0
            ? Physics2D.CircleCast(origin, hookRadius, hookDir, maxEnemyDist, enemyMask)
            : default;

        bool isSolidSurface = false;
        bool canAirPull = controller.Motor.IsGrounded || controller.Abilities.CanUseAirHookPull();

        if (enemyHit.collider != null && enemyHit.collider.gameObject != controller.gameObject)
        {
            // 1. Gegner getroffen -> Heranziehen + Vault
            currentHookRange = Mathf.Max(0.25f, enemyHit.distance);
            hookAnchorPoint = enemyHit.collider.bounds.center;
            hookAnchorNormal = -hookDir;
            hookedEnemyCollider = enemyHit.collider;
            hookTargetType = HookTargetType.Enemy;
            willPullToTarget = true;
            controller.Motor.Velocity *= hookHitVelocityDamping;
        }
        else if (wallHit.collider != null && wallHit.distance > 0.05f)
        {
            isSolidSurface = true;
            currentHookRange = Mathf.Max(0.18f, wallHit.distance);
            hookAnchorPoint = wallHit.point;
            hookAnchorNormal = controller.Motor.SnapToCardinal(wallHit.normal);

            if (wallHit.distance > 0.35f && controller.Motor.CanAttachTo(wallHit.normal, wallHit.collider))
            {
                // 2. Klebrige Wand -> Heranziehen & Haften
                hookTargetType = HookTargetType.StickyWall;
                willPullToTarget = true;
                controller.Motor.Velocity *= hookHitVelocityDamping;
            }
            else if (wallHit.distance > 0.35f && canAirPull)
            {
                // 3. Nicht-klebrige Wand -> Heranziehen & leicht abprallen
                hookTargetType = HookTargetType.NonStickyWall;
                willPullToTarget = true;
                if (!controller.Motor.IsGrounded)
                    controller.Abilities.ConsumeAirHookPull();
                controller.Motor.Velocity *= hookHitVelocityDamping;
            }
        }
        else if (canAirPull)
        {
            // 4. Leere Luft -> Elastischer Schleim-Zug (Dash-artig mit Schwung)
            currentHookRange = hookRange;
            hookAnchorPoint = origin + hookDir * hookRange;
            hookAnchorNormal = -hookDir;
            hookTargetType = HookTargetType.AirPull;
            willPullToTarget = true;
            if (!controller.Motor.IsGrounded)
                controller.Abilities.ConsumeAirHookPull();
            controller.Motor.Velocity *= hookHitVelocityDamping;
        }

        controller.AttackVisual?.PlayHook(
            localOffset, hookDir, currentHookRange, hookDuration,
            solidMask, isSolidSurface, hookAnchorPoint, hookAnchorNormal,
            willPullToTarget, hookExtendToTargetTime);

        metaballBody?.TriggerDirectionalImpulse(hookDir, 7.5f, 0.32f);
    }

    private void TickWhipHook(float deltaTime)
    {
        if (isHookWindingUp)
        {
            hookWindupTimer += deltaTime;
            float t = Mathf.Clamp01(hookWindupTimer / Mathf.Max(0.001f, hookWindupDuration));
            float eased = 1f - (1f - t) * (1f - t);
            metaballBody?.SetMidWindup(-hookDir, hookWindupPullStrength * eased);

            if (hookWindupTimer >= hookWindupDuration)
            {
                isHookWindingUp = false;
                metaballBody?.ClearMidWindup();
                LaunchWhipHook();
            }
            return;
        }

        if (isPulling)
        {
            pullTimer += deltaTime;
            Vector2 origin = GetOrigin();

            if (hookTargetType == HookTargetType.Enemy && hookedEnemyCollider != null)
                hookAnchorPoint = hookedEnemyCollider.bounds.center;

            bool isSolid = hookTargetType == HookTargetType.StickyWall || hookTargetType == HookTargetType.NonStickyWall;
            controller.AttackVisual?.UpdateHookPull(origin, hookAnchorPoint, isSolid);

            float distToTarget = Vector2.Distance(origin, hookAnchorPoint);
            float arriveDist = hookTargetType == HookTargetType.Enemy ? 0.75f
                             : hookTargetType == HookTargetType.AirPull ? 0.45f
                             : controller.Motor.GetColliderExtent(-hookAnchorNormal) + 0.14f;

            // Bei AirPull oder NonStickyWall auch abbrechen, wenn wir unterwegs gegen eine Wand stoßen
            bool blockedMidPull = (hookTargetType == HookTargetType.AirPull || hookTargetType == HookTargetType.NonStickyWall)
                                  && (controller.Motor.HitWall || controller.Motor.HitSurface);

            if (distToTarget <= arriveDist || pullTimer >= hookMaxPullDuration || blockedMidPull)
            {
                switch (hookTargetType)
                {
                    case HookTargetType.Enemy:
                        FinishEnemyVault();
                        break;
                    case HookTargetType.StickyWall:
                        FinishWallPull();
                        break;
                    case HookTargetType.NonStickyWall:
                        FinishNonStickyWallPull();
                        break;
                    case HookTargetType.AirPull:
                        FinishAirPull();
                        break;
                    default:
                        FinishAirPull();
                        break;
                }
            }
            return;
        }

        if (!isHookActive) return;

        hookTimer += deltaTime;

        if (willPullToTarget && hookTimer >= hookExtendToTargetTime)
        {
            BeginHookPull();
            return;
        }

        // Live-Check falls in der Luft keine Air-Ladung mehr da war, aber man doch noch einen Gegner/Wand erwischt
        if (!willPullToTarget && hookTimer <= hookDuration * 0.52f)
        {
            float progress = Mathf.Clamp01(hookTimer / hookDuration);
            float reach = progress < 0.16f ? Mathf.SmoothStep(0f, 1.0f, progress / 0.16f) : 1.0f;
            float checkDist = currentHookRange * reach;

            Vector2 origin = GetOrigin();
            LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
            LayerMask enemyMask = data != null ? data.enemyLayer : 0;

            RaycastHit2D liveEnemy = enemyMask.value != 0
                ? Physics2D.CircleCast(origin, hookRadius, hookDir, checkDist, enemyMask)
                : default;

            if (liveEnemy.collider != null && liveEnemy.collider.gameObject != controller.gameObject)
            {
                hookAnchorPoint = liveEnemy.collider.bounds.center;
                hookAnchorNormal = -hookDir;
                hookedEnemyCollider = liveEnemy.collider;
                hookTargetType = HookTargetType.Enemy;
                controller.Motor.Velocity *= hookHitVelocityDamping;
                controller.AttackVisual?.SetHookAnchor(hookAnchorPoint, hookAnchorNormal, false);
                BeginHookPull();
                return;
            }

            RaycastHit2D liveWall = Physics2D.CircleCast(origin, 0.14f, hookDir, checkDist, solidMask);
            if (liveWall.collider != null && liveWall.distance > 0.35f && controller.Motor.CanAttachTo(liveWall.normal, liveWall.collider))
            {
                hookAnchorPoint = liveWall.point;
                hookAnchorNormal = controller.Motor.SnapToCardinal(liveWall.normal);
                hookTargetType = HookTargetType.StickyWall;
                controller.Motor.Velocity *= hookHitVelocityDamping;
                controller.AttackVisual?.SetHookAnchor(hookAnchorPoint, hookAnchorNormal, true);
                BeginHookPull();
                return;
            }
        }

        if (hookTimer >= hookDuration)
        {
            isHookActive = false;
            willPullToTarget = false;
            hookTargetType = HookTargetType.None;
            controller.AttackVisual?.HideHook();
            metaballBody?.TriggerDirectionalImpulse(-hookDir, 6.5f, -0.28f);
        }
    }

    private void BeginHookPull()
    {
        isHookActive = false;
        willPullToTarget = false;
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
        hookTargetType = HookTargetType.None;
        controller.AttackVisual?.HideHook();

        float extent = controller.Motor.GetColliderExtent(-hookAnchorNormal);
        float skin = data != null ? data.skinWidth : 0.015f;
        Vector2 targetCenter = hookAnchorPoint + hookAnchorNormal * (extent + skin);

        controller.Motor.TeleportTo(targetCenter, true, hookAnchorNormal);
        controller.Motor.Velocity = Vector2.zero;
        controller.Abilities.ResetAllCharges();
        controller.Visuals.ApplySquashAndStretch(1.30f, 0.74f);
        controller.StateMachine.ChangeState(controller.GroundedState);
    }

    private void FinishAirPull()
    {
        isPulling = false;
        hookTargetType = HookTargetType.None;
        controller.AttackVisual?.HideHook();

        // Schwung sauber mitnehmen (Dash-Feeling)
        controller.Motor.Velocity = hookDir * airPullEndSpeed;
        controller.Visuals.ApplySquashAndStretch(1.16f, 0.86f);
        controller.StateMachine.ChangeState(controller.AirborneState);
    }

    private void FinishNonStickyWallPull()
    {
        isPulling = false;
        hookTargetType = HookTargetType.None;
        controller.AttackVisual?.HideHook();

        // Leicht von der glatten Wand lösen, ohne festzukleben
        Vector2 bounceVel = hookAnchorNormal * nonStickyBounceSpeed;
        if (Mathf.Abs(hookAnchorNormal.x) > 0.5f)
            bounceVel.y = 3.2f;

        controller.Motor.Velocity = bounceVel;
        controller.Visuals.ApplySquashAndStretch(0.80f, 1.22f);
        controller.StateMachine.ChangeState(controller.AirborneState);
    }

    private void FinishEnemyVault()
    {
        isPulling = false;
        hookTargetType = HookTargetType.None;
        controller.AttackVisual?.HideHook();

        if (hookedEnemyCollider != null)
        {
            hookedEnemyCollider.GetComponentInParent<IDamageable>()?.TakeDamage(hookEnemyDamage, hookDir);
            controller.AttackVisual?.SpawnSplash(hookAnchorPoint, Vector2.up);
        }
        hookedEnemyCollider = null;

        controller.GrantAttackInvincibility(enemyVaultInvincibility);
        controller.Abilities.ResetAllCharges();

        float forwardX = Mathf.Abs(hookDir.x) > 0.5f
            ? hookDir.x * enemyVaultForwardSpeed
            : controller.Input.MoveInput.x * enemyVaultForwardSpeed;

        controller.Motor.Velocity = new Vector2(forwardX, enemyVaultUpVelocity);
        controller.Visuals.ApplySquashAndStretch(0.76f, 1.28f);
        controller.StateMachine.ChangeState(controller.AirborneState);
    }

    private bool TryResolve4WayDirection(out Vector2 resolvedDir)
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