using UnityEngine;

public class SlimeMetaballAttackVisual : MonoBehaviour
{
    private enum HookMode { None, Extending, Pulling }

    [Header("Allgemein")]
    [SerializeField] private string liquidLayerName = "SlimeLiquid";
    [SerializeField] private int hookSegments = 16;
    [SerializeField] private int maxSpitVisuals = 6;

    [Header("Abgelöste Schleim-Peitsche (Hauptangriff)")]
    [SerializeField] private int slashSegments = 14;
    [SerializeField] private float slashArcSpan = 105f;
    [SerializeField] private float slashBackWrapRadius = 0.22f;
    [SerializeField] private float slashEllipseHeight = 0.26f;
    [SerializeField] private float slashDepthScaleBoost = 1.22f;
    [SerializeField] private float slashHeadScale = 0.56f;
    [SerializeField] private float slashTailScale = 0.30f;

    [Header("Greif-Peitsche (L2 / Q)")]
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

    private SlimeMetaballBody bodyVisual;

    // Abgelöste Schleim-Peitsche Pool
    private Transform[] slashNodes;
    private SpriteRenderer[] slashRenderers;
    private bool slashActive;
    private float slashTimer;
    private float slashDuration;
    private float slashRange;
    private float slashFlipSign = 1f;
    private Vector2 slashDir;
    private Vector2 slashPerp;
    private bool slashDropletsSpawned;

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
    private bool hookIsSolidSurface;
    private bool hookWillPull;
    private float hookExtendTime;
    private Vector2 hookAnchorPoint;
    private Vector2 hookAnchorNormal;

    private void Awake()
    {
        bodyVisual = GetComponentInChildren<SlimeMetaballBody>();
        BuildPools();
    }

    private void BuildPools()
    {
        int layer = LayerMask.NameToLayer(liquidLayerName);
        if (layer == -1) layer = 0;

        Sprite softSprite = SlimeMetaballBody.GetOrCreateSoftCircleSprite();
        Material addMat = SlimeMetaballBody.GetOrCreateAdditiveMaterial();

        slashNodes = new Transform[slashSegments];
        slashRenderers = new SpriteRenderer[slashSegments];
        for (int i = 0; i < slashSegments; i++)
            slashNodes[i] = CreateNode($"SlashNode_{i}", layer, softSprite, addMat, 6, out slashRenderers[i]);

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
    // ABGELÖSTE SCHLEIM-PEITSCHE (HAUPTANGRIFF)
    // =========================================================================

    public void PlaySlash(Vector2 localOffset, Vector2 dir, float range, float durationSec, float flipSign)
    {
        slashActive = true;
        slashDropletsSpawned = false;
        slashTimer = 0f;
        slashDuration = Mathf.Max(0.12f, durationSec);
        slashRange = Mathf.Max(0.8f, range);
        slashFlipSign = flipSign >= 0f ? 1f : -1f;
        slashDir = dir.normalized;
        slashPerp = new Vector2(-slashDir.y, slashDir.x) * slashFlipSign;

        SetSlashNodesEnabled(true);
        Vector2 slashOrigin = bodyVisual != null ? (Vector2)bodyVisual.transform.position : (Vector2)transform.position + localOffset;
        UpdateSlash(slashOrigin, 0f);
    }

    public void HideSlash()
    {
        slashActive = false;
        SetSlashNodesEnabled(false);
    }

    private void UpdateSlash(Vector2 origin, float progress)
    {
        float swingT = Mathf.Clamp01(progress / 0.72f);
        float easedSwing = Mathf.SmoothStep(0f, 1f, swingT);
        float mergeT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((progress - 0.55f) / 0.45f));

        float startAngle = -10f * Mathf.Deg2Rad;
        float endAngle = 165f * Mathf.Deg2Rad;
        float spanRad = slashArcSpan * Mathf.Deg2Rad;
        float headAngle = Mathf.Lerp(startAngle, endAngle, easedSwing);

        Vector2 headPos = origin;

        for (int i = 0; i < slashSegments; i++)
        {
            float segT = (float)i / Mathf.Max(1, slashSegments - 1);

            float stretchedT = segT < 0.68f
                ? segT * 0.88f
                : 0.5984f + Mathf.Pow((segT - 0.68f) / 0.32f, 1.25f) * 0.50f;

            float angle = headAngle - stretchedT * spanRad * Mathf.Lerp(0.4f, 1.0f, easedSwing);

            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            float horizRadius = cos >= 0f ? slashRange : slashBackWrapRadius;
            float along = cos * horizRadius;
            float perpOffset = sin * slashEllipseHeight;

            float dropletScatter = 0f;
            if (segT > 0.68f)
            {
                float tailFactor = (segT - 0.68f) / 0.32f;
                dropletScatter = Mathf.Sin(i * 2.9f) * 0.06f * tailFactor;
            }

            Vector2 orbitPos = origin + slashDir * along + slashPerp * (perpOffset + dropletScatter);

            float emergeT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / 0.18f));
            float nodeMerge = Mathf.Clamp01((mergeT * 1.35f) - (1f - segT) * 0.30f);

