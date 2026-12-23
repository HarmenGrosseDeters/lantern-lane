"""Downloads the source models named in models.json into a work folder (outside the repository).
Run: python3 -I fetch.py <work folder>. Then prepare.py and the C# tool (see README.md)."""
import json, os, sys, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "hobby-asset-fetch"}), timeout=300).read()


def put(base, rel, data):
    path = os.path.realpath(os.path.join(base, rel))
    assert path.startswith(os.path.realpath(base) + os.sep), rel
    os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, "wb").write(data)


def main(work):
    for m in json.load(open(os.path.join(HERE, "models.json"))):
        base = os.path.join(work, m["name"])
        os.makedirs(base, exist_ok=True)
        if m["source"] == "polyhaven":
            files = json.loads(get("https://api.polyhaven.com/files/" + m["id"]))["gltf"]["1k"]["gltf"]
            put(base, "model.gltf", get(files["url"]))
            for rel, f in files["include"].items():
                put(base, rel, get(f["url"]))
        elif m["source"] == "objaverse":
            put(base, "model.glb", get("https://huggingface.co/datasets/allenai/objaverse/resolve/main/" + m["path"]))
        elif m["source"] == "thingi10k":
            put(base, "model.stl", get("https://huggingface.co/datasets/Thingi10K/Thingi10K/resolve/main/raw_meshes/%s.stl" % m["id"]))
        print(m["name"], "ok")


if __name__ == "__main__":
    main(sys.argv[1])
