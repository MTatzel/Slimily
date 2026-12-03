using UnityEngine;

public class SlimeBlobClingState : SlimeState
{
    public SlimeBlob TargetBlob { get; private set; }

    private Rigidbody2D rb;
    private float clingTimer;

    public SlimeBlobClingState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data)
    {
        rb = controller.GetComponent<Rigidbody2D>();
    }

    public void SetTargetBlob(SlimeBlob blob)
    {
        TargetBlob = blob;
    }

    public override void Enter()
    {
        clingTimer = 0f;
        Motor.ZeroOutMomentum();
        Motor.ClearCornerState();
        Motor.IsGrounded = false;

        // Anti-Sequence-Break: 1x Reset pro Bodenkontakt verbrauchen & Luft-Fähigkeiten aufladen
        Abilities.ConsumeBlobReset();
        Abilities.RefreshAirChargesFromBlob();

        if (TargetBlob != null)
        {
            Vector2 snappedNormal = Motor.SnapToCardinal(TargetBlob.SurfaceNormal);
            Motor.CurrentSurfaceNormal = snappedNormal;
            Motor.TargetSurfaceNormal = snappedNormal;
        }

        Visuals.ApplySquashAndStretch(1.22f, 0.78f);
    }

    public override void Exit()
    {
        TargetBlob = null;
        Motor.CurrentSurfaceNormal = Vector2.up;
        Motor.TargetSurfaceNormal = Vector2.up;
    }

    public override void FrameUpdate()
    {
        clingTimer += Time.deltaTime;

        // Falls der Blob zurückgerufen oder zerstört wurde -> sauber ablösen
        if (TargetBlob == null || !TargetBlob.IsStuck)
        {
            DetachAndGoAirborne(Vector2.zero, collectBlob: false);
            return;
        }

        // 1. Abspringen vom Blob (nimmt den Blob direkt wieder mit)
        if (Input.HasBufferedJump)
        {
            ExecuteJumpFromBlob();
            return;
        }

        // 2. Loslassen per Runter-Eingabe
        if (clingTimer > 0.1f && Input.MoveInput.y <= -0.75f && Mathf.Abs(Input.MoveInput.x) <= 0.4f)
        {
            DetachAndGoAirborne(new Vector2(Input.MoveInput.x * data.moveSpeed * 0.5f, -2.5f), collectBlob: false);
            return;
        }

        Abilities.UpdateFacingDirection(Input.MoveInput, Vector2.right, 0f);
    }

    public override void PhysicsUpdate()
    {
        if (TargetBlob == null || rb == null) return;

        Motor.Velocity = Vector2.zero;

        Vector2 anchorPos = CalculateSafeAnchorPosition();
        Vector2 nextPos = Vector2.Lerp(rb.position, anchorPos, 30f * Time.fixedDeltaTime);
        rb.MovePosition(nextPos);
    }

    private Vector2 CalculateSafeAnchorPosition()
    {
        Vector2 normal = TargetBlob.SurfaceNormal.sqrMagnitude > 0.01f
            ? TargetBlob.SurfaceNormal.normalized
            : Vector2.up;

        // Exakter Abstand, damit der BoxCollider bündig VOR der Wand liegt
        float extent = Motor.GetColliderExtent(-normal);
        float margin = (data != null ? data.skinWidth * 2f : 0.03f) + 0.02f;
        Vector2 safeCenter = TargetBlob.SurfaceHitPoint + normal * (extent + margin);

        return safeCenter - Motor.BoxCollider.offset;
    }

    private void ExecuteJumpFromBlob()
    {
        controller.ConsumeJumpBuffer();

        float jumpVel = (data != null && data.blobBounceVelocity > 1f) ? data.blobBounceVelocity : data.jumpVelocity;
        Vector2 blobNormal = TargetBlob != null ? TargetBlob.SurfaceNormal : Vector2.up;

        float moveX = 0f;
        if (Mathf.Abs(Input.MoveInput.x) > 0.1f)
        {
            moveX = Input.MoveInput.x * data.moveSpeed;
        }
        else if (Mathf.Abs(blobNormal.x) > 0.5f)
        {
            // Kleiner Schub weg von der Wand, wenn keine Richtung gedrückt wird
            moveX = blobNormal.x * (data.moveSpeed * 0.65f);
        }

        Visuals.ApplySquashAndStretch(0.78f, 1.25f);
        DetachAndGoAirborne(new Vector2(moveX, jumpVel), collectBlob: true);
    }

    private void DetachAndGoAirborne(Vector2 exitVelocity, bool collectBlob)
    {
        SlimeBlob blobToCollect = collectBlob ? TargetBlob : null;
        Vector2 blobNormal = TargetBlob != null ? TargetBlob.SurfaceNormal : Vector2.up;

        // Vor dem Absprung sicherstellen, dass der Slime exakt auf der sicheren Position steht
        if (TargetBlob != null && rb != null)
            rb.position = CalculateSafeAnchorPosition();

        Motor.TriggerDetach(blobNormal, 0.14f);
        controller.BlobThrower.StartClingCooldown();
        Motor.Velocity = exitVelocity;

        if (blobToCollect != null)
            blobToCollect.CollectImmediately();

        stateMachine.ChangeState(controller.AirborneState);
    }
}