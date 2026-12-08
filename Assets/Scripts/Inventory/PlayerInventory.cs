// Перевод: текст через Loc
using System.Collections.Generic;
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

        private List<InventoryItem> _items = new();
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
            if (newItem.Type == ItemType.Gold)
            {
                _gold += newItem.Quantity;
                OnInventoryChanged?.Invoke();
                return true;
            }

            if (_items.Count >= _maxSlots)
            {
                Debug.Log("[INVENTORY] Нет места!");
                return false;
            }

            _items.Add(newItem);
            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool RemoveItem(string itemId)
        {
            var item = _items.Find(i => i.Id == itemId);
            if (item == null) return false;
            _items.Remove(item);
            OnInventoryChanged?.Invoke();
            return true;
        }

        /// <summary>Take custody of a non-gold item only after its current owner released it.</summary>
        internal bool ReceiveFrom(InventoryItem item, System.Func<bool> release)
        {
            if (item == null || item.Type == ItemType.Gold || release == null ||
                _items.Count >= _maxSlots || _items.Exists(existing => SameItem(existing, item)))
                return false;

            if (!release()) return false;
            _items.Add(item);
            OnInventoryChanged?.Invoke();
            return true;
        }

        /// <summary>Worn gear may return into the same slot that the outgoing piece vacates.</summary>
        internal bool TradeTo(InventoryItem offered, InventoryItem replaced, System.Func<bool> accept)
        {
            if (offered == null || offered.Type == ItemType.Gold || accept == null) return false;
            int i = _items.IndexOf(offered); // exact object seen in this player's bag
            if (i < 0) return false;
            if (replaced != null && (replaced.Type == ItemType.Gold ||
                _items.Exists(existing => SameItem(existing, replaced)))) return false;

            if (!accept()) return false;
            if (replaced == null) _items.RemoveAt(i);
            else _items[i] = replaced;
            OnInventoryChanged?.Invoke();
            return true;
        }

        private static bool SameItem(InventoryItem existing, InventoryItem item)
            => existing == item ||
               (existing != null && !string.IsNullOrEmpty(item.Id) && existing.Id == item.Id);

        public List<InventoryItem> GetAllItems() => _items;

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
            OnInventoryChanged?.Invoke();
            OnStorageChanged?.Invoke();
        }

        /// <summary>Мешок из записи: всё, что было, — заменить тем, что записано.</summary>
        public void ReplaceItems(IEnumerable<InventoryItem> items)
        {
            _items.Clear();
            if (items != null)
                foreach (var item in items)
                    if (item != null && item.Type != ItemType.Gold) _items.Add(item);
            OnInventoryChanged?.Invoke();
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
            OnInventoryChanged?.Invoke();
        }

        public void AddGold(int amount)
        {
            _gold += amount;
            OnInventoryChanged?.Invoke();
        }

        public bool SpendGold(int amount)
        {
            if (_gold < amount) return false;
            _gold -= amount;
            OnInventoryChanged?.Invoke();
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
