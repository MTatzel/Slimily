using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class BiomeBackgroundEntry
{
    public ZoneType zoneType;

    [Tooltip("Das Kind-Objekt unter BiomeBackgrounds (z. B. BG_Forest).")]
    public GameObject backgroundRoot;

    [Tooltip("Optional: Hintergrundfarbe der Main Camera für dieses Biom.")]
    public bool overrideCameraColor = true;
    public Color cameraBackgroundColor = new Color(0.05f, 0.08f, 0.12f, 1f);
}

public class BiomeBackgroundController : MonoBehaviour
{
    public static BiomeBackgroundController Instance { get; private set; }

    [Header("Fallback (falls für ein Biom noch kein eigener Hintergrund existiert)")]
    [SerializeField] private ZoneType fallbackZone = ZoneType.Forest;

    [Header("Biom-Zuordnungen")]
    [SerializeField] private List<BiomeBackgroundEntry> backgrounds = new List<BiomeBackgroundEntry>();

    private ZoneType? currentZone;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        // Beim Start direkt den Fallback aktivieren, damit nie Unity-Blau sichtbar ist
        SetBiome(fallbackZone, forceReset: true);
    }

    /// <summary>
    /// Aktiviert den passenden Hintergrund für das Biom und synchronisiert die Parallax-Ebenen.
    /// </summary>
    public void SetBiome(ZoneType zone, bool forceReset = false)
    {
        BiomeBackgroundEntry targetEntry = FindEntry(zone) ?? FindEntry(fallbackZone);

        for (int i = 0; i < backgrounds.Count; i++)
        {
            BiomeBackgroundEntry entry = backgrounds[i];
            if (entry == null || entry.backgroundRoot == null) continue;

            bool shouldBeActive = (entry == targetEntry);
            if (entry.backgroundRoot.activeSelf != shouldBeActive)
            {
                entry.backgroundRoot.SetActive(shouldBeActive);
            }
        }

        if (targetEntry != null)
        {
            if (targetEntry.overrideCameraColor && Camera.main != null)
            {
                Camera.main.clearFlags = CameraClearFlags.SolidColor;
                Camera.main.backgroundColor = targetEntry.cameraBackgroundColor;
            }

            if (forceReset || !currentZone.HasValue || currentZone.Value != zone)
            {
                ResetActiveParallaxOrigins(targetEntry.backgroundRoot);
            }
        }

        currentZone = zone;
    }

    /// <summary>
    /// Ruft ResetOrigin() auf allen aktiven Parallax-Ebenen auf (z. B. nach einem Raum-Teleport).
    /// </summary>
    public void ResetCurrentParallax()
    {
        if (!currentZone.HasValue) return;
        BiomeBackgroundEntry entry = FindEntry(currentZone.Value) ?? FindEntry(fallbackZone);
        if (entry != null && entry.backgroundRoot != null)
        {
            ResetActiveParallaxOrigins(entry.backgroundRoot);
        }
    }

    private void ResetActiveParallaxOrigins(GameObject root)
    {
        if (root == null) return;
        ParallaxLayer[] layers = root.GetComponentsInChildren<ParallaxLayer>(true);
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i].ResetOrigin();
        }
    }

    private BiomeBackgroundEntry FindEntry(ZoneType zone)
    {
        for (int i = 0; i < backgrounds.Count; i++)
        {
            if (backgrounds[i] != null && backgrounds[i].zoneType == zone && backgrounds[i].backgroundRoot != null)
            {
                return backgrounds[i];
            }
        }
        return null;
    }
}