using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SlimeMeshDeformer : MonoBehaviour
{
    [Header("Größe & Gitter-Auflösung")]
    [SerializeField] private float width = 0.85f;
    [SerializeField] private float height = 0.65f;
    [SerializeField] private int gridX = 18;   // Feineres Gitter für weiche 90°-Kurven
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

    [Header("Ballon-Schweben & Flummi-Kugel")]
    [Tooltip("0 = gar kein Lehnen beim Schweben, 0.15 = ganz leichtes Mitschwingen")]
    [Range(0f, 0.5f)] [SerializeField] private float floatLeanMultiplier = 0.12f;
    [Range(0.5f, 1.3f)] [SerializeField] private float balloonRoundness = 0.92f;
    [Range(0.8f, 1.5f)] [SerializeField] private float ballRadiusMultiplier = 1.15f;
    [Tooltip("Zieht die schmalere Oberseite der Kuppel-Grafik rund")]
    [Range(0f, 0.5f)] [SerializeField] private float roundTopExpand = 0.22f;
    [Tooltip("Hebt die unteren Ecken leicht an, damit der Boden rund wird")]
    [Range(0f, 0.4f)] [SerializeField] private float bottomCornerLift = 0.16f;
    [Tooltip("Flacht die Mitte oben & unten leicht ab (gegen Spitzen)")]
    [Range(0f, 0.25f)] [SerializeField] private float poleFlatten = 0.08f;

    [Header("Bewegung, Außen- & Innen-Ecken")]
    [SerializeField] private float idleBreathSpeed = 3.2f;
    [SerializeField] private float idleBreathAmount = 0.04f;
    [SerializeField] private float cornerRoundRadius = 0.18f;
    [Tooltip("Wie stark sich die Seiten in einer 90°-Innen-Ecke an Wand & Boden schmiegen")]
    [Range(0f, 0.5f)] [SerializeField] private float innerCornerFill = 0.30f;
    [Tooltip("Zieht die untere Mitte leicht in die 90°-Ecke hinein")]
    [Range(0f, 0.25f)] [SerializeField] private float innerCornerTipPull = 0.10f;

    private Mesh _mesh;
    private MeshRenderer _meshRenderer;
    private MaterialPropertyBlock _propBlock;

    private Vector3[] _baseVertices;
    private Vector3[] _deformedVertices;

    private float _currentStretch = 0f;
    private float _stretchVelocity = 0f;

    private float _currentLeanX = 0f;
    private float _leanVelocityX = 0f;

    // Außen-Ecken-Status (geglättet)
    private bool _wasOnOuterCorner = false;
    private float _cornerWrapBlend = 0f;
    private Vector2 _lastCornerVertex;
    private Vector2 _lastNormalA = Vector2.up;
    private Vector2 _lastNormalB = Vector2.right;
    private float _smoothedCornerProgress = 0.5f;

    // Innen-Ecken-Status
    private float _innerCornerBlend = 0f;

    private float _currentBallBlend = 0f;
    private float _currentFloatBlend = 0f;
    private float _currentScaleMult = 1f;

    private static readonly int ColorPropId = Shader.PropertyToID("_Color");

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
        _currentStretch = Mathf.Clamp(_currentStretch + targetImpulse * 0.75f, -0.55f, 0.55f);
        _stretchVelocity += targetImpulse * 11f;
    }

    public void ResetDeformation()
    {
        _currentStretch = 0f;
        _stretchVelocity = 0f;
        _currentLeanX = 0f;
        _leanVelocityX = 0f;
        _wasOnOuterCorner = false;
        _cornerWrapBlend = 0f;
        _innerCornerBlend = 0f;
        _currentBallBlend = 0f;
        _currentFloatBlend = 0f;
        _currentScaleMult = 1f;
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
        bool isOnOuterCorner,
        Vector2 cornerVertex,
        Vector2 cornerNormalA,
        Vector2 cornerNormalB,
        float cornerProgress,
        bool isInInnerCorner,
        bool isBallMode,
        bool isFloating,
        float targetScaleMult,
        float deltaTime)
    {
        if (_mesh == null || deltaTime <= 0.0001f) return;

        // 1. Vertikale Pudding-Feder
        float stretchForce = -stretchStiffness * _currentStretch - stretchDamping * _stretchVelocity;
        _stretchVelocity += stretchForce * deltaTime;
        _currentStretch += _stretchVelocity * deltaTime;

        // 2. Horizontale Feder
        float leanFactor = isBallMode ? 0f : (isFloating ? floatLeanMultiplier : 1f);
        float targetLean = Mathf.Clamp(localMoveSpeedX * forwardLeanAmount * leanFactor, -maxForwardLean, maxForwardLean);
        float leanForce = leanStiffness * (targetLean - _currentLeanX) - leanDamping * _leanVelocityX;
        _leanVelocityX += leanForce * deltaTime;
        _currentLeanX += _leanVelocityX * deltaTime;

        // 3. Außen-Ecken-Übergang weich glätten (verhindert Sprünge zwischen FixedUpdate-Ticks)
        if (isOnOuterCorner && !isBallMode && !isFloating)
        {
            float clampedProg = Mathf.Clamp01(cornerProgress);
            if (!_wasOnOuterCorner)
                _smoothedCornerProgress = clampedProg; // Beim ersten Frame sauber übernehmen
            else
                _smoothedCornerProgress = Mathf.Lerp(_smoothedCornerProgress, clampedProg, 28f * deltaTime);

            _lastCornerVertex = cornerVertex;
            _lastNormalA = cornerNormalA.normalized;
            _lastNormalB = cornerNormalB.normalized;
            _cornerWrapBlend = Mathf.MoveTowards(_cornerWrapBlend, 1f, 14f * deltaTime);
            _wasOnOuterCorner = true;
        }
        else
        {
            _cornerWrapBlend = Mathf.MoveTowards(_cornerWrapBlend, 0f, 14f * deltaTime);
            _wasOnOuterCorner = false;
        }

        // 4. Innen-Ecken-, Flummi- & Ballon-Übergänge
        float targetInner = (isInInnerCorner && !isBallMode && !isFloating) ? 1f : 0f;
        _innerCornerBlend = Mathf.MoveTowards(_innerCornerBlend, targetInner, 14f * deltaTime);
        _currentBallBlend = Mathf.MoveTowards(_currentBallBlend, isBallMode ? 1f : 0f, 12f * deltaTime);
        _currentFloatBlend = Mathf.MoveTowards(_currentFloatBlend, isFloating ? 1f : 0f, 10f * deltaTime);
        _currentScaleMult = Mathf.MoveTowards(_currentScaleMult, targetScaleMult, 12f * deltaTime);

        // 5. Vertices berechnen
        float breath = (isBallMode || isFloating) ? 0f : Mathf.Sin(Time.time * idleBreathSpeed) * idleBreathAmount;
        float totalStretch = Mathf.Clamp(_currentStretch + breath, -0.55f, 0.55f);

        float scaleY = 1f + totalStretch;
        float scaleX = 1f - totalStretch * 0.85f;
        float halfH = height * 0.5f;
        float halfW = width * 0.5f;
        float avgRadius = (halfW + halfH) * 0.5f;

        Vector2 tangentA = new Vector2(_lastNormalA.y, -_lastNormalA.x);
        float sideSign = Vector2.Dot(tangentA, _lastNormalB) >= 0f ? 1f : -1f;
        float cornerShift = (_smoothedCornerProgress - 0.5f) * (width * 0.72f);

        for (int i = 0; i < _baseVertices.Length; i++)
        {
            Vector3 p = _baseVertices[i];

            float uNorm = p.x / halfW;             // -1 bis 1
            float vNorm = (p.y / height) + 0.5f;   //  0 (unten) bis 1 (oben)
            float vCentered = (vNorm - 0.5f) * 2f; // -1 bis 1

            // A) Normale Boden-/Bewegungsform
            float bellyCurve = Mathf.Sin(vNorm * Mathf.PI);
            float bulge = -totalStretch * bellyBulgeStrength * bellyCurve;

            float x = p.x * (Mathf.Lerp(1f, scaleX, vNorm) + bulge);
            float y = (p.y + halfH) * scaleY - halfH;

            // B) Nach vorne lehnen
            x += _currentLeanX * (vNorm * vNorm);

            // C) 90°-Innen-Ecke ausfüllen (V-Form an der Unterseite)
            if (_innerCornerBlend > 0.001f)
            {
                float absU = Mathf.Abs(uNorm);
                float vLift = absU * innerCornerFill * (1f - vNorm * 0.45f);
                float tipPull = (1f - absU) * (1f - vNorm) * innerCornerTipPull;
                y += (vLift - tipPull) * _innerCornerBlend;
            }

            // D) Saubere runde Basis für Ballon & Flummi
            float u2 = uNorm * uNorm;
            float topMask = Mathf.Clamp01(vCentered);
            float bottomMask = Mathf.Clamp01(-vCentered);

            float roundX = uNorm * (1f + topMask * roundTopExpand - bottomMask * 0.08f);
            float roundY = vCentered
                         + bottomMask * u2 * bottomCornerLift
                         - Mathf.Sign(vCentered) * (1f - u2) * poleFlatten;

            Vector2 unitCircle = new Vector2(roundX, roundY);

            if (_currentFloatBlend > 0.001f)
            {
                Vector2 balloonPos = unitCircle * (avgRadius * balloonRoundness);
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

            // E) 90°-Schmiegen um Außen-Ecken (mit SmoothStep für weiche Übergänge)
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

            _deformedVertices[i] = finalLocalPos;
        }

        _mesh.vertices = _deformedVertices;
        _mesh.RecalculateBounds();
    }
}