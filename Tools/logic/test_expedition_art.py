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
