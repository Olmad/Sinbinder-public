// Import-level smoke checks. These run inside a real Unity Editor, not the .NET shims.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sinbinder.CloudSmoke
{
    public sealed class CloudProjectSmokeTests
    {
        private static readonly string[] CriticalScenes =
        {
            "Assets/Scenes/Prologue_Camp.unity",
            "Assets/Scenes/Prologue_Dream.unity",
            "Assets/Scenes/Tug/Field.unity",
            "Assets/Scenes/Tug/Multiplayer_Test.unity"
        };

        [Test]
        public void ExpectedEditorVersionIsUsed()
        {
            Assert.AreEqual("6000.3.22f1", Application.unityVersion,
                "Editor import must run using the version recorded by the project.");
        }

        [Test]
        public void CriticalScenesAreImportableAssets()
        {
            foreach (string path in CriticalScenes)
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(path),
                    "Missing or unimportable Unity scene: " + path);
        }

        [Test]
        public void CryptLaboratoryHasThreeUniquePhysicalUpgradeSockets()
        {
            // This test assembly cannot reference predefined Assembly-CSharp.
            var type = Type.GetType("Sinbinder.Crypt.UpgradeSocket, Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime UpgradeSocket type did not compile.");
            string path = "Assets/Scenes/Crypt_Test.unity";
            var scene = SceneManager.GetSceneByPath(path);
            bool openedHere = !scene.IsValid() || !scene.isLoaded;
            var previous = SceneManager.GetActiveScene();
            if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var slots = new HashSet<int>();
                Transform zone = null;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var socket in root.GetComponentsInChildren(type, true))
                    {
                        if (zone == null) zone = socket.transform.parent;
                        Assert.AreSame(zone, socket.transform.parent,
                            "All three physical sockets must be under the same authored zone.");
                        Assert.IsTrue(slots.Add(socket.transform.GetSiblingIndex()),
                            "Duplicate persistent socket index.");
                        Assert.IsNotNull(socket.GetComponentInChildren<TextMesh>(true),
                            "Physical socket needs a world label.");
                    }
                CollectionAssert.AreEquivalent(new[] { 0, 1, 2 }, slots);
            }
            finally
            {
                if (openedHere)
                {
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [Test]
        public void EnabledBuildScenesAreUniqueAndImportable()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int enabled = 0;
            foreach (EditorBuildSettingsScene entry in EditorBuildSettings.scenes)
            {
                if (!entry.enabled) continue;
                enabled++;
                Assert.IsTrue(seen.Add(entry.path), "Duplicate enabled scene: " + entry.path);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.path),
                    "Missing enabled scene: " + entry.path);
            }
            Assert.Greater(enabled, 0, "No scenes are enabled for the player.");
        }
    }
}
