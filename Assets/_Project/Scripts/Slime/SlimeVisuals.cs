using UnityEngine;

public class SlimeVisuals : MonoBehaviour
{
    private SlimeMotor motor;
    private SlimeAbilities abilities;
    private Transform visualTransform;
    private SlimeData data;
    private SpriteRenderer visualRenderer;

    private Color defaultSpriteColor = Color.white;
    private Vector3 defaultVisualScale = Vector3.one;
    private Vector2 currentScaleDeform = Vector2.one;
    private float currentBalloonScale = 1f;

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
            defaultSpriteColor = visualRenderer.color;
    }

    public void ResetVisuals()
    {
        if (visualRenderer != null) visualRenderer.color = defaultSpriteColor;
        if (visualTransform != null) visualTransform.localScale = defaultVisualScale;
        currentScaleDeform = Vector2.one;
        currentBalloonScale = 1f;
    }

    public void ApplySquashAndStretch(float scaleX, float scaleY)
    {
        if (data != null && !data.enableSquashAndStretch) return;
        currentScaleDeform = new Vector2(scaleX, scaleY);
    }

    public void UpdateVisuals(float invincibilityTimer)
    {
        transform.rotation = Quaternion.identity;
        UpdateInvincibilityBlink(invincibilityTimer);

        if (visualTransform == null || motor == null || motor.BoxCollider == null) return;

        Vector2 desiredVisualNormal = motor.TargetSurfaceNormal;
        bool isFloating = abilities != null && abilities.IsBalloonFloating;

        if (isFloating)
            desiredVisualNormal = Vector2.up;
        else if (motor.IsOnOuterCorner)
            desiredVisualNormal = motor.EffectiveSurfaceNormal;
        else if (motor.IsInInnerCornerPocket && motor.InnerCornerAdjacentNormal.sqrMagnitude > 0.1f)
            desiredVisualNormal = (motor.CurrentSurfaceNormal + motor.InnerCornerAdjacentNormal * 0.75f).normalized;

        float targetAngle = Mathf.Atan2(desiredVisualNormal.y, desiredVisualNormal.x) * Mathf.Rad2Deg - 90f;
        Quaternion targetRot = Quaternion.Euler(0f, 0f, targetAngle);
        float rotSpeed = (data != null && data.alignRotationSpeed > 0f) ? data.alignRotationSpeed : 680f;
        visualTransform.rotation = Quaternion.RotateTowards(visualTransform.rotation, targetRot, rotSpeed * Time.deltaTime);

        float halfColHeight = motor.BoxCollider.size.y * 0.5f;
        Vector2 targetOffset = (Vector2)motor.BoxCollider.offset - desiredVisualNormal * (halfColHeight - 0.26f);
        visualTransform.localPosition = Vector2.MoveTowards(visualTransform.localPosition, targetOffset, 20f * Time.deltaTime);

        float recovery = (data != null && data.squashRecoverySpeed > 0f) ? data.squashRecoverySpeed : 12f;
        currentScaleDeform = Vector2.MoveTowards(currentScaleDeform, Vector2.one, recovery * Time.deltaTime);

        float targetBalloon = 1f;
        if (isFloating)
        {
            float baseInflate = (data != null && data.balloonScaleMultiplier > 1f) ? data.balloonScaleMultiplier : 1.35f;
            targetBalloon = baseInflate + Mathf.Sin(Time.time * 14f) * 0.035f;
        }

        currentBalloonScale = Mathf.MoveTowards(currentBalloonScale, targetBalloon, (isFloating ? 10f : 14f) * Time.deltaTime);

        visualTransform.localScale = new Vector3(
            defaultVisualScale.x * currentScaleDeform.x * currentBalloonScale,
            defaultVisualScale.y * currentScaleDeform.y * currentBalloonScale,
            defaultVisualScale.z
        );
    }

    private void UpdateInvincibilityBlink(float invincibilityTimer)
    {
        if (visualRenderer == null) return;
        visualRenderer.color = invincibilityTimer <= 0f
            ? defaultSpriteColor
            : Color.Lerp(defaultSpriteColor, new Color(1f, 0.2f, 0.2f, 0.45f), Mathf.PingPong(Time.time * 18f, 1f));
    }
}