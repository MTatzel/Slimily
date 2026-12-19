using System;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(SlimeMotor))]
public class SlimeController : MonoBehaviour
{
    [SerializeField] private SlimeData data;
    [SerializeField] private Transform visualTransform;

    [Header("Buffers & Settings")]
    [SerializeField] private float jumpBufferDuration = 0.12f;
    [SerializeField] private float stickDeadzone = 0.2f;
    [SerializeField] private float damageInvincibilityDuration = 0.75f;

    public SlimeInput Input { get; private set; }
    public SlimeAbilities Abilities { get; private set; }
    public SlimeMotor Motor { get; private set; }
    public SlimeVisuals Visuals { get; private set; }
    public SlimeWhipAttack WhipAttack { get; private set; }
    public SlimeSlashVisual SlashVisual { get; private set; }
    public SlimeBlobController BlobController { get; private set; }
    public SlimeGrappleVisual GrappleVisual { get; private set; }

    public SlimeStateMachine StateMachine { get; private set; }
    public SlimeGroundedState GroundedState { get; private set; }
    public SlimeAirborneState AirborneState { get; private set; }
    public SlimeDashState DashState { get; private set; }
    public SlimeRamAttackState RamAttackState { get; private set; }
    public SlimeGrappleState GrappleState { get; private set; }

    public bool HasCoyoteTime => coyoteTimer > 0f;
    public bool IsInvincible => invincibilityTimer > 0f || attackInvincibilityTimer > 0f;

    public event Action OnDamaged;

    private float coyoteTimer;
    private float invincibilityTimer;
    private float attackInvincibilityTimer;

    private void Awake()
    {
        Motor = GetComponent<SlimeMotor>();
        Input = GetComponent<SlimeInput>() ?? gameObject.AddComponent<SlimeInput>();
        Abilities = GetComponent<SlimeAbilities>() ?? gameObject.AddComponent<SlimeAbilities>();
        Visuals = GetComponent<SlimeVisuals>() ?? gameObject.AddComponent<SlimeVisuals>();
        WhipAttack = GetComponent<SlimeWhipAttack>() ?? gameObject.AddComponent<SlimeWhipAttack>();
        SlashVisual = GetComponent<SlimeSlashVisual>() ?? gameObject.AddComponent<SlimeSlashVisual>();
        BlobController = GetComponent<SlimeBlobController>() ?? gameObject.AddComponent<SlimeBlobController>();
        GrappleVisual = GetComponent<SlimeGrappleVisual>() ?? gameObject.AddComponent<SlimeGrappleVisual>();

        Input.Initialize(stickDeadzone, jumpBufferDuration);
        Abilities.Initialize(data);
        Motor.Initialize(data, Abilities);
        Visuals.Initialize(Motor, Abilities, visualTransform, data);
        WhipAttack.Initialize(this, data);
        BlobController.Initialize(this, data);

        StateMachine = new SlimeStateMachine();
        GroundedState = new SlimeGroundedState(this, StateMachine, data);
        AirborneState = new SlimeAirborneState(this, StateMachine, data);
        DashState = new SlimeDashState(this, StateMachine, data);
        RamAttackState = new SlimeRamAttackState(this, StateMachine, data);
        GrappleState = new SlimeGrappleState(this, StateMachine, data);

        Motor.OnLandedOnSurface += HandleLandedOnSurface;
        Motor.OnElasticBounce += HandleElasticBounce;
    }

    private void Start()
    {
        foreach (var tm in FindObjectsByType<Tilemap>(FindObjectsInactive.Exclude))
            tm.RefreshAllTiles();

        StateMachine.Initialize(AirborneState);
    }

    private void OnDestroy()
    {
        if (Motor != null)
        {
            Motor.OnLandedOnSurface -= HandleLandedOnSurface;
            Motor.OnElasticBounce -= HandleElasticBounce;
        }
    }

    private void OnDisable()
    {
        if (Visuals != null) Visuals.ResetVisuals();
        if (WhipAttack != null) WhipAttack.Cancel();
        if (BlobController != null) BlobController.ClearActiveBlob();
    }

