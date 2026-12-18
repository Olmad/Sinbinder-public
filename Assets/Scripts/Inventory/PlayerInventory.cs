// Перевод: текст через Loc
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Sinbinder.Inventory
{
    /// <summary>
    /// Мешок Греховода — его личный инвентарь (docs/34-GEAR.md §9.1,
    /// решение автора 24 сентября). Не «запасы отряда» без места: его
    /// несёт сам Греховод, поэтому он и уходит с ним из сцены в сцену.
    /// Воинам вещи передают отсюда из рук в руки (<see cref="Gameplay.SquadGear"/>).
    /// Золото здесь же — кошель Греховода; в склепе он кладёт его в казну.
    /// </summary>
    public class PlayerInventory : MonoBehaviour
    {
        public static PlayerInventory Instance { get; private set; }

        [SerializeField] private int _maxSlots = 8;
        [SerializeField] private int _baseMaxSlots = 50;

        private readonly List<InventoryItem> _items = new();
        private ReadOnlyCollection<InventoryItem> _itemView;
        private List<StorageItem> _storage = new();
        private int _gold = 0;

        public System.Action OnInventoryChanged;
        public System.Action OnStorageChanged;

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        public bool AddItem(InventoryItem newItem)
        {
            if (newItem == null) return false;
            if (newItem.Type == ItemType.Gold) return AddGold(newItem.Quantity);

            if (HasMatchingItem(newItem)) return false;
            if (_items.Count >= _maxSlots)
            {
                Debug.Log("[INVENTORY] Нет места!");
                return false;
            }

            _items.Add(newItem);
            NotifyInventoryChanged();
            return true;
        }

        public bool RemoveItem(string itemId)
        {
            var item = _items.Find(i => i.Id == itemId);
            if (item == null) return false;
            _items.Remove(item);
            NotifyInventoryChanged();
            return true;
        }

        public ReadOnlyCollection<InventoryItem> GetAllItems() => _itemView ??= _items.AsReadOnly();

        internal bool HasMatchingItem(InventoryItem item) => _items.Exists(item.SameItemAs);

        /// <summary>
        /// Проверяет состояние мешка и переносит вещи после успешного изменения снаряжения.
        /// Вызывающий обновляет отряд и уведомляет наблюдателей после обеих частей обмена.
        /// </summary>
        internal bool TryExchangeGear(InventoryItem fromBag, InventoryItem toBag, System.Func<bool> changeWearer)
        {
            if (changeWearer == null || (fromBag == null && toBag == null) || fromBag?.Type == ItemType.Gold)
                return false;
            int index = fromBag == null ? -1 : _items.IndexOf(fromBag);
            if (fromBag != null && index < 0) return false;
            if (toBag != null && (toBag.Type == ItemType.Gold || HasMatchingItem(toBag) ||
                (index < 0 && _items.Count >= _maxSlots))) return false;

            if (!changeWearer()) return false;
            if (index < 0) _items.Add(toBag);
            else if (toBag == null) _items.RemoveAt(index);
            else _items[index] = toBag;
            return true;
        }

        internal void NotifyInventoryChanged()
        {
            try { OnInventoryChanged?.Invoke(); }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        /// <summary>
        /// Новая игра: мешок пуст, кошель пуст (автор, 26.10: «если начать сначала — всё ломается:
        /// … предметы»). Мешок живёт между сценами, и без этого новая партия начиналась
        /// с добром прошлой.
        /// </summary>
        public void Forget()
        {
            _items.Clear();
            _storage.Clear();
            _gold = 0;
            NotifyInventoryChanged();
            OnStorageChanged?.Invoke();
        }

        /// <summary>Мешок из записи: всё, что было, — заменить тем, что записано.</summary>
        public void ReplaceItems(IEnumerable<InventoryItem> items)
        {
            _items.Clear();
            if (items != null)
                foreach (var item in items)
                    if (item != null && item.Type != ItemType.Gold) _items.Add(item);
            NotifyInventoryChanged();
        }
        public int Count => _items.Count;
        public int MaxSlots => _maxSlots;
        public int Gold => _gold;

        /// <summary>
        /// Поставить казну целиком. Нужно загрузке: складывать
        /// сохранённое золото через AddGold значило бы прибавлять
        /// его к тому, что уже лежит в кошельке этой сессии.
        /// </summary>
        public void SetGold(int amount)
        {
            _gold = amount < 0 ? 0 : amount;
            NotifyInventoryChanged();
        }

        /// <summary>Начисляет положительную сумму, если она помещается в кошель.</summary>
        public bool AddGold(int amount)
        {
            if (!TryCreditGold(amount)) return false;
            NotifyInventoryChanged();
            return true;
        }

        /// <summary>Вносит монеты без уведомления, пока перенос со стороны источника ещё не завершён.</summary>
        internal bool TryCreditGold(int amount)
        {
            if (amount <= 0 || (long)_gold + amount > int.MaxValue) return false;
            _gold += amount;
            return true;
        }

        public bool SpendGold(int amount)
        {
            if (!TryDebitGold(amount)) return false;
            if (amount > 0) NotifyInventoryChanged();
            return true;
        }

        internal bool TryDebitGold(int amount)
        {
            if (amount < 0 || _gold < amount) return false;
            _gold -= amount;
            return true;
        }

        public bool AddToStorage(StorageItem newItem)
        {
            foreach (var item in _storage)
            {
                if (item.Name == newItem.Name && item.Type == newItem.Type)
                {
                    int space = item.MaxStack - item.Quantity;
                    int toAdd = Mathf.Min(space, newItem.Quantity);
                    item.Quantity += toAdd;
                    newItem.Quantity -= toAdd;
                    if (newItem.Quantity <= 0)
                    {
                        OnStorageChanged?.Invoke();
                        return true;
                    }
                }
            }

            if (_storage.Count >= _baseMaxSlots) return false;
            _storage.Add(newItem);
            OnStorageChanged?.Invoke();
            return true;
        }

        public List<StorageItem> GetAllStorage() => _storage;
    }
}
