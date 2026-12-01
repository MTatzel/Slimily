using System;
using System.Collections.Generic;
using UnityEngine;

public class BossDirector : MonoBehaviour
{
    public static BossDirector Instance { get; private set; }

    [Header("Verfügbare Boss-Profile")]
    [Tooltip("Alle Boss-Profile, die in diesem Level/Run erscheinen können.")]
    [SerializeField] private List<BossProfile> availableBosses = new List<BossProfile>();

    [Header("Laufzeit-Status (Read-Only)")]
    [SerializeField] private BossProfile activeProfile;
    [SerializeField] private GameObject activeBossObject;
    [SerializeField] private Vector2Int activeBossCoord; // Untere linke Anker-Koordinate bei Multi-Tile-Bossen

    public static event Action<BossProfile, GameObject, Vector2Int> OnBossSpawned;
    public static event Action<BossProfile, string> OnBossDespawned;

    public bool HasActiveBoss => activeBossObject != null;
    public BossProfile ActiveProfile => activeProfile;
    public GameObject ActiveBossObject => activeBossObject;
    public Vector2Int ActiveBossCoord => activeBossCoord;
    public Vector2Int ActiveFootprint => activeProfile != null ? activeProfile.SafeFootprint : Vector2Int.one;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this) { Destroy(this); return; }
    }

    public bool TryTriggerBoss(BossProfile specificProfile = null, string triggerReason = "Unbekannt")
    {
        if (HasActiveBoss)
        {
            Debug.Log($"[BossDirector] Trigger '{triggerReason}' ignoriert – Boss '{activeProfile?.displayName}' ist bereits aktiv.");
            return false;
        }

        BossProfile profileToSpawn = specificProfile != null ? specificProfile : PickRandomProfile();
        if (profileToSpawn == null)
        {
            Debug.LogWarning("[BossDirector] Kein BossProfile zugewiesen!");
            return false;
        }

        if (!TryFindSpawnCoordinate(profileToSpawn, out Vector2Int spawnCoord))
        {
            Debug.LogWarning($"[BossDirector] Keine gültige Spawn-Koordinate für '{profileToSpawn.displayName}' gefunden.");
            return false;
        }

        SpawnBossAt(profileToSpawn, spawnCoord, triggerReason);
        return true;
    }

    public void DespawnActiveBoss(string reason = "Besiegt")
    {
        if (!HasActiveBoss) return;

        BossProfile oldProfile = activeProfile;
        Destroy(activeBossObject);

        activeBossObject = null;
        activeProfile = null;
        activeBossCoord = Vector2Int.zero;

        Debug.Log($"[BossDirector] Boss '{oldProfile?.displayName}' entfernt ({reason}).");
        OnBossDespawned?.Invoke(oldProfile, reason);
    }

    public void UpdateActiveBossCoordinate(Vector2Int newCoord)
    {
        activeBossCoord = newCoord;
    }

    /// <summary>
    /// Berechnet die lokale Mittelpunkts-Position auf dem Grid für einen Boss (auch bei 2x2 etc.).
    /// </summary>
    public Vector3 GetFootprintCenterLocalPosition(Vector2Int anchorCoord, Vector2Int footprint)
    {
        float offset = (GridManager.Instance != null && GridManager.Instance.offset > 0.01f)
            ? GridManager.Instance.offset
            : 1.1f;

        float centerX = (anchorCoord.x + (Mathf.Max(1, footprint.x) - 1) * 0.5f) * offset;
        float centerY = (anchorCoord.y + (Mathf.Max(1, footprint.y) - 1) * 0.5f) * offset;
        return new Vector3(centerX, centerY, -0.6f);
    }

    /// <summary>
    /// Prüft, ob eine bestimmte Grid-Koordinate aktuell vom aktiven Boss (inkl. 2x2-Fläche) belegt ist.
    /// </summary>
    public bool IsCoordOccupiedByActiveBoss(Vector2Int coord)
    {
        if (!HasActiveBoss) return false;
        Vector2Int fp = ActiveFootprint;
        return coord.x >= activeBossCoord.x && coord.x < activeBossCoord.x + fp.x &&
               coord.y >= activeBossCoord.y && coord.y < activeBossCoord.y + fp.y;
    }

    /// <summary>
    /// Gibt alle vom aktiven Boss belegten Grid-Koordinaten zurück.
    /// </summary>
    public List<Vector2Int> GetActiveBossOccupiedCoords()
    {
        List<Vector2Int> coords = new List<Vector2Int>();
        if (!HasActiveBoss) return coords;

        Vector2Int fp = ActiveFootprint;
        for (int dx = 0; dx < fp.x; dx++)
        {
            for (int dy = 0; dy < fp.y; dy++)
            {
                coords.Add(new Vector2Int(activeBossCoord.x + dx, activeBossCoord.y + dy));
            }
        }
        return coords;
    }

    private void SpawnBossAt(BossProfile profile, Vector2Int coord, string triggerReason)
    {
        if (GridManager.Instance == null) return;

        Vector2Int footprint = profile.SafeFootprint;
        Vector3 localPos = GetFootprintCenterLocalPosition(coord, footprint);

        GameObject bossObj;
        if (profile.bossPrefab != null)
        {
            bossObj = Instantiate(profile.bossPrefab, GridManager.Instance.transform);
            bossObj.transform.localPosition = localPos;
            EnsureBossSortingVisibility(bossObj);
        }
        else
        {
            bossObj = CreateFallbackBossVisual(profile, localPos, footprint);
        }

        bossObj.name = $"ActiveBoss_{profile.bossId}";

        activeProfile = profile;
        activeBossObject = bossObj;
        activeBossCoord = coord;

        Debug.Log($"[BossDirector] '{profile.displayName}' ({footprint.x}x{footprint.y}) gespawnt bei {coord} (Auslöser: {triggerReason}).");
        OnBossSpawned?.Invoke(profile, bossObj, coord);
    }

    private bool TryFindSpawnCoordinate(BossProfile profile, out Vector2Int resultCoord)
    {
        resultCoord = Vector2Int.zero;
        if (GridManager.Instance == null || GridManager.Instance.grid == null) return false;

        Vector2Int footprint = profile.SafeFootprint;
        int maxX = GridManager.Instance.width - footprint.x;
        int maxY = GridManager.Instance.height - footprint.y;
        if (maxX < 0 || maxY < 0) return false;

        Vector2Int slimeCoord = MacroGridManager.Instance != null
            ? MacroGridManager.Instance.CurrentCoordinate
            : new Vector2Int(GridManager.Instance.width / 2, GridManager.Instance.height / 2);

        Vector2Int hubCoord = MacroGridManager.Instance != null
            ? MacroGridManager.Instance.StartCoordinate
            : slimeCoord;

        int minDist = Mathf.Min(profile.minSpawnDistanceFromSlime, profile.maxSpawnDistanceFromSlime);
        int maxDist = Mathf.Max(profile.minSpawnDistanceFromSlime, profile.maxSpawnDistanceFromSlime);

        List<Vector2Int> candidates = CollectSpawnCandidates(maxX, maxY, footprint, slimeCoord, hubCoord, minDist, maxDist, profile, enforceSurfaceRule: true);

        if (candidates.Count == 0)
        {
            candidates = CollectSpawnCandidates(maxX, maxY, footprint, slimeCoord, hubCoord, minDist, maxDist, profile, enforceSurfaceRule: false);
        }

        if (candidates.Count == 0) return false;

        resultCoord = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        return true;
    }

    private List<Vector2Int> CollectSpawnCandidates(
        int maxX, int maxY, Vector2Int footprint,
        Vector2Int slimeCoord, Vector2Int hubCoord,
        int minDist, int maxDist,
        BossProfile profile, bool enforceSurfaceRule)
    {
        List<Vector2Int> candidates = new List<Vector2Int>();

        for (int x = 0; x <= maxX; x++)
        {
            for (int y = 0; y <= maxY; y++)
            {
                Vector2Int anchor = new Vector2Int(x, y);

                int distToSlime = GetChebyshevDistance(anchor, slimeCoord);
                if (distToSlime < minDist || distToSlime > maxDist) continue;
                if (GetChebyshevDistance(anchor, hubCoord) < profile.minDistanceFromHub) continue;

                bool allCellsValid = true;
                for (int dx = 0; dx < footprint.x && allCellsValid; dx++)
                {
                    for (int dy = 0; dy < footprint.y; dy++)
                    {
                        Vector2Int c = new Vector2Int(x + dx, y + dy);
                        if (c == slimeCoord || c == hubCoord)
                        {
                            allCellsValid = false;
                            break;
                        }
                        if (enforceSurfaceRule && !MatchesSurfaceRule(c, profile.surfaceRule))
                        {
                            allCellsValid = false;
                            break;
                        }
                    }
                }

                if (allCellsValid) candidates.Add(anchor);
            }
        }

        return candidates;
    }

    private bool MatchesSurfaceRule(Vector2Int coord, BossSpawnSurfaceRule rule)
    {
        GridCell cell = GridManager.Instance.grid[coord.x, coord.y];
        if (cell == null) return false;

        bool isBuilt = cell.currentState == CellState.Built;
        return rule switch
        {
            BossSpawnSurfaceRule.VoidOnly => !isBuilt,
            BossSpawnSurfaceRule.BuiltRoomsOnly => isBuilt,
            _ => true
        };
    }

    private BossProfile PickRandomProfile()
    {
        List<BossProfile> valid = availableBosses.FindAll(p => p != null);
        if (valid.Count == 0) return null;
        return valid[UnityEngine.Random.Range(0, valid.Count)];
    }

    private int GetChebyshevDistance(Vector2Int a, Vector2Int b)
    {
        return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
    }

    private void EnsureBossSortingVisibility(GameObject bossObj)
    {
        if (bossObj == null || GridManager.Instance == null || GridManager.Instance.cellPrefab == null) return;

        SpriteRenderer cellSr = GridManager.Instance.cellPrefab.GetComponentInChildren<SpriteRenderer>();
        if (cellSr == null) return;

        SpriteRenderer[] bossRenderers = bossObj.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < bossRenderers.Length; i++)
        {
            bossRenderers[i].sortingLayerID = cellSr.sortingLayerID;
            if (bossRenderers[i].sortingOrder <= cellSr.sortingOrder + 10)
            {
                bossRenderers[i].sortingOrder = cellSr.sortingOrder + 20 + i;
            }
        }
    }

    private GameObject CreateFallbackBossVisual(BossProfile profile, Vector3 localPos, Vector2Int footprint)
    {
        float offset = (GridManager.Instance != null && GridManager.Instance.offset > 0.01f)
            ? GridManager.Instance.offset
            : 1.1f;

        GameObject obj = new GameObject("Boss_Fallback");
        obj.transform.SetParent(GridManager.Instance.transform, false);
        obj.transform.localPosition = localPos;
        obj.transform.localScale = new Vector3(footprint.x * offset * 0.92f, footprint.y * offset * 0.92f, 1f);

        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                bool isBorder = (x == 0 || x == 15 || y == 0 || y == 15);
                tex.SetPixel(x, y, isBorder ? Color.white : new Color(0.9f, 0.9f, 0.9f, 1f));
            }
        }
        tex.Apply();

        sr.sprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);

        Color safeColor = profile.themeColor;
        if (safeColor.a < 0.2f) safeColor = new Color(0.9f, 0.2f, 0.45f, 1f);
        sr.color = safeColor;

        EnsureBossSortingVisibility(obj);
        return obj;
    }

    [ContextMenu("Debug: Zufälligen Boss jetzt spawnen")]
    private void DebugSpawnRandomBoss()
    {
        TryTriggerBoss(null, "Inspector-Debug");
    }

    [ContextMenu("Debug: Aktiven Boss entfernen")]
    private void DebugDespawnBoss()
    {
        DespawnActiveBoss("Inspector-Debug");
    }
}