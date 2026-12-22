using UnityEngine;

public class SlimeMetaballAttackVisual : MonoBehaviour
{
    private enum HookMode { None, Extending, Pulling }

    [Header("Allgemein")]
    [SerializeField] private string liquidLayerName = "SlimeLiquid";
    [SerializeField] private int hookSegments = 16;
    [SerializeField] private int maxSpitVisuals = 6;

    [Header("Greif-Peitsche (L2)")]
    [SerializeField] private float hookArmScale = 0.46f;
    [SerializeField] private float hookTipScale = 0.88f;
    [SerializeField] private float hookWallPaddingFactor = 0.25f;

    [Header("Ground-Pound-Meteor")]
    [SerializeField] private int meteorSegments = 6;
    [SerializeField] private float meteorTailLength = 0.95f;
    [SerializeField] private float meteorBaseScale = 0.92f;

    [Header("Spritzer (Droplets)")]
    [SerializeField] private int dropletCount = 6;
    [SerializeField] private float dropletLifetime = 0.26f;

    // Greif-Peitsche Pool
    private Transform[] hookNodes;
    private SpriteRenderer[] hookRenderers;

    // Spuck-Tropfen Pool (3 Metaball-Punkte pro Tropfen -> echter Mini-Slime)
    private Transform[,] spitNodes;
    private SpriteRenderer[,] spitRenderers;

    // Ground-Pound-Meteor Pool
    private Transform[] meteorNodes;
    private SpriteRenderer[] meteorRenderers;

    // Spritzer Pool
    private Transform[] droplets;
    private SpriteRenderer[] dropletRenderers;
    private Vector2[] dropletVel;
    private float[] dropletTimer;
    private float[] dropletStartScale;

    private HookMode currentHookMode = HookMode.None;
    private bool dropletsSpawned;
    private float timer;
    private float duration;
    private float maxRange;
    private Vector2 hookDir;
    private Vector2 perpDir;

    private LayerMask hookWallMask;
    private bool hookHitTarget;
    private bool hookWillPull;
    private float hookExtendTime;
    private Vector2 hookAnchorPoint;
    private Vector2 hookAnchorNormal;

    private void Awake()
    {
        BuildPools();
    }

    private void BuildPools()
    {
        int layer = LayerMask.NameToLayer(liquidLayerName);
        if (layer == -1) layer = 0;

        Sprite softSprite = SlimeMetaballBody.GetOrCreateSoftCircleSprite();
        Material addMat = SlimeMetaballBody.GetOrCreateAdditiveMaterial();

        hookNodes = new Transform[hookSegments];
        hookRenderers = new SpriteRenderer[hookSegments];
        for (int i = 0; i < hookSegments; i++)
            hookNodes[i] = CreateNode($"HookNode_{i}", layer, softSprite, addMat, 6, out hookRenderers[i]);

        spitNodes = new Transform[maxSpitVisuals, 3];
        spitRenderers = new SpriteRenderer[maxSpitVisuals, 3];
        for (int i = 0; i < maxSpitVisuals; i++)
        {
            for (int n = 0; n < 3; n++)
                spitNodes[i, n] = CreateNode($"Spit_{i}_Node_{n}", layer, softSprite, addMat, 6, out spitRenderers[i, n]);
        }

        meteorNodes = new Transform[meteorSegments];
        meteorRenderers = new SpriteRenderer[meteorSegments];
        for (int i = 0; i < meteorSegments; i++)
            meteorNodes[i] = CreateNode($"GroundPoundMeteor_{i}", layer, softSprite, addMat, 6, out meteorRenderers[i]);

        droplets = new Transform[dropletCount];
        dropletRenderers = new SpriteRenderer[dropletCount];
        dropletVel = new Vector2[dropletCount];
        dropletTimer = new float[dropletCount];
        dropletStartScale = new float[dropletCount];
        for (int i = 0; i < dropletCount; i++)
            droplets[i] = CreateNode($"SplashDroplet_{i}", layer, softSprite, addMat, 6, out dropletRenderers[i]);
    }

