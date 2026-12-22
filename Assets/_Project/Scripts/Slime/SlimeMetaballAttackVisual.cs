using UnityEngine;

public class SlimeMetaballAttackVisual : MonoBehaviour
{
    private enum VisualMode { None, Whip, Punch, PunchPull }

    [Header("Allgemein")]
    [SerializeField] private string liquidLayerName = "SlimeLiquid";
    [SerializeField] private int segmentCount = 16;

    [Header("Peitsche (Whip)")]
    [SerializeField] private float arcAngle = 185f;
    [SerializeField] private float arcRoundness = 1.15f;
    [SerializeField] private float whipBaseScale = 0.56f;
    [SerializeField] private float whipTipScale = 0.64f;
    [SerializeField] private float foreshorteningBoost = 1.38f;
    [SerializeField] private float whipLag = 0.45f;
    [SerializeField] private float waveStrength = 0.24f;

    [Header("Faust (Punch)")]
    [SerializeField] private float punchArmScale = 0.48f;
    [SerializeField] private float punchFistScale = 0.90f;
    [SerializeField] private float fistWallPaddingFactor = 0.25f;

    [Header("Spritzer (Droplets)")]
    [SerializeField] private int dropletCount = 4;
    [SerializeField] private float dropletLifetime = 0.26f;

    private Transform[] nodes;
    private SpriteRenderer[] nodeRenderers;

    private Transform spitNode;
    private SpriteRenderer spitRenderer;
    private Transform spitTailNode;
    private SpriteRenderer spitTailRenderer;
    private float spitVisualScale = 0.8f;

    private Transform[] droplets;
    private SpriteRenderer[] dropletRenderers;
    private Vector2[] dropletVel;
    private float[] dropletTimer;
    private float[] dropletStartScale;

    private VisualMode currentMode = VisualMode.None;
    private bool dropletsSpawned;
    private float timer;
    private float duration;
    private float maxRange;
    private Vector2 attackDir;
    private Vector2 perpDir;

    // Wand-Treffer fürs Punch-Visual
    private LayerMask punchWallMask;
    private bool punchHitWall;
    private bool punchWillPull;
    private float punchExtendTime;
    private Vector2 punchWallPoint;
    private Vector2 punchWallNormal;

    private void Awake()
    {
        BuildPool();
    }

