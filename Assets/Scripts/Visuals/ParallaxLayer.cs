using UnityEngine;

public class ParallaxLayer : MonoBehaviour
{
    [Header("Referenz (leer lassen = automatisch Main Camera)")]
    [SerializeField] private Transform cameraTransform;

    [Header("Parallax-Stärke (0 = klebt an der Kamera, 1 = steht fest in der Welt)")]
    [Tooltip("Typische Werte: Himmel 0.05 | Ferne Bäume 0.25 | Nahe Bäume 0.55 | Vordergrund 1.15")]
    [SerializeField] private Vector2 parallaxFactor = new Vector2(0.3f, 0.1f);

    [Header("Endlos-Kacheln (Horizontal)")]
    [Tooltip("Aktivieren, wenn das Sprite links/rechts nahtlos wiederholt werden soll (SpriteRenderer Draw Mode: Tiled).")]
    [SerializeField] private bool infiniteHorizontal = true;

    private Vector3 startPosition;
    private Vector3 startCameraPosition;
    private float textureUnitSizeX;

    private void Start()
    {
        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        CacheSpriteWidth();
        ResetOrigin();
    }

    private void CacheSpriteWidth()
    {
        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;

        Sprite sprite = sr.sprite;
        Texture2D tex = sprite.texture;
        textureUnitSizeX = (tex.width / sprite.pixelsPerUnit) * transform.localScale.x;
    }

    /// <summary>
    /// Optional aufrufen, wenn der Spieler in einen neuen Micro-Raum teleportiert wird.
    /// </summary>
    public void ResetOrigin()
    {
        if (cameraTransform == null) return;
        startPosition = transform.position;
        startCameraPosition = cameraTransform.position;
    }

    private void LateUpdate()
    {
        if (cameraTransform == null) return;

        Vector3 camDelta = cameraTransform.position - startCameraPosition;

        // 1 - factor: Bei 0 bewegt sich der Layer 1:1 mit der Kamera (Himmel),
        // bei 1 bleibt er an seiner Weltposition (wie die Tilemap),
        // bei >1 zieht er im Vordergrund schneller vorbei.
        float moveX = camDelta.x * (1f - parallaxFactor.x);
        float moveY = camDelta.y * (1f - parallaxFactor.y);

        transform.position = new Vector3(
            startPosition.x + moveX,
            startPosition.y + moveY,
            startPosition.z
        );

        if (infiniteHorizontal && textureUnitSizeX > 0.01f)
        {
            float relativeCamX = cameraTransform.position.x - transform.position.x;
            if (Mathf.Abs(relativeCamX) >= textureUnitSizeX)
            {
                float offsetX = relativeCamX % textureUnitSizeX;
                startPosition.x = cameraTransform.position.x - offsetX - moveX;
            }
        }
    }
}