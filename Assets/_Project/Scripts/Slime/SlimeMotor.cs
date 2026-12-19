using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public class SlimeMotor : MonoBehaviour
{
    private Rigidbody2D rb;
    private BoxCollider2D boxCollider;
    private SlimeData data;
    private SlimeAbilities abilities;

    private readonly RaycastHit2D[] hitBuffer = new RaycastHit2D[8];
    private ContactFilter2D contactFilter;

    public Vector2 Velocity { get; set; }
    public bool IsGrounded { get; set; }
    public bool HitWall { get; private set; }
    public bool HitSurface { get; private set; }
    public Vector2 LastHitNormal { get; private set; }
    public Vector2 TargetSurfaceNormal { get; set; } = Vector2.up;
    public Vector2 CurrentSurfaceNormal { get; set; } = Vector2.up;

    public bool IsOnOuterCorner { get; private set; }
    public Vector2 OuterCornerVertex { get; private set; }
    public Vector2 OuterCornerNormalA { get; private set; } = Vector2.up;
    public Vector2 OuterCornerNormalB { get; private set; } = Vector2.right;
    [Range(0f, 1f)] public float OuterCornerProgress { get; private set; }

    public bool IsInInnerCornerPocket { get; private set; }
    public Vector2 InnerCornerAdjacentNormal { get; private set; } = Vector2.zero;
    public bool HasInnerCornerVisual { get; private set; }
    public Vector2 InnerCornerVertex { get; private set; }
    public Vector2 InnerCornerNormalA { get; private set; } = Vector2.up;
    public Vector2 InnerCornerNormalB { get; private set; } = Vector2.left;
    private float innerCornerSlowdownTimer = 0f;

    private float detachCooldownTimer;
    private Vector2 lastDetachedNormal = Vector2.zero;
    private Vector2 secondaryDetachedNormal = Vector2.zero;

    public BoxCollider2D BoxCollider => boxCollider;
    public event Action<Vector2> OnLandedOnSurface;
    public event Action<Vector2, Vector2, bool> OnElasticBounce; // (surfaceNormal, impactVelocity, wasDashing)

    public Vector2 EffectiveSurfaceNormal
    {
        get
        {
            if (IsOnOuterCorner)
            {
                float angleRad = Mathf.Clamp01(OuterCornerProgress) * Mathf.PI * 0.5f;
                return (OuterCornerNormalA * Mathf.Cos(angleRad) + OuterCornerNormalB * Mathf.Sin(angleRad)).normalized;
            }
            return CurrentSurfaceNormal;
        }
    }

    public Vector2 OuterCornerDiagonalNormal => (OuterCornerNormalA + OuterCornerNormalB).normalized;

    public Vector2 OuterCornerDiagonalTangent
    {
        get
        {
            Vector2 diag = OuterCornerDiagonalNormal;
            return new Vector2(diag.y, -diag.x);
        }
    }

    public float CornerSpeedMultiplier
    {
        get
        {
            if (IsOnOuterCorner)
                return (data != null && data.outerCornerSpeedMultiplier > 0.1f) ? data.outerCornerSpeedMultiplier : 0.82f;
            if (innerCornerSlowdownTimer > 0f)
                return (data != null && data.innerCornerSpeedMultiplier > 0.1f) ? data.innerCornerSpeedMultiplier : 0.85f;
            return 1f;
        }
    }

    private LayerMask CombinedSolidMask
    {
        get
        {
            if (data == null) return Physics2D.AllLayers;
            return data.groundLayer | data.nonStickyLayer;
        }
    }

    public void Initialize(SlimeData slimeData, SlimeAbilities slimeAbilities)
    {
        data = slimeData;
        abilities = slimeAbilities;
        rb = GetComponent<Rigidbody2D>();
        boxCollider = GetComponent<BoxCollider2D>();
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;

        contactFilter = new ContactFilter2D
        {
            layerMask = CombinedSolidMask,
            useLayerMask = true,
            useTriggers = false
        };
    }

    public void TickTimers(float deltaTime)
    {
        if (innerCornerSlowdownTimer > 0f) innerCornerSlowdownTimer -= deltaTime;
        if (detachCooldownTimer > 0f) detachCooldownTimer -= deltaTime;
    }

    public void ZeroOutMomentum()
    {
        Velocity = Vector2.zero;
        if (rb != null) rb.linearVelocity = Vector2.zero;
    }

    public void ClearCornerState()
    {
        HasInnerCornerVisual = false;
        IsOnOuterCorner = false;
        OuterCornerProgress = 0f;
        IsInInnerCornerPocket = false;
        InnerCornerAdjacentNormal = Vector2.zero;
    }

    public void TriggerDetach(Vector2 fromSurfaceNormal, float duration = 0.15f)
    {
        detachCooldownTimer = duration;
        lastDetachedNormal = SnapToCardinal(fromSurfaceNormal);
        secondaryDetachedNormal = IsInInnerCornerPocket ? InnerCornerAdjacentNormal : Vector2.zero;

        ClearCornerState();
        IsGrounded = false;
        TargetSurfaceNormal = Vector2.up;
        CurrentSurfaceNormal = Vector2.up;

        rb.position += fromSurfaceNormal.normalized * (data.skinWidth * 3f + 0.035f);
    }

    public void TriggerCornerDetach(Vector2 normalA, Vector2 normalB, float duration = 0.16f)
    {
        detachCooldownTimer = duration;
        lastDetachedNormal = SnapToCardinal(normalA);
        secondaryDetachedNormal = SnapToCardinal(normalB);

        Vector2 pushDir = EffectiveSurfaceNormal;
        ClearCornerState();
        IsGrounded = false;
        TargetSurfaceNormal = Vector2.up;
        CurrentSurfaceNormal = Vector2.up;

        rb.position += pushDir * (data.skinWidth * 4f + 0.045f);
    }

    public bool IsNonStickyCollider(Collider2D col)
    {
        if (col == null || data == null || data.nonStickyLayer.value == 0) return false;
        return ((1 << col.gameObject.layer) & data.nonStickyLayer.value) != 0;
    }

    public bool CanAttachTo(Vector2 candidateNormal, Collider2D hitCollider = null)
    {
        Vector2 snappedCandidate = SnapToCardinal(candidateNormal);

        // Nicht-klebbare Flächen erlauben nur normales Stehen am Boden, kein Wand-/Deckenkleben
        if (IsNonStickyCollider(hitCollider) && snappedCandidate.y <= 0.5f)
            return false;

        if (abilities != null && !abilities.CanAttachToSurface(snappedCandidate))
            return false;

        if (detachCooldownTimer <= 0f) return true;
        if (Vector2.Dot(snappedCandidate, lastDetachedNormal) > 0.5f) return false;
        if (secondaryDetachedNormal.sqrMagnitude > 0.1f && Vector2.Dot(snappedCandidate, secondaryDetachedNormal) > 0.5f) return false;

        return true;
    }

    public float GetColliderExtent(Vector2 direction)
    {
        Vector2 halfSize = boxCollider.size * 0.5f;
        return Mathf.Abs(direction.x) * halfSize.x + Mathf.Abs(direction.y) * halfSize.y;
    }

    public Vector2 SnapToCardinal(Vector2 rawNormal)
    {
        if (Mathf.Abs(rawNormal.x) > Mathf.Abs(rawNormal.y))
            return new Vector2(Mathf.Sign(rawNormal.x), 0f);
        return new Vector2(0f, Mathf.Sign(rawNormal.y));
    }

    public void MoveAndResolveCollisions(Vector2 deltaMovement, bool isGroundedMode, Vector2 moveInput)
    {
        HasInnerCornerVisual = false;
        IsGrounded = false;
        HitWall = false;
        HitSurface = false;
        LastHitNormal = Vector2.zero;
        IsInInnerCornerPocket = false;
        InnerCornerAdjacentNormal = Vector2.zero;

        Vector2 boxSize = boxCollider.size - (Vector2.one * (data.skinWidth * 2f));
        Vector2 position = rb.position;

        if (isGroundedMode)
            MoveGrounded(ref position, deltaMovement, boxSize, moveInput);
        else
            MoveAirborne(ref position, deltaMovement, boxSize);

        rb.MovePosition(position);
    }

    private void MoveGrounded(ref Vector2 position, Vector2 deltaMovement, Vector2 boxSize, Vector2 moveInput)
    {
        float moveAmount = deltaMovement.x;
        float remainingMove = Mathf.Abs(moveAmount);
        float moveSign = Mathf.Sign(moveAmount);

        int maxIterations = 4;
        while (remainingMove > 0.0001f && maxIterations > 0)
        {
            maxIterations--;

            if (IsOnOuterCorner)
            {
                Vector2 tangentA = new Vector2(OuterCornerNormalA.y, -OuterCornerNormalA.x);
                float dirFromAToB = Mathf.Sign(Vector2.Dot(tangentA, OuterCornerNormalB));
                float progressDir = moveSign * dirFromAToB;

                float arcLength = (data != null && data.outerCornerArcLength > 0.1f) ? data.outerCornerArcLength : 0.44f;
                float deltaProgress = (remainingMove / arcLength) * progressDir;
                float nextProgress = OuterCornerProgress + deltaProgress;

                if (nextProgress >= 1f)
                {
                    float usedRatio = (1f - OuterCornerProgress) / Mathf.Max(0.0001f, Mathf.Abs(deltaProgress));
                    remainingMove = Mathf.Max(0f, remainingMove * (1f - Mathf.Clamp01(usedRatio)));

                    CurrentSurfaceNormal = OuterCornerNormalB;
                    TargetSurfaceNormal = OuterCornerNormalB;

                    Vector2 exitCenter = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, 1f)
                                         - OuterCornerNormalA * 0.02f;
                    position = exitCenter - boxCollider.offset;

                    IsOnOuterCorner = false;
                    OuterCornerProgress = 0f;
                    IsGrounded = true;
                    continue;
                }
                else if (nextProgress <= 0f)
                {
                    float usedRatio = OuterCornerProgress / Mathf.Max(0.0001f, Mathf.Abs(deltaProgress));
                    remainingMove = Mathf.Max(0f, remainingMove * (1f - Mathf.Clamp01(usedRatio)));

                    CurrentSurfaceNormal = OuterCornerNormalA;
                    TargetSurfaceNormal = OuterCornerNormalA;

                    Vector2 exitCenter = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, 0f)
                                         - OuterCornerNormalB * 0.02f;
                    position = exitCenter - boxCollider.offset;

                    IsOnOuterCorner = false;
                    OuterCornerProgress = 0f;
                    IsGrounded = true;
                    continue;
                }
                else
                {
                    OuterCornerProgress = nextProgress;
                    Vector2 arcCenter = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, OuterCornerProgress);
                    position = arcCenter - boxCollider.offset;
                    TargetSurfaceNormal = EffectiveSurfaceNormal;
                    IsGrounded = true;
                    remainingMove = 0f;
                    break;
                }
            }

            Vector2 currentNormal = SnapToCardinal(CurrentSurfaceNormal);
            Vector2 currentTangent = new Vector2(currentNormal.y, -currentNormal.x);
            Vector2 moveDir = currentTangent * moveSign;

            Vector2 currentCenter = position + boxCollider.offset;
            float extentNormal = GetColliderExtent(-currentNormal);
            float extentTangent = GetColliderExtent(moveDir);

            float innerPreviewDist = (data != null && data.innerCornerBlendDistance > 0.05f) ? data.innerCornerBlendDistance : 0.40f;
            float lookAheadDist = Mathf.Max(remainingMove, innerPreviewDist) + extentTangent + data.skinWidth * 2f;

            if (FindFrontalWallHit(currentCenter, currentNormal, moveDir, extentNormal, extentTangent, lookAheadDist, out float hitDist, out Vector2 hitWallNormal, out Collider2D hitWallCollider))
            {
                float actualDistToWall = Mathf.Max(0f, hitDist - data.skinWidth);
                bool canClimbWall = CanAttachTo(hitWallNormal, hitWallCollider);

                if (canClimbWall && actualDistToWall <= innerPreviewDist && Mathf.Abs(Vector2.Dot(currentNormal, hitWallNormal)) < 0.35f)
                {
                    float blendT = 1f - Mathf.Clamp01(actualDistToWall / innerPreviewDist);
                    TargetSurfaceNormal = Vector2.Lerp(currentNormal, hitWallNormal, blendT * 0.5f).normalized;
                }

                if (actualDistToWall <= remainingMove + 0.005f)
                {
                    position += moveDir * actualDistToWall;

                    bool isInnerCorner = canClimbWall && Mathf.Abs(Vector2.Dot(currentNormal, hitWallNormal)) < 0.35f;

                    if (isInnerCorner)
                    {
                        TargetSurfaceNormal = hitWallNormal;
                        CurrentSurfaceNormal = hitWallNormal;
                        HitWall = true;
                        HitSurface = true;
                        LastHitNormal = hitWallNormal;
                        IsInInnerCornerPocket = true;
                        InnerCornerAdjacentNormal = currentNormal;
                        innerCornerSlowdownTimer = (data != null && data.innerCornerSlowdownDuration > 0f) ? data.innerCornerSlowdownDuration : 0.05f;

                        remainingMove = Mathf.Max(0f, remainingMove - actualDistToWall);
                        continue;
                    }
                    else
                    {
                        HitWall = true;
                        HitSurface = true;
                        LastHitNormal = hitWallNormal;
                        Velocity = Vector2.zero;
                        remainingMove = 0f;
                        break;
                    }
                }
            }

            float stepDist = remainingMove;
            Vector2 tentativePos = position + moveDir * stepDist;
            Vector2 tentativeCenter = tentativePos + boxCollider.offset;
            float floorCheckDist = extentNormal + Mathf.Max(0.25f, data.skinWidth * 8f);

            RaycastHit2D centerFloorCheck = Physics2D.Raycast(tentativeCenter, -currentNormal, floorCheckDist, CombinedSolidMask);

            if (centerFloorCheck.collider != null && centerFloorCheck.distance > 0.0005f && Vector2.Dot(SnapToCardinal(centerFloorCheck.normal), currentNormal) > 0.6f)
            {
                position = tentativePos;
                remainingMove = 0f;
            }
            else if (TryFindAdjacentOuterCornerWall(currentCenter, tentativeCenter, currentNormal, moveDir, extentNormal, extentTangent, stepDist, floorCheckDist, out Vector2 cornerPoint, out Vector2 newNormal, out Collider2D wallCol)
                     && CanAttachTo(newNormal, wallCol))
            {
                float distToCornerVertex = Mathf.Max(0f, Vector2.Dot(cornerPoint - currentCenter, moveDir));
                float pastVertexDist = Mathf.Max(0.002f, stepDist - distToCornerVertex);

                IsOnOuterCorner = true;
                OuterCornerVertex = cornerPoint;
                OuterCornerNormalA = currentNormal;
                OuterCornerNormalB = newNormal;
                OuterCornerProgress = 0f;

                Vector2 entryCenter = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, 0f);
                position = entryCenter - boxCollider.offset;
                IsGrounded = true;

                remainingMove = pastVertexDist;
                continue;
            }
            else
            {
                position = tentativePos;
                remainingMove = 0f;
            }
        }

        if (IsOnOuterCorner)
        {
            if (data != null && !data.allowStoppingOnOuterCorners && moveInput.sqrMagnitude < 0.04f)
            {
                float autoTarget = OuterCornerProgress >= 0.5f ? 1f : 0f;
                OuterCornerProgress = Mathf.MoveTowards(OuterCornerProgress, autoTarget, 4f * Time.fixedDeltaTime);
                if (OuterCornerProgress >= 0.99f)
                {
                    CurrentSurfaceNormal = OuterCornerNormalB;
                    TargetSurfaceNormal = OuterCornerNormalB;
                    position = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, 1f) - OuterCornerNormalA * 0.02f - boxCollider.offset;
                    IsOnOuterCorner = false;
                }
                else if (OuterCornerProgress <= 0.01f)
                {
                    CurrentSurfaceNormal = OuterCornerNormalA;
                    TargetSurfaceNormal = OuterCornerNormalA;
                    position = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, 0f) - OuterCornerNormalB * 0.02f - boxCollider.offset;
                    IsOnOuterCorner = false;
                }
            }

            if (IsOnOuterCorner)
            {
                position = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, OuterCornerProgress) - boxCollider.offset;
                TargetSurfaceNormal = EffectiveSurfaceNormal;
                IsGrounded = true;
            }
        }

        if (!IsOnOuterCorner)
        {
            Vector2 finalNormal = SnapToCardinal(CurrentSurfaceNormal);
            Vector2 snapDir = -finalNormal;
            Vector2 snapOrigin = position + boxCollider.offset;
            float snapDist = Mathf.Max(0.20f, data.skinWidth * 8f);

            if ((data == null || data.allowStoppingOnOuterCorners) &&
                TryDetectOuterCornerUnderneath(snapOrigin, finalNormal, out Vector2 detectedVertex, out Vector2 detectedWallNormal, out float detectedProgress, out Collider2D detectedWallCol) &&
                CanAttachTo(detectedWallNormal, detectedWallCol))
            {
                IsOnOuterCorner = true;
                OuterCornerVertex = detectedVertex;
                OuterCornerNormalA = finalNormal;
                OuterCornerNormalB = detectedWallNormal;
                OuterCornerProgress = detectedProgress;

                position = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, OuterCornerProgress) - boxCollider.offset;
                TargetSurfaceNormal = EffectiveSurfaceNormal;
                IsGrounded = true;
            }
            else
            {
                int groundHits = Physics2D.BoxCast(snapOrigin, boxSize, 0f, snapDir, contactFilter, hitBuffer, snapDist);
                int bestIndex = -1;
                for (int i = 0; i < groundHits; i++)
                {
                    if (hitBuffer[i].distance > 0.0001f && Vector2.Dot(SnapToCardinal(hitBuffer[i].normal), finalNormal) > 0.7f)
                    {
                        bestIndex = i;
                        break;
                    }
                }

                if (bestIndex >= 0)
                {
                    if (finalNormal.y <= 0.5f && IsNonStickyCollider(hitBuffer[bestIndex].collider))
                    {
                        IsGrounded = false;
                    }
                    else
                    {
                        float actualSnapDist = Mathf.Max(0f, hitBuffer[bestIndex].distance - data.skinWidth);
                        position += snapDir * actualSnapDist;
                        IsGrounded = true;
                        CurrentSurfaceNormal = finalNormal;
                    }
                }
                else
                {
                    RaycastHit2D centerGroundHit = Physics2D.Raycast(snapOrigin, snapDir, GetColliderExtent(snapDir) + snapDist, CombinedSolidMask);
                    if (centerGroundHit.collider != null && centerGroundHit.distance > 0.0005f && Vector2.Dot(SnapToCardinal(centerGroundHit.normal), finalNormal) > 0.7f)
                    {
                        if (finalNormal.y <= 0.5f && IsNonStickyCollider(centerGroundHit.collider))
                        {
                            IsGrounded = false;
                        }
                        else
                        {
                            float dist = Mathf.Max(0f, centerGroundHit.distance - GetColliderExtent(snapDir) - data.skinWidth);
                            position += snapDir * dist;
                            IsGrounded = true;
                            CurrentSurfaceNormal = finalNormal;
                        }
                    }
                    else if (groundHits > 0)
                    {
                        IsGrounded = true;
                        CurrentSurfaceNormal = finalNormal;
                    }
                    else
                    {
                        IsGrounded = false;
                    }
                }

                if (IsGrounded)
                {
                    CheckInnerCornerPocket(position + boxCollider.offset, finalNormal);
                    UpdateInnerCornerVisualData(position + boxCollider.offset, finalNormal);
                    if (!IsInInnerCornerPocket && moveInput.sqrMagnitude < 0.04f)
                        TargetSurfaceNormal = finalNormal;
                }
            }
        }
    }

    private void MoveAirborne(ref Vector2 position, Vector2 deltaMovement, Vector2 boxSize)
    {
        Vector2 impactVelocity = Velocity;
        bool isBall = abilities != null && abilities.IsBallMode;
        bool isDashing = abilities != null && abilities.IsDashing;
        bool isRamming = abilities != null && abilities.IsRamAttacking;

        // 1. Vertikale Kollision (Boden / Decke)
        if (Mathf.Abs(deltaMovement.y) > 0.0001f)
        {
            float yDist = Mathf.Abs(deltaMovement.y) + data.skinWidth;
            float yDir = Mathf.Sign(deltaMovement.y);
            Vector2 moveDirY = Vector2.up * yDir;

            int yHits = Physics2D.BoxCast(position + boxCollider.offset, boxSize, 0f, moveDirY, contactFilter, hitBuffer, yDist);
            int validHitIndex = FindFirstValidHit(yHits, moveDirY);

            if (validHitIndex >= 0)
            {
                float actualDist = Mathf.Max(0f, hitBuffer[validHitIndex].distance - data.skinWidth);
                position.y += yDir * actualDist;

                Vector2 snappedNormal = SnapToCardinal(hitBuffer[validHitIndex].normal);
                Collider2D hitCol = hitBuffer[validHitIndex].collider;

                if (ShouldElasticBounce(snappedNormal, impactVelocity, isBall, isDashing))
                {
                    position += snappedNormal * (data.skinWidth * 2f + 0.02f);
                    StartBounceDetachCooldown(snappedNormal);
                    OnElasticBounce?.Invoke(snappedNormal, impactVelocity, isDashing);
                    return;
                }

                if (isRamming)
                {
                    HitSurface = true;
                    LastHitNormal = snappedNormal;
                    Velocity = new Vector2(Velocity.x, 0f);
                }
                else if (CanAttachTo(snappedNormal, hitCol) && (!isBall || snappedNormal.y > 0.5f))
                {
                    AttachToSurfaceFromAir(ref position, snappedNormal);
                }
                else
                {
                    Velocity = new Vector2(Velocity.x, 0f);
                }
            }
            else
            {
                position.y += deltaMovement.y;
            }
        }

        // 2. Horizontale Kollision (Wände)
        if (!IsGrounded && Mathf.Abs(deltaMovement.x) > 0.0001f)
        {
            float xDist = Mathf.Abs(deltaMovement.x) + data.skinWidth;
            float xDir = Mathf.Sign(deltaMovement.x);
            Vector2 moveDirX = Vector2.right * xDir;

            int xHits = Physics2D.BoxCast(position + boxCollider.offset, boxSize, 0f, moveDirX, contactFilter, hitBuffer, xDist);
            int validHitIndex = FindFirstValidHit(xHits, moveDirX);

            if (validHitIndex >= 0)
            {
                float actualDist = Mathf.Max(0f, hitBuffer[validHitIndex].distance - data.skinWidth);
                position.x += xDir * actualDist;

                Vector2 snappedNormal = SnapToCardinal(hitBuffer[validHitIndex].normal);
                Collider2D hitCol = hitBuffer[validHitIndex].collider;
                HitWall = true;
                HitSurface = true;
                LastHitNormal = snappedNormal;

                if (ShouldElasticBounce(snappedNormal, impactVelocity, isBall, isDashing))
                {
                    position += snappedNormal * (data.skinWidth * 2f + 0.02f);
                    StartBounceDetachCooldown(snappedNormal);
                    OnElasticBounce?.Invoke(snappedNormal, impactVelocity, isDashing);
                    return;
                }

                // In Kugel-Form oder beim Ramm-Angriff klebt der Slime nicht an Wänden
                if (!isBall && !isRamming && CanAttachTo(snappedNormal, hitCol))
                    AttachToSurfaceFromAir(ref position, snappedNormal);
                else
                    Velocity = new Vector2(0f, Velocity.y);
            }
            else
            {
                position.x += deltaMovement.x;
            }
        }
    }

    private bool ShouldElasticBounce(Vector2 surfaceNormal, Vector2 impactVelocity, bool isBall, bool isDashing)
    {
        if (!isBall) return false;
        if (isDashing) return true;

        float impactSpeedIntoSurface = Mathf.Abs(Vector2.Dot(impactVelocity, -surfaceNormal));

        if (surfaceNormal.y > 0.5f)
            return impactSpeedIntoSurface >= (data != null ? data.minFloorBounceImpactSpeed : 11f);

        if (Mathf.Abs(surfaceNormal.x) > 0.5f)
            return impactSpeedIntoSurface >= (data != null ? data.minWallBounceImpactSpeed : 5f);

        if (surfaceNormal.y < -0.5f)
            return impactSpeedIntoSurface >= (data != null ? data.minWallBounceImpactSpeed : 5f);

        return false;
    }

    private void StartBounceDetachCooldown(Vector2 surfaceNormal)
    {
        detachCooldownTimer = 0.1f;
        lastDetachedNormal = SnapToCardinal(surfaceNormal);
        secondaryDetachedNormal = Vector2.zero;
        ClearCornerState();
        IsGrounded = false;
        TargetSurfaceNormal = Vector2.up;
        CurrentSurfaceNormal = Vector2.up;
    }

    private int FindFirstValidHit(int hitCount, Vector2 moveDir)
    {
        for (int i = 0; i < hitCount; i++)
        {
            if (Vector2.Dot(hitBuffer[i].normal, moveDir) < -0.3f && hitBuffer[i].distance > 0.0005f)
                return i;
        }
        return -1;
    }

    private void AttachToSurfaceFromAir(ref Vector2 position, Vector2 landedNormal)
    {
        TargetSurfaceNormal = landedNormal;
        CurrentSurfaceNormal = landedNormal;
        IsGrounded = true;

        if (data == null || data.allowStoppingOnOuterCorners)
        {
            Vector2 center = position + boxCollider.offset;
            if (TryDetectOuterCornerUnderneath(center, landedNormal, out Vector2 cornerVert, out Vector2 adjWallNormal, out float initProg, out Collider2D adjCol) &&
                CanAttachTo(adjWallNormal, adjCol))
            {
                IsOnOuterCorner = true;
                OuterCornerVertex = cornerVert;
                OuterCornerNormalA = landedNormal;
                OuterCornerNormalB = adjWallNormal;
                OuterCornerProgress = initProg;

                position = CalculateOuterCornerCenterPosition(OuterCornerVertex, OuterCornerNormalA, OuterCornerNormalB, OuterCornerProgress) - boxCollider.offset;
                TargetSurfaceNormal = EffectiveSurfaceNormal;
            }
        }

        OnLandedOnSurface?.Invoke(landedNormal);
    }

    private Vector2 CalculateOuterCornerCenterPosition(Vector2 vertex, Vector2 normalA, Vector2 normalB, float progress)
    {
        float clampedT = Mathf.Clamp01(progress);
        float angleRad = clampedT * Mathf.PI * 0.5f;
        float curvePower = (data != null && data.outerCornerCurvePower > 0.3f) ? data.outerCornerCurvePower : 0.82f;

        float weightA = Mathf.Pow(Mathf.Clamp01(Mathf.Cos(angleRad)), curvePower);
        float weightB = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(angleRad)), curvePower);

        float extentA = GetColliderExtent(-normalA) + data.skinWidth;
        float extentB = GetColliderExtent(-normalB) + data.skinWidth;

        return vertex + normalA * (weightA * extentA) + normalB * (weightB * extentB);
    }

    private bool TryFindAdjacentOuterCornerWall(Vector2 currentCenter, Vector2 tentativeCenter, Vector2 currentNormal, Vector2 moveDir,
        float extentNormal, float extentTangent, float stepDist, float floorCheckDist, out Vector2 cornerPoint, out Vector2 newNormal, out Collider2D hitWallCollider)
    {
        cornerPoint = Vector2.zero;
        newNormal = Vector2.zero;
        hitWallCollider = null;

        float[] depthFactors = { 0.25f, 0.50f, 0.12f };
        float probeForwardOffset = Mathf.Max(0.12f, extentTangent * 0.55f);
        float probeDist = probeForwardOffset + extentTangent + stepDist + 0.5f;

        RaycastHit2D validWallHit = default;
        bool foundWall = false;

        for (int i = 0; i < depthFactors.Length; i++)
        {
            float probeDepth = Mathf.Max(0.05f, extentNormal * depthFactors[i]);
            Vector2 probeOrigin = tentativeCenter + moveDir * probeForwardOffset - currentNormal * (extentNormal + probeDepth);

            RaycastHit2D wallHit = Physics2D.Raycast(probeOrigin, -moveDir, probeDist, CombinedSolidMask);
            if (wallHit.collider != null && wallHit.distance > 0.0005f && Vector2.Dot(SnapToCardinal(wallHit.normal), moveDir) > 0.5f)
            {
                validWallHit = wallHit;
                foundWall = true;
                break;
            }
        }

        if (!foundWall) return false;

        hitWallCollider = validWallHit.collider;
        newNormal = SnapToCardinal(validWallHit.normal);
        RaycastHit2D safeFloorHit = Physics2D.Raycast(currentCenter - moveDir * (extentTangent * 0.65f), -currentNormal, floorCheckDist, CombinedSolidMask);

        float cornerAlongNormal = (safeFloorHit.collider != null && safeFloorHit.distance > 0.0005f)
            ? Vector2.Dot(safeFloorHit.point, currentNormal)
            : Vector2.Dot(currentCenter - currentNormal * (extentNormal + data.skinWidth), currentNormal);

        float cornerAlongWall = Vector2.Dot(validWallHit.point, newNormal);
        cornerPoint = currentNormal * cornerAlongNormal + newNormal * cornerAlongWall;
        return true;
    }

    private bool FindFrontalWallHit(Vector2 currentCenter, Vector2 currentNormal, Vector2 moveDir,
        float extentNormal, float extentTangent, float castDist, out float distanceToWall, out Vector2 wallNormal, out Collider2D wallCollider)
    {
        distanceToWall = float.MaxValue;
        wallNormal = Vector2.zero;
        wallCollider = null;
        bool found = false;

        float rayLength = extentTangent + castDist;
        Vector2[] origins = { currentCenter - currentNormal * (extentNormal - data.skinWidth * 2f), currentCenter };

        foreach (var origin in origins)
        {
            RaycastHit2D hit = Physics2D.Raycast(origin, moveDir, rayLength, CombinedSolidMask);
            if (hit.collider != null && hit.distance > 0.0005f && Vector2.Dot(hit.normal, moveDir) < -0.35f)
            {
                float d = Mathf.Max(0f, hit.distance - extentTangent);
                if (d < distanceToWall)
                {
                    distanceToWall = d;
                    wallNormal = SnapToCardinal(hit.normal);
                    wallCollider = hit.collider;
                    found = true;
                }
            }
        }

        float normalClearance = 0.05f;
        Vector2 liftedOrigin = currentCenter + currentNormal * (normalClearance * 0.5f);
        Vector2 shrunkBoxSize = boxCollider.size - (Vector2.one * (data.skinWidth * 2f))
            - new Vector2(Mathf.Abs(currentNormal.x), Mathf.Abs(currentNormal.y)) * normalClearance;

        int hits = Physics2D.BoxCast(liftedOrigin, shrunkBoxSize, 0f, moveDir, contactFilter, hitBuffer, castDist);
        for (int i = 0; i < hits; i++)
        {
            if (hitBuffer[i].distance > 0.0005f && Vector2.Dot(hitBuffer[i].normal, moveDir) < -0.35f && hitBuffer[i].distance < distanceToWall)
            {
                distanceToWall = hitBuffer[i].distance;
                wallNormal = SnapToCardinal(hitBuffer[i].normal);
                wallCollider = hitBuffer[i].collider;
                found = true;
            }
        }

        return found;
    }

    private bool TryDetectOuterCornerUnderneath(Vector2 center, Vector2 surfaceNormal, out Vector2 cornerVertex, out Vector2 adjacentWallNormal, out float initialProgress, out Collider2D adjacentWallCollider)
    {
        cornerVertex = Vector2.zero;
        adjacentWallNormal = Vector2.zero;
        adjacentWallCollider = null;
        initialProgress = 0f;

        float extentNormal = GetColliderExtent(-surfaceNormal);
        float floorDist = extentNormal + Mathf.Max(0.25f, data.skinWidth * 8f);

        RaycastHit2D centerFloorHit = Physics2D.Raycast(center, -surfaceNormal, floorDist, CombinedSolidMask);
        if (centerFloorHit.collider != null && centerFloorHit.distance > 0.0005f && Vector2.Dot(SnapToCardinal(centerFloorHit.normal), surfaceNormal) > 0.6f)
            return false;

        Vector2 tangentCW = new Vector2(surfaceNormal.y, -surfaceNormal.x);
        float extentTangent = GetColliderExtent(tangentCW);

        int[] signs = { 1, -1 };
        foreach (int sign in signs)
        {
            Vector2 overhangDir = tangentCW * sign;
            Vector2 supportSideOrigin = center - overhangDir * (extentTangent * 0.85f);

            RaycastHit2D supportHit = Physics2D.Raycast(supportSideOrigin, -surfaceNormal, floorDist, CombinedSolidMask);
            if (supportHit.collider != null && supportHit.distance > 0.0005f && Vector2.Dot(SnapToCardinal(supportHit.normal), surfaceNormal) > 0.6f)
            {
                if (TryFindAdjacentOuterCornerWall(supportSideOrigin, center, surfaceNormal, overhangDir, extentNormal, extentTangent, 0.05f, floorDist, out cornerVertex, out adjacentWallNormal, out adjacentWallCollider))
                {
                    float overhangAmount = Mathf.Max(0f, Vector2.Dot(center - cornerVertex, overhangDir));
                    initialProgress = Mathf.Clamp(overhangAmount / Mathf.Max(0.1f, extentTangent), 0.08f, 0.50f);
                    return true;
                }
            }
        }

        return false;
    }

    private void CheckInnerCornerPocket(Vector2 center, Vector2 surfaceNormal)
    {
        Vector2 tangent = new Vector2(surfaceNormal.y, -surfaceNormal.x);
        float pocketCheckDist = GetColliderExtent(tangent) + data.skinWidth * 4f + 0.05f;

        Vector2[] dirs = { tangent, -tangent };
        foreach (var dir in dirs)
        {
            RaycastHit2D hit = Physics2D.Raycast(center, dir, pocketCheckDist, CombinedSolidMask);
            if (hit.collider != null && hit.distance > 0.0005f)
            {
                Vector2 hitNormal = SnapToCardinal(hit.normal);
                if (Mathf.Abs(Vector2.Dot(hitNormal, surfaceNormal)) < 0.25f && CanAttachTo(hitNormal, hit.collider))
                {
                    IsInInnerCornerPocket = true;
                    InnerCornerAdjacentNormal = hitNormal;
                    return;
                }
            }
        }
    }

    private void UpdateInnerCornerVisualData(Vector2 center, Vector2 surfaceNormal)
    {
        Vector2 tangent = new Vector2(surfaceNormal.y, -surfaceNormal.x);
        float skin = data != null ? data.skinWidth : 0.015f;
        float checkDist = GetColliderExtent(tangent) + 0.55f;

        float bestDist = float.MaxValue;
        Vector2 bestNormal = Vector2.zero;
        Vector2 bestHitPoint = Vector2.zero;
        bool found = false;

        Vector2[] dirs = { tangent, -tangent };
        foreach (var dir in dirs)
        {
            RaycastHit2D hit = Physics2D.Raycast(center, dir, checkDist, CombinedSolidMask);
            if (hit.collider != null && hit.distance > 0.0005f && hit.distance < bestDist)
            {
                Vector2 hitNormal = SnapToCardinal(hit.normal);
                if (Mathf.Abs(Vector2.Dot(hitNormal, surfaceNormal)) < 0.25f && CanAttachTo(hitNormal, hit.collider))
                {
                    bestDist = hit.distance;
                    bestNormal = hitNormal;
                    bestHitPoint = hit.point;
                    found = true;
                }
            }
        }

        if (!found)
        {
            HasInnerCornerVisual = false;
            return;
        }

        float extentNormal = GetColliderExtent(-surfaceNormal);
        Vector2 surfacePoint = center - surfaceNormal * (extentNormal + skin);

        InnerCornerVertex = surfaceNormal * Vector2.Dot(surfacePoint, surfaceNormal)
                          + bestNormal * Vector2.Dot(bestHitPoint, bestNormal);
        InnerCornerNormalA = surfaceNormal;
        InnerCornerNormalB = bestNormal;
        HasInnerCornerVisual = true;
    }

    public void TeleportTo(Vector2 targetCenter, bool attachToSurface = false, Vector2 surfaceNormal = default)
    {
        ClearCornerState();
        detachCooldownTimer = 0f;
        lastDetachedNormal = Vector2.zero;
        secondaryDetachedNormal = Vector2.zero;

        Vector2 newPos = targetCenter - boxCollider.offset;
        if (rb != null)
        {
            rb.position = newPos;
            rb.linearVelocity = Vector2.zero;
        }
        transform.position = new Vector3(newPos.x, newPos.y, transform.position.z);

        if (attachToSurface && surfaceNormal.sqrMagnitude > 0.1f)
        {
            Vector2 snapped = SnapToCardinal(surfaceNormal);
            CurrentSurfaceNormal = snapped;
            TargetSurfaceNormal = snapped;
            IsGrounded = true;
        }
        else
        {
            CurrentSurfaceNormal = Vector2.up;
            TargetSurfaceNormal = Vector2.up;
            IsGrounded = false;
        }
    }
}