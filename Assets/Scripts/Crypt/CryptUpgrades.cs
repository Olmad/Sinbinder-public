// Перевод: текст через Loc
using Sinbinder.Core;
using UnityEngine.SceneManagement;
namespace Sinbinder.Crypt
{
    /// <summary>Что можно поставить в склепе.</summary>
    public enum Upgrade
    {
        /// <summary>Ледник: собранные души держатся дольше.</summary>
        Cellar = 0,

        /// <summary>Казна: с вылазок несут золото, и отряду есть чем заплатить.</summary>
        Treasury = 1,

        /// <summary>
        /// Каменные оковы: устройство связывания выдерживает голема.
        ///
        /// Слово автора от 13 сентября: «големов в лагере быть не должно —
        /// их можно получить только с улучшением устройства для связывания
        /// душ». До этого голем стоял на столе тел наравне с остальными
        /// и выбирался с первой души.
        /// </summary>
        Shackles = 2,
    }

    /// <summary>
    /// Улучшения склепа.
    ///
    /// Их два, и оба выбраны не за пользу вообще, а за то, что каждое
    /// берётся за <b>свой конец главной механики</b>:
    ///
    /// <list type="bullet">
    /// <item>Ледник продлевает жизнь собранной души — значит расширяет
    /// выбор тела, потому что тяжёлое тело истлевшую душу не примет
    /// (<see cref="Sinbinder.Core.ShellChoice"/>). Улучшение, которое
    /// возвращает игроку решение, а не прибавляет число.</item>
    /// <item>Казна даёт чем заплатить — то есть включает единственный
    /// рычаг, которым игрок может убрать причину отказа заранее.
    /// Долг измерен (<c>12-BALANCE.md</c>): без уплаты отказы у должника
    /// доходят до трёх четвертей.</item>
    /// </list>
    ///
    /// Мета-прогрессия склепа отложена целиком (<c>05-BOUNDS.md</c>),
    /// и это исключение сделано намеренно: два улучшения — не система
    /// строительства, а два рычага, которых игроку не хватало.
    ///
    /// Правило без Unity — проверяется стендом.
    /// </summary>
    public static class CryptUpgrades
    {
        public const int Limit = 3;
        public const string LaboratoryScene = "Crypt_Test";

        private sealed class State
        {
            internal readonly bool[] Installed = new bool[Limit];
            internal readonly bool[] Delivered = new bool[Limit];
            // 0 is empty; otherwise the saved value is (int)Upgrade + 1.
            // Using a nonzero ID makes absent/short old saves unambiguous.
            internal readonly int[] Sockets = new int[Limit];
        }

        private static State _campaign = new State();
        private static State _lab = new State();
        public static bool InLaboratory => SceneManager.GetActiveScene().name == LaboratoryScene;
        private static State Active => InLaboratory ? _lab : _campaign;
        private static State ForScene(string sceneName) => sceneName == LaboratoryScene ? _lab : _campaign;
        private static bool InRange(int index) => index >= 0 && index < Limit;

        /// <summary>
        /// Можно ли связать душу с этим телом при нынешних улучшениях.
        /// Голем — только с оковами; остальные — всегда.
        /// </summary>
        public static bool AllowsShell(Sinbinder.Core.ShellType shell)
            => shell != Sinbinder.Core.ShellType.Golem
               // «Перетягивание»: голем — только по рецепту из экспедиции (автор, 28.10), а не оковами склепа демо.
               || (Sinbinder.Gameplay.Lords.Active
                   ? Sinbinder.Gameplay.Trophies.Has(Sinbinder.Gameplay.Lords.Player, Sinbinder.Gameplay.Trophies.Kind.GolemRecipe)
                   : Installed(Upgrade.Shackles));

        /// <summary>Почему нельзя — словами, для журнала и устройства.</summary>
        public static string WhyNot(Sinbinder.Core.ShellType shell)
            => AllowsShell(shell) ? ""
               : Sinbinder.Gameplay.Lords.Active ? Loc.T("Голема не поднять без рецепта. Его добывают в экспедициях — на обозах Ордена.")
               : Loc.T("Устройство не выдержит камня. Нужны каменные оковы.");

        /// <summary>Поставлено ли.</summary>
        public static bool Installed(Upgrade what) => InRange((int)what) && Active.Installed[(int)what];

        /// <summary>Принесено с вылазки, но ещё не поставлено.</summary>
        public static bool Brought(Upgrade what)
            => InRange((int)what) && Active.Delivered[(int)what] && !Active.Installed[(int)what];

