"""Builds the defibrillator bundle: the Vortex rangefinder prefab with its meshes swapped for the two paddles.

Usage: python build_bundle.py <SPT install> <model folder> <output .bundle>
Requires UnityPy, etcpak, numpy and Pillow.
"""
import hashlib
import os
import struct
import sys

import etcpak
import numpy as np
import UnityPy
from PIL import Image
from UnityPy.enums import ClassIDType
from UnityPy.files.ObjectReader import ObjectReader

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import paddles  # noqa: E402

NAME = "defibrillator_container"
DONOR = "assets/content/weapons/usable_items/item_ranger_1500"
DONOR_ROOT = "item_ranger_1500_container"
UNITY = "6000.5."

DONOR_MESH = 2862098059284656005
DONOR_MATERIAL = -6071355603909298981
DONOR_TEXTURES = {"_MainTex": 7963219322675015643, "_SpecMap": -3816889335413803828, "_BumpMap": 1437538148212469148}

# In the prefab, LOD0 becomes the right paddle and the unused back lens the left one. The hidden parts get an empty
# mesh, as the game turns every renderer back on when a dropped item is picked up.
RIGHT, LEFT = "item_ranger_1500_LOD0", "back_linza"
HIDDEN = {"linza", "item_ranger_1500_LOD1"}
EMPTY = "defib_empty"

# Resting pose on the item bone (dropped on the ground): contact plates together, buttons the same way.
REST = {
    RIGHT: ((-0.0168, 0.0, 0.037), (0.0, 0.7071068, 0.0, 0.7071068)),
    LEFT: ((0.0168, 0.0, 0.037), (0.0, -0.7071068, 0.0, 0.7071068)),
}
REST_SIZE = (0.068, 0.135, 0.088)


saved = {}  # UnityPy re-reads an edited object as it was, so edits are kept here


def read(obj):
    return saved[obj.path_id] if obj.path_id in saved else obj.read_typetree()


def save(obj, tree):
    saved[obj.path_id] = tree
    obj.save_typetree(tree)


def pid(label):
    return struct.unpack("<q", hashlib.sha1(("defibrillator:" + label).encode()).digest()[:8])[0] or 1


def serialized(bundle):
    return next(f for f in bundle.files.values() if hasattr(f, "objects"))


def xyz(v, keys="xyz"):
    return {k: float(x) for k, x in zip(keys, v)}


def ref(path_id=0, file_id=0):
    return {"m_FileID": file_id, "m_PathID": path_id}


def make_mesh(template, name, m):
    tree = dict(template)
    count = len(m["pos"])
    vertices = np.hstack([m["pos"], m["nrm"], m["tan"], m["uv"]]).astype("<f4")
    aabb = {"m_Center": xyz((0, 0, 0)), "m_Extent": xyz(np.abs(m["pos"]).max(0))}
    indices = m["tris"].astype("<u2")
    sub = dict(template["m_SubMeshes"][0])
    sub.update(firstByte=0, indexCount=int(indices.size), topology=0, baseVertex=0, firstVertex=0,
               vertexCount=count, localAABB=aabb)
    data = dict(template["m_VertexData"])
    data.update(m_VertexCount=count, m_DataSize=vertices.tobytes())
    tree.update(m_Name=name, m_SubMeshes=[sub], m_IndexBuffer=list(indices.tobytes()), m_VertexData=data,
                m_LocalAABB=aabb, m_BakedConvexCollisionMesh=[], m_BakedTriangleCollisionMesh=[])
    if isinstance(template["m_IndexBuffer"], (bytes, bytearray)):
        tree["m_IndexBuffer"] = indices.tobytes()
    return tree


