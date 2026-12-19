using UnityEngine;

[CreateAssetMenu(fileName = "SlimeData", menuName = "Slimily/Slime Data")]
public class SlimeData : ScriptableObject
{
    [Header("Gravity & Air")]
    public float gravity = -30f;
    public float maxFallSpeed = 20f;

    [Tooltip("Ab welcher vertikalen Geschwindigkeit nahe 0 der Scheitelpunkt (Apex) aktiv wird")]
    public float apexVelocityThreshold = 2.5f;
    [Range(0.3f, 1f)] public float apexGravityMultiplier = 0.72f;
    public float apexAirAccelerationMultiplier = 1.25f;

    [Header("Movement (Normal-Form)")]
    public float moveSpeed = 7.5f;
    public float groundAcceleration = 55f;
    public float groundDeceleration = 55f;
    public float airAcceleration = 34f;
    public float airDeceleration = 5f;

    [Header("Kugel-Form (Rollen & Elastisch Abprallen)")]
    public float rollSpeed = 10.5f;
    public float rollAcceleration = 45f;
    [Tooltip("Trägeres Ausrollen am Boden in Kugel-Form")]
    public float ballGroundDeceleration = 18f;
    [Tooltip("Stark reduzierte Luftkontrolle im Flummi-Modus")]
    public float ballAirAcceleration = 12f;
    public float ballAirDeceleration = 2f;
    [Tooltip("Mindestzeit zwischen zwei Formwechseln (verhindert Spamming)")]
    public float ballModeSwitchCooldown = 0.18f;
    [Range(0.7f, 1.0f)] public float ballModeScaleMultiplier = 0.88f;
    public float ballRollRotationSpeed = 65f;
    public Color ballModeTint = new Color(0.75f, 1f, 0.85f, 1f);
    [Tooltip("Optionales Kreis-Sprite für die Kugel-Form (leer lassen = automatischer Fallback-Kreis)")]
    public Sprite ballSprite;

    [Header("8-Richtungen-Dash")]
    public float dashSpeed = 20f;
    public float dashDuration = 0.15f;
    public float dashEndSpeed = 8.5f;
    public float dashCooldown = 0.14f;
    public int maxAirDashes = 1;

    [Header("Elastisches Abprallen (Kugel-Form / Unten-Dash)")]
    [Tooltip("Absprungkraft beim Unten-Dash am Boden oder Boden-Aufprall aus dem Dash")]
    public float downDashSuperJumpVelocity = 17.5f;
    [Tooltip("Horizontaler Rückprall beim Wand-Ricochet in Kugel-Form")]
    public float wallBounceHorizontalSpeed = 11.5f;
    [Tooltip("Vertikaler Aufwärtsschub beim Wand-Ricochet in Kugel-Form")]
    public float wallBounceVerticalSpeed = 13.5f;
    public float ceilingBounceSpeed = 10f;
    [Tooltip("Mindest-Fallgeschwindigkeit für elastischen Boden-Bounce ohne Dash")]
    public float minFloorBounceImpactSpeed = 11f;
    [Tooltip("Mindest-Seitwärtsgeschwindigkeit für elastischen Wand-Bounce ohne Dash")]
    public float minWallBounceImpactSpeed = 5f;
    [Range(0.5f, 1.1f)] public float floorBounceRestitution = 0.85f;
    [Tooltip("Lädt den Dash bei einem elastischen Wand-/Boden-Abprall wieder auf (für Ping-Pong-Passagen)")]
    public bool resetDashOnElasticBounce = true;
    public int maxElasticBounceChains = 2;

    [Header("Jumping & Coyote Time")]
    public float jumpVelocity = 13.5f;
    [Range(0.5f, 1.0f)] public float jumpCutMultiplier = 0.85f;
    [Range(1.0f, 3.0f)] public float lowJumpGravityMultiplier = 1.75f;
    public float coyoteTimeDuration = 0.1f;

    [Header("Doppelsprung (optionales Upgrade)")]
    public int maxAirJumps = 1;
    public float doubleJumpVelocity = 12.5f;