        /// <summary>Есть ли хоть что-то, ждущее гнезда.</summary>
        public static bool AnyBrought
        {
            get
            {
                for (int i = 0; i < Limit; i++)
                    if (Brought((Upgrade)i)) return true;
                return false;
            }
        }

        /// <summary>Первое из принесённого. Гнездо берёт то, что лежит.</summary>
        public static Upgrade FirstBrought()
        {
            for (int i = 0; i < Limit; i++)
                if (Brought((Upgrade)i)) return (Upgrade)i;

            return Upgrade.Cellar;
        }

        /// <summary>
        /// Принести с вылазки. Возвращает, что именно принесли, или
        /// <c>false</c>, если нести уже нечего: второго ледника не бывает.
        /// </summary>
        public static bool Bring(out Upgrade what)
        {
            var state = Active;
            for (int i = 0; i < Limit; i++)
            {
                if (state.Delivered[i] || state.Installed[i]) continue;

                state.Delivered[i] = true;
                what = (Upgrade)i;
                return true;
            }

            what = Upgrade.Cellar;
            return false;
        }

        public static bool AtSocket(int slot, out Upgrade what)
        {
            what = default;
            if (!InRange(slot)) return false;
            var state = Active;
            int index = state.Sockets[slot] - 1;
            if (!InRange(index) || !state.Installed[index]) return false;
            what = (Upgrade)index;
            return true;
        }

        // Use only from the physical socket entry point; the army
        // overview and supply command never install a delivered trophy.
        internal static bool TryInstallAtSocket(int slot, out Upgrade what)
        {
            what = default;
            var state = Active;
            if (!InRange(slot) || state.Sockets[slot] != 0 || !AnyBrought) return false;
            what = FirstBrought();
            state.Sockets[slot] = (int)what + 1;
            state.Installed[(int)what] = true;
            return true;
        }

        public static string Name(Upgrade what)
        {
            switch (what)
            {
                case Upgrade.Cellar:   return Loc.T("Ледник");
                case Upgrade.Treasury: return Loc.T("Казна");
                default:               return Loc.T("Каменные оковы");
            }
        }

        /// <summary>Что оно делает — словами и без цифр.</summary>
        public static string Does(Upgrade what)
        {
            switch (what)
            {
                case Upgrade.Cellar:
                    return Loc.T("Собранные души держатся дольше. Значит и тел им доступно больше.");
                case Upgrade.Treasury:
                    return Loc.T("С вылазок несут золото. Значит отряду есть чем заплатить.");
                default:
                    return Loc.T("Устройство выдерживает камень. Значит душу можно вселить в голема.");
            }
        }

        /// <summary>
        /// Во сколько раз ледник продлевает жизнь души. Читает
        /// <c>SoulManager</c>: срок остаётся его, а множитель — здешний.
        /// </summary>
        public static float FadeMultiplier => Installed(Upgrade.Cellar) ? 2f : 1f;

        // Snapshots belong to the destination's save profile, not the scene
        // that happened to be active just before a staged save/load.
        public static bool[] InstalledAll(string sceneName) => (bool[])ForScene(sceneName).Installed.Clone();
        public static bool[] BroughtAll(string sceneName) => (bool[])ForScene(sceneName).Delivered.Clone();
        public static int[] SocketLayout(string sceneName) => (int[])ForScene(sceneName).Sockets.Clone();

        public static void Restore(bool[] installed, bool[] brought, int[] slots, string sceneName)
        {
            var state = new State();
            var placed = new bool[Limit];

            for (int i = 0; i < Limit; i++)
            {
                state.Installed[i] = installed != null && i < installed.Length && installed[i];
                state.Delivered[i] = state.Installed[i] ||
                    (brought != null && i < brought.Length && brought[i]);
            }

            // Keep all valid modern positions. Legacy saves carried effects,
            // but not placement; create a single fallback slot per recorded
            // installed item. Corrupt/duplicate slot entries cannot clone it.
            for (int slot = 0; slots != null && slot < Limit && slot < slots.Length; slot++)
            {
                int id = slots[slot];
                if (id < 1 || id > Limit || !state.Installed[id - 1] || placed[id - 1]) continue;
                state.Sockets[slot] = id;
                placed[id - 1] = true;
            }
            for (int i = 0; i < Limit; i++)
            {
                if (!state.Installed[i] || placed[i]) continue;
                for (int slot = 0; slot < Limit; slot++)
                {
                    if (state.Sockets[slot] != 0) continue;
                    state.Sockets[slot] = i + 1;
                    break;
                }
            }
            if (sceneName == LaboratoryScene) _lab = state;
            else _campaign = state;
        }

        public static void Forget()
        {
            _campaign = new State();
            _lab = new State();
        }
    }
}
