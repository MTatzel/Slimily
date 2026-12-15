using UnityEngine;

public class SlimeVisuals : MonoBehaviour
{
    private SlimeMotor motor;
    private SlimeAbilities abilities;
    private Transform visualTransform;
    private SlimeData data;
    private SlimeMeshDeformer meshDeformer;

    private float currentBallRollAngle = 0f;
    private bool wasGrounded = false;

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
        wasGrounded = false;
        if (meshDeformer != null)
            meshDeformer.ResetDeformation();
    }

    public void ApplySquashAndStretch(float scaleX, float scaleY)
    {
        if (data != null && !data.enableSquashAndStretch) return;
        if (meshDeformer != null)
            meshDeformer.TriggerSquashStretch(scaleX, scaleY);
    }

    public void UpdateVisuals(float invincibilityTimer, bool isBlobActive = false)
    {
        transform.rotation = Quaternion.identity;
        if (visualTransform == null || motor == null || motor.BoxCollider == null) return;

        bool isFloating = abilities != null && abilities.IsBalloonFloating;
        bool isBall = abilities != null && abilities.IsBallMode;
        bool isGrounded = motor.IsGrounded;
        bool justLanded = isGrounded && !wasGrounded;

        // Nähe zur 90°-Innen-Ecke (0 = weit weg, 1 = direkt in der Ecke)
        float innerCornerProximity = 0f;
        bool hasInnerCorner = isGrounded && !motor.IsOnOuterCorner && motor.HasInnerCornerVisual;
        if (hasInnerCorner)
        {
            Vector2 colCenter = (Vector2)motor.transform.position + motor.BoxCollider.offset;
            float distToAdjacent = Vector2.Dot(colCenter - motor.InnerCornerVertex, motor.InnerCornerNormalB);
            float halfExtent = motor.GetColliderExtent(motor.InnerCornerNormalB);
            float excessDist = Mathf.Max(0f, distToAdjacent - halfExtent);
            float blendRange = (data != null && data.innerCornerBlendDistance > 0.05f) ? data.innerCornerBlendDistance : 0.45f;
            innerCornerProximity = 1f - Mathf.Clamp01(excessDist / blendRange);
        }

        // 1. Rotation & Position an der Oberfläche
        if (isBall)
        {
            float spinRate = (data != null && data.ballRollRotationSpeed > 0f) ? data.ballRollRotationSpeed : 65f;
            currentBallRollAngle -= motor.Velocity.x * spinRate * Time.deltaTime;
            visualTransform.rotation = Quaternion.Euler(0f, 0f, currentBallRollAngle);
            visualTransform.localPosition = Vector3.Lerp(visualTransform.localPosition, motor.BoxCollider.offset, 1f - Mathf.Exp(-14f * Time.deltaTime));
        }
        else
        {
            Vector2 desiredVisualNormal = motor.TargetSurfaceNormal;
            if (isFloating)
            {
                desiredVisualNormal = Vector2.up;
            }
            else if (motor.IsOnOuterCorner)
            {
                desiredVisualNormal = motor.EffectiveSurfaceNormal;
            }
            else if (hasInnerCorner && innerCornerProximity > 0.01f)
            {
                Vector2 cornerBisector = (motor.InnerCornerNormalA + motor.InnerCornerNormalB).normalized;
                desiredVisualNormal = Vector2.Lerp(motor.CurrentSurfaceNormal, cornerBisector, innerCornerProximity).normalized;
            }

            float targetAngle = Mathf.Atan2(desiredVisualNormal.y, desiredVisualNormal.x) * Mathf.Rad2Deg - 90f;
            Quaternion targetRot = Quaternion.Euler(0f, 0f, targetAngle);

            float halfColHeight = motor.BoxCollider.size.y * 0.5f;
            Vector2 targetOffset = (Vector2)motor.BoxCollider.offset - desiredVisualNormal * (halfColHeight - 0.28f);

            float angleDiff = Quaternion.Angle(visualTransform.rotation, targetRot);
            if (justLanded && angleDiff > 35f)
            {
                visualTransform.rotation = targetRot;
                visualTransform.localPosition = targetOffset;
                meshDeformer?.TriggerSurfaceSplat(true);
            }
            else
            {
                float floatBlend = meshDeformer != null ? meshDeformer.CurrentFloatBlend : 0f;
                float baseRotSmooth = (data != null && data.alignRotationSpeed > 0f) ? data.alignRotationSpeed / 36f : 16f;
                float rotSmooth = Mathf.Lerp(baseRotSmooth, baseRotSmooth * 0.55f, floatBlend);

                visualTransform.rotation = Quaternion.Slerp(visualTransform.rotation, targetRot, 1f - Mathf.Exp(-rotSmooth * Time.deltaTime));

                float posSmooth = Mathf.Lerp(18f, 10f, floatBlend);
                visualTransform.localPosition = Vector3.Lerp(visualTransform.localPosition, targetOffset, 1f - Mathf.Exp(-posSmooth * Time.deltaTime));
            }

            currentBallRollAngle = visualTransform.eulerAngles.z;
        }

        // 2. Daten inklusive Außen- & Innen-Ecken-Geometrie ans Mesh übergeben
        if (meshDeformer != null)
        {
            float localSpeedX = isGrounded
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

            if (isBlobActive)
            {
                float shrink = (data != null && data.blobShrinkScaleMultiplier > 0.3f) ? data.blobShrinkScaleMultiplier : 0.80f;
                targetScaleMult *= shrink;
            }

            meshDeformer.UpdateDeformation(
                localSpeedX,
                isGrounded,
                motor.IsOnOuterCorner,
                motor.OuterCornerVertex,
                motor.OuterCornerNormalA,
                motor.OuterCornerNormalB,
                motor.OuterCornerProgress,
                hasInnerCorner,
                motor.InnerCornerVertex,
                motor.InnerCornerNormalA,
                motor.InnerCornerNormalB,
                innerCornerProximity,
                isBall,
                isFloating,
                targetScaleMult,
                Time.deltaTime
            );

            Color ballTint = (data != null) ? data.ballModeTint : Color.white;
            Color baseColor = Color.Lerp(Color.white, ballTint, meshDeformer.CurrentBallBlend);

            Color finalColor = invincibilityTimer <= 0f
                ? baseColor
                : Color.Lerp(baseColor, new Color(1f, 0.2f, 0.2f, 0.45f), Mathf.PingPong(Time.time * 18f, 1f));

            meshDeformer.SetTintColor(finalColor);
        }

        wasGrounded = isGrounded;
    }
}