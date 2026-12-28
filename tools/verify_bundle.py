"""Checks a built bundle: every reference resolves, both prefabs show two paddles and the textures decode.

Usage: python verify_bundle.py <bundle> [texture export folder]
"""
import os
import sys

import UnityPy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build_bundle import EMPTY, HIDDEN, LEFT, NAME, RIGHT, references, serialized  # noqa: E402

bundle = UnityPy.load(sys.argv[1]).file
sf = serialized(bundle)
trees = {p: o.read_typetree() for p, o in sf.objects.items()}
kind = {p: o.type.name for p, o in sf.objects.items()}

dangling = [(p, kind[p], r) for p, t in trees.items() for r in references(t) if r not in trees]
assert not dangling, f"dangling references: {dangling[:5]}"
assert not any(k == "Font" for k in kind.values()), "unused fonts were kept"

table = next(t for p, t in trees.items() if kind[p] == "AssetBundle")
roots = [trees[i["asset"]["m_PathID"]]["m_Name"] for path, i in table["m_Container"] if path.endswith(".prefab")]
assert NAME in roots, roots

shown = 0
for p, go in trees.items():
    if kind[p] != "GameObject" or go["m_Name"] not in {RIGHT, LEFT, *HIDDEN}:
        continue
    parts = {kind[c["component"]["m_PathID"]]: trees[c["component"]["m_PathID"]] for c in go["m_Component"]}
    if go["m_Name"] in HIDDEN and "MeshRenderer" not in parts:
        continue
    renderer, pointer = parts["MeshRenderer"], parts["MeshFilter"]["m_Mesh"]
    assert pointer["m_FileID"] == 0, f"{go['m_Name']} still has the rangefinder's mesh"
    mesh = trees[pointer["m_PathID"]]
    if go["m_Name"] in HIDDEN:
        assert mesh["m_Name"] == EMPTY and not renderer["m_Enabled"], f"{go['m_Name']} is visible"
        continue
    material = trees[renderer["m_Materials"][0]["m_PathID"]]
    assert len(renderer["m_Materials"]) == 1 and material["m_Name"] == "defibrillator" and renderer["m_Enabled"]
    assert mesh["m_Name"] == ("defib_paddle_right" if go["m_Name"] == RIGHT else "defib_paddle_left")
    shown += 1
assert shown == 4, f"{shown} paddles, expected two in each prefab"

for t in (o.read() for p, o in sf.objects.items() if kind[p] == "Texture2D"):
    image = t.image
    print("texture", t.m_Name, image.size)
    if len(sys.argv) > 2 and t.m_Name.startswith("defib"):
        image.convert("RGB").save(os.path.join(sys.argv[2], t.m_Name + ".png"))
print(f"OK: {len(trees)} objects, files {list(bundle.files)}")