    private Transform CreateNode(string nodeName, int layer, Sprite sprite, Material mat, int sortOrder, out SpriteRenderer sr)
    {
        GameObject obj = new GameObject(nodeName);
        obj.layer = layer;
        obj.transform.SetParent(transform, false);

        sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (mat != null) sr.sharedMaterial = mat;
        sr.color = Color.white;
        sr.sortingOrder = sortOrder;
        sr.enabled = false;

        return obj.transform;
    }

    // =========================================================================
    // SPUCK-TROPFEN (3-PUNKTE MINI-SLIME)
    // =========================================================================

    public void SyncSpitDroplet(
        int index,
        bool active,
        Vector2 worldPos,
        Vector2 velocity,
        Vector2 surfaceNormal,
        float radius,
        bool isResting,
        bool isReturning,
        float restAge)
    {
        if (spitNodes == null || index < 0 || index >= maxSpitVisuals) return;

        if (!active)
        {
            for (int n = 0; n < 3; n++) spitRenderers[index, n].enabled = false;
            return;
        }

        for (int n = 0; n < 3; n++) spitRenderers[index, n].enabled = true;

        float baseScale = Mathf.Max(0.42f, radius * 3.2f);

if (isResting)
        {
            // Gelandet: eng überlappende Basis-Punkte -> komplett gerade Auflagefläche ohne U-Knick
            Vector2 norm = surfaceNormal.sqrMagnitude > 0.01f ? surfaceNormal.normalized : Vector2.up;
            Vector2 tangent = new Vector2(-norm.y, norm.x);

            float impactWobble = Mathf.Exp(-restAge * 6.5f) * Mathf.Cos(restAge * 26f) * 0.22f;
            float idleBreath = Mathf.Sin(Time.time * 8f + index * 1.7f) * 0.05f;
            float squash = Mathf.Clamp(impactWobble + idleBreath, -0.25f, 0.28f);

            float scaleFactor = baseScale / 0.64f;
            float spread = (0.075f + squash * 0.06f) * scaleFactor;
            float domeHeight = (0.075f - squash * 0.06f) * scaleFactor;
            float baseOffset = 0.03f * scaleFactor;

            Vector2 leftBase = worldPos + norm * baseOffset - tangent * spread;
            Vector2 rightBase = worldPos + norm * baseOffset + tangent * spread;
            Vector2 dome = worldPos + norm * (baseOffset + domeHeight);

            spitNodes[index, 0].position = new Vector3(leftBase.x, leftBase.y, 0f);
            spitNodes[index, 0].localScale = Vector3.one * (baseScale * 0.86f);

            spitNodes[index, 1].position = new Vector3(rightBase.x, rightBase.y, 0f);
            spitNodes[index, 1].localScale = Vector3.one * (baseScale * 0.86f);

            spitNodes[index, 2].position = new Vector3(dome.x, dome.y, 0f);
            spitNodes[index, 2].localScale = Vector3.one * (baseScale * 0.90f);
        }
        else
        {
            // Im Flug / Rückfluss: 3 überlappende Punkte als flüssiger Kometen-Tropfen
            float scale = isReturning ? baseScale * 0.88f : baseScale;
            Vector2 backDir = velocity.sqrMagnitude > 0.25f ? -velocity.normalized : Vector2.left;

            spitNodes[index, 0].position = new Vector3(worldPos.x, worldPos.y, 0f);
            spitNodes[index, 0].localScale = Vector3.one * scale;

            Vector2 midPos = worldPos + backDir * (scale * 0.22f);
            spitNodes[index, 1].position = new Vector3(midPos.x, midPos.y, 0f);
            spitNodes[index, 1].localScale = Vector3.one * (scale * 0.78f);

            Vector2 tailPos = worldPos + backDir * (scale * 0.42f);
            spitNodes[index, 2].position = new Vector3(tailPos.x, tailPos.y, 0f);
            spitNodes[index, 2].localScale = Vector3.one * (scale * 0.56f);
        }
    }

