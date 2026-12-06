using UnityEngine;

public class SlimeVisuals : MonoBehaviour
{
    private SlimeMotor motor;
    private SlimeAbilities abilities;
    private Transform visualTransform;
    private SlimeData data;
    private SpriteRenderer visualRenderer;

    private Sprite defaultSprite;
    private Sprite fallbackBallSprite;
    private Color defaultSpriteColor = Color.white;
    private Vector3 defaultVisualScale = Vector3.one;
    private Vector2 currentScaleDeform = Vector2.one;
    private float currentModeScale = 1f;
    private float currentBallRollAngle = 0f;

    public void Initialize(SlimeMotor slimeMotor, SlimeAbilities slimeAbilities, Transform targetVisualTransform, SlimeData slimeData)
    {
        motor = slimeMotor;
        abilities = slimeAbilities;
        visualTransform = targetVisualTransform;
        data = slimeData;

        if (visualTransform != null)
        {
            defaultVisualScale = visualTransform.localScale;
            visualRenderer = visualTransform.GetComponentInChildren<SpriteRenderer>();
        }
        if (visualRenderer == null)
            visualRenderer = GetComponentInChildren<SpriteRenderer>();
        if (visualRenderer != null)
        {
            defaultSprite = visualRenderer.sprite;
            defaultSpriteColor = visualRenderer.color;
        }
    }

    public void ResetVisuals()
    {
        if (visualRenderer != null)
        {
            visualRenderer.sprite = defaultSprite;
            visualRenderer.color = defaultSpriteColor;
        }
        if (visualTransform != null) visualTransform.localScale = defaultVisualScale;
        currentScaleDeform = Vector2.one;
        currentModeScale = 1f;
        currentBallRollAngle = 0f;
    }

    public void ApplySquashAndStretch(float scaleX, float scaleY)
    {
        if (data != null && !data.enableSquashAndStretch) return;
        currentScaleDeform = new Vector2(scaleX, scaleY);
    }

    public void UpdateVisuals(float invincibilityTimer)
    {
        transform.rotation = Quaternion.identity;
        UpdateSpriteAndColor(invincibilityTimer);

        if (visualTransform == null || motor == null || motor.BoxCollider == null) return;

        bool isFloating = abilities != null && abilities.IsBalloonFloating;
        bool isBall = abilities != null && abilities.IsBallMode;

        if (isBall)
        {
            // Kontinuierliche Roll-Drehung anhand der Geschwindigkeit
            float spinRate = (data != null && data.ballRollRotationSpeed > 0f) ? data.ballRollRotationSpeed : 65f;
            currentBallRollAngle -= motor.Velocity.x * spinRate * Time.deltaTime;
            visualTransform.rotation = Quaternion.Euler(0f, 0f, currentBallRollAngle);
            visualTransform.localPosition = Vector2.MoveTowards(visualTransform.localPosition, motor.BoxCollider.offset, 20f * Time.deltaTime);
        }
        else
        {
            Vector2 desiredVisualNormal = motor.TargetSurfaceNormal;
            if (isFloating)
                desiredVisualNormal = Vector2.up;
            else if (motor.IsOnOuterCorner)
                desiredVisualNormal = motor.EffectiveSurfaceNormal;
            else if (motor.IsInInnerCornerPocket && motor.InnerCornerAdjacentNormal.sqrMagnitude > 0.1f)
                desiredVisualNormal = (motor.CurrentSurfaceNormal + motor.InnerCornerAdjacentNormal * 0.75f).normalized;

            float targetAngle = Mathf.Atan2(desiredVisualNormal.y, desiredVisualNormal.x) * Mathf.Rad2Deg - 90f;
            Quaternion targetRot = Quaternion.Euler(0f, 0f, targetAngle);
            float rotSpeed = (data != null && data.alignRotationSpeed > 0f) ? data.alignRotationSpeed : 580f;
            visualTransform.rotation = Quaternion.RotateTowards(visualTransform.rotation, targetRot, rotSpeed * Time.deltaTime);

            float halfColHeight = motor.BoxCollider.size.y * 0.5f;
            Vector2 targetOffset = (Vector2)motor.BoxCollider.offset - desiredVisualNormal * (halfColHeight - 0.26f);
            visualTransform.localPosition = Vector2.MoveTowards(visualTransform.localPosition, targetOffset, 20f * Time.deltaTime);
        }

        float recovery = (data != null && data.squashRecoverySpeed > 0f) ? data.squashRecoverySpeed : 12f;
        currentScaleDeform = Vector2.MoveTowards(currentScaleDeform, Vector2.one, recovery * Time.deltaTime);

        float targetModeScale = 1f;
        if (isFloating)
        {
            float baseInflate = (data != null && data.balloonScaleMultiplier > 1f) ? data.balloonScaleMultiplier : 1.35f;
            targetModeScale = baseInflate + Mathf.Sin(Time.time * 14f) * 0.035f;
        }
        else if (isBall)
        {
            targetModeScale = (data != null && data.ballModeScaleMultiplier > 0.5f) ? data.ballModeScaleMultiplier : 0.88f;
        }

        currentModeScale = Mathf.MoveTowards(currentModeScale, targetModeScale, 12f * Time.deltaTime);

        visualTransform.localScale = new Vector3(
            defaultVisualScale.x * currentScaleDeform.x * currentModeScale,
            defaultVisualScale.y * currentScaleDeform.y * currentModeScale,
            defaultVisualScale.z
        );
    }

    private void UpdateSpriteAndColor(float invincibilityTimer)
    {
        if (visualRenderer == null) return;

        bool isBall = abilities != null && abilities.IsBallMode;

        if (isBall)
            visualRenderer.sprite = (data != null && data.ballSprite != null) ? data.ballSprite : GetOrCreateFallbackBallSprite();
        else if (defaultSprite != null)
            visualRenderer.sprite = defaultSprite;

        Color baseColor = (isBall && data != null) ? data.ballModeTint : defaultSpriteColor;

        visualRenderer.color = invincibilityTimer <= 0f
            ? baseColor
            : Color.Lerp(baseColor, new Color(1f, 0.2f, 0.2f, 0.45f), Mathf.PingPong(Time.time * 18f, 1f));
    }

    private Sprite GetOrCreateFallbackBallSprite()
    {
        if (fallbackBallSprite != null) return fallbackBallSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float center = (size - 1) * 0.5f;
        float radiusSq = (size * 0.46f) * (size * 0.46f);

        // Kleiner dunklerer Punkt nahe dem Rand, damit man das Rollen sofort sieht
        Vector2 dotCenter = new Vector2(center + size * 0.2f, center + size * 0.14f);
        float dotRadiusSq = (size * 0.09f) * (size * 0.09f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                if ((dx * dx + dy * dy) <= radiusSq)
                {
                    float ddx = x - dotCenter.x;
                    float ddy = y - dotCenter.y;
                    bool isDot = (ddx * ddx + ddy * ddy) <= dotRadiusSq;
                    tex.SetPixel(x, y, isDot ? new Color(0.65f, 0.65f, 0.65f, 1f) : Color.white);
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }

        tex.Apply();
        fallbackBallSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return fallbackBallSprite;
    }
}