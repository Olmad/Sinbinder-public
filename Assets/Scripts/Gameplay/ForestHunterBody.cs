using System;
using System.Collections.Generic;
using Sinbinder.Core;
using Sinbinder.Inventory;

namespace Sinbinder.Gameplay
{
    // Detached data only. The scene adapter still has to authenticate the
    // settled forest, reserve identities atomically, and place real actors on
    // tested navigation. Preparing data authorizes no creation or movement.
    internal sealed class ForestHunterBody : IForestHunterBodySnapshot
    {
        private readonly SoulData _soul;
        private readonly EquippedItem[] _gear;
        private readonly string _title;
        private readonly bool _commander, _legendary;
        private readonly float _hp, _max;

        public string BodyId { get; }
        public string SoulId => _soul.Id;
        public string PersonId => _soul.PersonId;

        private ForestHunterBody(Warrior source, Damageable body, SoulData soul, EquippedItem[] gear)
        {
            BodyId = source.Id;
            _soul = soul;
            _gear = gear;
            _title = AOS.TitleManager.TitleOf(source);
            _commander = source.IsCommander;
            _legendary = source.Reputation.LegendaryUnlocked;
            _hp = body.HP;
            _max = body.MaxHP;
        }

        internal static ForestHunterBody CaptureLivingEnemy(Warrior source, Damageable body)
        {
            if (source == null || body == null || !ReferenceEquals(body.Warrior, source)
                || !source.isActiveAndEnabled || source.Team != Team.Enemy || source.Shell != ShellType.Living
                || source.IsDead || body.IsDead || body.HasRetreated || source.Soul == null
                || string.IsNullOrWhiteSpace(source.Id) || string.IsNullOrWhiteSpace(source.Soul.Id)
                || string.IsNullOrWhiteSpace(source.Soul.PersonId) || string.IsNullOrWhiteSpace(source.Soul.Name)
                || !Trades.OfOrder(source.Soul.Trade)
                || !(body.HP > 0f && body.HP <= body.MaxHP) || float.IsInfinity(body.MaxHP))
                return null;

            // Capture memory/gear by value. No scene references or mutable
            // data returned to the old warrior are kept in the journey.
            var spectra = source.Soul.CopySpectra();
            if (!SoulData.IsValidRosterSpectra(spectra)) return null;
            var equipped = source.CaptureEquipment();
            if (equipped == null) return null;
            var slots = new HashSet<GearSlot>();
            var itemIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in equipped)
                if (!entry.IsValid || string.IsNullOrWhiteSpace(entry.Item.Id)
                    || !slots.Add(entry.Slot) || !itemIds.Add(entry.Item.Id))
                    return null;

            return new ForestHunterBody(source, body, CopySoul(source.Soul, spectra), CopyGear(equipped));
        }

        private static SoulData CopySoul(SoulData source, float[] spectra)
        {
            // This is existing identity reconstruction with an actual bound
            // spectrum. The legacy path that generates a fresh ID never runs.
            var copy = SoulData.FromRoster(source.Name, source.Sin, source.Moral, source.SinIntensity,
                source.Level, spectra, MemorySeed.Copy(source.Memory), source.Gender, source.Id,
                source.Kin, source.PersonId);
            copy.SetTrade(source.Trade);
            copy.Remember(source.EarnedTitle);
            return copy;
        }

        private static EquippedItem[] CopyGear(IReadOnlyList<EquippedItem> source)
        {
            var copy = new EquippedItem[source.Count];
            for (int i = 0; i < copy.Length; i++)
                copy[i] = new EquippedItem { Slot = source[i].Slot,
                    Item = source[i].Item.CopyIdentitySnapshot() };
            return copy;
        }

        internal sealed class Prepared
        {
            internal readonly string BodyId, Title;
            internal readonly SoulData Soul;
            internal readonly bool Commander, Legendary;
            internal readonly float Health, MaxHealth;
            internal readonly IReadOnlyList<EquippedItem> Gear;
            internal const ShellType Shell = ShellType.Living;
            internal const Team Side = Team.Enemy;

            internal Prepared(ForestHunterBody snapshot)
            {
                BodyId = snapshot.BodyId;
                Title = snapshot._title;
                Soul = CopySoul(snapshot._soul, snapshot._soul.CopySpectra());
                Commander = snapshot._commander;
                Legendary = snapshot._legendary;
                Health = snapshot._hp;
                MaxHealth = snapshot._max;
                Gear = Array.AsReadOnly(CopyGear(snapshot._gear));
            }
        }

        // identityFree is a read-only check for all three occupied identity
        // domains in this scene. Reserving and committing the batch is a
        // separate operation owned by a future actor adapter, not this method.
        internal static bool TryPrepare(IReadOnlyList<ForestHunterDeparture> receipt,
                Func<string, string, string, bool> identityFree, out IReadOnlyList<Prepared> batch)
        {
            batch = null;
            if (receipt == null) return false;
            if (receipt.Count == 0) { batch = Array.Empty<Prepared>(); return true; }
            if (identityFree == null) return false;

            var sources = new List<ForestHunterBody>(receipt.Count);
            var bodies = new HashSet<string>(StringComparer.Ordinal);
            var souls = new HashSet<string>(StringComparer.Ordinal);
            var people = new HashSet<string>(StringComparer.Ordinal);
            var items = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in receipt)
            {
                if (!member.Valid || !(member.Body is ForestHunterBody data)
                    || member.BodyId != data.BodyId || member.SoulId != data.SoulId
                    || member.PersonId != data.PersonId || member.Trade != data._soul.Trade
                    || member.Health != data._hp || member.MaxHealth != data._max
                    || !bodies.Add(data.BodyId) || !souls.Add(data.SoulId) || !people.Add(data.PersonId))
                    return false;
                foreach (var equipped in data._gear)
                    if (!items.Add(equipped.Item.Id)) return false;
                sources.Add(data);
            }

            foreach (var data in sources)
                if (!identityFree(data.BodyId, data.SoulId, data.PersonId)) return false;

            var prepared = new List<Prepared>(sources.Count);
            foreach (var data in sources) prepared.Add(new Prepared(data));
            batch = prepared.AsReadOnly();
            return true;
        }
    }
}