    // =========================================================================
    // GROUND-POUND-METEOR (GESCHLOSSENER KOMETER-SCHWEIF NACH OBEN)
    // =========================================================================

    public void SetGroundPoundVisual(bool active, Vector2 origin, bool isDiving)
    {
        if (meteorNodes == null) return;

        for (int i = 0; i < meteorNodes.Length; i++)
        {
            meteorRenderers[i].enabled = active;
            if (!active) continue;

            float t = (float)i / Mathf.Max(1, meteorNodes.Length - 1);

            if (!isDiving)
            {
                // Windup: kompakt & dicht aufgeladen
                Vector2 pos = origin + Vector2.up * (t * 0.22f);
                meteorNodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float scale = Mathf.Lerp(meteorBaseScale * 0.95f, meteorBaseScale * 0.65f, t);
                meteorNodes[i].localScale = new Vector3(scale, scale, 1f);
            }
            else
            {
                // Sturzflug: wuchtige, geschlossene Masse unten + dichter Schweif nach oben
                Vector2 pos = origin + Vector2.down * 0.10f + Vector2.up * (t * meteorTailLength);
                meteorNodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float scale = Mathf.Lerp(meteorBaseScale, meteorBaseScale * 0.48f, t);
                meteorNodes[i].localScale = new Vector3(scale, scale, 1f);
            }
        }
    }

    // =========================================================================
    // GREIF-PEITSCHE (L2)
    // =========================================================================

    public void PlayHook(
        Vector2 localOffset,
        Vector2 dir,
        float range,
        float hookDuration,
        LayerMask wallMask,
        bool hitTarget = false,
        Vector2 anchorPoint = default,
        Vector2 anchorNormal = default,
        bool willPull = false,
        float extendTime = 0.055f)
    {
        currentHookMode = HookMode.Extending;
        dropletsSpawned = false;
        timer = 0f;
        duration = Mathf.Max(0.10f, hookDuration);
        maxRange = Mathf.Max(0.18f, range);
        hookDir = dir.normalized;
        perpDir = new Vector2(-hookDir.y, hookDir.x);

        hookWallMask = wallMask;
        hookHitTarget = hitTarget;
        hookWillPull = willPull;
        hookExtendTime = Mathf.Max(0.03f, extendTime);
        hookAnchorPoint = anchorPoint;
        hookAnchorNormal = anchorNormal.sqrMagnitude > 0.01f ? anchorNormal.normalized : -hookDir;

        SetHookNodesEnabled(true);
        UpdateHookExtending((Vector2)transform.position + localOffset, 0f);
    }

    public void SetHookAnchor(Vector2 anchorPoint, Vector2 anchorNormal)
    {
        hookHitTarget = true;
        hookWillPull = true;
        hookAnchorPoint = anchorPoint;
        hookAnchorNormal = anchorNormal.sqrMagnitude > 0.01f ? anchorNormal.normalized : -hookDir;
    }

