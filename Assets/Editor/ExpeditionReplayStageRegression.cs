using System;
using System.Reflection;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.UI;
using UnityEditor;
using UnityEngine;

// Run in Edit Mode or with -batchmode -executeMethod ExpeditionReplayStageRegression.Run.
public static class ExpeditionReplayStageRegression
{
    [MenuItem("Tools/Sinbinder/Verify replay stage labels")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run in Edit Mode.");
        var method = typeof(ExpeditionReplayViewer).GetMethod("StageName",
            BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(ExpeditionReplayKind) }, null);
        if (method == null) throw new MissingMethodException("ExpeditionReplayViewer.StageName");
        var cases = new (ExpeditionReplayKind kind, string ru, string en)[]
        {
            (ExpeditionReplayKind.Departure, "Выступление", "Departure"),
            (ExpeditionReplayKind.March, "Маршрут", "March"),
            (ExpeditionReplayKind.CommandDecision, "Решение командира", "Command decision"),
            (ExpeditionReplayKind.CombatAction, "Боевой эпизод", "Combat encounter"),
            (ExpeditionReplayKind.Loot, "Добыча", "Loot"),
            (ExpeditionReplayKind.Return, "Возвращение", "Return"),
            ((ExpeditionReplayKind)int.MaxValue, "Событие", "Event")
        };
        var original = Loc.Language;
        var previous = original == Loc.Source ? null : Resources.Load<TextAsset>("Lang/" + original);
        if (original != Loc.Source && previous == null)
            throw new InvalidOperationException("Cannot restore original catalog.");
        var catalog = Resources.Load<TextAsset>("Lang/en");
        if (catalog == null) throw new InvalidOperationException("Missing English catalog.");
        try
        {
            foreach (var language in new[] { "en", "ru", "en" })
            {
                Loc.Use(language, language == "en" ? catalog.text : null);
                foreach (var item in cases)
                {
                    var expected = language == "en" ? item.en : item.ru;
                    var actual = (string)method.Invoke(null, new object[] { item.kind });
                    if (actual != expected)
                        throw new InvalidOperationException($"{language}/{item.kind}: expected {expected}, got {actual}");
                }
            }
            Debug.Log("PASS: 21 production replay stage label checks (EN/RU/EN).");
        }
        finally { Loc.Use(original, previous == null ? null : previous.text); }
    }
}