    private void BuildPool()
    {
        int layer = LayerMask.NameToLayer(liquidLayerName);
        if (layer == -1) layer = 0;

        Sprite softSprite = SlimeMetaballBody.GetOrCreateSoftCircleSprite();
        Material addMat = SlimeMetaballBody.GetOrCreateAdditiveMaterial();

        nodes = new Transform[segmentCount];
        nodeRenderers = new SpriteRenderer[segmentCount];
        for (int i = 0; i < segmentCount; i++)
        {
            nodes[i] = CreateNode($"AttackNode_{i}", layer, softSprite, addMat, 6, out nodeRenderers[i]);
        }

        spitNode = CreateNode("SpitProjectileNode", layer, softSprite, addMat, 6, out spitRenderer);
        spitTailNode = CreateNode("SpitTailNode", layer, softSprite, addMat, 6, out spitTailRenderer);

        droplets = new Transform[dropletCount];
        dropletRenderers = new SpriteRenderer[dropletCount];
        dropletVel = new Vector2[dropletCount];
        dropletTimer = new float[dropletCount];
        dropletStartScale = new float[dropletCount];
        for (int i = 0; i < dropletCount; i++)
        {
            droplets[i] = CreateNode($"AttackDroplet_{i}", layer, softSprite, addMat, 6, out dropletRenderers[i]);
        }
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

    public void PlayWhip(Vector2 localOffset, Vector2 dir, float radius, float swingDuration, float flipSign)
    {
        currentMode = VisualMode.Whip;
        dropletsSpawned = false;
        timer = 0f;
        duration = Mathf.Max(0.12f, swingDuration);
        maxRange = Mathf.Max(0.6f, radius);
        attackDir = dir.normalized;
        perpDir = new Vector2(-attackDir.y, attackDir.x) * (flipSign >= 0f ? 1f : -1f);

        SetNodesEnabled(true);
        UpdateWhip((Vector2)transform.position + localOffset, 0f);
    }

    public void PlayPunch(
        Vector2 localOffset,
        Vector2 dir,
        float range,
        float punchDuration,
        LayerMask wallMask,
        bool hitWall = false,
        Vector2 wallPoint = default,
        Vector2 wallNormal = default,
        bool willPull = false,
        float extendTime = 0.055f)
    {
        currentMode = VisualMode.Punch;
        dropletsSpawned = false;
        timer = 0f;
        duration = Mathf.Max(0.10f, punchDuration);
        maxRange = Mathf.Max(0.18f, range);
        attackDir = dir.normalized;
        perpDir = new Vector2(-attackDir.y, attackDir.x);

        punchWallMask = wallMask;
        punchHitWall = hitWall;
        punchWillPull = willPull;
        punchExtendTime = Mathf.Max(0.03f, extendTime);
        punchWallPoint = wallPoint;
        punchWallNormal = wallNormal.sqrMagnitude > 0.01f ? wallNormal.normalized : -attackDir;

        SetNodesEnabled(true);
        UpdatePunch((Vector2)transform.position + localOffset, 0f);
    }

    public void CancelPunchPull()
    {
        punchWillPull = false;
    }

    public void UpdatePunchPull(Vector2 origin, Vector2 anchorPoint)
    {
        currentMode = VisualMode.PunchPull;
        SetNodesEnabled(true);

        float wallOffset = punchFistScale * fistWallPaddingFactor;
        Vector2 surfaceFistPos = anchorPoint + punchWallNormal * wallOffset;
        Vector2 wallTangent = new Vector2(-punchWallNormal.y, punchWallNormal.x);

        for (int i = 0; i < segmentCount; i++)
        {
            float t = (float)i / (segmentCount - 1);

            if (i < segmentCount - 3)
            {
                Vector2 pos = Vector2.Lerp(origin, surfaceFistPos, t);
                nodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float armWidth = Mathf.Lerp(punchArmScale * 1.2f, punchArmScale * 0.85f, t);
                nodes[i].localScale = new Vector3(armWidth, armWidth, 1f);
            }
            else
            {
                int fistIdx = i - (segmentCount - 3);
                Vector2 offset = fistIdx == 0 ? Vector2.zero
                               : fistIdx == 1 ? wallTangent * 0.17f
                               : -wallTangent * 0.17f;

                nodes[i].position = new Vector3(surfaceFistPos.x + offset.x, surfaceFistPos.y + offset.y, 0f);
                float scale = fistIdx == 0 ? punchFistScale * 0.88f : punchFistScale * 0.68f;
                nodes[i].localScale = new Vector3(scale, scale, 1f);
            }
        }
    }

    public void HideAttack()
    {
        currentMode = VisualMode.None;
        punchWillPull = false;
        SetNodesEnabled(false);
    }

    public void ShowSpit(Vector2 worldPos, float radius)
    {
        spitVisualScale = Mathf.Max(0.45f, radius * 4.2f);
        spitNode.position = new Vector3(worldPos.x, worldPos.y, 0f);
        spitNode.localScale = Vector3.one * spitVisualScale;
        spitRenderer.enabled = true;

        spitTailNode.position = spitNode.position;
        spitTailNode.localScale = Vector3.one * (spitVisualScale * 0.65f);
        spitTailRenderer.enabled = true;
    }

    public void UpdateSpit(Vector2 worldPos, Vector2 velocity)
    {
        if (!spitRenderer.enabled) return;
        spitNode.position = new Vector3(worldPos.x, worldPos.y, 0f);

        Vector2 backDir = velocity.sqrMagnitude > 0.1f ? -velocity.normalized : Vector2.left;
        Vector2 tailPos = worldPos + backDir * (spitVisualScale * 0.22f);
        spitTailNode.position = new Vector3(tailPos.x, tailPos.y, 0f);
    }

    public void HideSpit()
    {
        if (spitRenderer != null) spitRenderer.enabled = false;
        if (spitTailRenderer != null) spitTailRenderer.enabled = false;
    }

    public void SpawnSpitSplash(Vector2 hitPoint, Vector2 hitNormal)
    {
        SpawnDroplets(hitPoint, hitNormal.sqrMagnitude > 0.1f ? hitNormal.normalized : Vector2.up, 3.5f, 7.0f);
    }

    public void Tick(float deltaTime, Vector2 localOffset)
    {
        UpdateDroplets(deltaTime);

        if (currentMode == VisualMode.None || currentMode == VisualMode.PunchPull) return;

        timer += deltaTime;
        float progress = Mathf.Clamp01(timer / duration);

        // Sicherheits-Abbruch, damit der Arm niemals hängenbleiben kann
        if ((!punchWillPull && progress >= 1f) || timer > duration + 0.4f)
        {
            HideAttack();
            return;
        }

        Vector2 origin = (Vector2)transform.position + localOffset;
        if (currentMode == VisualMode.Whip)
            UpdateWhip(origin, progress);
        else if (currentMode == VisualMode.Punch)
            UpdatePunch(origin, progress);
    }

    private void UpdateWhip(Vector2 origin, float progress)
    {
        float halfArcRad = (arcAngle * 0.5f) * Mathf.Deg2Rad;
        float extend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / 0.18f));
        float retract = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((progress - 0.72f) / 0.28f));
        float lengthFactor = extend * retract;
        float sweepP = Mathf.SmoothStep(0f, 1f, progress);

        Vector2 tipPos = origin;
        Vector2 tipDir = attackDir;

        for (int i = 0; i < segmentCount; i++)
        {
            float t = (float)i / (segmentCount - 1);
            float delayedP = Mathf.Clamp01((sweepP - t * whipLag) / Mathf.Max(0.1f, 1f - whipLag * 0.5f));
            float angle = Mathf.Lerp(-halfArcRad, halfArcRad, delayedP);

            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            Vector2 dirAtNode = (attackDir * cos + perpDir * (sin * arcRoundness)).normalized;
            float currentDist = maxRange * lengthFactor * t;

            float wave = Mathf.Sin(t * Mathf.PI * 1.4f - progress * 8f) * waveStrength * Mathf.Sin(t * Mathf.PI) * lengthFactor;
            Vector2 nodePerp = new Vector2(-dirAtNode.y, dirAtNode.x);

            Vector2 pos = origin + dirAtNode * currentDist + nodePerp * wave;
            nodes[i].position = new Vector3(pos.x, pos.y, 0f);

            float depthScale = Mathf.Lerp(0.68f, foreshorteningBoost, Mathf.Clamp01(cos));
            float profile = t < 0.76f
                ? Mathf.Lerp(whipBaseScale, whipBaseScale * 0.55f, t / 0.76f)
                : Mathf.Lerp(whipBaseScale * 0.55f, whipTipScale, (t - 0.76f) / 0.24f);

            float finalScale = profile * depthScale * Mathf.Clamp01(lengthFactor * 1.4f);
            nodes[i].localScale = new Vector3(finalScale, finalScale, 1f);

            if (i == segmentCount - 1) { tipPos = pos; tipDir = dirAtNode; }
        }

        if (!dropletsSpawned && progress >= 0.48f)
        {
            dropletsSpawned = true;
            SpawnDroplets(tipPos, (tipDir + perpDir * 0.6f).normalized, 4.0f, 7.5f);
        }
    }

   private void UpdatePunch(Vector2 origin, float progress)
    {
        float reach;
        if (punchWillPull)
        {
            reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / punchExtendTime));
        }
        else if (progress < 0.16f)
        {
            // Blitzschnelles Rausschießen
            float maxReach = punchHitWall ? 1.0f : 1.05f;
            reach = Mathf.SmoothStep(0f, maxReach, progress / 0.16f);
        }
        else if (progress < 0.58f)
        {
            // Langes Stehenbleiben (Hang-Time) für spürbaren Impact
            float maxReach = punchHitWall ? 1.0f : 1.05f;
            reach = Mathf.Lerp(maxReach, 1.0f, (progress - 0.16f) / 0.42f);
        }
        else
        {
            // Elastisches Zurückschnellen
            reach = 1f - Mathf.SmoothStep(0f, 1f, (progress - 0.58f) / 0.42f);
        }

        float wallPad = punchFistScale * fistWallPaddingFactor;
        Vector2 fistPos;
        bool activeWallContact = punchHitWall;
        Vector2 activeWallPoint = punchWallPoint;
        Vector2 activeWallNormal = punchWallNormal;

        if (punchWillPull && punchHitWall)
        {
            Vector2 targetTip = punchWallPoint + punchWallNormal * wallPad;
            fistPos = Vector2.Lerp(origin, targetTip, reach);
        }
        else
        {
            float desiredDist = maxRange * reach;
            fistPos = origin + attackDir * desiredDist;

            if (desiredDist > 0.05f && punchWallMask.value != 0)
            {
                RaycastHit2D liveHit = Physics2D.CircleCast(origin, 0.14f, attackDir, desiredDist, punchWallMask);
                if (liveHit.collider != null && !liveHit.collider.isTrigger)
                {
                    activeWallContact = true;
                    activeWallPoint = liveHit.point;
                    activeWallNormal = liveHit.normal.sqrMagnitude > 0.01f ? liveHit.normal.normalized : -attackDir;
                    fistPos = activeWallPoint + activeWallNormal * wallPad;
                }
            }
        }

        float wallSplat = activeWallContact ? Mathf.InverseLerp(0.55f, 1.0f, reach) : 0f;
        Vector2 spreadAxis = activeWallContact ? new Vector2(-activeWallNormal.y, activeWallNormal.x) : perpDir;

        int armCount = segmentCount - 3;

        for (int i = 0; i < segmentCount; i++)
        {
            if (i < armCount)
            {
                // Arm läuft sauber von 0% bis 95% direkt in die Faust hinein -> keine abgerissene Kugel mehr
                float armT = (float)i / Mathf.Max(1, armCount - 1);
                Vector2 pos = Vector2.Lerp(origin, fistPos, armT * 0.95f);
                nodes[i].position = new Vector3(pos.x, pos.y, 0f);
                float armWidth = Mathf.Lerp(punchArmScale * 1.15f, punchArmScale * 0.88f, armT) * Mathf.Clamp01(reach * 1.5f);
                nodes[i].localScale = new Vector3(armWidth, armWidth, 1f);
            }
            else
            {
                int fistIdx = i - armCount;
                float sideSpread = Mathf.Lerp(0.09f, 0.18f, wallSplat);
                float backOffset = Mathf.Lerp(0.05f, 0.0f, wallSplat);

                Vector2 offset = fistIdx == 0 ? Vector2.zero
                               : fistIdx == 1 ? spreadAxis * sideSpread - attackDir * backOffset
                               : -spreadAxis * sideSpread - attackDir * backOffset;

                nodes[i].position = new Vector3(fistPos.x + offset.x, fistPos.y + offset.y, 0f);
                float fistBoost = fistIdx == 0
                    ? Mathf.Lerp(punchFistScale, punchFistScale * 0.88f, wallSplat)
                    : Mathf.Lerp(punchFistScale * 0.78f, punchFistScale * 0.72f, wallSplat);
                float scale = fistBoost * Mathf.Clamp01(reach * 1.3f);
                nodes[i].localScale = new Vector3(scale, scale, 1f);
            }
        }

        if (!dropletsSpawned && ((punchWillPull && timer >= punchExtendTime * 0.9f) || (!punchWillPull && (activeWallContact || progress >= 0.16f))))
        {
            dropletsSpawned = true;
            Vector2 splashPos = activeWallContact ? activeWallPoint : fistPos;
            Vector2 splashDir = activeWallContact ? activeWallNormal : attackDir;
            SpawnDroplets(splashPos, splashDir, 4.0f, 7.5f);
        }
    }

    private void SetNodesEnabled(bool state)
    {
        if (nodeRenderers == null) return;
        for (int i = 0; i < nodeRenderers.Length; i++)
            nodeRenderers[i].enabled = state;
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
            dropletStartScale[i] = Random.Range(0.24f, 0.38f);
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
    public void SetPunchWallAnchor(Vector2 wallPoint, Vector2 wallNormal)
    {
        punchHitWall = true;
        punchWillPull = true;
        punchWallPoint = wallPoint;
        punchWallNormal = wallNormal.sqrMagnitude > 0.01f ? wallNormal.normalized : -attackDir;
    }
}