    public void UpdateHookPull(Vector2 origin, Vector2 anchorPoint)
    {
        currentHookMode = HookMode.Pulling;
        SetHookNodesEnabled(true);

        float wallOffset = hookTipScale * hookWallPaddingFactor;
        Vector2 surfaceTipPos = anchorPoint + hookAnchorNormal * wallOffset;
        Vector2 tangent = new Vector2(-hookAnchorNormal.y, hookAnchorNormal.x);

        int armCount = hookSegments - 3;
        for (int i = 0; i < hookSegments; i++)
        {
            if (i < armCount)
            {
                float armT = (float)i / Mathf.Max(1, armCount - 1);
                Vector2 pos = Vector2.Lerp(origin, surfaceTipPos, armT * 0.95f);
                hookNodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float armWidth = Mathf.Lerp(hookArmScale * 1.15f, hookArmScale * 0.85f, armT);
                hookNodes[i].localScale = new Vector3(armWidth, armWidth, 1f);
            }
            else
            {
                int tipIdx = i - armCount;
                Vector2 offset = tipIdx == 0 ? Vector2.zero
                               : tipIdx == 1 ? tangent * 0.16f
                               : -tangent * 0.16f;

                hookNodes[i].position = new Vector3(surfaceTipPos.x + offset.x, surfaceTipPos.y + offset.y, 0f);
                float scale = tipIdx == 0 ? hookTipScale * 0.88f : hookTipScale * 0.68f;
                hookNodes[i].localScale = new Vector3(scale, scale, 1f);
            }
        }
    }

    public void HideHook()
    {
        currentHookMode = HookMode.None;
        hookWillPull = false;
        SetHookNodesEnabled(false);
    }

    public void SpawnSplash(Vector2 pos, Vector2 baseDir)
    {
        Vector2 dir = baseDir.sqrMagnitude > 0.05f ? baseDir.normalized : Vector2.up;
        SpawnDroplets(pos, dir, 3.5f, 7.2f);
    }

    public void Tick(float deltaTime, Vector2 localOffset)
    {
        UpdateDroplets(deltaTime);

        if (currentHookMode != HookMode.Extending) return;

        timer += deltaTime;
        float progress = Mathf.Clamp01(timer / duration);

        if ((!hookWillPull && progress >= 1f) || timer > duration + 0.4f)
        {
            HideHook();
            return;
        }

        UpdateHookExtending((Vector2)transform.position + localOffset, progress);
    }

