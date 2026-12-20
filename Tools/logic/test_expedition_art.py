"""Static checks for expedition resources. Editor import has separate smoke tests."""
from pathlib import Path
import re
import struct
import unittest

ASSETS = Path(__file__).resolve().parents[2] / "Assets"


def metadata(path):
    return Path(str(path) + ".meta").read_text(encoding="utf-8")


def guid(path):
    return re.search(r"^guid: (\w{32})$", metadata(path), re.M)[1]


class ExpeditionArt(unittest.TestCase):
    def test_bandits_do_not_trigger_named_character_behaviours(self):
        gameplay = ASSETS / "Scripts/Gameplay"
        outfits = (gameplay / "BanditOutfit.cs").read_text(encoding="utf-8")
        names = re.findall(r'Loc\.N\("([^"]+)"\)', outfits)
        self.assertEqual(len(names), 4)
        for script in gameplay.glob("*.cs"):
            for trigger in re.findall(r'DisplayName\.Contains\("([^"]+)"\)', script.read_text(encoding="utf-8-sig")):
                for name in names:
                    self.assertNotIn(trigger, name, script.name)

    def test_bandit_outfits_resolve_on_living(self):
        gameplay = ASSETS / "Scripts/Gameplay"
        book = (gameplay / "ExpeditionBook.cs").read_text(encoding="utf-8")
        self.assertRegex(book, r'Id = "bandits",[^}]*Guards = 4,')
        wardrobe = (gameplay / "Wardrobe.cs").read_text(encoding="utf-8")
        slots = dict(re.findall(r'\{ "(\w+)", "(\w+)" \}', wardrobe))
        outfits = (gameplay / "BanditOutfit.cs").read_text(encoding="utf-8")
        items = set(re.findall(r'"([A-Z][a-zA-Z]+)"', outfits))
        items.update(["BanditMask", "BanditHarness", "BanditSash", "Scabbard", "DaggerSheath"])
        items.update(w + "Stowed" for w in ("Sword", "Axe", "Dagger", "Club"))
        guids = set()
        for item in sorted(items):
            with self.subTest(item=item):
                self.assertIn(item, slots)
                model = ASSETS / "Resources/Wear/Living" / (item + ".fbx")
                self.assertTrue(model.read_bytes().startswith(b"Kaydara FBX Binary"))
                self.assertIn("addColliders: 0", metadata(model))
                self.assertNotIn(guid(model), guids)
                guids.add(guid(model))

    def test_demo_outfits_match_exported_shells_and_bones(self):
        gameplay = ASSETS / "Scripts/Gameplay"
        wardrobe = (gameplay / "Wardrobe.cs").read_text(encoding="utf-8")
        slots = dict(re.findall(r'\{ "(\w+)", "(\w+)" \}', wardrobe))
        outfits = (gameplay / "DemoOutfit.cs").read_text(encoding="utf-8")
        generator = (ASSETS.parent / "Tools/art/demo_outfits.py").read_text(encoding="utf-8")
        bones = dict(re.findall(r'Item\("(\w+)","(\w+)"', generator))
        guids = set()
        for role, shell in [("Captain", "Living"), ("ChapelDead", "Skeleton"), ("Villager", "Living")]:
            start = outfits.index(f"{role} = new(ShellType.{shell},")
            items = re.findall(r'"(\w+)"', outfits[start:outfits.index(";", start)])
            self.assertTrue(items)
            for item in items:
                with self.subTest(role=role, item=item):
                    self.assertEqual(slots[item], bones.pop(item))
                    model = ASSETS / "Resources/Wear" / shell / (item + ".fbx")
                    self.assertTrue(model.read_bytes().startswith(b"Kaydara FBX Binary"))
                    self.assertIn("addColliders: 0", metadata(model))
                    self.assertIn("importAnimation: 0", metadata(model))
                    self.assertNotIn(guid(model), guids)
                    guids.add(guid(model))
        self.assertFalse(bones, "exported item missing from game")
        self.assertEqual(len(guids), 9)

    def test_speaker_and_village_appearance_wiring(self):
        gameplay = ASSETS / "Scripts/Gameplay"
        expedition = (gameplay / "PersonalExpedition.cs").read_text(encoding="utf-8")
        spawn = expedition.split("private void SpawnGuards()", 1)[1].split("void Update()", 1)[0]
        self.assertLess(spawn.index("_guards.Add(w)"), spawn.index("Captain()==w"))
        self.assertLess(spawn.index("Captain()==w"), spawn.index("WarriorRig.Attach(go)"))
        self.assertIn("captain ? DemoOutfit.Captain : bones ? DemoOutfit.ChapelDead : null", spawn)
        self.assertIn("bool bones=undead && !hunter;", spawn)
        residents = (gameplay / "Residents.cs").read_text(encoding="utf-8")
        local = residents.split("private static void AtWell(", 1)[1].split("public Warrior Newcomer", 1)[0]
        self.assertIn("DemoOutfit.Villager", local)
        self.assertNotIn("AddComponent", local)
        self.assertNotIn("_folk.Add", local)
        wardrobe = (gameplay / "Wardrobe.cs").read_text(encoding="utf-8")
        self.assertIn("if (outfit == DemoOutfit.Villager) yield break;", wardrobe)

    def test_props_resolve_to_their_urp_materials(self):
        builder = (ASSETS / "Scripts/Gameplay/ExpeditionMapBuilder.cs").read_text(encoding="utf-8")
        chapel = ["ChapelStone", "ChapelBasalt", "ChapelBronze"]
        for prop in ("SaltWagon", "ChapelStele", "ChapelColumn", "ChapelAltar"):
            with self.subTest(prop=prop):
                self.assertIn(f'"{prop}"', builder)
                model = ASSETS / "Resources/Props" / (prop + ".fbx")
                self.assertTrue(model.read_bytes().startswith(b"Kaydara FBX Binary"))
                self.assertIn("addColliders: 0", metadata(model))
                for slot in (["SaltWagon"] if prop == "SaltWagon" else chapel):
                    mat = ASSETS / "Materials" / (slot + ".mat")
                    self.assertTrue(mat.is_file())
                    self.assertIn(f"name: {slot}\n    second: {{fileID: 2100000, guid: {guid(mat)},", metadata(model))

    def test_wagon_palette_preserves_texture_data(self):
        # The ambientCG postprocessor under Assets/Textures would force mipmaps.
        material = (ASSETS / "Materials/SaltWagon.mat").read_text(encoding="utf-8")
        for slot, suffix in (("_BaseMap", "Color"), ("_MetallicGlossMap", "Metal"), ("_EmissionMap", "Light")):
            texture = ASSETS / "Materials" / ("SaltWagon" + suffix + ".png")
            self.assertIn(f"{slot}:\n        m_Texture: {{fileID: 2800000, guid: {guid(texture)},", material)
            self.assertEqual(struct.unpack_from(">II", texture.read_bytes(), 16), (8, 4))
            settings = metadata(texture)
            self.assertIn("enableMipMap: 0", settings)
            self.assertIn("filterMode: 0", settings)
            self.assertIn("sRGBTexture: " + ("0" if suffix == "Metal" else "1"), settings)
