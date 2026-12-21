using UnityEngine;

public class SlimeEyes : MonoBehaviour
{
    [Header("Augen-Setup")]
    [SerializeField] private Vector2 eyeOffset = new Vector2(0f, 0.06f);
    [SerializeField] private float eyeSpacing = 0.22f;
    [SerializeField] private float eyeScale = 0.13f;
    [SerializeField] private Color eyeColor = new Color(0.18f, 0.04f, 0.12f, 1f);
    [SerializeField] private int sortingOrder = 15;

    [Header("Animation & Blick")]
    [SerializeField] private float lookLeadAmount = 0.06f;
    [SerializeField] private float lookSmoothSpeed = 10f;
    [SerializeField] private float blinkIntervalMin = 3.0f;
    [SerializeField] private float blinkIntervalMax = 6.5f;
    [SerializeField] private float blinkDuration = 0.13f;

    private SlimeController controller;
    private Transform visualParent;

    private Transform eyeLeft;
    private Transform eyeRight;
    private SpriteRenderer srLeft;
    private SpriteRenderer srRight;

    private Vector2 currentLookOffset;
    private float blinkTimer;
    private float nextBlinkTime;
    private bool isBlinking;

    private Vector3 baseScaleLeft;
    private Vector3 baseScaleRight;

    private void Start()
    {
        controller = GetComponentInParent<SlimeController>();
        visualParent = controller != null ? controller.Visuals.transform : transform;

        GenerateProceduralEyes();
        ScheduleNextBlink();
    }

    private void GenerateProceduralEyes()
    {
        Sprite eyeSprite = CreateEyeSprite();

        GameObject leftObj = new GameObject("Eye_Left");
        leftObj.transform.SetParent(visualParent, false);
        leftObj.transform.localPosition = new Vector3(-eyeSpacing * 0.5f + eyeOffset.x, eyeOffset.y, -0.05f);
        srLeft = leftObj.AddComponent<SpriteRenderer>();
        srLeft.sprite = eyeSprite;
        srLeft.sortingOrder = sortingOrder;
        eyeLeft = leftObj.transform;

        GameObject rightObj = new GameObject("Eye_Right");
        rightObj.transform.SetParent(visualParent, false);
        rightObj.transform.localPosition = new Vector3(eyeSpacing * 0.5f + eyeOffset.x, eyeOffset.y, -0.05f);
        srRight = rightObj.AddComponent<SpriteRenderer>();
        srRight.sprite = eyeSprite;
        srRight.sortingOrder = sortingOrder;
        eyeRight = rightObj.transform;

        baseScaleLeft = new Vector3(eyeScale, eyeScale, 1f);
        baseScaleRight = new Vector3(eyeScale, eyeScale, 1f);

        eyeLeft.localScale = baseScaleLeft;
        eyeRight.localScale = baseScaleRight;
    }

    private void Update()
    {
        if (controller == null) return;

        // 1. Blickrichtung (Folgt Bewegung oder Zielen)
        Vector2 targetLook = Vector2.zero;
        if (controller.Input.RawAimInput.sqrMagnitude > 0.04f)
        {
            targetLook = controller.Input.RawAimInput.normalized * lookLeadAmount;
        }
        else if (Mathf.Abs(controller.Motor.Velocity.x) > 0.1f)
        {
            targetLook = new Vector2(Mathf.Sign(controller.Motor.Velocity.x) * lookLeadAmount, 0f);
        }
        else
        {
            float facingX = controller.Abilities.LastFacingDirection.x;
            targetLook = new Vector2((facingX >= 0f ? 1f : -1f) * (lookLeadAmount * 0.5f), -0.01f);
        }

        currentLookOffset = Vector2.Lerp(currentLookOffset, targetLook, Time.deltaTime * lookSmoothSpeed);

        Vector3 leftTargetPos = new Vector3(-eyeSpacing * 0.5f + eyeOffset.x + currentLookOffset.x, eyeOffset.y + currentLookOffset.y, -0.05f);
        Vector3 rightTargetPos = new Vector3(eyeSpacing * 0.5f + eyeOffset.x + currentLookOffset.x, eyeOffset.y + currentLookOffset.y, -0.05f);

        eyeLeft.localPosition = leftTargetPos;
        eyeRight.localPosition = rightTargetPos;

        // 2. Blinzeln & Angriffs-Kneifen
        bool isAttacking = controller.AttackController != null && (controller.AttackController.IsActive || controller.AttackController.IsPulling);

        if (isAttacking)
        {
            // Beim Angriff Augen entschlossen zusammenkneifen (schmale Schlitze)
            eyeLeft.localScale = Vector3.Lerp(eyeLeft.localScale, new Vector3(eyeScale * 1.3f, eyeScale * 0.15f, 1f), Time.deltaTime * 24f);
            eyeRight.localScale = Vector3.Lerp(eyeRight.localScale, new Vector3(eyeScale * 1.3f, eyeScale * 0.15f, 1f), Time.deltaTime * 24f);
        }
        else
        {
            blinkTimer += Time.deltaTime;
            if (!isBlinking && blinkTimer >= nextBlinkTime)
            {
                isBlinking = true;
                blinkTimer = 0f;
            }

            if (isBlinking)
            {
                float t = blinkTimer / blinkDuration;
                if (t >= 1f)
                {
                    isBlinking = false;
                    ScheduleNextBlink();
                }
                else
                {
                    // Kurzes Zu- und Aufblinzeln
                    float scaleY = Mathf.Abs(Mathf.Sin(t * Mathf.PI)) < 0.5f ? 0.05f : 1f;
                    eyeLeft.localScale = new Vector3(eyeScale, eyeScale * (1f - Mathf.Sin(t * Mathf.PI) * 0.95f), 1f);
                    eyeRight.localScale = new Vector3(eyeScale, eyeScale * (1f - Mathf.Sin(t * Mathf.PI) * 0.95f), 1f);
                }
            }
            else
            {
                eyeLeft.localScale = Vector3.Lerp(eyeLeft.localScale, baseScaleLeft, Time.deltaTime * 12f);
                eyeRight.localScale = Vector3.Lerp(eyeRight.localScale, baseScaleRight, Time.deltaTime * 12f);
            }
        }
    }

    private void ScheduleNextBlink()
    {
        blinkTimer = 0f;
        nextBlinkTime = Random.Range(blinkIntervalMin, blinkIntervalMax);
    }

    private Sprite CreateEyeSprite()
    {
        const int size = 48;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        float r = size * 0.42f;
        Vector2 glintCenter = center + new Vector2(size * 0.14f, size * 0.14f);
        float glintR = size * 0.11f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x, y);
                float distToCenter = Vector2.Distance(p, center);
                float distToGlint = Vector2.Distance(p, glintCenter);

                if (distToGlint < glintR)
                {
                    float a = smoothstep(glintR, glintR - 0.75f, distToGlint);
                    tex.SetPixel(x, y, Color.Lerp(eyeColor, Color.white, a));
                }
                else if (distToCenter < r)
                {
                    float a = smoothstep(r, r - 0.75f, distToCenter);
                    Color col = eyeColor;
                    col.a *= a;
                    tex.SetPixel(x, y, col);
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    private float smoothstep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}