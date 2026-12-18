using System;
using System.IO;
using Sinbinder.Core;
using Sinbinder.Crypt;
using Sinbinder.Gameplay;
using UnityEngine.SceneManagement;

internal static class Program
{
    private static int _passed;
    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
        _passed++;
    }

    public static int Main(string[] args)
    {
        var lab = CryptUpgrades.LaboratoryScene;
        const string campaign = "Crypt_Entrance";
        SceneManager.SceneName = lab;
        CryptUpgrades.Forget();
        Check(!CryptUpgrades.AnyBrought && !CryptUpgrades.TryInstallAtSocket(2, out _),
            "empty socket cannot fabricate an upgrade");
        Check(CryptUpgrades.Bring(out var one) && one == Upgrade.Cellar &&
              CryptUpgrades.Brought(one) && CryptUpgrades.FadeMultiplier == 1f,
            "delivered cellar does not act before placement");
        Check(!CryptUpgrades.TryInstallAtSocket(-1, out _) && !CryptUpgrades.TryInstallAtSocket(3, out _),
            "out of bounds placement cannot consume an upgrade");
        Check(CryptUpgrades.TryInstallAtSocket(2, out var placed) && placed == one &&
              CryptUpgrades.AtSocket(2, out var stored) && stored == one && !CryptUpgrades.Brought(one) &&
              CryptUpgrades.FadeMultiplier == 2f, "placed cellar activates only at its actual physical position");
        Check(CryptUpgrades.Bring(out var two) && two == Upgrade.Treasury &&
              !CryptUpgrades.TryInstallAtSocket(2, out _) && CryptUpgrades.Brought(two),
            "another delivery remains available if the destination is occupied");
        Check(CryptUpgrades.TryInstallAtSocket(1, out _) && CryptUpgrades.Bring(out var three) &&
              three == Upgrade.Shackles && !CryptUpgrades.Bring(out _) &&
              !CryptUpgrades.AllowsShell(ShellType.Golem),
            "all three deliveries are finite and uninstalled shackles do not unlock golems");
        Check(CryptUpgrades.TryInstallAtSocket(0, out _) && CryptUpgrades.AllowsShell(ShellType.Golem),
            "the actual shackles unlock the workshop shell only when installed");
        var layout = CryptUpgrades.SocketLayout(lab);
        var installed = CryptUpgrades.InstalledAll(lab);
        var delivered = CryptUpgrades.BroughtAll(lab);
        layout[1] = 0;
        Check(CryptUpgrades.AtSocket(1, out var was) && was == Upgrade.Treasury,
            "mutating a save snapshot cannot erase the live socket");
        layout = CryptUpgrades.SocketLayout(lab);
        CryptUpgrades.Forget();
        SceneManager.SceneName = campaign;
        CryptUpgrades.Restore(installed, delivered, layout, lab);
        Check(CryptUpgrades.FadeMultiplier == 1f && !CryptUpgrades.AllowsShell(ShellType.Golem),
            "restoring a test save while still in campaign does not affect campaign");
        SceneManager.SceneName = lab;
        Check(CryptUpgrades.FadeMultiplier == 2f && CryptUpgrades.AtSocket(1, out var treasury) &&
              treasury == Upgrade.Treasury && CryptUpgrades.AtSocket(2, out var cellar) &&
              cellar == Upgrade.Cellar,
            "test scene reentry restores saved positions and effects");
        Lords.Active = true;
        Check(!CryptUpgrades.AllowsShell(ShellType.Golem), "lords mode ignores the shackles and needs recipe");
        Trophies.HasRecipe = true;
        Check(CryptUpgrades.AllowsShell(ShellType.Golem), "lords mode still accepts an actual recipe");
        Lords.Active = false;
        CryptUpgrades.Restore(new[] { false, true }, null, null, lab);
        Check(CryptUpgrades.AtSocket(0, out var legacy) && legacy == Upgrade.Treasury &&
              !CryptUpgrades.AtSocket(1, out _), "legacy installs preserve the effect with one fallback slot");
        CryptUpgrades.Restore(installed, delivered, new[] { 2, 2, 99 }, lab);
        Check(CryptUpgrades.AtSocket(0, out var first) && first == Upgrade.Treasury &&
              CryptUpgrades.AtSocket(1, out var second) && second == Upgrade.Cellar &&
              CryptUpgrades.AtSocket(2, out var third) && third == Upgrade.Shackles,
            "duplicate and invalid slot entries cannot clone or destroy an installed upgrade");

        string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        var socket = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Crypt/UpgradeSocket.cs"));
        Check(socket.Contains("TryInstallAtSocket(Slot") && socket.Contains("Time.frameCount") &&
              socket.Contains("purse == null || !purse.SpendGold(cost)"),
            "physical path guards one press and refuses a payment with no purse");
        var overview = File.ReadAllText(Path.Combine(root, "Assets/Scripts/UI/SelectedUnitPanelUI.KnownRoster.cs"));
        Check(!overview.Contains("TryInstallAtSocket") && overview.Contains("В демо гнёзд нет"),
            "overview distinguishes demo from laboratory and cannot install");
        var save = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Core/SaveSystem.cs"));
        Check(save.Contains("CryptUpgrades.SocketLayout(destination)") &&
              save.Contains("CryptUpgrades.Restore(save.Installed, save.Brought, save.UpgradeSockets, save.Scene)"),
            "staged saves and reloads use the recorded destination profile");
        var console = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Dev/CheatConsole.cs"));
        Check(console.Contains("chamber upgrade delivery") &&
              console.Contains("!Crypt.CryptUpgrades.InLaboratory || Gameplay.Lords.Active") &&
              console.Contains("Crypt.CryptUpgrades.Bring(out var what)"),
            "fixture supplies are explicit and scoped to the mechanics test chamber");
        Console.WriteLine($"PASS: {_passed} production crypt upgrade, custody and compatibility assertions");
        return 0;
    }
}
