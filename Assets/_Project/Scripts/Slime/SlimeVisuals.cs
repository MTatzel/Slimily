using UnityEngine;

public class SlimeVisuals : MonoBehaviour
{
    private SlimeMotor motor;
    private SlimeAbilities abilities;
    private Transform visualTransform;
    private SlimeData data;
    private SlimeMeshDeformer meshDeformer;

    private float currentBallRollAngle = 0f;

    public void Initialize(SlimeMotor slimeMotor, SlimeAbilities slimeAbilities, Transform targetVisualTransform, SlimeData slimeData)
    {
        motor = slimeMotor;
        abilities = slimeAbilities;
        visualTransform = targetVisualTransform;
        data = slimeData;

        if (visualTransform != null)
            meshDeformer = visualTransform.GetComponent<SlimeMeshDeformer>();
        if (meshDeformer == null)
            meshDeformer = GetComponentInChildren<SlimeMeshDeformer>();
    }

    public void ResetVisuals()
    {
        currentBallRollAngle = 0f;
        if (meshDeformer != null)
            meshDeformer.ResetDeformation();
    }

    public void ApplySquashAndStretch(float scaleX, float scaleY)
    {
        if (data != null && !data.enableSquashAndStretch) return;
        if (meshDeformer != null)
            meshDeformer.TriggerSquashStretch(scaleX, scaleY);
    }

    public void UpdateVisuals(float invincibilityTimer)
    {
        transform.rotation = Quaternion.identity;
        if (visualTransform == null || motor == null || motor.BoxCollider == null) return;

        bool isFloating = abilities != null && abilities.IsBalloonFloating;
        bool isBall = abilities != null && abilities.IsBallMode;

        // 1. Rotation & Position an der Oberfläche
        if (isBall)
        {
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
                desiredVisualNormal = (motor.CurrentSurfaceNormal + motor.InnerCornerAdjacentNormal).normalized;

            float targetAngle = Mathf.Atan2(desiredVisualNormal.y, desiredVisualNormal.x) * Mathf.Rad2Deg - 90f;
            Quaternion targetRot = Quaternion.Euler(0f, 0f, targetAngle);
            float rotSpeed = (data != null && data.alignRotationSpeed > 0f) ? data.alignRotationSpeed : 580f;
            visualTransform.rotation = Quaternion.RotateTowards(visualTransform.rotation, targetRot, rotSpeed * Time.deltaTime);

            float halfColHeight = motor.BoxCollider.size.y * 0.5f;
            Vector2 targetOffset = (Vector2)motor.BoxCollider.offset - desiredVisualNormal * (halfColHeight - 0.28f);
            visualTransform.localPosition = Vector2.MoveTowards(visualTransform.localPosition, targetOffset, 20f * Time.deltaTime);
        }

        // 2. Daten inklusive Außen- & Innen-Ecken ans Mesh übergeben
        if (meshDeformer != null)
        {
            float localSpeedX = motor.IsGrounded
                ? motor.Velocity.x
                : visualTransform.InverseTransformDirection(motor.Velocity).x;

            float targetScaleMult = 1f;
            if (isFloating)
            {
                float baseInflate = (data != null && data.balloonScaleMultiplier > 1f) ? data.balloonScaleMultiplier : 1.35f;
                targetScaleMult = baseInflate + Mathf.Sin(Time.time * 14f) * 0.035f;
            }
            else if (isBall)
            {
                targetScaleMult = (data != null && data.ballModeScaleMultiplier > 0.5f) ? data.ballModeScaleMultiplier : 0.88f;
            }

            meshDeformer.UpdateDeformation(
                localSpeedX,
                motor.IsOnOuterCorner,
                motor.OuterCornerVertex,
                motor.OuterCornerNormalA,
                motor.OuterCornerNormalB,
                motor.OuterCornerProgress,
                motor.IsInInnerCornerPocket,
                isBall,
                isFloating,
                targetScaleMult,
                Time.deltaTime
            );

            Color baseColor = (isBall && data != null) ? data.ballModeTint : Color.white;
            Color finalColor = invincibilityTimer <= 0f
                ? baseColor
                : Color.Lerp(baseColor, new Color(1f, 0.2f, 0.2f, 0.45f), Mathf.PingPong(Time.time * 18f, 1f));

            meshDeformer.SetTintColor(finalColor);
        }
    }
}