    [Header("Ballon-Schweben (Sprungtaste halten)")]
    public float maxFloatDuration = 1.25f;
    [Range(0f, 5f)] public float floatFallSpeed = 0.6f;
    public float floatBrakeAcceleration = 85f;
    [Range(1.1f, 1.8f)] public float balloonScaleMultiplier = 1.35f;

    [Header("Äußere Ecken (270° Wrapping)")]
    [Range(0.3f, 1.2f)] public float outerCornerSpeedMultiplier = 0.82f;
    [Range(0.25f, 1.0f)] public float outerCornerArcLength = 0.44f;
    [Range(0.55f, 1.0f)] public float outerCornerCurvePower = 0.82f;
    public bool allowStoppingOnOuterCorners = true;

    [Header("Innere Ecken (90° Übergang)")]
    [Range(0.3f, 1.0f)] public float innerCornerSpeedMultiplier = 0.85f;
    public float innerCornerSlowdownDuration = 0.05f;
    public float innerCornerBlendDistance = 0.40f;

    [Header("Sensors & Collision")]
    public LayerMask groundLayer;
    [Tooltip("Flächen auf diesem Layer sind glatt/rutschig (Slime klebt hier nicht, kann aber in Kugel-Form abprallen)")]
    public LayerMask nonStickyLayer;
    public float skinWidth = 0.015f;
    public float alignRotationSpeed = 580f;

    [Header("Ceiling Detach")]
    public float ceilingDetachHoldDuration = 0.25f;

    [Header("Juice (Squash & Stretch)")]
    public bool enableSquashAndStretch = true;
    [Range(0f, 0.4f)] public float jumpStretchAmount = 0.16f;
    [Range(0f, 0.4f)] public float landSquashAmount = 0.18f;
    public float squashRecoverySpeed = 12f;
   [Header("Kampf & Gegner")]
    public LayerMask enemyLayer;

    [Header("Greifhaken (vorbereitet / inaktiv)")]
    [Tooltip("Layer für zukünftige Greifhaken-Objekte")]
    public LayerMask grappleLayer;
    public float grappleRange = 5.5f;
    public float grappleCastRadius = 0.22f;
    public float grappleExtendSpeed = 42f;
    public float grappleRetractSpeed = 48f;
    public float grapplePullSpeed = 22f;
    public float grappleCooldown = 0.22f;
    public float grappleMaxPullDuration = 0.45f;
    [Header("Schleim-Blob (Schuss & Platztausch)")]
    public float blobSpeed = 18f;
    public float blobGravity = 0f;
    public float blobRadius = 0.18f;
    public float blobCooldown = 0.2f;
    public float blobMaxLifetime = 6f;
    public Color blobColor = new Color(0.45f, 1f, 0.72f, 1f);
    public int blobDamage = 1;
    public float blobEnemyBounceBackSpeed = 6.5f;
    public float blobEnemyBounceUpVelocity = 9.5f;
    public float blobEnemyPogoUpVelocity = 12.5f;
    public float blobHitInvincibility = 0.3f;
    [Range(0.5f, 1f)] public float blobShrinkScaleMultiplier = 0.80f;
    [Header("Flummi-Ramm-Angriff (Viereck / 4-Wege)")]
    public float ramAttackSpeed = 16.5f;
    public float ramAttackDuration = 0.13f;
    public float ramAttackEndSpeed = 4.5f;
    public float ramAttackCooldown = 0.22f;
    public int ramAttackDamage = 1;
    public float ramEnemyBounceBackSpeed = 7.5f;
    public float ramEnemyBounceUpVelocity = 9.0f;
    public float ramEnemyPogoUpVelocity = 13.5f;
    public float ramWallBounceSpeed = 5.5f;
    public float ramPostHitInvincibility = 0.25f;
    [Header("Schleim-Peitsche (Normal-Angriff)")]
    public float whipAttackRange = 3.2f;
    public float whipAttackRadius = 0.28f;
    public float whipExtendDuration = 0.09f;
    public float whipRetractDuration = 0.09f;
    public float whipAttackCooldown = 0.24f;
    public int whipAttackDamage = 1;
    public float whipPogoUpVelocity = 13.5f;
    public float whipSideRecoilSpeed = 3.5f;
    public float whipWaveAmplitude = 0.22f;
    public Color whipColor = new Color(0.45f, 1f, 0.72f, 1f);
}