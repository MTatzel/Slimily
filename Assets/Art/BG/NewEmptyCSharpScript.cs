using UnityEngine;

public class ParallaxLayer : MonoBehaviour
{
    [Tooltip("0 = bewegt sich gar nicht (unendlich weit weg), 1 = bewegt sich wie der Vordergrund")]
    [Range(0f, 1f)]
    [SerializeField] private float parallaxFactor = 0.2f;

    [SerializeField] private bool applyVerticalParallax = false;
    [Range(0f, 1f)]
    [SerializeField] private float verticalFactor = 0.05f;

    private Transform cam;
    private Vector3 lastCamPos;

    private void Start()
    {
        if (Camera.main != null)
        {
            cam = Camera.main.transform;
            lastCamPos = cam.position;
        }
    }

    private void LateUpdate()
    {
        if (cam == null) return;

        Vector3 delta = cam.position - lastCamPos;

        // 1f - parallaxFactor: Bei kleinem Wert folgt das Objekt der Kamera fast komplett (wirkt weit entfernt)
        float moveX = delta.x * (1f - parallaxFactor);
        float moveY = applyVerticalParallax ? delta.y * (1f - verticalFactor) : 0f;

        transform.position += new Vector3(moveX, moveY, 0f);
        lastCamPos = cam.position;
    }
}