            Vector2 activePos = Vector2.Lerp(origin, orbitPos, emergeT);
            Vector2 finalPos = Vector2.Lerp(activePos, origin, nodeMerge * nodeMerge);

            slashNodes[i].position = new Vector3(finalPos.x, finalPos.y, 0f);

            float depthScale = Mathf.Lerp(0.84f, slashDepthScaleBoost, Mathf.Clamp01((sin + 1f) * 0.5f));

            float thickness;
            if (segT < 0.20f)
            {
                thickness = Mathf.Lerp(slashHeadScale * 0.82f, slashHeadScale, segT / 0.20f);
            }
            else if (segT < 0.68f)
            {
                thickness = Mathf.Lerp(slashHeadScale, slashHeadScale * 0.62f, (segT - 0.20f) / 0.48f);
            }
            else
            {
                float tailT = (segT - 0.68f) / 0.32f;
                float pulse = (i % 2 == 0) ? 1.08f : 0.86f;
                thickness = Mathf.Lerp(slashHeadScale * 0.56f, slashTailScale, tailT) * pulse;
            }

            float appear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / 0.12f));
            float mergeScale = Mathf.Lerp(1f, 0.45f, nodeMerge);
            float finalScale = thickness * depthScale * appear * mergeScale;

            slashNodes[i].localScale = new Vector3(finalScale, finalScale, 1f);

            if (i == 0) headPos = finalPos;
        }

        if (!slashDropletsSpawned && progress >= 0.25f)
        {
            slashDropletsSpawned = true;
            SpawnDroplets(headPos, (slashDir + slashPerp * 0.35f).normalized, 3.5f, 6.2f, 2);
        }
    }

    private void SetSlashNodesEnabled(bool state)
    {
        if (slashRenderers == null) return;
        for (int i = 0; i < slashRenderers.Length; i++)
            slashRenderers[i].enabled = state;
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
    // GROUND-POUND-METEOR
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
                Vector2 pos = origin + Vector2.up * (t * 0.22f);
                meteorNodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float scale = Mathf.Lerp(meteorBaseScale * 0.95f, meteorBaseScale * 0.65f, t);
                meteorNodes[i].localScale = new Vector3(scale, scale, 1f);
            }
            else
            {
                Vector2 pos = origin + Vector2.down * 0.10f + Vector2.up * (t * meteorTailLength);
                meteorNodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float scale = Mathf.Lerp(meteorBaseScale, meteorBaseScale * 0.48f, t);
                meteorNodes[i].localScale = new Vector3(scale, scale, 1f);
            }
        }
    }

    // =========================================================================
    // GREIF-PEITSCHE (L2 / Q)
    // =========================================================================

    public void PlayHook(
        Vector2 localOffset,
        Vector2 dir,
        float range,
        float hookDuration,
        LayerMask wallMask,
        bool isSolidSurface = false,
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
        hookIsSolidSurface = isSolidSurface;
        hookWillPull = willPull;
        hookExtendTime = Mathf.Max(0.03f, extendTime);
        hookAnchorPoint = anchorPoint;
        hookAnchorNormal = anchorNormal.sqrMagnitude > 0.01f ? anchorNormal.normalized : -hookDir;

        SetHookNodesEnabled(true);
        UpdateHookExtending((Vector2)transform.position + localOffset, 0f);
    }

    public void SetHookAnchor(Vector2 anchorPoint, Vector2 anchorNormal, bool isSolidSurface)
    {
        hookIsSolidSurface = isSolidSurface;
        hookWillPull = true;
        hookAnchorPoint = anchorPoint;
        hookAnchorNormal = anchorNormal.sqrMagnitude > 0.01f ? anchorNormal.normalized : -hookDir;
    }

    public void UpdateHookPull(Vector2 origin, Vector2 anchorPoint, bool isSolidSurface)
    {
        currentHookMode = HookMode.Pulling;
        SetHookNodesEnabled(true);

        float wallOffset = isSolidSurface ? hookTipScale * hookWallPaddingFactor : 0f;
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
                // An Wänden flach splatten, in der Luft/am Gegner ein kompakter runder Tropfen
                float spread = isSolidSurface ? 0.16f : 0.06f;
                Vector2 offset = tipIdx == 0 ? Vector2.zero
                               : tipIdx == 1 ? tangent * spread
                               : -tangent * spread;

                hookNodes[i].position = new Vector3(surfaceTipPos.x + offset.x, surfaceTipPos.y + offset.y, 0f);
                float scale = tipIdx == 0 ? hookTipScale * 0.90f : hookTipScale * (isSolidSurface ? 0.68f : 0.74f);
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

        Vector2 origin = (Vector2)transform.position + localOffset;
        Vector2 slashOrigin = bodyVisual != null ? (Vector2)bodyVisual.transform.position : origin;

        if (slashActive)
        {
            slashTimer += deltaTime;
            float slashP = Mathf.Clamp01(slashTimer / slashDuration);
            if (slashP >= 1f)
                HideSlash();
            else
                UpdateSlash(slashOrigin, slashP);
        }

        if (currentHookMode != HookMode.Extending) return;

        timer += deltaTime;
        float progress = Mathf.Clamp01(timer / duration);

        if ((!hookWillPull && progress >= 1f) || timer > duration + 0.4f)
        {
            HideHook();
            return;
        }

        UpdateHookExtending(origin, progress);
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
            float maxReach = hookIsSolidSurface ? 1.0f : 1.05f;
            reach = Mathf.SmoothStep(0f, maxReach, progress / 0.16f);
        }
        else if (progress < 0.56f)
        {
            float maxReach = hookIsSolidSurface ? 1.0f : 1.05f;
            reach = Mathf.Lerp(maxReach, 1.0f, (progress - 0.16f) / 0.40f);
        }
        else
        {
            reach = 1f - Mathf.SmoothStep(0f, 1f, (progress - 0.56f) / 0.44f);
        }

        float wallPad = hookTipScale * hookWallPaddingFactor;
        Vector2 tipPos;
        bool activeWallSplat = hookIsSolidSurface;
        Vector2 activePoint = hookAnchorPoint;
        Vector2 activeNormal = hookAnchorNormal;

        if (hookWillPull)
        {
            Vector2 targetTip = hookIsSolidSurface
                ? hookAnchorPoint + hookAnchorNormal * wallPad
                : hookAnchorPoint;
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
                    activeWallSplat = true;
                    activePoint = liveHit.point;
                    activeNormal = liveHit.normal.sqrMagnitude > 0.01f ? liveHit.normal.normalized : -hookDir;
                    tipPos = activePoint + activeNormal * wallPad;
                }
            }
        }

        float splat = activeWallSplat ? Mathf.InverseLerp(0.55f, 1.0f, reach) : 0f;
        Vector2 spreadAxis = activeWallSplat ? new Vector2(-activeNormal.y, activeNormal.x) : perpDir;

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
                float sideSpread = activeWallSplat ? Mathf.Lerp(0.09f, 0.17f, splat) : 0.06f;
                float backOffset = activeWallSplat ? Mathf.Lerp(0.05f, 0.0f, splat) : 0.04f;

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

        if (!dropletsSpawned && ((hookWillPull && timer >= hookExtendTime * 0.9f) || (!hookWillPull && (activeWallSplat || progress >= 0.16f))))
        {
            dropletsSpawned = true;
            SpawnDroplets(activeWallSplat ? activePoint : tipPos, activeWallSplat ? activeNormal : hookDir, 3.8f, 7.2f);
        }
    }

    private void SetHookNodesEnabled(bool state)
    {
        if (hookRenderers == null) return;
        for (int i = 0; i < hookRenderers.Length; i++)
            hookRenderers[i].enabled = state;
    }

    private void SpawnDroplets(Vector2 pos, Vector2 baseDir, float minSpeed, float maxSpeed, int count = -1)
    {
        int spawnTotal = count > 0 ? Mathf.Min(count, dropletCount) : dropletCount;
        for (int i = 0; i < spawnTotal; i++)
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
            dropletStartScale[i] = Random.Range(0.24f, 0.34f);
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