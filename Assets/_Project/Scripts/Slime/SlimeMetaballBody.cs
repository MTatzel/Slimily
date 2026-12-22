using UnityEngine;

public class SlimeMetaballBody : MonoBehaviour
{
    [Header("Layer & Basis")]
    [SerializeField] private string liquidLayerName = "SlimeLiquid";
    [SerializeField] private float width = 0.85f;
    [SerializeField] private float height = 0.65f;
    [SerializeField] private float nodeBaseScale = 0.86f;

    [Header("Wand-Clamping & Splat (kein Durchclippen)")]
    [Tooltip("Leer lassen = automatisch alle festen Layer außer Slime/Liquid")]
    [SerializeField] private LayerMask wallCollisionMask;
    [SerializeField] private float nodeWallPaddingFactor = 0.28f;
    [SerializeField] private float wallSplatSpread = 0.45f;

    [Header("Pudding-Feder (Squash & Stretch)")]
    [SerializeField] private float stretchStiffness = 175f;
    [SerializeField] private float stretchDamping = 6.5f;
    [SerializeField] private float leanStiffness = 140f;
    [SerializeField] private float leanDamping = 8.5f;
    [SerializeField] private float forwardLeanAmount = 0.032f;
    [SerializeField] private float maxForwardLean = 0.25f;

    [Header("Glibber-Wabbeln (Nachschwingen pro Punkt)")]
    [SerializeField] private float wobbleStiffness = 190f;
    [SerializeField] private float wobbleDamping = 9.5f;
    [SerializeField] private float maxWobbleOffset = 0.22f;

    [Header("Zustands-Übergänge & Ecken")]
    [SerializeField] private float formEnterSpeed = 12f;
    [SerializeField] private float formExitSpeed = 5f;
    [SerializeField] private float scaleStiffness = 130f;
    [SerializeField] private float scaleDamping = 11f;
    [SerializeField] private float cornerRoundRadius = 0.20f;

    private static Sprite cachedSoftSprite;
    private static Material cachedAdditiveMat;

    private Transform[] nodes;
    private Vector2[] baseOffsets;
    private float[] baseRadii;
    private float[] wobbleWeights;
    private Vector2 _midWindupWorldOffset;

    private Vector3[] nodeWorldPos;
    private Vector3[] nodeWorldVel;
    private bool initializedWorldPos;

    private int effectiveWallMask;
    private Transform rootTransform;

    private float _currentStretch;
    private float _stretchVelocity;
    private float _currentLeanX;
    private float _leanVelocityX;
    private float _currentBallBlend;
    private float _currentFloatBlend;
    private float _currentScaleMult = 1f;
    private float _scaleVelocity;

    // Außen-Ecken
    private bool _wasOnOuterCorner;
    private float _cornerWrapBlend;
    private Vector2 _lastCornerVertex;
    private Vector2 _lastNormalA = Vector2.up;
    private Vector2 _lastNormalB = Vector2.right;
    private float _smoothedCornerProgress = 0.5f;

    // Innen-Ecken
    private float _innerActiveBlend;
    private Vector2 _lastInnerVertex;
    private Vector2 _lastInnerNormalA = Vector2.up;
    private Vector2 _lastInnerNormalB = Vector2.left;

    public float CurrentBallBlend => _currentBallBlend;
    public float CurrentFloatBlend => _currentFloatBlend;

    private void Awake()
    {
        rootTransform = transform.root;
        ResolveWallMask();
        BuildMetaballCluster();
    }

    private void ResolveWallMask()
    {
        if (wallCollisionMask.value != 0)
        {
            effectiveWallMask = wallCollisionMask.value;
            return;
        }

        // Fallback: alles außer SlimeLiquid, Player, Enemy und Ignore Raycast
        int ignore = LayerMask.GetMask(liquidLayerName, "Player", "Slime", "Enemy", "Ignore Raycast");
        ignore |= (1 << rootTransform.gameObject.layer);
        effectiveWallMask = ~ignore;
    }

