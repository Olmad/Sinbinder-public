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

        [TestCase("Living", "BanditCap", "Head")]
        [TestCase("Living", "BanditKerchief", "Head")]
        [TestCase("Living", "BanditMask", "Head")]
        [TestCase("Living", "BanditHarness", "Chest")]
        [TestCase("Living", "BanditSash", "Hips")]
        [TestCase("Living", "SaltKettle", "Head")]
        [TestCase("Living", "SaltJerkin", "Chest")]
        [TestCase("Living", "DriverCap", "Head")]
        [TestCase("Living", "DriverCape", "Chest")]
        [TestCase("Living", "OrderHelm", "Head")]
        [TestCase("Living", "OrderCross", "Chest")]
        [TestCase("Living", "TrailHat", "Head")]
        [TestCase("Living", "TrailPack", "Chest")]
        [TestCase("Living", "ForestCowl", "Chest")]
        [TestCase("Living", "RushHat", "Head")]
        [TestCase("Living", "WillowBasket", "Chest")]
        [TestCase("Living", "InnCap", "Head")]
        [TestCase("Living", "InnTowel", "Hips")]
        [TestCase("Living", "InnApron", "Chest")]
        [TestCase("Living", "Tankard", "RightHand")]
        [TestCase("Living", "ForgeBeard", "Head")]
        [TestCase("Living", "ForgeBelt", "Hips")]
        [TestCase("Living", "ForgeApron", "Chest")]
        [TestCase("Living", "ForgeHammer", "RightHand")]
        [TestCase("Living", "ChiefPelt", "Chest")]
        [TestCase("Living", "HighBanner", "Chest")]
        [TestCase("Living", "HeirHelm", "Head")]
        [TestCase("Living", "HeirPlate", "Chest")]
        [TestCase("Living", "HuntBraid", "Head")]
        [TestCase("Living", "HuntCape", "Chest")]
        [TestCase("Living", "RuneBeard", "Head")]
        [TestCase("Living", "RuneMail", "Chest")]
        [TestCase("Golem", "StoneSeal", "Spine")]
        [TestCase("Golem", "StoneDiadem", "Head")]
        [TestCase("Living", "SaltHelm", "Head")]
        [TestCase("Living", "SaltMantle", "Chest")]
        [TestCase("Living", "VillageKerchief", "Head")]
        [TestCase("Living", "VillageBib", "Chest")]
        [TestCase("Living", "VillageApron", "Hips")]
        [TestCase("Skeleton", "ChapelShroud", "Chest")]
        [TestCase("Skeleton", "ChapelRags", "Hips")]
        [TestCase("Skeleton", "ChapelLeft", "LeftUpperLeg")]
        [TestCase("Skeleton", "ChapelRight", "RightUpperLeg")]
        public void WardrobeItemFitsItsRig(string shell, string item, string bone)
        {
            var body = Resources.Load<GameObject>("Bodies/" + shell);
            Assert.IsNotNull(body);
            var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.IsNotNull(skin);
            Assert.AreEqual(shell + "Mesh", skin.sharedMesh.name);
            Assert.IsTrue(Array.Exists(skin.bones, b => b != null && b.name == bone));
            var gear = Resources.Load<GameObject>("Wear/" + shell + "/" + item);
            Assert.IsNotNull(gear);
            Assert.Zero(gear.GetComponentsInChildren<Collider>(true).Length);
            var mesh = gear.GetComponentInChildren<MeshFilter>().sharedMesh;
            Assert.Greater(mesh.vertexCount, 0);
            Assert.AreEqual(mesh.subMeshCount, gear.GetComponentInChildren<MeshRenderer>().sharedMaterials.Length);
        }

        [TestCase("ChapelStele", .66f, 1.70f, .42f)]
        [TestCase("ChapelColumn", .78f, 3.73f, .78f)]
        [TestCase("ChapelAltar", 3.50f, 2f, 2f)]
        public void ChapelModelsAreVisualOnly(string prop, float width, float height, float depth)
        {
            var prefab = Resources.Load<GameObject>("Props/" + prop);
            Assert.IsNotNull(prefab);
            var model = UnityEngine.Object.Instantiate(prefab);
            try
            {
                Assert.Zero(model.GetComponentsInChildren<Collider>(true).Length);
                var renderer = model.GetComponentInChildren<MeshRenderer>();
                Assert.IsNotNull(renderer);
                var size = renderer.bounds.size;
                Assert.That(size.y, Is.GreaterThan(0f));
                Assert.That(size.x / size.y, Is.EqualTo(width / height).Within(.02f));
                Assert.That(size.z / size.y, Is.EqualTo(depth / height).Within(.02f));
                CollectionAssert.AreEquivalent(
                    new[] { "ChapelStone", "ChapelBasalt", "ChapelBronze" },
                    Array.ConvertAll(renderer.sharedMaterials, m => m.name));
                foreach (var m in renderer.sharedMaterials)
                    Assert.AreEqual("Assets/Materials/" + m.name + ".mat", AssetDatabase.GetAssetPath(m));
            }
            finally { UnityEngine.Object.DestroyImmediate(model); }
        }

        [Test]
        public void SaltWagonImportsWithCargoPaletteAndLamp()
        {
            var prefab = Resources.Load<GameObject>("Props/SaltWagon");
            Assert.IsNotNull(prefab);
            var wagon = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var meshes = wagon.GetComponentsInChildren<MeshFilter>(true);
                Assert.AreEqual(1, meshes.Length);
                var mesh = meshes[0].sharedMesh;
                Assert.AreEqual(1, mesh.subMeshCount);
                Assert.AreEqual(12120 * 3, mesh.GetIndexCount(0));
                Assert.Zero(wagon.GetComponentsInChildren<Collider>(true).Length);
                var renderer = meshes[0].GetComponent<MeshRenderer>();
                var size = renderer.bounds.size;
                Assert.That(size.y, Is.GreaterThan(0f));
                Assert.That(size.x / size.y, Is.EqualTo(6.43f / 2.72f).Within(.02f));
                Assert.That(size.z / size.y, Is.EqualTo(2.94f / 2.72f).Within(.02f));
                var anchor = wagon.transform.Find("LampAnchor");
                Assert.IsNotNull(anchor);
                Assert.IsTrue(renderer.bounds.Contains(anchor.position));
                var mat = renderer.sharedMaterial;
                Assert.AreEqual("Assets/Materials/SaltWagon.mat", AssetDatabase.GetAssetPath(mat));
                foreach (string key in new[] { "_BaseMap", "_MetallicGlossMap", "_EmissionMap" })
                {
                    var palette = mat.GetTexture(key);
                    Assert.IsNotNull(palette, key);
                    Assert.AreEqual(8, palette.width);
                    Assert.AreEqual(4, palette.height);
                    Assert.AreEqual(FilterMode.Point, palette.filterMode);
                    Assert.AreEqual(1, palette.mipmapCount);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(wagon); }
        }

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
