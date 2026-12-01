// Перевод: текст через Loc
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sinbinder.AOS
{
    /// <summary>Воспоминание в файле: чьё оно и сколько ему секунд (не Time.time — часы сессии).</summary>
    [Serializable]
    public class SavedMemory
    {
        public string Owner;
        public string EventType;
        public string TargetID;
        // Stable identity, if the target was known at the time of the event.
        public string TargetPersonId;
        public int Emotion;
        public float Importance;
        public float DecayRate;
        public float Age;

        internal bool IsValidForTransfer()
            => !string.IsNullOrEmpty(Owner) && !string.IsNullOrEmpty(EventType) &&
               Enum.IsDefined(typeof(EmotionType), Emotion) &&
               !float.IsNaN(Importance) && !float.IsInfinity(Importance) && Importance >= 0f && Importance <= 1f &&
               !float.IsNaN(DecayRate) && !float.IsInfinity(DecayRate) && DecayRate >= 0f &&
               !float.IsNaN(Age) && !float.IsInfinity(Age) && Age >= 0f;

        internal SavedMemory CopyAtAge(float extraAge, string newOwner = null)
            => new SavedMemory
            {
                Owner = newOwner ?? Owner, EventType = EventType,
                TargetID = newOwner != null && TargetID == Owner ? newOwner : TargetID ?? "",
                TargetPersonId = TargetPersonId,
                Emotion = Emotion, Importance = Importance, DecayRate = DecayRate,
                Age = Age + Math.Max(0f, extraAge),
            };

        internal MemoryRecord ToLive(float now)
            => new MemoryRecord
            {
                EventType = EventType, TargetID = TargetID ?? "", TargetPersonId = TargetPersonId, Emotion = (EmotionType)Emotion,
                Importance = Importance, DecayRate = DecayRate, CreationTime = now - Age,
            };
    }

    [Serializable]
    public class MemoryRecord
    {
        public string EventType;
        public string TargetID;
        // Stable identity, if the target was known at the time of the event.
        public string TargetPersonId;
        public EmotionType Emotion;      // Теперь enum
        public float Importance;         // 0..1
        public float DecayRate;          // скорость забывания
        public float CreationTime;       // Time.time в момент создания

        // A known person can only match the same known person. A missing
        // identity is not evidence that the old body still belongs to them.
        // Preserve body-address matching only for two legacy/unknown records.
        internal bool MatchesTarget(string bodyId, string personId)
            => !string.IsNullOrEmpty(TargetPersonId) || !string.IsNullOrEmpty(personId)
                ? !string.IsNullOrEmpty(TargetPersonId) && TargetPersonId == personId
                : (TargetID ?? "") == (bodyId ?? "");

        internal static Dictionary<string, string> UniqueLivingBodies(IEnumerable<KeyValuePair<string, string>> bodies)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var body in bodies)
            {
                if (string.IsNullOrEmpty(body.Key) || string.IsNullOrEmpty(body.Value)) continue;
                if (!result.TryGetValue(body.Key, out var previous)) result.Add(body.Key, body.Value);
                else if (previous != body.Value) result[body.Key] = null;

                // Two people sharing one live body address is just as ambiguous
                // as one person appearing in two live bodies.
                if (!owners.TryGetValue(body.Value, out var owner)) owners.Add(body.Value, body.Key);
                else if (owner != body.Key)
                {
                    result[owner] = null;
                    result[body.Key] = null;
                }
            }
            return result;
        }

        // A projected address is for current AOS decisions only. Original
        // record and event time stay unchanged for persistence and history.
        internal MemoryRecord ProjectTarget(IReadOnlyDictionary<string, string> current)
        {
            if (string.IsNullOrEmpty(TargetPersonId) || current == null) return this;
            // When the person is absent, never expose their historical body
            // as a current target: it may now belong to somebody else.
            current.TryGetValue(TargetPersonId, out var bodyId);
            if ((bodyId ?? "") == TargetID) return this;
            return new MemoryRecord
            {
                EventType = EventType, TargetID = bodyId ?? "", TargetPersonId = TargetPersonId,
                Emotion = Emotion, Importance = Importance, DecayRate = DecayRate, CreationTime = CreationTime,
            };
        }

        /// <summary>A brief, read-only account of the strongest surviving
        /// social memory. Unknown events are not translated into invented
        /// stories. A missing or ambiguous name still permits the true
        /// remembered event to be described, without identifying anyone.</summary>
        public static string DescribeStrongestSocial(IEnumerable<MemoryRecord> memories,
            float now, Func<MemoryRecord, string> visibleName)
        {
            MemoryRecord best = null;
            float strength = 0.05f;
            if (memories != null)
                foreach (var memory in memories)
                {
                    if (memory == null) continue;
                    switch (memory.EventType)
                    {
                        case "AllySavedMe": case "SavedAlly": case "AllyBetrayedMe":
                        case "WitnessedBetrayal": case "AllyDied": case "EnemyKilledAlly":
                        case "MurderedMe": break;
                        default: continue;
                    }
                    float vivid = Math.Abs(memory.GetCurrentStrength(now));
                    if (float.IsNaN(vivid) || float.IsInfinity(vivid) || vivid <= strength) continue;
                    best = memory;
                    strength = vivid;
                }
            if (best == null) return "";
            string name = visibleName?.Invoke(best);
            bool known = !string.IsNullOrEmpty(name);
            switch (best.EventType)
            {
                case "AllySavedMe": return known ? Core.Loc.F("Помню, кто мне помог: {0}.", name)
                    : Core.Loc.T("Помню, как мне помогли.");
                case "SavedAlly": return known ? Core.Loc.F("Помню, кому довелось помочь: {0}.", name)
                    : Core.Loc.T("Помню, как довелось помочь товарищу.");
                case "AllyBetrayedMe": return known ? Core.Loc.F("Помню, кто меня предал: {0}.", name)
                    : Core.Loc.T("Помню, как меня предали.");
                case "WitnessedBetrayal": return known ? Core.Loc.F("Помню предательство. Имя помню: {0}.", name)
                    : Core.Loc.T("Помню предательство.");
                case "AllyDied": return known ? Core.Loc.F("Помню гибель товарища: {0}.", name)
                    : Core.Loc.T("Помню гибель товарища.");
                case "EnemyKilledAlly": return known ? Core.Loc.F("Помню, кто убил моего товарища: {0}.", name)
                    : Core.Loc.T("Помню, как убили моего товарища.");
                case "MurderedMe": return known ? Core.Loc.F("Помню своего убийцу: {0}.", name)
                    : Core.Loc.T("Помню свою смерть.");
                default: return "";
            }
        }

        // Для обратной совместимости — вычисляемое свойство
        public float Strength => GetCurrentStrength(Time.time);

        // Пустой конструктор для сериализации
        public MemoryRecord() { }

        // Основной конструктор
        public MemoryRecord(string targetID, string eventType, EmotionType emotion, float importance, float decayRate = 0.01f)
        {
            TargetID = targetID;
            EventType = eventType;
            Emotion = emotion;
            Importance = Mathf.Clamp01(importance);
            DecayRate = decayRate;
            CreationTime = Time.time;
        }

        /// <summary>
        /// Текущая сила воспоминания с учётом затухания.
        /// Формула: Strength = Importance * |вес эмоции| * Recency * знак веса
        /// Recency = 1 / (1 + Age * DecayRate)
        /// </summary>
        public float GetCurrentStrength(float currentTime)
        {
            float age = currentTime - CreationTime;
            float recency = 1f / (1f + age * DecayRate);
            float emotionWeight = GetEmotionWeight(Emotion);
            return Importance * Mathf.Abs(emotionWeight) * recency * Mathf.Sign(emotionWeight);
        }

        // Веса эмоций (возьми свои или эти, основанные на твоих описаниях)
        public static float GetEmotionWeight(EmotionType emotion)
        {
            return emotion switch
            {
                EmotionType.Joy      =>  1.0f,
                EmotionType.Hope     =>  0.8f,
                EmotionType.Calm     =>  0.3f,
                EmotionType.Surprise =>  0.5f,
                EmotionType.Fear     => -0.8f,
                EmotionType.Anger    => -1.3f,
                EmotionType.Sadness  => -0.5f,
                EmotionType.Disgust  => -0.7f,
                _                    =>  0.2f
            };
        }
    }
}