    public static Material GetOrCreateAdditiveMaterial()
    {
        if (cachedAdditiveMat != null) return cachedAdditiveMat;
        Shader s = Shader.Find("Slimily/SlimeNodeAdditive");
        if (s != null)
            cachedAdditiveMat = new Material(s);
        return cachedAdditiveMat;
    }

    private void BuildMetaballCluster()
    {
        int layer = LayerMask.NameToLayer(liquidLayerName);
        if (layer == -1) layer = 0;

        Sprite softSprite = GetOrCreateSoftCircleSprite();
        Material addMat = GetOrCreateAdditiveMaterial();

        float hw = width * 0.38f;
        float hh = height * 0.38f;

        baseOffsets = new Vector2[]
        {
            new Vector2( 0f,         -hh * 0.15f), // 0: Kern
            new Vector2(-hw,         -hh * 0.68f), // 1: Fuß links außen
            new Vector2(-hw * 0.45f, -hh * 0.68f), // 2: Fuß links mitte
            new Vector2( 0f,         -hh * 0.68f), // 3: Fuß mitte
            new Vector2( hw * 0.45f, -hh * 0.68f), // 4: Fuß rechts mitte
            new Vector2( hw,         -hh * 0.68f), // 5: Fuß rechts außen
            new Vector2(-hw * 0.75f, -hh * 0.05f), // 6: Flanke links
            new Vector2( hw * 0.75f, -hh * 0.05f), // 7: Flanke rechts
            new Vector2(-hw * 0.45f,  hh * 0.42f), // 8: Schulter links
            new Vector2( hw * 0.45f,  hh * 0.42f), // 9: Schulter rechts
            new Vector2( 0f,          hh * 0.62f), // 10: Kuppel oben
        };

        baseRadii     = new float[] { 1.15f, 0.74f, 0.78f, 0.80f, 0.78f, 0.74f, 0.82f, 0.82f, 0.82f, 0.82f, 0.88f };
        wobbleWeights = new float[] { 0.40f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.55f, 0.55f, 0.85f, 0.85f, 1.00f };

        int count = baseOffsets.Length;
        nodes = new Transform[count];
        nodeWorldPos = new Vector3[count];
        nodeWorldVel = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            GameObject nodeObj = new GameObject($"MetaballNode_{i}");
            nodeObj.layer = layer;
            nodeObj.transform.SetParent(transform, false);
            nodeObj.transform.localPosition = baseOffsets[i];

            var sr = nodeObj.AddComponent<SpriteRenderer>();
            sr.sprite = softSprite;
            if (addMat != null) sr.sharedMaterial = addMat;
            sr.color = Color.white;
            sr.sortingOrder = 5;

            nodes[i] = nodeObj.transform;
        }
    }

    public void TriggerSquashStretch(float scaleX, float scaleY)
    {
        float impulse = (scaleY - scaleX) * 0.5f;
        _currentStretch = Mathf.Clamp(_currentStretch + impulse * 0.85f, -0.58f, 0.58f);
        _stretchVelocity += impulse * 13f;
    }

    public void TriggerDirectionalImpulse(Vector2 worldDir, float impulseStrength, float stretchImpulse = 0f)
    {
        if (nodes == null || worldDir.sqrMagnitude < 0.001f) return;

        Vector3 dir3 = worldDir.normalized;
        for (int i = 0; i < nodes.Length; i++)
        {
            float w = wobbleWeights[i];
            if (w > 0.05f)
                nodeWorldVel[i] += dir3 * (impulseStrength * w);
        }

        if (Mathf.Abs(stretchImpulse) > 0.001f)
        {
            _currentStretch = Mathf.Clamp(_currentStretch + stretchImpulse * 0.5f, -0.58f, 0.58f);
            _stretchVelocity += stretchImpulse * 10f;
        }
    }

    public void SetMidWindup(Vector2 pullWorldDir, float amount)
    {
        _midWindupWorldOffset = pullWorldDir.sqrMagnitude > 0.001f
            ? pullWorldDir.normalized * amount
            : Vector2.zero;
    }

    public void ClearMidWindup()
    {
        _midWindupWorldOffset = Vector2.zero;
    }

    public void TriggerSurfaceSplat(bool isWallOrCeiling)
    {
        if (!isWallOrCeiling) return;
        _currentStretch = -0.45f;
        _stretchVelocity = -4f;
        _currentLeanX = 0f;
        _leanVelocityX = 0f;
    }

    public void ResetDeformation()
    {
        _currentStretch = 0f;
        _stretchVelocity = 0f;
        _currentLeanX = 0f;
        _leanVelocityX = 0f;
        _currentBallBlend = 0f;
        _currentFloatBlend = 0f;
        _currentScaleMult = 1f;
        _scaleVelocity = 0f;
        _wasOnOuterCorner = false;
        _cornerWrapBlend = 0f;
        _innerActiveBlend = 0f;
        _midWindupWorldOffset = Vector2.zero;
        initializedWorldPos = false;
    }

    public void SetTintColor(Color color) { }

    public void UpdateDeformation(
        float localMoveSpeedX,
        bool isGrounded,
        bool isOnOuterCorner,
        Vector2 cornerVertex,
        Vector2 cornerNormalA,
        Vector2 cornerNormalB,
        float cornerProgress,
        bool hasInnerCorner,
        Vector2 innerCornerVertex,
        Vector2 innerNormalA,
        Vector2 innerNormalB,
        float innerCornerProximity,
        bool isBallMode,
        bool isFloating,
        float targetScaleMult,
        float deltaTime)
    {
        if (nodes == null || deltaTime <= 0.0001f) return;

        // 1. Federn
        float stretchForce = -stretchStiffness * _currentStretch - stretchDamping * _stretchVelocity;
        _stretchVelocity += stretchForce * deltaTime;
        _currentStretch += _stretchVelocity * deltaTime;

        float leanFactor = isBallMode ? 0f : (isGrounded ? 1f : 0.4f);
        if (hasInnerCorner) leanFactor *= 0.25f;
        float targetLean = Mathf.Clamp(localMoveSpeedX * forwardLeanAmount * leanFactor, -maxForwardLean, maxForwardLean);
        float leanForce = leanStiffness * (targetLean - _currentLeanX) - leanDamping * _leanVelocityX;
        _leanVelocityX += leanForce * deltaTime;
        _currentLeanX += _leanVelocityX * deltaTime;

        // 2. Form-Blends
        _currentBallBlend = Mathf.Lerp(_currentBallBlend, isBallMode ? 1f : 0f, 1f - Mathf.Exp(-(isBallMode ? formEnterSpeed : formExitSpeed) * deltaTime));
        _currentFloatBlend = Mathf.Lerp(_currentFloatBlend, isFloating ? 1f : 0f, 1f - Mathf.Exp(-(isFloating ? formEnterSpeed : formExitSpeed) * deltaTime));

        float scaleForce = scaleStiffness * (targetScaleMult - _currentScaleMult) - scaleDamping * _scaleVelocity;
        _scaleVelocity += scaleForce * deltaTime;
        _currentScaleMult = Mathf.Max(0.5f, _currentScaleMult + _scaleVelocity * deltaTime);

        // 3. Außen-Ecken-Übergang
        if (isOnOuterCorner && !isBallMode && !isFloating)
        {
            float clampedProg = Mathf.Clamp01(cornerProgress);
            _smoothedCornerProgress = !_wasOnOuterCorner
                ? clampedProg
                : Mathf.Lerp(_smoothedCornerProgress, clampedProg, 28f * deltaTime);

            _lastCornerVertex = cornerVertex;
            _lastNormalA = cornerNormalA.normalized;
            _lastNormalB = cornerNormalB.normalized;
            _cornerWrapBlend = Mathf.MoveTowards(_cornerWrapBlend, 1f, 20f * deltaTime);
            _wasOnOuterCorner = true;
        }
        else
        {
            _cornerWrapBlend = Mathf.MoveTowards(_cornerWrapBlend, 0f, 14f * deltaTime);
            _wasOnOuterCorner = false;
        }

        // 3b. Innen-Ecken-Übergang (echte L-Form)
        bool useInner = hasInnerCorner && !isOnOuterCorner && !isBallMode && !isFloating;
        if (useInner)
        {
            _lastInnerVertex = innerCornerVertex;
            _lastInnerNormalA = innerNormalA.normalized;
            _lastInnerNormalB = innerNormalB.normalized;
            float targetInner = Mathf.Clamp01(innerCornerProximity);
            _innerActiveBlend = Mathf.Lerp(_innerActiveBlend, targetInner, 1f - Mathf.Exp(-22f * deltaTime));
        }
        else
        {
            _innerActiveBlend = Mathf.Lerp(_innerActiveBlend, 0f, 1f - Mathf.Exp(-18f * deltaTime));
        }

        float breath = Mathf.Sin(Time.time * 3.2f) * 0.04f * (1f - _currentBallBlend);
        float totalStretch = Mathf.Clamp(_currentStretch + breath, -0.58f, 0.58f);
        float scaleY = 1f + totalStretch;
        float scaleX = 1f - totalStretch * 0.8f;

        float roundBlend = Mathf.Clamp01(Mathf.Max(_currentBallBlend, _currentFloatBlend * 0.85f));
        if (!isGrounded && !isBallMode && !isFloating)
            roundBlend = Mathf.Max(roundBlend, 0.55f);

        float halfH = height * 0.5f;

        Vector2 outerTangentA = new Vector2(_lastNormalA.y, -_lastNormalA.x);
        float outerSideSign = Vector2.Dot(outerTangentA, _lastNormalB) >= 0f ? 1f : -1f;
        float cornerShift = (_smoothedCornerProgress - 0.5f) * (width * 0.72f);

        Vector2 innerTangentA = new Vector2(_lastInnerNormalA.y, -_lastInnerNormalA.x);
        float innerSideSign = Vector2.Dot(innerTangentA, -_lastInnerNormalB) >= 0f ? 1f : -1f;
        Vector2 centerRelInner = (Vector2)transform.position - _lastInnerVertex;
        float distFromWall = Vector2.Dot(centerRelInner, _lastInnerNormalB);
        float innerShift = -distFromWall + (width * 0.32f * _currentScaleMult);

        Vector2 bodyCenterWorld = transform.position;

        for (int i = 0; i < nodes.Length; i++)
        {
            Vector2 p = baseOffsets[i];
            float heightWeight = Mathf.InverseLerp(-height * 0.35f, height * 0.35f, p.y);

            Vector2 slimePos = new Vector2(
                p.x * scaleX + _currentLeanX * (heightWeight * heightWeight),
                (p.y + halfH) * scaleY - halfH
            );

            Vector2 roundPos = p.sqrMagnitude > 0.001f ? p.normalized * (width * 0.22f) : Vector2.zero;
            Vector2 localTarget = Vector2.Lerp(slimePos, roundPos, roundBlend) * _currentScaleMult;

            // A) Außen-Ecke
            if (_cornerWrapBlend > 0.001f && !isBallMode && !isFloating)
            {
                float s = localTarget.x * outerSideSign + cornerShift;
                s = Mathf.Lerp(s, cornerShift, heightWeight * 0.38f);
                float h = Mathf.Max(0.02f, localTarget.y + halfH * _currentScaleMult);

                Vector2 surfacePoint = s < 0f
                    ? _lastCornerVertex + _lastNormalB * s
                    : _lastCornerVertex - _lastNormalA * s;

                float rawBlend = Mathf.Clamp01((s + cornerRoundRadius) / (2f * cornerRoundRadius));
                Vector2 smoothNormal = Vector2.Lerp(_lastNormalA, _lastNormalB, Mathf.SmoothStep(0f, 1f, rawBlend)).normalized;
                Vector2 wrappedWorld = surfacePoint + smoothNormal * h;
                Vector3 wrappedLocal = transform.InverseTransformPoint(new Vector3(wrappedWorld.x, wrappedWorld.y, transform.position.z));

                localTarget = Vector2.Lerp(localTarget, new Vector2(wrappedLocal.x, wrappedLocal.y), _cornerWrapBlend);
            }

            // B) Innen-Ecke
            if (_innerActiveBlend > 0.001f && _cornerWrapBlend < 0.5f && !isBallMode && !isFloating)
            {
                float s = localTarget.x * innerSideSign + innerShift;
                float h = Mathf.Max(0.04f, localTarget.y + halfH * _currentScaleMult);

                Vector2 surfacePoint = _lastInnerVertex
                    + _lastInnerNormalB * Mathf.Max(0f, -s)
                    + _lastInnerNormalA * Mathf.Max(0f, s);

                float rawBlend = Mathf.Clamp01((s + cornerRoundRadius) / (2f * cornerRoundRadius));
                Vector2 smoothNormal = Vector2.Lerp(_lastInnerNormalA, _lastInnerNormalB, Mathf.SmoothStep(0f, 1f, rawBlend)).normalized;

                Vector2 foldedWorld = surfacePoint + smoothNormal * h;
                Vector3 foldedLocal = transform.InverseTransformPoint(new Vector3(foldedWorld.x, foldedWorld.y, transform.position.z));

                localTarget = Vector2.Lerp(localTarget, new Vector2(foldedLocal.x, foldedLocal.y), _innerActiveBlend);
            }

            Vector3 targetWorld = transform.TransformPoint(new Vector3(localTarget.x, localTarget.y, 0f));

            // Mitte beim Ausholen gezielt nach hinten spannen (oben & unten bleiben ruhig)
            if (_midWindupWorldOffset.sqrMagnitude > 0.0001f)
            {
                Vector2 pullDir = _midWindupWorldOffset.normalized;
                float strength = Mathf.Clamp(_midWindupWorldOffset.magnitude, 0f, 0.45f);

                Vector2 rel = (Vector2)targetWorld - bodyCenterWorld;
                float along = Vector2.Dot(rel, pullDir);
                Vector2 perp = rel - pullDir * along;

                // Entlang der Schlagachse stauchen + leicht zurückziehen, quer dazu breiter machen
                Vector2 squashed = bodyCenterWorld
                    + pullDir * (along * (1f - strength * 0.75f) + strength * 0.35f)
                    + perp * (1f + strength * 0.55f);

                targetWorld = new Vector3(squashed.x, squashed.y, targetWorld.z);
            }

            // Welt-Feder für echtes Glibber-Wabbeln
            float cornerDamp = 1f - Mathf.Max(_cornerWrapBlend, _innerActiveBlend) * 0.75f;
            if (!initializedWorldPos || Vector3.Distance(nodeWorldPos[i], targetWorld) > 1.5f)
            {
                nodeWorldPos[i] = targetWorld;
                nodeWorldVel[i] = Vector3.zero;
            }
            else
            {
                float w = isBallMode ? 0.15f : wobbleWeights[i] * cornerDamp;
                if (w > 0.05f)
                {
                    float k = wobbleStiffness / Mathf.Lerp(0.4f, 1.25f, w);
                    Vector3 force = (targetWorld - nodeWorldPos[i]) * k - nodeWorldVel[i] * wobbleDamping;
                    nodeWorldVel[i] += force * deltaTime;
                    nodeWorldPos[i] += nodeWorldVel[i] * deltaTime;

                    Vector3 offset = nodeWorldPos[i] - targetWorld;
                    if (offset.magnitude > maxWobbleOffset)
                        nodeWorldPos[i] = targetWorld + offset.normalized * maxWobbleOffset;
                }
                else
                {
                    nodeWorldPos[i] = targetWorld;
                    nodeWorldVel[i] = Vector3.zero;
                }
            }

            float cornerBoost = 1f + _cornerWrapBlend * heightWeight * 0.24f;
            float radius = nodeBaseScale * baseRadii[i] * _currentScaleMult * cornerBoost;

            // C) Wand-Clamping & Splat: kein Punkt ragt in Wände, stattdessen flach verteilen
            Vector2 clampedPos = ClampAndSplatAgainstWalls(bodyCenterWorld, nodeWorldPos[i], radius, i, ref nodeWorldVel[i]);
            nodeWorldPos[i] = new Vector3(clampedPos.x, clampedPos.y, targetWorld.z);

            nodes[i].position = nodeWorldPos[i];
            nodes[i].localScale = new Vector3(radius, radius, 1f);
        }

        initializedWorldPos = true;
    }

    private Vector2 ClampAndSplatAgainstWalls(Vector2 center, Vector2 desiredPos, float nodeScale, int nodeIndex, ref Vector3 vel)
    {
        Vector2 delta = desiredPos - center;
        float dist = delta.magnitude;
        if (dist < 0.001f) return desiredPos;

        // Einheitlicher, sicherer Radius (immer kleiner als der BoxCollider), damit die Sohle komplett flach bleibt
        float visRadius = Mathf.Min(nodeBaseScale * 0.78f * _currentScaleMult * nodeWallPaddingFactor, 0.20f);
        Vector2 dir = delta / dist;

        // CircleCast trifft auch bei schrägem Winkel (äußere Füße) exakt die Boden-/Wandkante
        RaycastHit2D hit = Physics2D.CircleCast(center, visRadius, dir, dist, effectiveWallMask);
        if (hit.collider == null || hit.collider.isTrigger || hit.collider.transform.root == rootTransform)
            return desiredPos;

        // hit.centroid ist die exakte Position, an der die Kugel die Wand berührt ohne einzudringen
        Vector2 clamped = hit.centroid;
        float penetration = Mathf.Max(0f, dist - hit.distance);

        // Weiches seitliches Verteilen beim Aufprall
        if (penetration > 0.001f && wallSplatSpread > 0.001f)
        {
            Vector2 tangent = new Vector2(-hit.normal.y, hit.normal.x);
            float tangentDot = Vector2.Dot(delta, tangent);
            float spreadFactor = Mathf.Clamp(tangentDot / 0.18f, -1f, 1f);

            float slideDist = penetration * wallSplatSpread * Mathf.Abs(spreadFactor);
            if (slideDist > 0.001f)
            {
                Vector2 slideDir = tangent * Mathf.Sign(spreadFactor);

                RaycastHit2D slideHit = Physics2D.CircleCast(clamped, visRadius, slideDir, slideDist, effectiveWallMask);
                if (slideHit.collider != null && !slideHit.collider.isTrigger && slideHit.collider.transform.root != rootTransform)
                {
                    slideDist = Mathf.Max(0f, slideHit.distance);
                }

                clamped += slideDir * slideDist;
            }
        }

        // Geschwindigkeit in Richtung Wand abbremsen
        float vn = Vector2.Dot(vel, hit.normal);
        if (vn < 0f)
            vel -= (Vector3)(hit.normal * vn);

        return clamped;
    }

    public static Sprite GetOrCreateSoftCircleSprite()
    {
        if (cachedSoftSprite != null) return cachedSoftSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxR = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxR;
                float alpha = Mathf.Clamp01(1f - d);
                alpha = alpha * alpha * (3f - 2f * alpha);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        cachedSoftSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return cachedSoftSprite;
    }
}