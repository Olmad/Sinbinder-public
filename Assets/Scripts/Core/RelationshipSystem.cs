// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.AOS;

namespace Sinbinder.Core
{
    public class RelationshipSystem
    {
        private MemoryProcessor _memoryProcessor;

        public RelationshipSystem(MemoryProcessor memoryProcessor)
        {
            _memoryProcessor = memoryProcessor;
        }

        public float GetRelationship(string warriorId, string targetId)
        {
            if (_memoryProcessor == null) return 0f;
            float totalScore = 0f;
            var memories = _memoryProcessor.GetMemoriesById(warriorId);
            float currentTime = Time.time;
            foreach (var memory in memories)
            {
                if (memory.TargetID != targetId) continue;
                totalScore += memory.GetCurrentStrength(currentTime);
            }
            return Mathf.Clamp(totalScore, -100f, 100f);
        }

        /// <summary>For a player-facing consequence, missing data is
        /// unknown, not a neutral relationship. Read the same score the
        /// AOS reads; never maintain a second relationship ledger.</summary>
        public float? ReadForNotice(string warriorId, string targetId)
        {
            if (_memoryProcessor == null || string.IsNullOrEmpty(warriorId)
                || string.IsNullOrEmpty(targetId) || warriorId == targetId) return null;
            return GetRelationship(warriorId, targetId);
        }

        // This describes the signed aggregate of existing memories,
        // not a new relationship class, promise of help or reciprocal bond.
        public static string DescribeCurrent(string target, float? score)
        {
            if (string.IsNullOrEmpty(target) || !score.HasValue ||
                float.IsNaN(score.Value) || float.IsInfinity(score.Value) ||
                System.Math.Abs(score.Value) <= 0.0001f) return "";
            return score.Value > 0f
                ? Loc.F("Воспоминания о воине {0} в сумме положительные.", target)
                : Loc.F("Воспоминания о воине {0} в сумме отрицательные.", target);
        }

        public static string DescribeChange(string observer, string target, float? before, float? after)
        {
            if (!before.HasValue || !after.HasValue
                || float.IsNaN(before.Value) || float.IsInfinity(before.Value)
                || float.IsNaN(after.Value) || float.IsInfinity(after.Value)
                || System.Math.Abs(after.Value - before.Value) <= 0.0001f) return "";
            return after.Value > before.Value
                ? Loc.F("{0}: отношение к воину {1} улучшилось.", observer, target)
                : Loc.F("{0}: отношение к воину {1} ухудшилось.", observer, target);
        }

        [System.Obsolete("Use real events instead of direct manipulation.")]
        public void Change(string warriorId, string targetId, float amount)
        {
            if (_memoryProcessor == null) return;
            EmotionType emotion = amount > 0 ? EmotionType.Hope : EmotionType.Anger;
            float importance = Mathf.Abs(amount) / 50f;
            _memoryProcessor.CreateMemoryById(warriorId, "LegacyChange", targetId, emotion, importance);
        }
    }
}