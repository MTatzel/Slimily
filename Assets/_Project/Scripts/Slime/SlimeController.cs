using System;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(SlimeMotor))]
public class SlimeController : MonoBehaviour
{
    [SerializeField] private SlimeData data;
    [SerializeField] private Transform visualTransform;
    [SerializeField] private SlimeBlob blobPrefab;

    [Header("Buffers & Settings")]
    [SerializeField] private float jumpBufferDuration = 0.12f;
    [SerializeField] private float stickDeadzone = 0.2f;
    [SerializeField] private float damageInvincibilityDuration = 0.75f;

    public SlimeInput Input { get; private set; }
    public SlimeAbilities Abilities { get; private set; }
    public SlimeMotor Motor { get; private set; }
    public SlimeVisuals Visuals { get; private set; }
    public SlimeBlobThrower BlobThrower { get; private set; }

    public SlimeStateMachine StateMachine { get; private set; }
    public SlimeGroundedState GroundedState { get; private set; }
    public SlimeAirborneState AirborneState { get; private set; }
    public SlimeBlobClingState BlobClingState { get; private set; }

    public bool HasCoyoteTime => coyoteTimer > 0f;
    public bool IsInvincible => invincibilityTimer > 0f;

    public event Action OnDamaged;

    private float coyoteTimer;
    private float invincibilityTimer;

    private void Awake()
    {
        Motor = GetComponent<SlimeMotor>();
        Input = GetComponent<SlimeInput>() ?? gameObject.AddComponent<SlimeInput>();
        Abilities = GetComponent<SlimeAbilities>() ?? gameObject.AddComponent<SlimeAbilities>();
        Visuals = GetComponent<SlimeVisuals>() ?? gameObject.AddComponent<SlimeVisuals>();
        BlobThrower = GetComponent<SlimeBlobThrower>() ?? gameObject.AddComponent<SlimeBlobThrower>();

        Input.Initialize(stickDeadzone, jumpBufferDuration);
        Abilities.Initialize(data);
        Motor.Initialize(data, Abilities);
        Visuals.Initialize(Motor, Abilities, visualTransform, data);
        BlobThrower.Initialize(this, data, blobPrefab);

        StateMachine = new SlimeStateMachine();
        GroundedState = new SlimeGroundedState(this, StateMachine, data);
        AirborneState = new SlimeAirborneState(this, StateMachine, data);
        BlobClingState = new SlimeBlobClingState(this, StateMachine, data);

        Motor.OnLandedOnSurface += HandleLandedOnSurface;
    }

    private void Start()
    {
        foreach (var tm in FindObjectsByType<Tilemap>(FindObjectsInactive.Exclude))
            tm.RefreshAllTiles();

        StateMachine.Initialize(AirborneState);
    }

    private void OnDestroy()
    {
        if (Motor != null) Motor.OnLandedOnSurface -= HandleLandedOnSurface;
    }

    private void OnDisable()
    {
        if (Visuals != null) Visuals.ResetVisuals();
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

        BlobThrower.Tick(Time.unscaledDeltaTime);
        StateMachine.Update();
        Visuals.UpdateVisuals(invincibilityTimer);
    }

    private void FixedUpdate()
    {
        StateMachine.FixedUpdate();

        if (StateMachine.CurrentState == BlobClingState)
            return;

        bool isGroundedMode = StateMachine.CurrentState == GroundedState;
        Motor.MoveAndResolveCollisions(Motor.Velocity * Time.fixedDeltaTime, isGroundedMode, Input.MoveInput);
    }

    public void EnterBlobCling(SlimeBlob blob)
    {
        BlobClingState.SetTargetBlob(blob);
        StateMachine.ChangeState(BlobClingState);
    }

    private void HandleLandedOnSurface(Vector2 landedNormal)
    {
        float squash = (data != null) ? data.landSquashAmount : 0.18f;
        Visuals.ApplySquashAndStretch(1f + squash, 1f - squash);
        StateMachine.ChangeState(GroundedState);
    }

    public void ConsumeJumpBuffer()
    {
        Input.ConsumeJumpBuffer();
        coyoteTimer = 0f;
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