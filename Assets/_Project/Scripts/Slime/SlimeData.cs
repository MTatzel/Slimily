using UnityEngine;

[CreateAssetMenu(fileName = "SlimeData", menuName = "Slimily/Slime Data")]
public class SlimeData : ScriptableObject
{
    [Header("Gravity & Air")]
    public float gravity = -35f;
    public float maxFallSpeed = 20f;

    [Tooltip("Ab welcher vertikalen Geschwindigkeit nahe 0 der Scheitelpunkt (Apex) aktiv wird")]
    public float apexVelocityThreshold = 2.5f;
    [Range(0.3f, 1f)] public float apexGravityMultiplier = 0.72f;
    public float apexAirAccelerationMultiplier = 1.25f;

    [Header("Movement")]
    public float moveSpeed = 8f;
    public float groundAcceleration = 70f;
    public float groundDeceleration = 65f;
    public float airAcceleration = 38f;
    public float airDeceleration = 5f;

    [Header("Jumping & Coyote Time")]
    public float jumpVelocity = 14f;
    [Range(0.5f, 1.0f)] public float jumpCutMultiplier = 0.85f;
    [Range(1.0f, 3.0f)] public float lowJumpGravityMultiplier = 1.75f;
    public float coyoteTimeDuration = 0.1f;

    [Header("Doppelsprung")]
    public int maxAirJumps = 1;
    public float doubleJumpVelocity = 12.8f;

    [Header("Ballon-Schweben (Sprungtaste halten)")]
    public float maxFloatDuration = 1.25f;
    [Range(0f, 5f)] public float floatFallSpeed = 0.6f;
    public float floatBrakeAcceleration = 85f;
    [Range(1.1f, 1.8f)] public float balloonScaleMultiplier = 1.35f;

    [Header("Äußere Ecken (270° Wrapping)")]
    [Range(0.3f, 1.2f)] public float outerCornerSpeedMultiplier = 0.78f;
    [Range(0.25f, 1.0f)] public float outerCornerArcLength = 0.44f;
    [Range(0.55f, 1.0f)] public float outerCornerCurvePower = 0.82f;
    public bool allowStoppingOnOuterCorners = true;

    [Header("Innere Ecken (90° Übergang)")]
    [Range(0.3f, 1.0f)] public float innerCornerSpeedMultiplier = 0.82f;
    public float innerCornerSlowdownDuration = 0.06f;
    public float innerCornerBlendDistance = 0.40f;

    [Header("Sensors & Collision")]
    public LayerMask groundLayer;
    public float skinWidth = 0.015f;
    public float alignRotationSpeed = 680f;

    [Header("Ceiling Detach")]
    public float ceilingDetachHoldDuration = 0.25f;

    [Header("Juice (Squash & Stretch)")]
    public bool enableSquashAndStretch = true;
    [Range(0f, 0.4f)] public float jumpStretchAmount = 0.16f;
    [Range(0f, 0.4f)] public float landSquashAmount = 0.18f;
    public float squashRecoverySpeed = 12f;
}