    private void Update()
    {
        Input.ReadInput();
        Motor.TickTimers(Time.deltaTime);
        Abilities.TickTimers(Time.deltaTime);

        if (Motor.IsGrounded)
            coyoteTimer = (data != null && data.coyoteTimeDuration > 0f) ? data.coyoteTimeDuration : 0.1f;
        else if (coyoteTimer > 0f)
            coyoteTimer -= Time.deltaTime;

        if (invincibilityTimer > 0f)
            invincibilityTimer -= Time.deltaTime;

        if (attackInvincibilityTimer > 0f)
            attackInvincibilityTimer -= Time.deltaTime;

        if (StateMachine.CurrentState == GroundedState || StateMachine.CurrentState == AirborneState)
        {
            // 1. Halbkreis-Slash (Viereck / X) – blockiert Bewegung nicht
            WhipAttack.HandleInput();

            // 2. Flummi-Ramm-Angriff (R1 / RB)
            if (Input.HasBufferedRam && Abilities.CanUseRamAttack())
            {
                Input.ConsumeRamBuffer();
                if (RamAttackState.TryResolveDirection(out Vector2 dir, out bool keepGrounded))
                {
                    WhipAttack.Cancel();
                    RamAttackState.Prepare(dir, keepGrounded);
                    StateMachine.ChangeState(RamAttackState);
                }
            }
            else
            {
                // 3. Blob (L2) & Platztausch (Kreis / B)
                BlobController.HandleInput();
            }
        }

        StateMachine.Update();
        WhipAttack.Tick(Time.deltaTime);
        Visuals.UpdateVisuals(invincibilityTimer, BlobController.HasActiveBlob);
    }

    private void FixedUpdate()
    {
        StateMachine.FixedUpdate();
        bool isGroundedMode = StateMachine.CurrentState == GroundedState
                              || (StateMachine.CurrentState == RamAttackState && RamAttackState.StayGrounded)
                              || (StateMachine.CurrentState == GrappleState && !GrappleState.IsPulling && GrappleState.WasGroundedOnEnter);
        Motor.MoveAndResolveCollisions(Motor.Velocity * Time.fixedDeltaTime, isGroundedMode, Input.MoveInput);
    }

    private void HandleLandedOnSurface(Vector2 landedNormal)
    {
        float squash = (data != null) ? data.landSquashAmount : 0.18f;
        Visuals.ApplySquashAndStretch(1f + squash, 1f - squash);
        StateMachine.ChangeState(GroundedState);
    }

    private void HandleElasticBounce(Vector2 surfaceNormal, Vector2 impactVelocity, bool wasDashing)
    {
        Abilities.NotifyElasticBounce();

        Vector2 bounceVel;

        if (surfaceNormal.y > 0.5f)
        {
            float bounceY = wasDashing
                ? (data != null ? data.downDashSuperJumpVelocity : 17.5f)
                : Mathf.Max(data.jumpVelocity * 0.9f, Mathf.Abs(impactVelocity.y) * data.floorBounceRestitution);

            float bounceX = Mathf.Abs(impactVelocity.x) > 0.1f
                ? impactVelocity.x
                : Input.MoveInput.x * data.moveSpeed;

            bounceVel = new Vector2(bounceX, bounceY);
            Visuals.ApplySquashAndStretch(1.32f, 0.72f);
        }
        else if (Mathf.Abs(surfaceNormal.x) > 0.5f)
        {
            float horizSpeed = (data != null && data.wallBounceHorizontalSpeed > 1f) ? data.wallBounceHorizontalSpeed : 11.5f;
            float vertSpeed = (data != null && data.wallBounceVerticalSpeed > 1f) ? data.wallBounceVerticalSpeed : 13.5f;

            bounceVel = new Vector2(surfaceNormal.x * horizSpeed, vertSpeed);
            Visuals.ApplySquashAndStretch(0.72f, 1.32f);
        }
        else
        {
            float ceilSpeed = (data != null && data.ceilingBounceSpeed > 1f) ? data.ceilingBounceSpeed : 10f;
            bounceVel = new Vector2(impactVelocity.x, -ceilSpeed);
            Visuals.ApplySquashAndStretch(1.32f, 0.72f);
        }

        Motor.Velocity = bounceVel;
        StateMachine.ChangeState(AirborneState);
    }

    public void ConsumeJumpBuffer()
    {
        Input.ConsumeJumpBuffer();
        coyoteTimer = 0f;
    }

    public void GrantAttackInvincibility(float duration)
    {
        attackInvincibilityTimer = Mathf.Max(attackInvincibilityTimer, duration);
    }

    public void TakeDamage()
    {
        if (IsInvincible) return;
        invincibilityTimer = damageInvincibilityDuration;
        OnDamaged?.Invoke();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Hazard")) TakeDamage();
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.collider.CompareTag("Hazard")) TakeDamage();
    }
}