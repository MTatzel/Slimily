public class SlimeStateMachine
{
    public SlimeState CurrentState { get; private set; }

    public void Initialize(SlimeState startingState)
    {
        CurrentState = startingState;
        CurrentState.Enter();
    }

    public void ChangeState(SlimeState newState)
    {
        CurrentState?.Exit();
        CurrentState = newState;
        CurrentState.Enter();
    }

    public void Update() => CurrentState?.FrameUpdate();
    public void FixedUpdate() => CurrentState?.PhysicsUpdate();
}