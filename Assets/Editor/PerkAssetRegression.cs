using System;
using System.Collections.Generic;
using Sinbinder.Core;
using UnityEditor;
using UnityEngine;

// Read-only observation of the imported asset, not the initializer's in-memory objects.
public static class PerkAssetRegression
{
    [MenuItem("Tools/Sinbinder/Inspect serialized perk database")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run in Edit Mode.");
        var db = Resources.Load<PerkDatabase>("PerkDatabase");
        if (db == null || db.AllPerks == null)
            throw new InvalidOperationException("Missing PerkDatabase or AllPerks.");

        var names = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int nullPerks = 0, unnamed = 0, nullLists = 0, nullEffects = 0;
        int effects = 0, actions = 0, named = 0;
        for (int i = 0; i < db.AllPerks.Count; i++)
        {
            var perk = db.AllPerks[i];
            if (perk == null) { nullPerks++; continue; }
            if (string.IsNullOrEmpty(perk.PerkName)) unnamed++;
            else
            {
                named++;
                names.TryGetValue(perk.PerkName, out int count);
                names[perk.PerkName] = count + 1;
            }
            if (perk.Effects == null) { nullLists++; continue; }
            for (int j = 0; j < perk.Effects.Count; j++)
            {
                var effect = perk.Effects[j];
                if (effect == null) { nullEffects++; continue; }
                effects++;
                if (effect.UnlockedAction.HasValue) actions++;
                Debug.Log($"PERK_ASSET effect [{i},{j}] name={perk.PerkName} condition={effect.Condition} action={effect.UnlockedAction?.ToString() ?? "<null>"} modifier={effect.ScoreModifier}");
            }
        }
        int duplicateNames = 0;
        foreach (var pair in names)
        {
            if (pair.Value <= 1) continue;
            duplicateNames++;
            Debug.Log($"PERK_ASSET duplicate name={pair.Key} count={pair.Value}");
        }
        Debug.Log($"PERK_ASSET observed path={AssetDatabase.GetAssetPath(db)} entries={db.AllPerks.Count} named={named} uniqueNames={names.Count} duplicateNames={duplicateNames} duplicateEntries={named - names.Count} nullPerks={nullPerks} unnamed={unnamed} nullEffectLists={nullLists} nullEffects={nullEffects} effects={effects} unlockedActionHasValue={actions} unlockedActionMissing={effects - actions}");
        Debug.Log("PERK_ASSET observation complete; no assertion about resolver scoring or duplicate application.");
    }
}
