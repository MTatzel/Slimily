using System;
using UnityEngine;

public class SlimeBlob : MonoBehaviour
{
    public enum BlobState
    {
        Flying,
        Stuck,
        Returning
    }

    public BlobState CurrentState { get; private set; } = BlobState.Flying;
    public bool IsStuck => CurrentState == BlobState.Stuck;
    public bool IsReturning => CurrentState == BlobState.Returning;
    public Vector2 SurfaceNormal { get; private set; } = Vector2.up;
    public Vector2 SurfaceHitPoint { get; private set; }
    public float TimeSinceThrown { get; private set; }

    public event Action<SlimeBlob> OnReturned;

    private Transform ownerTransform;
    private SlimeData data;
    private LayerMask stickLayerMask;
    private Vector2 travelDirection;
    private float traveledDistance;
    private SpriteRenderer spriteRenderer;

    private void Awake()
    {
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
    }

    public void Initialize(Transform owner, Vector2 startPos, Vector2 direction, SlimeData slimeData, LayerMask stickMask)
    {
        ownerTransform = owner;
        data = slimeData;
        stickLayerMask = stickMask;
        travelDirection = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.right;
        traveledDistance = 0f;
        TimeSinceThrown = 0f;
        CurrentState = BlobState.Flying;
        SurfaceNormal = Vector2.up;
        SurfaceHitPoint = startPos;

        transform.position = startPos;
        transform.rotation = Quaternion.identity;
    }

    public void Recall()
    {
        if (CurrentState == BlobState.Returning) return;
        CurrentState = BlobState.Returning;
    }

    public void CollectImmediately()
    {
        FinishReturn();
    }

    public void SetBounceAvailableVisual(bool canReset)
    {
        if (spriteRenderer == null) return;
        spriteRenderer.color = canReset
            ? new Color(0.35f, 1f, 0.55f, 1f)   // Frisch / Reset verfügbar
            : new Color(0.55f, 0.7f, 0.6f, 0.7f); // Reset für diesen Sprung verbraucht
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        TimeSinceThrown += dt;

        switch (CurrentState)
        {
            case BlobState.Flying:
                UpdateFlying(dt);
                break;

            case BlobState.Returning:
                UpdateReturning(dt);
                break;

            case BlobState.Stuck:
                break;
        }
    }

    private void UpdateFlying(float dt)
    {
        float speed = (data != null && data.blobThrowSpeed > 0.1f) ? data.blobThrowSpeed : 24f;
        float maxRange = (data != null && data.blobMaxRange > 0.5f) ? data.blobMaxRange : 7.5f;
        float radius = (data != null && data.blobRadius > 0.05f) ? data.blobRadius : 0.25f;

        float step = speed * dt;
        Vector2 currentPos = transform.position;

        RaycastHit2D hit = Physics2D.CircleCast(currentPos, radius, travelDirection, step, stickLayerMask);
        if (hit.collider != null)
        {
            StickToSurface(hit.point, hit.normal, radius);
            return;
        }

        transform.position = currentPos + travelDirection * step;
        traveledDistance += step;

        if (traveledDistance >= maxRange)
        {
            if (data == null || data.blobReturnOnMaxRange)
                Recall();
            else
                StickToSurface(transform.position, Vector2.up, 0f);
        }
    }

    private void StickToSurface(Vector2 hitPoint, Vector2 normal, float radius)
    {
        CurrentState = BlobState.Stuck;
        SurfaceHitPoint = hitPoint;
        SurfaceNormal = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector2.up;
        transform.position = hitPoint + SurfaceNormal * (radius * 0.65f);

        float angle = Mathf.Atan2(SurfaceNormal.y, SurfaceNormal.x) * Mathf.Rad2Deg - 90f;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
    }

    private void UpdateReturning(float dt)
    {
        if (ownerTransform == null)
        {
            FinishReturn();
            return;
        }

        float recallSpeed = (data != null && data.blobRecallSpeed > 0.1f) ? data.blobRecallSpeed : 32f;
        Vector2 targetPos = ownerTransform.position;
        Vector2 currentPos = transform.position;
        Vector2 nextPos = Vector2.MoveTowards(currentPos, targetPos, recallSpeed * dt);

        transform.position = nextPos;

        if (Vector2.Distance(nextPos, targetPos) <= 0.35f)
            FinishReturn();
    }

    private void FinishReturn()
    {
        OnReturned?.Invoke(this);
        Destroy(gameObject);
    }
}