def mip_chain(rgba, fmt):
    compress = etcpak.compress_bc1 if fmt == 10 else etcpak.compress_bc3
    image, out, mips = Image.fromarray(rgba, "RGBA"), b"", 0
    while True:
        w, h = image.size
        padded = image if min(w, h) >= 4 else image.resize((max(w, 4), max(h, 4)), Image.NEAREST)
        out += compress(padded.tobytes(), *padded.size)
        mips += 1
        if w == 1 and h == 1:
            return out, mips
        image = image.resize((max(w // 2, 1), max(h // 2, 1)), Image.BOX)


def make_texture(template, name, rgba):
    data, mips = mip_chain(np.ascontiguousarray(rgba[::-1]), template["m_TextureFormat"])
    tree = dict(template)
    tree.update({"m_Name": name, "m_Width": rgba.shape[1], "m_Height": rgba.shape[0], "m_MipCount": mips,
                 "m_CompleteImageSize": len(data), "m_StreamingMipmaps": False, "image data": data,
                 "m_StreamData": {"offset": 0, "size": 0, "path": ""}})
    return tree


def load_textures(folder):
    def load(name, size):
        image = Image.open(os.path.join(folder, name)).convert("RGB").resize((size, size), Image.LANCZOS)
        return np.asarray(image).astype(np.float32)

    def pack(*channels):
        return np.dstack(channels).clip(0, 255).astype(np.uint8)

    diffuse = load("defibrillator_d.tga", 2048) * 1.35  # painted for a brighter renderer than Tarkov's
    # Specular source: green is the bare metal (contact plates), blue the painted plastic.
    spec = load("defibrillator_s.tga", 2048)
    metal, plastic = spec[..., 1], spec[..., 2] * (1 - spec[..., 1] / 255)
    reflectivity = 10 + metal * 0.35 + plastic * 0.04
    gloss = np.asarray(Image.fromarray((60 + metal * 0.5 + plastic * 0.25).clip(0, 255).astype(np.uint8))
                       .resize((1024, 1024), Image.LANCZOS))
    normal = load("normal2.tga", 512)
    full = np.full((512, 512), 255.0)
    return {
        "_MainTex": pack(diffuse, reflectivity),
        "_SpecMap": pack(gloss, gloss, gloss, np.full_like(gloss, 255)),
        "_BumpMap": pack(full, normal[..., 1], normal[..., 1], normal[..., 0]),
    }


def references(node):
    if isinstance(node, dict):
        if node.keys() == {"m_FileID", "m_PathID"}:
            if node["m_FileID"] == 0 and node["m_PathID"]:
                yield node["m_PathID"]
            return
        node = node.values()
    elif not isinstance(node, (list, tuple)):
        return
    for child in node:
        yield from references(child)


def main():
    game, model, output = sys.argv[1:4]
    donor = os.path.join(game, "EscapeFromTarkov_Data", "StreamingAssets", "Windows", DONOR)
    bundle = UnityPy.load(os.path.join(donor, "item_ranger_1500_container.bundle")).file
    sf = serialized(bundle)
    assets = serialized(UnityPy.load(os.path.join(donor, "client_assets.bundle")).file)
    diffuse = serialized(UnityPy.load(os.path.join(donor, "textures", "client_assets.bundle")).file)
    if not sf.unity_version.startswith(UNITY):
        raise SystemExit(f"Built for Unity {UNITY}x, this install has {sf.unity_version}")

    externals = [e.path for e in sf.externals]

    def donor_tree(path_id):
        source = assets if path_id in assets.objects else diffuse
        return source.objects[path_id].read_typetree()

    def add(class_id, label, tree):
        index = next((i for i, t in enumerate(sf.types) if t.class_id == class_id), None)
        if index is None:
            sf.types.append(next(t for t in assets.types if t.class_id == class_id))
            index = len(sf.types) - 1
        path_id = pid(label)
        obj = ObjectReader(assets_file=sf, reader=next(iter(sf.objects.values())).reader, path_id=path_id,
                           type_id=index, serialized_type=sf.types[index], class_id=class_id,
                           type=ClassIDType(class_id), byte_start=0, byte_size=0, is_destroyed=None, is_stripped=None)
        save(obj, tree)
        sf.objects[path_id] = obj
        return path_id

    meshes = paddles.load(os.path.join(model, "DEFRIB.obj"))
    template = donor_tree(DONOR_MESH)
    mesh_of = {RIGHT: add(43, "mesh_right", make_mesh(template, "defib_paddle_right", meshes["right"])),
               LEFT: add(43, "mesh_left", make_mesh(template, "defib_paddle_left", meshes["left"]))}
    point = dict(pos=np.zeros((3, 3)), nrm=np.tile([0.0, 0, 1], (3, 1)), tan=np.tile([1.0, 0, 0, 1], (3, 1)),
                 uv=np.zeros((3, 2)), tris=np.array([[0, 1, 2]]))
    empty_mesh = add(43, "mesh_empty", make_mesh(template, EMPTY, point))
    texture_of = {slot: add(28, slot, make_texture(donor_tree(DONOR_TEXTURES[slot]), "defibrillator" + slot, rgba))
                  for slot, rgba in load_textures(model).items()}

    material = donor_tree(DONOR_MATERIAL)
    material["m_Name"] = "defibrillator"

    def remap(pointer):
        path = assets.externals[pointer["m_FileID"] - 1].path
        return ref(pointer["m_PathID"], externals.index(path) + 1)

    material["m_Shader"] = remap(material["m_Shader"])
    slots = []
    for slot, env in material["m_SavedProperties"]["m_TexEnvs"]:
        env = dict(env)
        if slot in texture_of:
            env["m_Texture"] = ref(texture_of[slot])
        elif env["m_Texture"]["m_FileID"]:
            env["m_Texture"] = remap(env["m_Texture"])
        slots.append((slot, env))
    material["m_SavedProperties"]["m_TexEnvs"] = slots
    material_id = add(21, "material", material)

    # --- prefab ---
    objects = {}
    for path_id, obj in sf.objects.items():
        if obj.type.name == "GameObject":
            objects[path_id] = read(obj)

    def components(go):
        for c in objects[go]["m_Component"]:
            obj = sf.objects.get(c["component"]["m_PathID"])
            if obj is not None:
                yield obj, read(obj)

    renderer_of = {}  # LOD0 renderer -> back lens renderer of the same prefab variant
    parents = {}
    for go, tree in objects.items():
        name = tree["m_Name"]
        if name not in mesh_of and name not in HIDDEN and name != DONOR_ROOT:
            continue
        if name == DONOR_ROOT:
            tree["m_Name"] = NAME
            save(sf.objects[go], tree)
            continue
        for obj, t in components(go):
            kind = obj.type.name
            if kind == "MeshRenderer":
                if name in mesh_of:
                    t["m_Materials"] = [ref(material_id)]
                    parents.setdefault(father, {})[name] = obj.path_id
                else:
                    t["m_Enabled"] = False
            elif kind == "MeshFilter":
                t["m_Mesh"] = ref(mesh_of.get(name, empty_mesh))
            elif kind == "Transform":
                father = t["m_Father"]["m_PathID"]
                if name in REST:
                    position, rotation = REST[name]
                    t["m_LocalPosition"], t["m_LocalRotation"] = xyz(position), xyz(rotation, "xyzw")
            elif kind == "BoxCollider":
                t["m_Center"], t["m_Size"] = xyz((0, 0, 0.037)), xyz(REST_SIZE)
            save(obj, t)
    for pair in parents.values():
        renderer_of[pair[RIGHT]] = pair[LEFT]
    assert len(renderer_of) == 2, "expected the full and the simple prefab"

    for obj in list(sf.objects.values()):
        if obj.type.name == "LODGroup":
            t = read(obj)
            first = t["m_LODs"][0]
            left = renderer_of[first["renderers"][0]["renderer"]["m_PathID"]]
            first["renderers"].append({"renderer": ref(left)})
            first["screenRelativeHeight"] = 0.005
            t["m_LODs"] = [first]
            save(obj, t)
        elif obj.type.name == "MonoBehaviour":
            t = read(obj)
            if "m_fontAsset" in t:
                # The distance readout never switches on, so its fonts (40 MB) can go.
                for key in ("m_fontAsset", "m_sharedMaterial", "m_baseMaterial"):
                    if key in t:
                        t[key] = ref()
                for key in ("m_fontSharedMaterials", "m_fontMaterials"):
                    if key in t:
                        t[key] = []
                save(obj, t)

    # --- asset list, without what nothing refers to any more ---
    table = next(o for o in sf.objects.values() if o.type.name == "AssetBundle")
    tree = read(table)
    keep, queue = {table.path_id}, [info["asset"]["m_PathID"] for _, info in tree["m_Container"]]
    while queue:
        path_id = queue.pop()
        if path_id in keep or path_id not in sf.objects:
            continue
        keep.add(path_id)
        queue.extend(references(read(sf.objects[path_id])))
    for path_id in [p for p in sf.objects if p not in keep]:
        del sf.objects[path_id]

    added = [ref(p) for p in (*mesh_of.values(), empty_mesh, *texture_of.values(), material_id)]
    preload, container = [], []
    for path, info in tree["m_Container"]:
        start = info["preloadIndex"]
        entries = [e for e in tree["m_PreloadTable"][start:start + info["preloadSize"]]
                   if e["m_FileID"] or e["m_PathID"] in sf.objects]
        if path.endswith(".prefab"):
            entries += added
        container.append((path.lower().replace(DONOR, "assets/content/weapons/defibrillator")
                          .replace("item_ranger_1500", "defibrillator"),
                          dict(info, preloadIndex=len(preload), preloadSize=len(entries))))
        preload += entries
    tree.update(m_Name=NAME, m_AssetBundleName=f"defibrillator/{NAME}.bundle", m_PreloadTable=preload, m_Container=container)
    save(table, tree)

    # --- own CAB name, so it loads next to the rangefinder ---
    old, new = sf.name, "CAB-" + hashlib.md5(b"defibrillator").hexdigest()
    streamed = False
    for obj in sf.objects.values():
        if obj.type.name not in ("AudioClip", "Texture2D", "Mesh"):
            continue
        t = read(obj)
        for key, field in (("m_Resource", "m_Source"), ("m_StreamData", "path")):
            if t.get(key) and old in t[key].get(field, ""):
                t[key][field] = t[key][field].replace(old, new)
                streamed |= key == "m_StreamData"
                save(obj, t)
    bundle.files = {name.replace(old, new): f for name, f in bundle.files.items()
                    if streamed or not name.endswith(".resS")}
    sf.name = new

    os.makedirs(os.path.dirname(os.path.abspath(output)), exist_ok=True)
    data = bundle.save(packer="lz4")
    with open(output, "wb") as f:
        f.write(data)
    print(f"Wrote {output} ({len(data) / 1e6:.1f} MB, {len(sf.objects)} objects)")


if __name__ == "__main__":
    main()
