using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[Serializable]
public class ThreatOrbEntry
{
    public TimelineEventType eventType = TimelineEventType.BossMajorPulse;
    public string iconSymbol = "💀";
    public string title = "Boss-Aktion";
    public string description = "";
    public Color orbColor = new Color(0.9f, 0.2f, 0.2f, 1f);
    public int countdown = 4;
    public int maxInterval = 4;
    public Vector2Int targetGridCoord;
    public bool highlightTargetOnGrid = false;

    [HideInInspector] public float pulseAnimTimer;
    [HideInInspector] public bool isManagedByBossDirector;
}

public class ThreatTrackerManager : MonoBehaviour
{
    public static ThreatTrackerManager Instance { get; private set; }

    [Header("Dynamische Boss-Anbindung")]
    public bool trackActiveBoss = true;
    public Color defaultBossOrbColor = new Color(0.92f, 0.18f, 0.18f, 1f);

    [Header("Optionale Test-Symbole (Inspector)")]
    public List<ThreatOrbEntry> manualInspectorThreats = new List<ThreatOrbEntry>();

    [Header("Live-Kamera-Ausschnitt (PiP) & Timing")]
    [Tooltip("Zeigt bei Boss-Aktion / Spawn automatisch das kleine Live-Grid-Fenster oben rechts an.")]
    public bool showPiPWindowOnZero = true;
    [Tooltip("Zeigt das PiP-Fenster auch kurz beim ersten Erscheinen eines Bosses.")]
    public bool showPiPWindowOnBossSpawn = true;
    [Tooltip("1. Phase: Dauer des langsamen Einblendens (Fade-In) in Sekunden.")]
    public float pipFadeInDuration = 0.5f;
    [Tooltip("2. Phase: Wartezeit NACH dem Einblenden, BEVOR nicht-Boss-Events starten.")]
    public float pipPreActionDelay = 0.8f;
    [Tooltip("4. Phase: Wie lange das Fenster NACH der Aktion noch voll sichtbar bleibt.")]
    public float pipHoldDuration = 1.8f;
    [Tooltip("5. Phase: Wie lange das langsame Ausblenden (Fade-Out) am Ende dauert.")]
    public float pipFadeDuration = 1.2f;
    public bool allowR2Inspection = true;

    private readonly List<ThreatOrbEntry> activeOrbs = new List<ThreatOrbEntry>();
    private readonly Queue<ThreatOrbEntry> pendingZeroOrbs = new Queue<ThreatOrbEntry>();
    private int selectedOrbIndex = -1;

    private bool isPipSequenceRunning = false;
    private bool isPipTrackingBoss = false;
    private float currentSequenceAlpha = 0f;
    private Coroutine activeSequenceCoroutine;

    public float PipActiveTimer => isPipSequenceRunning ? 1f : 0f;
    public bool IsPipTrackingBoss => isPipTrackingBoss;
    public string PipEventTitle { get; private set; } = "";
    public Color PipFrameColor { get; private set; } = Color.red;
    public Vector2Int PipFocusCoord { get; private set; } = new Vector2Int(25, 25);

    public float CurrentPipAlpha
    {
        get
        {
            if (SelectedOrb != null) return 1f;
            return isPipSequenceRunning ? currentSequenceAlpha : 0f;
        }
    }