    private void UpdateHookExtending(Vector2 origin, float progress)
    {
        float reach;
        if (hookWillPull)
        {
            reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / hookExtendTime));
        }
        else if (progress < 0.16f)
        {
            float maxReach = hookHitTarget ? 1.0f : 1.05f;
            reach = Mathf.SmoothStep(0f, maxReach, progress / 0.16f);
        }
        else if (progress < 0.56f)
        {
            float maxReach = hookHitTarget ? 1.0f : 1.05f;
            reach = Mathf.Lerp(maxReach, 1.0f, (progress - 0.16f) / 0.40f);
        }
        else
        {
            reach = 1f - Mathf.SmoothStep(0f, 1f, (progress - 0.56f) / 0.44f);
        }

        float wallPad = hookTipScale * hookWallPaddingFactor;
        Vector2 tipPos;
        bool activeContact = hookHitTarget;
        Vector2 activePoint = hookAnchorPoint;
        Vector2 activeNormal = hookAnchorNormal;

        if (hookWillPull && hookHitTarget)
        {
            Vector2 targetTip = hookAnchorPoint + hookAnchorNormal * wallPad;
            tipPos = Vector2.Lerp(origin, targetTip, reach);
        }
        else
        {
            float desiredDist = maxRange * reach;
            tipPos = origin + hookDir * desiredDist;

            if (desiredDist > 0.05f && hookWallMask.value != 0)
            {
                RaycastHit2D liveHit = Physics2D.CircleCast(origin, 0.14f, hookDir, desiredDist, hookWallMask);
                if (liveHit.collider != null && !liveHit.collider.isTrigger)
                {
                    activeContact = true;
                    activePoint = liveHit.point;
                    activeNormal = liveHit.normal.sqrMagnitude > 0.01f ? liveHit.normal.normalized : -hookDir;
                    tipPos = activePoint + activeNormal * wallPad;
                }
            }
        }

        float splat = activeContact ? Mathf.InverseLerp(0.55f, 1.0f, reach) : 0f;
        Vector2 spreadAxis = activeContact ? new Vector2(-activeNormal.y, activeNormal.x) : perpDir;

        int armCount = hookSegments - 3;
        for (int i = 0; i < hookSegments; i++)
        {
            if (i < armCount)
            {
                float armT = (float)i / Mathf.Max(1, armCount - 1);
                Vector2 pos = Vector2.Lerp(origin, tipPos, armT * 0.95f);
                hookNodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float armWidth = Mathf.Lerp(hookArmScale * 1.15f, hookArmScale * 0.88f, armT) * Mathf.Clamp01(reach * 1.5f);
                hookNodes[i].localScale = new Vector3(armWidth, armWidth, 1f);
            }
            else
            {
                int tipIdx = i - armCount;
                float sideSpread = Mathf.Lerp(0.09f, 0.17f, splat);
                float backOffset = Mathf.Lerp(0.05f, 0.0f, splat);

                Vector2 offset = tipIdx == 0 ? Vector2.zero
                               : tipIdx == 1 ? spreadAxis * sideSpread - hookDir * backOffset
                               : -spreadAxis * sideSpread - hookDir * backOffset;

                hookNodes[i].position = new Vector3(tipPos.x + offset.x, tipPos.y + offset.y, 0f);
                float tipBoost = tipIdx == 0
                    ? Mathf.Lerp(hookTipScale, hookTipScale * 0.88f, splat)
                    : Mathf.Lerp(hookTipScale * 0.78f, hookTipScale * 0.72f, splat);
                float scale = tipBoost * Mathf.Clamp01(reach * 1.3f);
                hookNodes[i].localScale = new Vector3(scale, scale, 1f);
            }
        }

        if (!dropletsSpawned && ((hookWillPull && timer >= hookExtendTime * 0.9f) || (!hookWillPull && (activeContact || progress >= 0.16f))))
        {
            dropletsSpawned = true;
            SpawnDroplets(activeContact ? activePoint : tipPos, activeContact ? activeNormal : hookDir, 3.8f, 7.2f);
        }
    }

    private void SetHookNodesEnabled(bool state)
    {
        if (hookRenderers == null) return;
        for (int i = 0; i < hookRenderers.Length; i++)
            hookRenderers[i].enabled = state;
    }

    private void SpawnDroplets(Vector2 pos, Vector2 baseDir, float minSpeed, float maxSpeed)
    {
        for (int i = 0; i < dropletCount; i++)
        {
            droplets[i].position = new Vector3(pos.x, pos.y, 0f);
            dropletRenderers[i].enabled = true;
            dropletTimer[i] = dropletLifetime * Random.Range(0.75f, 1.15f);

            float angle = Random.Range(-55f, 55f) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(
                baseDir.x * Mathf.Cos(angle) - baseDir.y * Mathf.Sin(angle),
                baseDir.x * Mathf.Sin(angle) + baseDir.y * Mathf.Cos(angle)
            ).normalized;

            dropletVel[i] = dir * Random.Range(minSpeed, maxSpeed);
            dropletStartScale[i] = Random.Range(0.24f, 0.36f);
            droplets[i].localScale = Vector3.one * dropletStartScale[i];
        }
    }

    private void UpdateDroplets(float deltaTime)
    {
        if (droplets == null) return;

        for (int i = 0; i < dropletCount; i++)
        {
            if (dropletTimer[i] <= 0f) continue;

            dropletTimer[i] -= deltaTime;
            if (dropletTimer[i] <= 0f)
            {
                dropletRenderers[i].enabled = false;
                continue;
            }

            dropletVel[i] += Vector2.down * (14f * deltaTime);
            Vector3 p = droplets[i].position;
            p.x += dropletVel[i].x * deltaTime;
            p.y += dropletVel[i].y * deltaTime;
            droplets[i].position = p;

            float lifeRatio = Mathf.Clamp01(dropletTimer[i] / dropletLifetime);
            float scale = dropletStartScale[i] * lifeRatio;
            droplets[i].localScale = new Vector3(scale, scale, 1f);
        }
    }
}