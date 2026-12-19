using UnityEngine;

public class SlimeSlashVisual : MonoBehaviour
{
    [Header("Halbkreis-Slash Optik")]
    [SerializeField] private int arcSegments = 20;
    [SerializeField] private float arcAngle = 150f;
    [Range(0.2f, 0.85f)] [SerializeField] private float innerRadiusRatio = 0.45f;
    [SerializeField] private int sortingOrder = 6;

    private GameObject slashObj;
    private Mesh mesh;
    private MeshRenderer meshRenderer;

    private Vector3[] vertices;
    private Color[] colors;
    private int[] triangles;

    private bool isPlaying;
    private float timer;
    private float duration;
    private float outerRadius;
    private Color baseColor;

    private void Awake()
    {
        slashObj = new GameObject("SlimeSlashArc");
        slashObj.transform.SetParent(transform, false);

        MeshFilter mf = slashObj.AddComponent<MeshFilter>();
        meshRenderer = slashObj.AddComponent<MeshRenderer>();

        Shader spriteShader = Shader.Find("Sprites/Default");
        if (spriteShader != null)
            meshRenderer.material = new Material(spriteShader);

        meshRenderer.sortingOrder = sortingOrder;

        mesh = new Mesh { name = "SlimeSlashMesh" };
        mf.mesh = mesh;

        int vertCount = (arcSegments + 1) * 2;
        vertices = new Vector3[vertCount];
        colors = new Color[vertCount];
        triangles = new int[arcSegments * 6];

        int t = 0;
        for (int i = 0; i < arcSegments; i++)
        {
            int root = i * 2;
            triangles[t++] = root;
            triangles[t++] = root + 1;
            triangles[t++] = root + 3;

            triangles[t++] = root;
            triangles[t++] = root + 3;
            triangles[t++] = root + 2;
        }

        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.triangles = triangles;
        meshRenderer.enabled = false;
    }

    public void Play(Vector2 localOffset, Vector2 dir, float radius, float swingDuration, Color color, float flipSign)
    {
        isPlaying = true;
        timer = 0f;
        duration = Mathf.Max(0.05f, swingDuration);
        outerRadius = Mathf.Max(0.4f, radius);
        baseColor = color;

        float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        slashObj.transform.localPosition = new Vector3(localOffset.x, localOffset.y, 0f);
        slashObj.transform.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
        slashObj.transform.localScale = new Vector3(1f, flipSign >= 0f ? 1f : -1f, 1f);

        meshRenderer.enabled = true;
        UpdateMesh(0f);
    }

    public void Hide()
    {
        isPlaying = false;
        if (meshRenderer != null)
            meshRenderer.enabled = false;
    }

    public void Tick(float deltaTime, Vector2 localOffset)
    {
        if (!isPlaying) return;

        slashObj.transform.localPosition = new Vector3(localOffset.x, localOffset.y, 0f);

        timer += deltaTime;
        float progress = Mathf.Clamp01(timer / duration);

        if (progress >= 1f)
        {
            Hide();
            return;
        }

        UpdateMesh(progress);
    }

    private void UpdateMesh(float progress)
    {
        float halfArcRad = (arcAngle * 0.5f) * Mathf.Deg2Rad;
        float innerRadius = outerRadius * innerRadiusRatio;

        // Schnelles Aufziehen (0 -> 0.45), danach zieht der Schweif nach und blendet aus
        float head = Mathf.Clamp01(progress / 0.45f);
        float tail = Mathf.Clamp01((progress - 0.25f) / 0.75f);
        float globalFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((progress - 0.45f) / 0.55f));

        for (int i = 0; i <= arcSegments; i++)
        {
            float u = (float)i / arcSegments;
            // Sichtbares Fenster entlang des Bogens
            float uClamped = Mathf.Lerp(tail, head, u);
            float angle = Mathf.Lerp(-halfArcRad, halfArcRad, uClamped);

            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            // Sichel-Form: an beiden Enden spitz, in der Mitte dick
            float crescent = Mathf.Sin(u * Mathf.PI);
            float rOuter = outerRadius;
            float rInner = Mathf.Lerp(outerRadius, innerRadius, crescent);

            int vIdx = i * 2;
            vertices[vIdx] = new Vector3(cos * rInner, sin * rInner, 0f);
            vertices[vIdx + 1] = new Vector3(cos * rOuter, sin * rOuter, 0f);

            // Außenkante hell & knackig, Innenkante weich auslaufend
            float outerAlpha = baseColor.a * globalFade * Mathf.Clamp01(crescent * 1.6f);
            float innerAlpha = outerAlpha * 0.12f;

            Color outerCol = Color.Lerp(baseColor, Color.white, 0.35f);
            outerCol.a = outerAlpha;

            Color innerCol = baseColor;
            innerCol.a = innerAlpha;

            colors[vIdx] = innerCol;
            colors[vIdx + 1] = outerCol;
        }

        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.RecalculateBounds();
    }
}