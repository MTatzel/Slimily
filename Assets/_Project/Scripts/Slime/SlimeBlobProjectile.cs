using System;
using UnityEngine;

public class SlimeBlobProjectile : MonoBehaviour
{
    public Vector2 Velocity { get; private set; }
    public bool IsStuck { get; private set; }
    public Vector2 StuckPoint { get; private set; }
    public Vector2 StuckNormal { get; private set; }
    public Collider2D StuckCollider { get; private set; }
    public Vector2 Position => transform.position;

    public event Action<SlimeBlobProjectile, Collider2D, Vector2, Vector2> OnHitEnemy;

    private float radius;
    private float gravity;
    private float lifetimeTimer;
    private LayerMask groundMask;
    private LayerMask nonStickyMask;
    private LayerMask enemyMask;
    private LayerMask solidMask;
    private LayerMask combinedMask;
    private GameObject owner;
    private bool hasHitEnemy;

    private static Sprite cachedCircleSprite;

    public void Initialize(
        Vector2 startPos,
        Vector2 initialVelocity,
        SlimeData data,
        GameObject ownerObject)
    {
        owner = ownerObject;
        transform.position = new Vector3(startPos.x, startPos.y, 0f);
        Velocity = initialVelocity;

        radius = (data != null && data.blobRadius > 0.05f) ? data.blobRadius : 0.18f;
        gravity = data != null ? data.blobGravity : 0f;
        lifetimeTimer = (data != null && data.blobMaxLifetime > 0.5f) ? data.blobMaxLifetime : 6f;

        groundMask = data != null ? data.groundLayer : Physics2D.AllLayers;
        nonStickyMask = data != null ? data.nonStickyLayer : 0;
        enemyMask = data != null ? data.enemyLayer : 0;
        solidMask = groundMask | nonStickyMask;
        combinedMask = solidMask | enemyMask;

        SetupPrototypeVisual(data);
    }

    private void SetupPrototypeVisual(SlimeData data)
    {
        int liquidLayer = LayerMask.NameToLayer("SlimeLiquid");
        if (liquidLayer != -1)
            gameObject.layer = liquidLayer;

        var sr = gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = SlimeMetaballBody.GetOrCreateSoftCircleSprite();
        sr.color = Color.white;
        sr.sortingOrder = 6;

        // Größer skalieren, weil der weiche Rand erst ab dem Shader-Threshold sichtbar wird
        float diameter = radius * 4.5f;
        transform.localScale = new Vector3(diameter, diameter, 1f);
    }

    private void Update()
    {
        lifetimeTimer -= Time.deltaTime;
        if (lifetimeTimer <= 0f)
            Destroy(gameObject);
    }

    private void FixedUpdate()
    {
        if (IsStuck || hasHitEnemy) return;

        if (Mathf.Abs(gravity) > 0.01f)
            Velocity += Vector2.up * (gravity * Time.fixedDeltaTime);

        Vector2 step = Velocity * Time.fixedDeltaTime;
        float dist = step.magnitude;
        if (dist <= 0.0001f) return;

        Vector2 currentPos = transform.position;
        Vector2 dir = step / dist;

        RaycastHit2D[] hits = Physics2D.CircleCastAll(currentPos, radius, dir, dist, combinedMask);
        RaycastHit2D closestHit = default;
        float bestDist = float.MaxValue;
        bool foundHit = false;

        foreach (var hit in hits)
        {
            if (hit.collider == null || hit.collider.gameObject == owner)
                continue;

            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                closestHit = hit;
                foundHit = true;
            }
        }

        if (!foundHit)
        {
            transform.position = new Vector3(currentPos.x + step.x, currentPos.y + step.y, 0f);
            return;
        }

        bool isEnemy = enemyMask.value != 0 && ((1 << closestHit.collider.gameObject.layer) & enemyMask.value) != 0;
        if (isEnemy)
        {
            hasHitEnemy = true;
            Vector2 hitPoint = closestHit.distance > 0.001f
                ? closestHit.point
                : closestHit.collider.ClosestPoint(currentPos);

            OnHitEnemy?.Invoke(this, closestHit.collider, hitPoint, dir);
            Destroy(gameObject);
            return;
        }

        bool isNonSticky = nonStickyMask.value != 0 && ((1 << closestHit.collider.gameObject.layer) & nonStickyMask.value) != 0;

        if (isNonSticky)
        {
            Vector2 bouncePos = currentPos + dir * Mathf.Max(0f, closestHit.distance - 0.01f);
            transform.position = new Vector3(bouncePos.x, bouncePos.y, 0f);
            Velocity = Vector2.Reflect(Velocity, closestHit.normal) * 0.85f;
        }
        else
        {
            IsStuck = true;
            StuckPoint = closestHit.point;
            StuckNormal = closestHit.normal.normalized;
            StuckCollider = closestHit.collider;
            Velocity = Vector2.zero;

            Vector2 stickPos = StuckPoint + StuckNormal * (radius * 0.8f);
            transform.position = new Vector3(stickPos.x, stickPos.y, 0f);
        }
    }

    private static Sprite GetOrCreateCircleSprite()
    {
        if (cachedCircleSprite != null) return cachedCircleSprite;

        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxR = size * 0.5f - 1f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center);
                float alpha = Mathf.Clamp01((maxR - d) * 1.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        cachedCircleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return cachedCircleSprite;
    }
}