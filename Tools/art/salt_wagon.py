"""Blender 4.3: blender -b --factory-startup -P Tools/art/salt_wagon.py -- /path/to/Sinbinder-Salt-Wagon.glb

Bake Dot's static export (not the studio scene) into one Unity submesh.
Palette UVs address the middle of unfiltered texels; keep mipmaps off.
"""
import hashlib
import json
from pathlib import Path
import struct
import sys
import zlib

import bpy
from mathutils import Vector

ASSETS = Path(__file__).resolve().parents[2] / "Assets"
SOURCE = "99446779a64438c3118cae81f361b8699f7d88f60223c4ec3b88abe92f902d3f"


def palette(name, colors):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    colors += [(0, 0, 0, 1)] * (32 - len(colors))
    pixels = bytes(round(255 * v) for color in colors for v in color)
    raw = b"".join(b"\0" + pixels[i:i+32] for i in range(96, -1, -32))
    header = struct.pack(">IIBBBBB", 8, 4, 8, 6, 0, 0, 0)
    path = ASSETS / "Materials" / ("SaltWagon" + name + ".png")
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))


def srgb(x):
    return 12.92*x if x <= .0031308 else 1.055*x**(1/2.4) - .055


def bake(source):
    raw = source.read_bytes()
    if hashlib.sha256(raw).hexdigest() != SOURCE:
        raise ValueError("Check geometry, material slots and lamp before using another GLB")
    table = json.loads(raw[20:20+struct.unpack_from("<I", raw, 12)[0]])["materials"]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    obj = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.name = obj.data.name = "SaltWagon"
    mesh = obj.data
    assert len(mesh.polygons) == 12120 and len(mesh.materials) == 26
    by_name = {m["name"]: m for m in table}
    base, metal, glow = [], [], []
    for mat in mesh.materials:
        src = by_name[mat.name]
        pbr = src["pbrMetallicRoughness"]
        base.append((*map(srgb, pbr["baseColorFactor"][:3]), 1))
        metal.append((pbr["metallicFactor"], 0, 0, 1-pbr["roughnessFactor"]))
        glow.append((*map(srgb, src.get("emissiveFactor", (0, 0, 0))), 1))
    palette("Color", base)
    palette("Metal", metal)
    palette("Light", glow)

    # Export an anchor at the actual glass so axis conversion and either map yaw
    # affect the point light exactly as they affect the imported lantern.
    glass = []
    while mesh.uv_layers:
        mesh.uv_layers.remove(mesh.uv_layers[0])
    uv = mesh.uv_layers.new(name="Palette")
    for face in mesh.polygons:
        i = face.material_index
        if glow[i][0] > 0:
            glass.extend(mesh.vertices[v].co for v in face.vertices)
        for k in face.loop_indices:
            uv.data[k].uv = ((i % 8 + .5)/8, (i // 8 + .5)/4)
        face.material_index = 0
    anchor = bpy.data.objects.new("LampAnchor", None)
    bpy.context.collection.objects.link(anchor)
    anchor.parent = obj
    anchor.location = Vector((max(v[i] for v in glass) + min(v[i] for v in glass))/2 for i in range(3))
    mesh.materials.clear()
    mesh.materials.append(bpy.data.materials.new("SaltWagon"))
    bpy.ops.export_scene.fbx(filepath=str(ASSETS / "Resources/Props/SaltWagon.fbx"),
                             object_types={"MESH", "EMPTY"}, bake_anim=False,
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE")


if __name__ == "__main__":
    bake(Path(sys.argv[sys.argv.index("--") + 1]).resolve())
