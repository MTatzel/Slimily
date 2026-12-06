using UnityEngine;

public class SlimeDashState : SlimeState
{
    private Vector2 dashDirection = Vector2.right;
    private float dashTimer;

    public SlimeDashState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
        : base(controller, stateMachine, data) { }

    public override void Enter()
    {
        Abilities.ConsumeDash();
        Abilities.IsDashing = true;
        Abilities.IsBalloonFloating = false;
        Abilities.SyncBallModeDuringDash(Input.BallModeHeld);

        dashDirection = GetSnapped8WayDirection(Input.RawAimInput);

        // Einheitlich für Boden, Wand & Decke:
        // Dashst du direkt IN die Fläche, an der du haftest -> harter Abstoß im Spiegelwinkel!
        if (Motor.IsGrounded)
        {
            Vector2 surfaceNormal = Motor.EffectiveSurfaceNormal;
            if (Vector2.Dot(dashDirection, surfaceNormal) < -0.35f)
            {
                ExecuteSurfacePushOff(surfaceNormal);
                return;
            }

            Motor.TriggerDetach(surfaceNormal, 0.12f);
        }

        dashTimer = (data != null && data.dashDuration > 0.02f) ? data.dashDuration : 0.15f;
        float dashSpeed = (data != null && data.dashSpeed > 1f) ? data.dashSpeed : 20f;

        Motor.Velocity = dashDirection * dashSpeed;
        ApplyDashStretch(dashDirection);
    }

    public override void Exit()
    {
        Abilities.IsDashing = false;
    }

    public override void FrameUpdate()
    {
        // R2 gedrückt = Flummi (prallt ab), losgelassen = Weich (klebt fest)
        Abilities.SyncBallModeDuringDash(Input.BallModeHeld);

        dashTimer -= Time.deltaTime;
        if (dashTimer <= 0f)
        {
            float endSpeed = (data != null && data.dashEndSpeed >= 0f) ? data.dashEndSpeed : 8.5f;
            Motor.Velocity = dashDirection * endSpeed;
            stateMachine.ChangeState(controller.AirborneState);
        }
    }

    public override void PhysicsUpdate()
    {
        float dashSpeed = (data != null && data.dashSpeed > 1f) ? data.dashSpeed : 20f;
        Motor.Velocity = dashDirection * dashSpeed;
    }

    private void ExecuteSurfacePushOff(Vector2 surfaceNormal)
    {
        Motor.TriggerDetach(surfaceNormal, 0.14f);

        float pushSpeed = (data != null && data.downDashSuperJumpVelocity > 1f)
            ? data.downDashSuperJumpVelocity
            : 17.5f;

        // Spiegelwinkel:
        // Boden + Unten-Rechts -> Oben-Rechts | Wand + Gerade rein -> Gerade raus (+ leichter Aufwärtsbogen) | Decke + Oben-Rechts -> Unten-Rechts
        Vector2 reflectDir = Vector2.Reflect(dashDirection, surfaceNormal).normalized;

        if (Mathf.Abs(surfaceNormal.x) > 0.5f && Mathf.Abs(reflectDir.y) < 0.15f)
            reflectDir = (reflectDir + Vector2.up * 0.28f).normalized;

        Motor.Velocity = reflectDir * pushSpeed;
        ApplyDashStretch(reflectDir);
        stateMachine.ChangeState(controller.AirborneState);
    }

    private Vector2 GetSnapped8WayDirection(Vector2 rawAim)
    {
        Vector2 source = rawAim.sqrMagnitude > 0.04f
            ? rawAim
            : Abilities.LastFacingDirection;

        if (source.sqrMagnitude < 0.01f)
            return Vector2.right;

        float angle = Mathf.Atan2(source.y, source.x) * Mathf.Rad2Deg;
        float snappedAngle = Mathf.Round(angle / 45f) * 45f;
        float rad = snappedAngle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;
    }

    private void ApplyDashStretch(Vector2 dir)
    {
        if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.y))
            Visuals.ApplySquashAndStretch(1.32f, 0.72f);
        else
            Visuals.ApplySquashAndStretch(0.72f, 1.32f);
    }
}