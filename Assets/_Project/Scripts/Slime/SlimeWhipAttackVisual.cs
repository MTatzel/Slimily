using UnityEngine;

public class SlimeWhipAttackVisual : MonoBehaviour
{
    [Header("Peitschen-Optik")]
    [SerializeField] private int segmentCount = 14;
    [SerializeField] private int sortingOrder = 5;

    private LineRenderer lineRenderer;

    private void Awake()
    {
        // Eigenes Child-Objekt, damit es keinen Konflikt mit dem LineRenderer von SlimeGrappleVisual gibt
        GameObject lineObj = new GameObject("WhipAttackLine");
        lineObj.transform.SetParent(transform, false);

        lineRenderer = lineObj.AddComponent<LineRenderer>();
        lineRenderer.positionCount = segmentCount;
        lineRenderer.useWorldSpace = true;
        lineRenderer.numCapVertices = 6;
        lineRenderer.numCornerVertices = 4;
        lineRenderer.sortingOrder = sortingOrder;

        // Breite Basis -> dünner Schaft -> leichte Tropfen-Spitze
        AnimationCurve widthCurve = new AnimationCurve(
            new Keyframe(0.0f, 0.28f),
            new Keyframe(0.25f, 0.14f),
            new Keyframe(0.75f, 0.08f),
            new Keyframe(0.92f, 0.15f),
            new Keyframe(1.0f, 0.04f)
        );
        lineRenderer.widthCurve = widthCurve;

        Shader spriteShader = Shader.Find("Sprites/Default");
        if (spriteShader != null)
            lineRenderer.material = new Material(spriteShader);

        lineRenderer.enabled = false;
    }

    public void Show(Color color)
    {
        if (lineRenderer == null) return;
        lineRenderer.positionCount = segmentCount;
        lineRenderer.startColor = color;
        lineRenderer.endColor = color;
        lineRenderer.enabled = true;
    }

    public void UpdateWhip(Vector2 origin, Vector2 dir, float currentLength, float waveAmplitude, float wavePhase, float crackStraighten)
    {
        if (lineRenderer == null || !lineRenderer.enabled) return;

        if (lineRenderer.positionCount != segmentCount)
            lineRenderer.positionCount = segmentCount;

        Vector2 perp = new Vector2(-dir.y, dir.x);
        float amp = waveAmplitude * (1f - crackStraighten);

        for (int i = 0; i < segmentCount; i++)
        {
            float t = (float)i / (segmentCount - 1);
            float envelope = Mathf.Sin(t * Mathf.PI);
            float wave = Mathf.Sin(t * Mathf.PI * 2.2f - wavePhase) * amp * envelope;

            Vector2 pos = origin + dir * (currentLength * t) + perp * wave;
            lineRenderer.SetPosition(i, new Vector3(pos.x, pos.y, 0f));
        }
    }

    public void Hide()
    {
        if (lineRenderer != null)
            lineRenderer.enabled = false;
    }
}