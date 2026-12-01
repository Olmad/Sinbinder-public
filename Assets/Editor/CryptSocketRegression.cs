using System;
using System.Reflection;
using Sinbinder.Core;
using Sinbinder.Crypt;
using UnityEditor;
using UnityEngine;

// Run in Edit Mode, preferably in an empty scene. Never use an active game save.
public static class CryptSocketRegression
{
    [MenuItem("Tools/Sinbinder/Check binding socket hints")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !CryptHands.Empty)
            throw new InvalidOperationException("Run in Edit Mode with empty CryptHands.");
        var hint = typeof(BindingSocket).GetProperty("Hint", BindingFlags.Instance | BindingFlags.NonPublic);
        if (hint == null) throw new InvalidOperationException("BindingSocket.Hint not found.");
        int checks = 0;
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("CRYPT_SOCKET FAIL: " + label);
            checks++;
        }
        var go = new GameObject("CryptSocketRegression") { hideFlags = HideFlags.HideAndDontSave };
        BindingDevice device = null;
        try
        {
            device = go.AddComponent<BindingDevice>();
            var socket = go.AddComponent<BindingSocket>();
            var soul = new SoulData("Socket probe", SinType.Greed, MoralType.Neutral, 1, 20f);
            foreach (BindingSocket.Slot slot in Enum.GetValues(typeof(BindingSocket.Slot)))
            {
                socket.Set(slot, device);
                bool isSoul = slot == BindingSocket.Slot.Soul;
                string Read() => (string)hint.GetValue(socket);
                string key = Controls.Name(Act.Interact);
                string place = Loc.F("{0} — положить на {1}.", socket.Label, key);
                string take = Loc.F("{0} занято — забрать на {1}.", socket.Label, key);
                string blocked() => socket.Label + ": " + Loc.F("Руки заняты: {0}.", CryptHands.What);
                string wrong() => Loc.F("{0}: сюда это не кладут. В руках {1}.", socket.Label, CryptHands.What);
                void Hold(bool soulItem)
                {
                    bool ok = soulItem ? CryptHands.TakeSoul(soul, SoulQuality.Shock)
                                       : CryptHands.TakeShell(ShellType.Skeleton);
                    Check(ok, slot + ": prepare held item");
                }
                bool Put() => isSoul ? device.PutSoul() : device.PutShell();
                bool Take() => isSoul ? device.TakeSoulBack() : device.TakeShellBack();
                string empty = isSoul
                    ? Loc.T("Гнездо души пусто: сюда кладут душу. Возьмите банку с полки и подойдите.")
                    : Loc.T("Ложе тела пусто: сюда кладут тело. Возьмите его со стойки с телами и подойдите.");
                Check(Read() == empty, slot + ": empty socket, empty hands");
                Hold(!isSoul);
                Check(Read() == wrong() && !Put() && !Take(), slot + ": empty socket, incompatible item");
                CryptHands.Drop();
                Hold(isSoul);
                Check(Read() == place && Put() && CryptHands.Empty, slot + ": valid placement");
                Check(Read() == take, slot + ": occupied socket, empty hands");
                foreach (bool heldSoul in new[] { false, true })
                {
                    Hold(heldSoul);
                    Check(Read() == blocked() && !Put() && !Take(), slot + ": occupied socket, hands full");
                    CryptHands.Drop();
                }
                Check(Take() && (isSoul ? ReferenceEquals(CryptHands.Soul, soul) : CryptHands.HasShell),
                      slot + ": retrieve original contents");
                CryptHands.Drop();
                Check(Read() == empty, slot + ": empty again after retrieval");
            }
            socket.Set(BindingSocket.Slot.Soul, null);
            Check((string)hint.GetValue(socket) == socket.Label, "missing device does not promise interaction");
            Debug.Log($"CRYPT_SOCKET {checks}/{checks} PASS (Edit Mode, current language/key; not gameplay)");
        }
        finally
        {
            CryptHands.Drop();
            if (device != null && device.HasSoul) device.TakeSoulBack();
            CryptHands.Drop();
            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
