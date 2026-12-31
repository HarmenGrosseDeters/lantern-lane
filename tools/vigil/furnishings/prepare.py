"""For each downloaded model: the material and base-colour picture of every primitive, in the order GLTFReader appends them
(scene nodes depth first, one mesh per node), and ASCII STL turned binary. Run: python3 -I prepare.py <work folder>. Needs Pillow."""
import io, json, os, re, struct, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))


def inside(base, rel):
    path = os.path.realpath(os.path.join(base, rel))
    assert path.startswith(os.path.realpath(base) + os.sep), rel
    return path


def gltf(base):
    if os.path.exists(os.path.join(base, "model.glb")):
        d = open(os.path.join(base, "model.glb"), "rb").read()
        n = struct.unpack("<I", d[12:16])[0]
        return json.loads(d[20:20 + n]), d[28 + n:]
    return json.load(open(os.path.join(base, "model.gltf"))), None


def picture(base, g, binary, index):
    image = g["images"][g["textures"][index]["source"]]
    if "uri" in image:
        return Image.open(inside(base, image["uri"]))
    view = g["bufferViews"][image["bufferView"]]
    start = view.get("byteOffset", 0)
    return Image.open(io.BytesIO(binary[start:start + view["byteLength"]]))


def materials(base):
    g, binary = gltf(base)
    order = []

    def visit(n):
        node = g["nodes"][n]
        if "mesh" in node:
            order.append(node["mesh"])
        for c in node.get("children", []):
            visit(c)

    for n in g["scenes"][g.get("scene", 0)]["nodes"]:
        visit(n)
    pictures = {}
    meshes = []
    for mi in order:
        prims = []
        for p in g["meshes"][mi]["primitives"]:
            if p.get("mode", 4) < 4:
                continue
            mat = g["materials"][p["material"]] if "material" in p else {}
            pbr = mat.get("pbrMetallicRoughness", {})
            entry = {"material": mat.get("name", ""), "factor": pbr.get("baseColorFactor", [1, 1, 1, 1])[:3], "picture": None}
            if "baseColorTexture" in pbr:
                index = pbr["baseColorTexture"]["index"]
                if index not in pictures:
                    pictures[index] = "tex%d.ppm" % index
                    picture(base, g, binary, index).convert("RGB").resize((512, 512), Image.LANCZOS).save(os.path.join(base, pictures[index]))
                entry["picture"] = pictures[index]
            prims.append(entry)
        meshes.append(prims)
    json.dump(meshes, open(os.path.join(base, "materials.json"), "w"))


def binary_stl(path):
    d = open(path, "rb").read()
    if not (d[:5] == b"solid" and b"facet" in d[:2000]):
        return
    v = [float(x) for m in re.finditer(rb"vertex\s+(\S+)\s+(\S+)\s+(\S+)", d) for x in m.groups()]
    out = bytearray(80) + struct.pack("<I", len(v) // 9)
    for i in range(len(v) // 9):
        out += struct.pack("<12fH", 0, 0, 0, *v[9 * i:9 * i + 9], 0)
    open(path, "wb").write(out)


for m in json.load(open(os.path.join(HERE, "models.json"))):
    folder = os.path.join(sys.argv[1], m["name"])
    if m["source"] == "thingi10k":
        binary_stl(os.path.join(folder, "model.stl"))
    else:
        materials(folder)
    print(m["name"], "ok")