    public IReadOnlyList<ThreatOrbEntry> ActiveOrbs => activeOrbs;
    public int SelectedOrbIndex => selectedOrbIndex;
    public ThreatOrbEntry SelectedOrb => (selectedOrbIndex >= 0 && selectedOrbIndex < activeOrbs.Count) ? activeOrbs[selectedOrbIndex] : null;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Debug.LogWarning($"[ThreatTrackerManager] Doppelte Komponente auf '{gameObject.name}' gefunden und entfernt.");
            Destroy(this);
        }
    }

    private void OnEnable()
    {
        BossDirector.OnBossSpawned += HandleBossSpawned;
        BossDirector.OnBossDespawned += HandleBossDespawned;
        BossMacroBehaviorController.OnBossPhaseChanged += HandleBossPhaseChanged;
        BossMacroBehaviorController.OnBossTurnExecuted += HandleBossTurnExecuted;
    }

    private void OnDisable()
    {
        BossDirector.OnBossSpawned -= HandleBossSpawned;
        BossDirector.OnBossDespawned -= HandleBossDespawned;
        BossMacroBehaviorController.OnBossPhaseChanged -= HandleBossPhaseChanged;
        BossMacroBehaviorController.OnBossTurnExecuted -= HandleBossTurnExecuted;
    }

    private void Update()
    {
        if (allowR2Inspection)
        {
            HandleR2InspectionInput();
        }
        else
        {
            selectedOrbIndex = -1;
        }

        for (int i = 0; i < activeOrbs.Count; i++)
        {
            if (activeOrbs[i].pulseAnimTimer > 0f)
            {
                activeOrbs[i].pulseAnimTimer = Mathf.MoveTowards(activeOrbs[i].pulseAnimTimer, 0f, Time.deltaTime * 2.5f);
            }
        }

        SyncBossOrbWithController();
    }

    private void HandleR2InspectionInput()
    {
        var gamepad = Gamepad.current;
        var keyboard = Keyboard.current;

        bool r2Pressed = (gamepad != null && gamepad.rightTrigger.wasPressedThisFrame) ||
                         (keyboard != null && keyboard.tabKey.wasPressedThisFrame);

        if (r2Pressed && activeOrbs.Count > 0)
        {
            selectedOrbIndex++;
            if (selectedOrbIndex >= activeOrbs.Count)
            {
                selectedOrbIndex = -1;
            }
        }
    }

    public void InitializeOrbs(int bossInterval = 4)
    {
        StopPipSequence();
        ClearManualHighlights();
        activeOrbs.Clear();
        pendingZeroOrbs.Clear();
        selectedOrbIndex = -1;

        if (trackActiveBoss && BossDirector.Instance != null && BossDirector.Instance.HasActiveBoss)
        {
            AddOrUpdateBossOrb(BossDirector.Instance.ActiveProfile, BossMacroBehaviorController.Instance?.CurrentPhase);
        }

        if (manualInspectorThreats != null)
        {
            foreach (ThreatOrbEntry manual in manualInspectorThreats)
            {
                if (manual == null) continue;
                ThreatOrbEntry copy = new ThreatOrbEntry
                {
                    eventType = manual.eventType,
                    iconSymbol = string.IsNullOrEmpty(manual.iconSymbol) ? "!" : manual.iconSymbol,
                    title = manual.title,
                    description = manual.description,
                    orbColor = manual.orbColor,
                    countdown = Mathf.Max(1, manual.countdown),
                    maxInterval = Mathf.Max(1, manual.maxInterval),
                    targetGridCoord = manual.targetGridCoord,
                    highlightTargetOnGrid = manual.highlightTargetOnGrid,
                    isManagedByBossDirector = false
                };
                activeOrbs.Add(copy);

                if (copy.highlightTargetOnGrid && GridManager.Instance != null)
                {
                    GridManager.Instance.HighlightCell(copy.targetGridCoord, copy.orbColor);
                }
            }
        }
    }

    [ContextMenu("Inspector-Symbole jetzt neu laden")]
    public void ReloadOrbsFromInspector()
    {
        int interval = GameManager.Instance != null ? GameManager.Instance.MaxFocusPerTurn : 4;
        InitializeOrbs(interval);
    }

    public void AdvanceAllOrbs(int ticks, EventManager eventManager)
    {
        if (ticks <= 0) return;

        for (int step = 0; step < ticks; step++)
        {
            for (int i = 0; i < activeOrbs.Count; i++)
            {
                ThreatOrbEntry orb = activeOrbs[i];

                // Der echte Boss-Orb wird vom BossMacroBehaviorController heruntergezählt – hier nur Puls-Animation auslösen
                if (orb.isManagedByBossDirector)
                {
                    orb.pulseAnimTimer = 0.5f;
                    continue;
                }

                orb.countdown--;
                orb.pulseAnimTimer = 0.5f;

                if (orb.countdown <= 0)
                {
                    orb.countdown = Mathf.Max(1, orb.maxInterval);
                    orb.pulseAnimTimer = 0.9f;
                    pendingZeroOrbs.Enqueue(orb);
                }
            }
        }

        if (pendingZeroOrbs.Count > 0 && activeSequenceCoroutine == null)
        {
            activeSequenceCoroutine = StartCoroutine(RunPipAndEventSequenceRoutine(eventManager));
        }
    }

    public void DelayAllOrbs(int extraTicks)
    {
        if (extraTicks <= 0) return;

        if (BossMacroBehaviorController.Instance != null)
        {
            BossMacroBehaviorController.Instance.DelayNextAction(extraTicks);
        }

        for (int i = 0; i < activeOrbs.Count; i++)
        {
            if (!activeOrbs[i].isManagedByBossDirector)
            {
                activeOrbs[i].countdown += extraTicks;
            }
            activeOrbs[i].pulseAnimTimer = 0.6f;
        }
    }

    public int GetBossOrbCountdown()
    {
        if (BossDirector.Instance != null && BossDirector.Instance.HasActiveBoss && BossMacroBehaviorController.Instance != null)
        {
            return BossMacroBehaviorController.Instance.TicksUntilNextAction;
        }

        return 0;
    }

    // =========================================================================
    // BOSS-DIRECTOR & BEHAVIOR EVENTS
    // =========================================================================

    private void HandleBossSpawned(BossProfile profile, GameObject bossObj, Vector2Int spawnCoord)
    {
        if (!trackActiveBoss || profile == null) return;

        AddOrUpdateBossOrb(profile, BossMacroBehaviorController.Instance?.CurrentPhase);

        if (showPiPWindowOnBossSpawn)
        {
            TriggerBossPiP($"⚠ {profile.displayName}", profile.themeColor, spawnCoord);
        }
    }

    private void HandleBossPhaseChanged(BossProfile profile, BossPhaseConfig phase, bool isInitialPhase)
    {
        if (!trackActiveBoss || profile == null) return;
        AddOrUpdateBossOrb(profile, phase);
    }

    private void HandleBossTurnExecuted(BossProfile profile, BossPhaseConfig phase, Vector2Int targetCoord)
    {
        if (profile == null) return;

        ThreatOrbEntry bossOrb = FindBossOrb();
        if (bossOrb != null)
        {
            bossOrb.pulseAnimTimer = 1f;
        }

        if (showPiPWindowOnZero)
        {
            Color frameCol = phase != null ? phase.phaseColor : profile.themeColor;
            TriggerBossPiP($"⚡ {profile.displayName}", frameCol, BossDirector.Instance != null ? BossDirector.Instance.ActiveBossCoord : targetCoord);
        }
    }

    private void HandleBossDespawned(BossProfile profile, string reason)
    {
        for (int i = activeOrbs.Count - 1; i >= 0; i--)
        {
            if (activeOrbs[i].isManagedByBossDirector)
            {
                activeOrbs.RemoveAt(i);
            }
        }

        if (selectedOrbIndex >= activeOrbs.Count)
        {
            selectedOrbIndex = -1;
        }

        if (isPipTrackingBoss)
        {
            StopPipSequence();
        }
    }

    public void TriggerBossPiP(string title, Color frameColor, Vector2Int focusCoord)
    {
        StopPipSequence();
        PipEventTitle = title;
        PipFrameColor = frameColor;
        PipFocusCoord = focusCoord;
        isPipTrackingBoss = true;
        activeSequenceCoroutine = StartCoroutine(RunBossPiPDisplayRoutine());
    }

    private IEnumerator RunBossPiPDisplayRoutine()
    {
        isPipSequenceRunning = true;
        currentSequenceAlpha = 0f;

        if (pipFadeInDuration > 0.01f)
        {
            float elapsed = 0f;
            while (elapsed < pipFadeInDuration)
            {
                elapsed += Time.deltaTime;
                currentSequenceAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / pipFadeInDuration));
                yield return null;
            }
        }
        currentSequenceAlpha = 1f;

        if (pipHoldDuration > 0.01f)
        {
            yield return new WaitForSeconds(pipHoldDuration);
        }

        if (pipFadeDuration > 0.01f)
        {
            float elapsed = 0f;
            while (elapsed < pipFadeDuration)
            {
                elapsed += Time.deltaTime;
                currentSequenceAlpha = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(elapsed / pipFadeDuration));
                yield return null;
            }
        }

        currentSequenceAlpha = 0f;
        isPipSequenceRunning = false;
        isPipTrackingBoss = false;
        activeSequenceCoroutine = null;
    }

    private IEnumerator RunPipAndEventSequenceRoutine(EventManager eventManager)
    {
        if (eventManager == null) eventManager = FindAnyObjectByType<EventManager>();

        if (!showPiPWindowOnZero)
        {
            while (pendingZeroOrbs.Count > 0)
            {
                ThreatOrbEntry orb = pendingZeroOrbs.Dequeue();
                if (eventManager != null)
                {
                    yield return StartCoroutine(eventManager.ExecuteSingleEventRoutine(orb.eventType));
                }
            }
            activeSequenceCoroutine = null;
            yield break;
        }

        isPipSequenceRunning = true;
        isPipTrackingBoss = false;
        currentSequenceAlpha = 0f;

        ThreatOrbEntry firstOrb = pendingZeroOrbs.Peek();
        UpdatePipMetadataForOrb(firstOrb);

        if (pipFadeInDuration > 0.01f)
        {
            float elapsed = 0f;
            while (elapsed < pipFadeInDuration)
            {
                elapsed += Time.deltaTime;
                currentSequenceAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / pipFadeInDuration));
                yield return null;
            }
        }
        currentSequenceAlpha = 1f;

        if (pipPreActionDelay > 0.01f)
        {
            yield return new WaitForSeconds(pipPreActionDelay);
        }

        while (pendingZeroOrbs.Count > 0)
        {
            ThreatOrbEntry currentOrb = pendingZeroOrbs.Dequeue();
            UpdatePipMetadataForOrb(currentOrb);

            if (eventManager != null)
            {
                yield return StartCoroutine(eventManager.ExecuteSingleEventRoutine(currentOrb.eventType));
            }
        }

        if (pipHoldDuration > 0.01f)
        {
            yield return new WaitForSeconds(pipHoldDuration);
        }

        if (pipFadeDuration > 0.01f)
        {
            float elapsed = 0f;
            while (elapsed < pipFadeDuration)
            {
                elapsed += Time.deltaTime;
                currentSequenceAlpha = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(elapsed / pipFadeDuration));
                yield return null;
            }
        }

        currentSequenceAlpha = 0f;
        isPipSequenceRunning = false;
        activeSequenceCoroutine = null;
    }

    private void StopPipSequence()
    {
        if (activeSequenceCoroutine != null)
        {
            StopCoroutine(activeSequenceCoroutine);
            activeSequenceCoroutine = null;
        }
        isPipSequenceRunning = false;
        isPipTrackingBoss = false;
        currentSequenceAlpha = 0f;
    }

    private void AddOrUpdateBossOrb(BossProfile profile, BossPhaseConfig phase)
    {
        if (profile == null) return;

        ThreatOrbEntry bossOrb = FindBossOrb();
        int ticks = BossMacroBehaviorController.Instance != null ? BossMacroBehaviorController.Instance.TicksUntilNextAction : 4;
        int interval = BossMacroBehaviorController.Instance != null ? BossMacroBehaviorController.Instance.CurrentPhaseInterval : 4;
        Color col = phase != null ? phase.phaseColor : (profile.themeColor != default ? profile.themeColor : defaultBossOrbColor);

        if (bossOrb == null)
        {
            bossOrb = new ThreatOrbEntry
            {
                eventType = TimelineEventType.BossMajorPulse,
                iconSymbol = "💀",
                isManagedByBossDirector = true,
                highlightTargetOnGrid = false
            };
            activeOrbs.Insert(0, bossOrb);
        }

        bossOrb.title = phase != null ? $"{profile.displayName} ({phase.phaseName})" : profile.displayName;
        bossOrb.description = "Handelt bei 0 auf dem Macro-Grid.";
        bossOrb.orbColor = col;
        bossOrb.countdown = Mathf.Max(0, ticks);
        bossOrb.maxInterval = Mathf.Max(1, interval);
        bossOrb.targetGridCoord = GetCurrentBossGridCoord();
    }

    private ThreatOrbEntry FindBossOrb()
    {
        for (int i = 0; i < activeOrbs.Count; i++)
        {
            if (activeOrbs[i].isManagedByBossDirector) return activeOrbs[i];
        }
        return null;
    }

    private void SyncBossOrbWithController()
    {
        bool hasBoss = BossDirector.Instance != null && BossDirector.Instance.HasActiveBoss;
        ThreatOrbEntry bossOrb = FindBossOrb();

        if (!hasBoss)
        {
            if (bossOrb != null)
            {
                activeOrbs.Remove(bossOrb);
                if (selectedOrbIndex >= activeOrbs.Count) selectedOrbIndex = -1;
            }
            return;
        }

        if (bossOrb == null && trackActiveBoss)
        {
            AddOrUpdateBossOrb(BossDirector.Instance.ActiveProfile, BossMacroBehaviorController.Instance?.CurrentPhase);
            bossOrb = FindBossOrb();
        }

        Vector2Int bossCoord = GetCurrentBossGridCoord();

        if (bossOrb != null)
        {
            bossOrb.targetGridCoord = bossCoord;
            if (BossMacroBehaviorController.Instance != null)
            {
                bossOrb.countdown = Mathf.Max(0, BossMacroBehaviorController.Instance.TicksUntilNextAction);
                bossOrb.maxInterval = BossMacroBehaviorController.Instance.CurrentPhaseInterval;
            }
        }

        if (isPipSequenceRunning && isPipTrackingBoss)
        {
            PipFocusCoord = bossCoord;
        }
    }

    private void UpdatePipMetadataForOrb(ThreatOrbEntry orb)
    {
        if (orb == null) return;
        PipFocusCoord = orb.isManagedByBossDirector ? GetCurrentBossGridCoord() : orb.targetGridCoord;
        PipEventTitle = $"⚡ {orb.title}";
        PipFrameColor = orb.orbColor;
    }

    private Vector2Int GetCurrentBossGridCoord()
    {
        if (BossDirector.Instance != null && BossDirector.Instance.HasActiveBoss)
        {
            return BossDirector.Instance.ActiveBossCoord;
        }

        return MacroGridManager.Instance != null ? MacroGridManager.Instance.CurrentCoordinate : new Vector2Int(25, 25);
    }

    private void ClearManualHighlights()
    {
        if (GridManager.Instance == null) return;
        foreach (var orb in activeOrbs)
        {
            if (orb.highlightTargetOnGrid)
            {
                GridManager.Instance.ResetCellHighlight(orb.targetGridCoord);
            }
        }
    }
}