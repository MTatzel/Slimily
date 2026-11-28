using UnityEngine;

/// <summary>
/// Modulares Feedback-Skript für das Boss-System:
/// Löst bei Boss-Spawn, Phasenwechsel und Angriff den Micro-Kamera-Rumble aus.
/// </summary>
public class BossFeedbackController : MonoBehaviour
{
    [Header("Micro-Kamera Rumble")]
    public bool rumbleOnSpawn = true;
    public float spawnRumbleIntensity = 0.42f;
    public float spawnRumbleDuration = 0.45f;

    public bool rumbleOnPhaseChange = true;
    public float phaseRumbleIntensity = 0.35f;
    public float phaseRumbleDuration = 0.38f;

    public bool rumbleOnAttack = true;
    public float attackRumbleIntensity = 0.28f;
    public float attackRumbleDuration = 0.30f;

    private void OnEnable()
    {
        BossDirector.OnBossSpawned += HandleBossSpawned;
        BossMacroBehaviorController.OnBossPhaseChanged += HandleBossPhaseChanged;
        BossMacroBehaviorController.OnBossTurnExecuted += HandleBossTurnExecuted;
    }

    private void OnDisable()
    {
        BossDirector.OnBossSpawned -= HandleBossSpawned;
        BossMacroBehaviorController.OnBossPhaseChanged -= HandleBossPhaseChanged;
        BossMacroBehaviorController.OnBossTurnExecuted -= HandleBossTurnExecuted;
    }

    private void HandleBossSpawned(BossProfile profile, GameObject bossObj, Vector2Int spawnCoord)
    {
        if (!rumbleOnSpawn || GameManager.Instance == null) return;
        GameManager.Instance.TriggerMicroCameraRumble(spawnRumbleIntensity, spawnRumbleDuration);
    }

    private void HandleBossPhaseChanged(BossProfile profile, BossPhaseConfig phase, bool isInitialPhase)
    {
        if (isInitialPhase || !rumbleOnPhaseChange || GameManager.Instance == null) return;
        GameManager.Instance.TriggerMicroCameraRumble(phaseRumbleIntensity, phaseRumbleDuration);
    }

    private void HandleBossTurnExecuted(BossProfile profile, BossPhaseConfig phase, Vector2Int targetCoord)
    {
        if (!rumbleOnAttack || GameManager.Instance == null) return;
        GameManager.Instance.TriggerMicroCameraRumble(attackRumbleIntensity, attackRumbleDuration);
    }
}