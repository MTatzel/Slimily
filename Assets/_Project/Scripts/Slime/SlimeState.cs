using UnityEngine;

public abstract class SlimeState
{
    protected SlimeController controller;
    protected SlimeStateMachine stateMachine;
    protected SlimeData data;

    protected SlimeInput Input => controller.Input;
    protected SlimeAbilities Abilities => controller.Abilities;
    protected SlimeVisuals Visuals => controller.Visuals;
    protected SlimeMotor Motor => controller.Motor;

    public SlimeState(SlimeController controller, SlimeStateMachine stateMachine, SlimeData data)
    {
        this.controller = controller;
        this.stateMachine = stateMachine;
        this.data = data;
    }

    public virtual void Enter() { }
    public virtual void Exit() { }
    public virtual void FrameUpdate() { }
    public virtual void PhysicsUpdate() { }

    protected void ApplyHorizontalMovement(float accel, float decel, float maxSpeed)
    {
        float inputX = Input.MoveInput.x;
        float targetSpeed = inputX * maxSpeed;
        Vector2 vel = Motor.Velocity;

        float rate;
        if (Mathf.Abs(inputX) > 0.05f)
        {
            bool movingFasterInSameDir = (vel.x * inputX > 0f) && (Mathf.Abs(vel.x) > Mathf.Abs(targetSpeed));
            rate = movingFasterInSameDir ? decel : accel;
        }
        else
        {
            rate = decel;
        }

        vel.x = Mathf.MoveTowards(vel.x, targetSpeed, rate * Time.fixedDeltaTime);
        Motor.Velocity = vel;
    }
}