using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class BiomeTileVisualEntry
{
    public ZoneType zoneType;

    [Tooltip("1 oder mehrere 1x1 Mini-Weltkarten-Sprites für dieses Biom. Bei mehreren wird pro Koordinate variiert.")]
    public List<Sprite> builtSprites = new List<Sprite>();

    [Tooltip("Farb-Tint für das Sprite (Weiß = Originalfarben des Bildes).")]
    public Color spriteTint = Color.white;

    [Tooltip("Spiegelt manche Kacheln zufällig horizontal – verdoppelt die optische Abwechslung bei Bäumen/Ruinen.")]
    public bool allowHorizontalFlip = true;
}

[CreateAssetMenu(fileName = "MacroGridTheme_Default", menuName = "Slimily/Grid/Macro Grid Theme")]
public class MacroGridThemeSO : ScriptableObject
{
    [Header("Kamera-Hintergrund (Killt das Unity-Blau)")]
    public bool overrideMacroCameraBackground = true;
    public Color macroCameraBackgroundColor = new Color(0.035f, 0.043f, 0.067f, 1f); // #090B11

    [Header("Leere Felder / Nebel (CellState.Empty)")]
    [Tooltip("Optionales ruhiges Sprite für leere Nebel-Felder (leer = Standard-Quadrat).")]
    public Sprite emptyFogSprite;
    public Color emptyFogColor = new Color(0.065f, 0.075f, 0.105f, 1f);
    public Color purpleBorderFogColor = new Color(0.14f, 0.07f, 0.19f, 1f);
    public Color blackVoidFogColor = new Color(0.025f, 0.02f, 0.035f, 1f);

    [Header("Blockierte Felder (CellState.Blocked)")]
    public Sprite blockedCellSprite;
    public Color blockedCellColor = new Color(0.10f, 0.14f, 0.24f, 1f);

    [Header("Symbol-Lesbarkeit auf Mini-Kacheln")]
    [Tooltip("Zeichnet eine dezente dunkle Kreis-Plakette hinter Symbole (Altar, Sanduhr, ?, Truhe).")]
    public bool showAttributeBackdrop = true;
    public Color attributeBackdropColor = new Color(0.04f, 0.05f, 0.08f, 0.72f);

    [Header("Gebaute Biom-Kacheln (Option B: Mini-Weltkarte)")]
    public List<BiomeTileVisualEntry> biomeVisuals = new List<BiomeTileVisualEntry>
    {
        new BiomeTileVisualEntry { zoneType = ZoneType.Hub, allowHorizontalFlip = false },
        new BiomeTileVisualEntry { zoneType = ZoneType.Forest, allowHorizontalFlip = true },
        new BiomeTileVisualEntry { zoneType = ZoneType.Ruins, allowHorizontalFlip = true },
        new BiomeTileVisualEntry { zoneType = ZoneType.Ocean, allowHorizontalFlip = true },
        new BiomeTileVisualEntry { zoneType = ZoneType.Swamp, allowHorizontalFlip = true },
        new BiomeTileVisualEntry { zoneType = ZoneType.PurpleNightmare, allowHorizontalFlip = true },
        new BiomeTileVisualEntry { zoneType = ZoneType.BlackVoid, allowHorizontalFlip = true }
    };

    public bool TryGetBuiltVisual(ZoneType zone, int x, int y, out Sprite sprite, out Color tint, out bool flipX)
    {
        sprite = null;
        tint = Color.white;
        flipX = false;

        if (biomeVisuals == null) return false;

        for (int i = 0; i < biomeVisuals.Count; i++)
        {
            BiomeTileVisualEntry entry = biomeVisuals[i];
            if (entry == null || entry.zoneType != zone) continue;
            if (entry.builtSprites == null || entry.builtSprites.Count == 0) return false;

            // Deterministischer Hash aus (x, y), damit jede Kachel dauerhaft ihre Variante behält
            int hash = Mathf.Abs((x * 73856093) ^ (y * 19349663));
            Sprite candidate = entry.builtSprites[hash % entry.builtSprites.Count];
            if (candidate == null) return false;

            sprite = candidate;
            tint = entry.spriteTint.a > 0.01f ? entry.spriteTint : Color.white;
            flipX = entry.allowHorizontalFlip && ((hash / 7) % 2 == 1);
            return true;
        }

        return false;
    }
}