using UnityEngine;

public class SlimeGrappleVisual : MonoBehaviour
{
    [Header("Optik (Prototyp)")]
    [SerializeField] private Color grappleColor = new Color(1f, 0.45f, 0.72f, 0.95f);
    [SerializeField] private float startWidth = 0.16f;
    [SerializeField] private float endWidth = 0.08f;
    [SerializeField] private int sortingOrder = 4;

    private LineRenderer lineRenderer;

    private void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer == null)
            lineRenderer = gameObject.AddComponent<LineRenderer>();

        lineRenderer.positionCount = 2;
        lineRenderer.useWorldSpace = true;
        lineRenderer.startWidth = startWidth;
        lineRenderer.endWidth = endWidth;
        lineRenderer.numCapVertices = 6;
        lineRenderer.sortingOrder = sortingOrder;

        if (lineRenderer.sharedMaterial == null)
        {
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
                lineRenderer.material = new Material(spriteShader);
        }

        lineRenderer.startColor = grappleColor;
        lineRenderer.endColor = grappleColor;
        lineRenderer.enabled = false;
    }

    public void Show(Vector2 startPos, Vector2 tipPos)
    {
        if (lineRenderer == null) return;
        lineRenderer.enabled = true;
        UpdateLine(startPos, tipPos);
    }

    public void UpdateLine(Vector2 startPos, Vector2 tipPos)
    {
        if (lineRenderer == null || !lineRenderer.enabled) return;
        lineRenderer.SetPosition(0, new Vector3(startPos.x, startPos.y, 0f));
        lineRenderer.SetPosition(1, new Vector3(tipPos.x, tipPos.y, 0f));
    }

    public void Hide()
    {
        if (lineRenderer != null)
            lineRenderer.enabled = false;
    }
}