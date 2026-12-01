// Assets/Scripts/Crypt/ShellStand.cs
// Перевод: текст через Loc
using UnityEngine;
using Sinbinder.Core;
using Sinbinder.Gameplay;

namespace Sinbinder.Crypt
{
    /// <summary>
    /// Тело на столе: его берут и несут к устройству.
    ///
    /// Табличка говорит, <b>к чему тело тянет душу</b>, а не сколько
    /// у него здоровья. Оболочка в этой игре — не набор характеристик,
    /// а давление: «тело волка добавляет Гнева и отнимает Терпения»
    /// (<c>ShellData</c>). Показав вместо этого крепость и скорость,
    /// мы бы описали не ту механику.
    ///
    /// Тела не кончаются: подставка — не склад, а витрина. Считать
    /// оболочки имеет смысл там, где их добывают, и это работа основной
    /// игры, а не полигона.
    /// </summary>
    public class ShellStand : CryptInteractable
    {
        [SerializeField] private ShellType _shell = ShellType.Zombie;

        public ShellType Shell => _shell;

        public override string Label
        {
            get
            {
                var data = ShellLibrary.Get(_shell);
                string pull = data != null ? data.DescribeBias() : Loc.T("Тело ничего не навязывает.");
                // «Перетягивание»: из чего это тело и что есть на столе (Remains).
                if (Remains.Counted) pull += "\n" + Remains.Ledger();
                return $"{CryptHands.ShellName(_shell)}\n{pull}";
            }
        }

        protected override string Hint
            => CryptHands.Empty
                ? Loc.F("{0} — взять на {1}.", Flat(Label), InteractionKey)
                : Loc.F("{0}. В руках {1}.", Flat(Label), CryptHands.What);

        protected override void Use()
        {
            // «Перетягивание»: стол — склад. Ноша на плечах — положить; тело с подставки — из материала (Remains).
            if (Remains.Counted && Remains.Carrying) { Remains.Lay(); return; }

            if (!CryptHands.Empty)
            {
                Say(Loc.F("Руки заняты: {0}.", CryptHands.What));
                return;
            }

            if (Remains.Counted)
            {
                if (!Remains.Enough(_shell)) { Say(Loc.F("Не из чего: {0}. Принесите тела с поля.", Remains.Ledger())); return; }
                Remains.Spend(_shell);
            }

            CryptHands.TakeShell(_shell);
            Say(Loc.F("Взято тело: {0}.", CryptHands.ShellName(_shell)));
        }

        /// <summary>Настроить из сборщика сцены.</summary>
        public void Set(ShellType shell) => _shell = shell;
    }
}
