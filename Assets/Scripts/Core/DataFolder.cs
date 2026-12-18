// Assets/Scripts/Core/DataFolder.cs
// Куда игра пишет свои файлы: сохранения, настройки, черновики карт, журнал сна.
//
// Автор, 26.11: «нужно, чтобы сохранение несобранной игры сохранялось у тебя, а если это билд — сохранялось
// на ПК»; «на рабочем ПК ничего не должно сохраняться».
// - Редактор (несобранная игра) с флешки — в рабочей папке Claude: <диск>\Claude\Сохранения Sinbinder\редактор.
//   Едет вместе с флешкой; прогоны и проверки больше не пишут на ПК.
// - Сборка — как прежде, папка игры на ПК (Application.persistentDataPath). Кроме рабочих ПК: их имена — в
//   <диск сборки>\Claude\рабочие-пк.txt (по одному в строке; файл на флешке, не в репозитории). Там сборка пишет
//   в <диск>\Claude\Сохранения Sinbinder\сборка, а настройки — файлом там же (Prefs), не в реестр.
// Системный диск (C:) флешкой не считается: проект или сборка на нём пишут, как прежде, на ПК.
using System;
using System.IO;
using UnityEngine;

namespace Sinbinder.Core
{
    public static class DataFolder
    {
        // Keep this exact token in sync with PrologueForestRoute. An opt-in run
        // remains isolated even when the forest is missing and we load the crypt directly.
        private const string BigDemoQaFlag = "-big-demo-forest";
        private const string BigDemoQaDirectory = ".Sinbinder-BigDemo-QA-v1";

        private static bool _decided;
        private static string _offPcRoot;

        /// <summary>Пишем не на ПК (редактор с флешки или рабочий ПК): настройки — файлом, а не в реестр.</summary>
        public static bool OffPc { get { Decide(); return _offPcRoot != null; } }

        /// <summary>Папка для файлов игры. На ПК — persistentDataPath, читается каждый раз заново.</summary>
        public static string Root { get { Decide(); return _offPcRoot ?? Application.persistentDataPath; } }

        private static void Decide()
        {
            if (_decided) return;
            // Decide before any Prefs/SaveSystem lookup, not from an arrival callback.
            if ((Application.isEditor || Debug.isDebugBuild)
                && Array.IndexOf(Environment.GetCommandLineArgs(), BigDemoQaFlag) >= 0)
            {
                _offPcRoot = OpenBigDemoQaRoot();
                _decided = true;
                return;
            }

            _decided = true;
            string root = null;
            try
            {
                string drive = Path.GetPathRoot(Path.GetFullPath(Application.dataPath));
                string system = Path.GetPathRoot(Environment.SystemDirectory);
                string claude = string.IsNullOrEmpty(drive) ? null : Path.Combine(drive, "Claude");
                // Только флешка с рабочей папкой Claude: копия проекта без неё (или на диске C:) пишет на ПК.
                if (claude != null && !string.Equals(drive, system, StringComparison.OrdinalIgnoreCase) && Directory.Exists(claude))
                {
#if UNITY_EDITOR
                    root = Path.Combine(claude, "Сохранения Sinbinder", "редактор");
#else
                    if (WorkPc(Path.Combine(claude, "рабочие-пк.txt")))
                        root = Path.Combine(claude, "Сохранения Sinbinder", "сборка");
#endif
                    if (root != null) Directory.CreateDirectory(root);
                }
            }
            catch (Exception e)
            {
                root = null;
                Debug.LogWarning("[ЗАПИСЬ] папка на флешке недоступна, пишу на ПК: " + e.Message);
            }
            _offPcRoot = root;
        }

        private static string OpenBigDemoQaRoot()
        {
            // dataPath points at Assets in Editor, <product>_Data in the player.
            // The sibling is scoped to the isolated project/build copy, across restarts.
            try
            {
                var copy = Directory.GetParent(Path.GetFullPath(Application.dataPath));
                if (copy == null) throw new IOException("Не определена папка тестовой копии.");
                string root = Path.GetFullPath(Path.Combine(copy.FullName, BigDemoQaDirectory));
                string ordinaryRoot = ComparisonPath(Application.persistentDataPath);
                if (string.Equals(root, ordinaryRoot, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Тестовая папка совпадает с обычной.");
                // A normal-looking leaf can still alias a live profile through
                // a symbolic link or junction higher in either directory chain.
                RejectLinkedProfilePath(ordinaryRoot);
                RejectLinkedProfilePath(root);
                Directory.CreateDirectory(root);
                RejectLinkedProfilePath(root);
                return root;
            }
            catch (Exception e)
            {
                // Fail closed. Do not enter the ordinary fallback or normal PlayerPrefs.
                throw new InvalidOperationException(
                    "Тестовое сохранение Большого демо недоступно; обычный профиль не используется.", e);
            }
        }

        private static void RejectLinkedProfilePath(string path)
        {
            for (var entry = new DirectoryInfo(path); entry != null; entry = entry.Parent)
            {
                FileAttributes attributes;
                try { attributes = File.GetAttributes(entry.FullName); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("В пути к тестовому или обычному профилю есть ссылка или перенаправленная папка.");
            }
        }

        // Standard 2.1 has no Path.TrimEndingDirectorySeparator. Do not trim
        // the filesystem root (for example, / or a drive root) to a relative path.
        private static string ComparisonPath(string path)
        {
            string full = Path.GetFullPath(path);
            int rootLength = Path.GetPathRoot(full).Length;
            int end = full.Length;
            while (end > rootLength && (full[end - 1] == Path.DirectorySeparatorChar ||
                                        full[end - 1] == Path.AltDirectorySeparatorChar))
                end--;
            return end == full.Length ? full : full.Substring(0, end);
        }

        /// <summary>Этот ПК — в списке рабочих (имя ПК без учёта регистра; # — примечание).</summary>
        private static bool WorkPc(string list)
        {
            if (!File.Exists(list)) return false;
            string me = Environment.MachineName;
            foreach (var raw in File.ReadAllLines(list))
            {
                string line = raw.Split('#')[0].Trim();
                if (line.Length > 0 && string.Equals(line, me, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
