using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SlimeMeshDeformer : MonoBehaviour
{
    [Header("Größe & Gitter-Auflösung")]
    [SerializeField] private float width = 0.85f;
    [SerializeField] private float height = 0.65f;
    [SerializeField] private int gridX = 18;
    [SerializeField] private int gridY = 10;

    [Header("Pudding-Feder: Vertikal (Landung, Sprung, Bounce)")]
    [SerializeField] private float stretchStiffness = 175f;
    [SerializeField] private float stretchDamping = 6.5f;
    [SerializeField] private float bellyBulgeStrength = 0.35f;

    [Header("Pudding-Feder: Horizontal (Nach vorne lehnen)")]
    [SerializeField] private float leanStiffness = 140f;
    [SerializeField] private float leanDamping = 8.5f;
    [SerializeField] private float forwardLeanAmount = 0.032f;
    [SerializeField] private float maxForwardLean = 0.28f;

    [Header("Luft-Form & Wand-Klatscher (Versteckte Rotation)")]
    [Range(0f, 1f)] [SerializeField] private float airBlobRoundness = 0.65f;
    [Range(0.15f, 0.55f)] [SerializeField] private float wallSplatSquash = 0.42f;
    [SerializeField] private float splatMeltSpeed = 8f;

    [Header("Zustands-Übergänge (Weiches Morphen)")]
    [SerializeField] private float formEnterSpeed = 12f;
    [SerializeField] private float formExitSpeed = 4.5f;
    [SerializeField] private float scaleStiffness = 130f;
    [SerializeField] private float scaleDamping = 11f;
    [Range(0f, 0.5f)] [SerializeField] private float balloonSplatStrength = 0.25f;

    [Header("Mesh-Peitsche (Direkte Verformung)")]
    [Tooltip("Wie schmal der Bereich am Körper ist, der zur Peitsche ausgezogen wird")]
    [Range(0.25f, 1.0f)] [SerializeField] private float whipWidthFocus = 0.62f;
    [Tooltip("Wie stark sich die Peitsche zur Spitze hin verjüngt")]
    [Range(0.2f, 0.95f)] [SerializeField] private float whipTipPinch = 0.78f;

    [Header("Ballon-Schweben & Flummi-Kugel")]
    [Range(0f, 0.5f)] [SerializeField] private float floatLeanMultiplier = 0.12f;
    [Range(0.5f, 1.3f)] [SerializeField] private float balloonRoundness = 0.92f;
    [Range(0.8f, 1.5f)] [SerializeField] private float ballRadiusMultiplier = 1.15f;
    [Range(0f, 0.5f)] [SerializeField] private float roundTopExpand = 0.22f;
    [Range(0f, 0.4f)] [SerializeField] private float bottomCornerLift = 0.16f;
    [Range(0f, 0.25f)] [SerializeField] private float poleFlatten = 0.08f;

    [Header("Bewegung, Außen- & Innen-Ecken")]
    [SerializeField] private float idleBreathSpeed = 3.2f;
    [SerializeField] private float idleBreathAmount = 0.04f;
    [SerializeField] private float cornerRoundRadius = 0.18f;
    [Range(0f, 0.45f)] [SerializeField] private float innerCornerPull = 0.22f;
    [Range(0f, 0.8f)] [SerializeField] private float innerCornerSlide = 0.35f;

    private Mesh _mesh;
    private MeshRenderer _meshRenderer;
    private MaterialPropertyBlock _propBlock;

    private Vector3[] _baseVertices;
    private Vector3[] _deformedVertices;

    private float _currentStretch = 0f;
    private float _stretchVelocity = 0f;

    private float _currentLeanX = 0f;
    private float _leanVelocityX = 0f;

    // Außen-Ecken-Status
    private bool _wasOnOuterCorner = false;
    private float _cornerWrapBlend = 0f;
    private Vector2 _lastCornerVertex;
    private Vector2 _lastNormalA = Vector2.up;
    private Vector2 _lastNormalB = Vector2.right;
    private float _smoothedCornerProgress = 0.5f;

    // Innen-Ecken-Status
    private float _innerActiveBlend = 0f;
    private float _innerPullBlend = 0f;
    private Vector2 _lastInnerVertex;
    private Vector2 _lastInnerNormalA = Vector2.up;
    private Vector2 _lastInnerNormalB = Vector2.left;

    // Weiche Form-, Luft- und Splat-Übergänge
    private float _currentAirBlend = 0f;
    private float _splatSoftBlend = 0f;
    private float _currentBallBlend = 0f;
    private float _currentFloatBlend = 0f;
    private float _currentScaleMult = 1f;
    private float _scaleVelocity = 0f;

    private static readonly int ColorPropId = Shader.PropertyToID("_Color");

    public float CurrentBallBlend => _currentBallBlend;
    public float CurrentFloatBlend => _currentFloatBlend;

    private void Awake()
    {
        _meshRenderer = GetComponent<MeshRenderer>();
        _propBlock = new MaterialPropertyBlock();
        GenerateGridMesh();
    }

    private void GenerateGridMesh()
    {
        _mesh = new Mesh { name = "SlimeDynamicMesh" };
        GetComponent<MeshFilter>().mesh = _mesh;

        int vertCount = (gridX + 1) * (gridY + 1);
        _baseVertices = new Vector3[vertCount];
        _deformedVertices = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] triangles = new int[gridX * gridY * 6];

        int v = 0;
        for (int y = 0; y <= gridY; y++)
        {
            float vCoord = (float)y / gridY;
            float posY = (vCoord - 0.5f) * height;

            for (int x = 0; x <= gridX; x++)
            {
                float uCoord = (float)x / gridX;
                float posX = (uCoord - 0.5f) * width;

                _baseVertices[v] = new Vector3(posX, posY, 0f);
                _deformedVertices[v] = _baseVertices[v];
                uvs[v] = new Vector2(uCoord, vCoord);
                v++;
            }
        }

        int t = 0;
        for (int y = 0; y < gridY; y++)
        {
            for (int x = 0; x < gridX; x++)
            {
                int bottomLeft = y * (gridX + 1) + x;
                int bottomRight = bottomLeft + 1;
                int topLeft = bottomLeft + (gridX + 1);
                int topRight = topLeft + 1;

                triangles[t++] = bottomLeft;
                triangles[t++] = topLeft;
                triangles[t++] = topRight;

                triangles[t++] = bottomLeft;
                triangles[t++] = topRight;
                triangles[t++] = bottomRight;
            }
        }

        _mesh.vertices = _baseVertices;
        _mesh.uv = uvs;
        _mesh.triangles = triangles;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
    }

    public void TriggerSquashStretch(float scaleX, float scaleY)
    {
        float targetImpulse = (scaleY - scaleX) * 0.5f;

        if (targetImpulse < 0f && _currentFloatBlend > 0.25f)
            targetImpulse -= balloonSplatStrength * _currentFloatBlend;

        _currentStretch = Mathf.Clamp(_currentStretch + targetImpulse * 0.75f, -0.58f, 0.58f);
        _stretchVelocity += targetImpulse * 11f;
    }

    public void TriggerSurfaceSplat(bool isWallOrCeiling)
    {
        if (!isWallOrCeiling) return;

        float extraBalloon = _currentFloatBlend * balloonSplatStrength;
        float splat = Mathf.Clamp(wallSplatSquash + extraBalloon, 0.2f, 0.58f);

        _currentStretch = -splat;
        _stretchVelocity = -3.5f;
        _currentLeanX = 0f;
        _leanVelocityX = 0f;

        _splatSoftBlend = Mathf.Clamp01(Mathf.Max(0.75f, _currentFloatBlend));
    }

    public void ResetDeformation()
    {
        _currentStretch = 0f;
        _stretchVelocity = 0f;
        _currentLeanX = 0f;
        _leanVelocityX = 0f;
        _wasOnOuterCorner = false;
        _cornerWrapBlend = 0f;
        _innerActiveBlend = 0f;
        _innerPullBlend = 0f;
        _currentAirBlend = 0f;
        _splatSoftBlend = 0f;
        _currentBallBlend = 0f;
        _currentFloatBlend = 0f;
        _currentScaleMult = 1f;
        _scaleVelocity = 0f;
        SetTintColor(Color.white);
    }

    public void SetTintColor(Color color)
    {
        if (_meshRenderer == null || _propBlock == null) return;
        _meshRenderer.GetPropertyBlock(_propBlock);
        _propBlock.SetColor(ColorPropId, color);
        _meshRenderer.SetPropertyBlock(_propBlock);
    }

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
        float deltaTime,
        Vector2 whipWorldDir = default,
        float whipLength = 0f,
        float whipWaveAmp = 0f,
        float whipWavePhase = 0f,
        float whipCrackStraighten = 0f)
    {
        if (_mesh == null || deltaTime <= 0.0001f) return;

        // 1. Vertikale Pudding-Feder
        float stretchForce = -stretchStiffness * _currentStretch - stretchDamping * _stretchVelocity;
        _stretchVelocity += stretchForce * deltaTime;
        _currentStretch += _stretchVelocity * deltaTime;

        // 2. Horizontale Feder
        float leanFactor = isBallMode ? 0f : Mathf.Lerp(1f, floatLeanMultiplier, _currentFloatBlend);
        if (!isGrounded) leanFactor *= 0.45f;
        if (hasInnerCorner) leanFactor *= Mathf.Lerp(1f, 0.35f, innerCornerProximity);
        float targetLean = Mathf.Clamp(localMoveSpeedX * forwardLeanAmount * leanFactor, -maxForwardLean, maxForwardLean);
        float leanForce = leanStiffness * (targetLean - _currentLeanX) - leanDamping * _leanVelocityX;
        _leanVelocityX += leanForce * deltaTime;
        _currentLeanX += _leanVelocityX * deltaTime;

        // 3. Weiche Übergänge für Luft-Blob, Splat, Flummi & Ballon
        bool isAirBlob = !isGrounded && !isBallMode && !isFloating;
        float airRate = isAirBlob ? 11f : 8f;
        _currentAirBlend = Mathf.Lerp(_currentAirBlend, isAirBlob ? 1f : 0f, 1f - Mathf.Exp(-airRate * deltaTime));
        _splatSoftBlend = Mathf.Lerp(_splatSoftBlend, 0f, 1f - Mathf.Exp(-splatMeltSpeed * deltaTime));

        float ballRate = isBallMode ? formEnterSpeed : formExitSpeed;
        float floatRate = isFloating ? formEnterSpeed : formExitSpeed;
        _currentBallBlend = Mathf.Lerp(_currentBallBlend, isBallMode ? 1f : 0f, 1f - Mathf.Exp(-ballRate * deltaTime));
        _currentFloatBlend = Mathf.Lerp(_currentFloatBlend, isFloating ? 1f : 0f, 1f - Mathf.Exp(-floatRate * deltaTime));

        // 4. Elastische Feder für die Gesamtgröße
        float scaleForce = scaleStiffness * (targetScaleMult - _currentScaleMult) - scaleDamping * _scaleVelocity;
        _scaleVelocity += scaleForce * deltaTime;
        _currentScaleMult = Mathf.Max(0.5f, _currentScaleMult + _scaleVelocity * deltaTime);

        // 5. Außen-Ecken-Übergang
        if (isOnOuterCorner && !isBallMode && !isFloating)
        {
            float clampedProg = Mathf.Clamp01(cornerProgress);
            if (!_wasOnOuterCorner)
                _smoothedCornerProgress = clampedProg;
            else
                _smoothedCornerProgress = Mathf.Lerp(_smoothedCornerProgress, clampedProg, 28f * deltaTime);

            _lastCornerVertex = cornerVertex;
            _lastNormalA = cornerNormalA.normalized;
            _lastNormalB = cornerNormalB.normalized;
            _cornerWrapBlend = Mathf.MoveTowards(_cornerWrapBlend, 1f, 18f * deltaTime);
            _wasOnOuterCorner = true;
        }
        else
        {
            _cornerWrapBlend = Mathf.MoveTowards(_cornerWrapBlend, 0f, 10f * deltaTime);
            _wasOnOuterCorner = false;
        }

        // 6. Innen-Ecken-Übergang
        bool useInner = hasInnerCorner && !isOnOuterCorner && !isBallMode && !isFloating;
        if (useInner)
        {
            _lastInnerVertex = innerCornerVertex;
            _lastInnerNormalA = innerNormalA.normalized;
            _lastInnerNormalB = innerNormalB.normalized;
            _innerActiveBlend = Mathf.MoveTowards(_innerActiveBlend, 1f, 24f * deltaTime);
            _innerPullBlend = Mathf.Lerp(_innerPullBlend, Mathf.Clamp01(innerCornerProximity), 1f - Mathf.Exp(-18f * deltaTime));
        }
        else
        {
            _innerActiveBlend = Mathf.MoveTowards(_innerActiveBlend, 0f, 14f * deltaTime);
            _innerPullBlend = Mathf.Lerp(_innerPullBlend, 0f, 1f - Mathf.Exp(-14f * deltaTime));
        }

        // 7. Peitschen-Richtung in lokale Mesh-Koordinaten umrechnen
        bool hasMeshWhip = whipLength > 0.05f && whipWorldDir.sqrMagnitude > 0.01f;
        Vector2 localWhipDir = Vector2.zero;
        Vector2 localWhipPerp = Vector2.zero;
        float activeWaveAmp = whipWaveAmp * (1f - whipCrackStraighten);
        if (hasMeshWhip)
        {
            Vector3 localDir3 = transform.InverseTransformDirection(new Vector3(whipWorldDir.x, whipWorldDir.y, 0f));
            localWhipDir = new Vector2(localDir3.x, localDir3.y).normalized;
            localWhipPerp = new Vector2(-localWhipDir.y, localWhipDir.x);
        }

        // 8. Vertices berechnen
        float idleWeight = Mathf.Clamp01(1f - Mathf.Max(_currentBallBlend, _currentFloatBlend));
        float breath = Mathf.Sin(Time.time * idleBreathSpeed) * idleBreathAmount * idleWeight;
        float totalStretch = Mathf.Clamp(_currentStretch + breath, -0.58f, 0.58f);

        float scaleY = 1f + totalStretch;
        float scaleX = 1f - totalStretch * 0.85f;
        float halfH = height * 0.5f;
        float halfW = width * 0.5f;
        float avgRadius = (halfW + halfH) * 0.5f;

        Vector2 tangentA = new Vector2(_lastNormalA.y, -_lastNormalA.x);
        float sideSign = Vector2.Dot(tangentA, _lastNormalB) >= 0f ? 1f : -1f;
        float cornerShift = (_smoothedCornerProgress - 0.5f) * (width * 0.72f);

        float softBlobBlend = Mathf.Clamp01(Mathf.Max(_currentAirBlend * airBlobRoundness, _splatSoftBlend * 0.75f));

        for (int i = 0; i < _baseVertices.Length; i++)
        {
            Vector3 p = _baseVertices[i];

            float uNorm = p.x / halfW;
            float vNorm = (p.y / height) + 0.5f;
            float vCentered = (vNorm - 0.5f) * 2f;

            // A) Normale Boden-/Wandform
            float bellyCurve = Mathf.Sin(vNorm * Mathf.PI);
            float bulge = -totalStretch * bellyBulgeStrength * bellyCurve;

            float x = p.x * (Mathf.Lerp(1f, scaleX, vNorm) + bulge);
            float y = (p.y + halfH) * scaleY - halfH;

            // B) Nach vorne lehnen
            x += _currentLeanX * (vNorm * vNorm);

            // C) Runde Basis (Luft-Blob, Splat, Ballon & Flummi)
            float u2 = uNorm * uNorm;
            float topMask = Mathf.Clamp01(vCentered);
            float bottomMask = Mathf.Clamp01(-vCentered);

            float roundX = uNorm * (1f + topMask * roundTopExpand - bottomMask * 0.08f);
            float roundY = vCentered
                         + bottomMask * u2 * bottomCornerLift
                         - Mathf.Sign(vCentered) * (1f - u2) * poleFlatten;

            Vector2 unitCircle = new Vector2(roundX, roundY);

            if (softBlobBlend > 0.001f)
            {
                Vector2 blobPos = unitCircle * (avgRadius * 0.96f);
                float blobX = blobPos.x * (scaleX + bulge * 0.6f);
                float blobY = (blobPos.y + halfH) * scaleY - halfH;

                x = Mathf.Lerp(x, blobX, softBlobBlend);
                y = Mathf.Lerp(y, blobY, softBlobBlend);
            }

            if (_currentFloatBlend > 0.001f)
            {
                Vector2 balloonPos = unitCircle * (avgRadius * balloonRoundness);
                balloonPos.x *= Mathf.Lerp(1f, scaleX, 0.55f);
                balloonPos.y = (balloonPos.y + halfH) * Mathf.Lerp(1f, scaleY, 0.55f) - halfH;
                balloonPos.x += _currentLeanX * 0.5f;

                x = Mathf.Lerp(x, balloonPos.x, _currentFloatBlend);
                y = Mathf.Lerp(y, balloonPos.y, _currentFloatBlend);
            }

            if (_currentBallBlend > 0.001f)
            {
                Vector2 ballPos = unitCircle * (avgRadius * ballRadiusMultiplier);
                x = Mathf.Lerp(x, ballPos.x, _currentBallBlend);
                y = Mathf.Lerp(y, ballPos.y, _currentBallBlend);
            }

            Vector3 finalLocalPos = new Vector3(x * _currentScaleMult, y * _currentScaleMult, 0f);

            // D) Direkte Mesh-Peitsche: zieht die Angriffsseite als schwingenden Tentakel heraus
            if (hasMeshWhip)
            {
                Vector2 local2D = new Vector2(finalLocalPos.x, finalLocalPos.y);
                float along = Vector2.Dot(local2D, localWhipDir);
                float across = Vector2.Dot(local2D, localWhipPerp);

                float dirExtent = Mathf.Abs(localWhipDir.x) * halfW + Mathf.Abs(localWhipDir.y) * halfH;
                float perpExtent = Mathf.Abs(localWhipPerp.x) * halfW + Mathf.Abs(localWhipPerp.y) * halfH;

                if (along > 0f && dirExtent > 0.05f)
                {
                    float tAlong = Mathf.Clamp01(along / (dirExtent * _currentScaleMult));
                    float tAcross = Mathf.Abs(across) / Mathf.Max(0.05f, perpExtent * _currentScaleMult);

                    // Nur der mittlere Bereich der Angriffsseite zieht sich als Peitsche raus
                    float widthMask = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(tAcross / whipWidthFocus));
                    float stretchCurve = Mathf.Pow(tAlong, 2.2f) * widthMask;

                    if (stretchCurve > 0.001f)
                    {
                        float extraDist = Mathf.Max(0f, whipLength - dirExtent * _currentScaleMult) * stretchCurve;
                        float wave = Mathf.Sin(stretchCurve * Mathf.PI * 2.2f - whipWavePhase)
                                   * activeWaveAmp
                                   * Mathf.Sin(stretchCurve * Mathf.PI);

                        local2D += localWhipDir * extraDist;
                        local2D += localWhipPerp * wave;
                        // Zur Spitze hin verjüngen
                        local2D -= localWhipPerp * (across * stretchCurve * whipTipPinch);

                        finalLocalPos.x = local2D.x;
                        finalLocalPos.y = local2D.y;
                    }
                }
            }

            // E) 90°-Schmiegen um Außen-Ecken
            if (_cornerWrapBlend > 0.001f && !isBallMode && !isFloating)
            {
                float s = (x * _currentScaleMult) * sideSign + cornerShift;
                float h = Mathf.Max(0f, (y + halfH) * _currentScaleMult);

                Vector2 surfacePoint = s < 0f
                    ? _lastCornerVertex + _lastNormalB * s
                    : _lastCornerVertex - _lastNormalA * s;

                float rawBlend = Mathf.Clamp01((s + cornerRoundRadius) / (2f * cornerRoundRadius));
                float smoothBlend = Mathf.SmoothStep(0f, 1f, rawBlend);
                Vector2 smoothNormal = Vector2.Lerp(_lastNormalA, _lastNormalB, smoothBlend).normalized;

                Vector2 worldPos = surfacePoint + smoothNormal * h;
                Vector3 wrappedLocalPos = transform.InverseTransformPoint(new Vector3(worldPos.x, worldPos.y, transform.position.z));
                wrappedLocalPos.z = 0f;

                finalLocalPos = Vector3.Lerp(finalLocalPos, wrappedLocalPos, _cornerWrapBlend);
            }

            // F) 90°-Falten in Innen-Ecken
            if (_innerActiveBlend > 0.001f && _cornerWrapBlend < 0.5f && !isBallMode && !isFloating)
            {
                Vector3 worldPos3 = transform.TransformPoint(finalLocalPos);
                Vector2 rel = new Vector2(worldPos3.x, worldPos3.y) - _lastInnerVertex;

                float d1 = Vector2.Dot(rel, _lastInnerNormalA);
                float d2 = Vector2.Dot(rel, _lastInnerNormalB);

                float bottomWeight = (1f - vNorm) * (1f - vNorm);
                float centerWeight = 1f - Mathf.Abs(uNorm) * 0.45f;
                float pull = innerCornerPull * _innerPullBlend * bottomWeight * centerWeight;
                d1 -= pull;
                d2 -= pull;

                float pen1 = Mathf.Max(0f, -d1);
                float pen2 = Mathf.Max(0f, -d2);
                d1 = Mathf.Max(0f, d1) + Mathf.Max(0f, pen2 - pen1) * innerCornerSlide;
                d2 = Mathf.Max(0f, d2) + Mathf.Max(0f, pen1 - pen2) * innerCornerSlide;

                Vector2 foldedWorld = _lastInnerVertex + _lastInnerNormalA * d1 + _lastInnerNormalB * d2;
                Vector3 foldedLocal = transform.InverseTransformPoint(new Vector3(foldedWorld.x, foldedWorld.y, transform.position.z));
                foldedLocal.z = 0f;

                finalLocalPos = Vector3.Lerp(finalLocalPos, foldedLocal, _innerActiveBlend);
            }

            _deformedVertices[i] = finalLocalPos;
        }

        _mesh.vertices = _deformedVertices;
        _mesh.RecalculateBounds();
    }
}