"""Write the PicoGK exchange-position cutaway as glTF 2.0. Requires NumPy."""
import argparse
import json
import struct
from pathlib import Path

import numpy as np


def read_mesh(path):
    with path.open("rb") as stream:
        n, f = struct.unpack("<II", stream.read(8))
        points = np.fromfile(stream, [("xyz", "<3f4"), ("normal", "4i1")], n)
        indices = np.fromfile(stream, "<u4").reshape((f, 3))
    return points, indices


def export(pitch):
    folder = Path("wwwroot/geometry/gyroid") / pitch
    dest = Path("out/gyroid") / pitch / "gyroid-cutaway.glb"
    dest.parent.mkdir(parents=True, exist_ok=True)
    data = bytearray()
    doc = {"asset": {"version": "2.0", "generator": "Generative Modeling / PicoGK"},
           "scene": 0, "scenes": [{"name": "Exchange position", "nodes": []}],
           "nodes": [], "meshes": [], "materials": [], "accessors": [], "bufferViews": []}

    def store(array, index=False, bounds=False):
        view = len(doc["bufferViews"])
        doc["bufferViews"].append({"buffer": 0, "byteOffset": len(data), "byteLength": array.nbytes,
                                   "target": 34963 if index else 34962})
        data.extend(array.tobytes())
        accessor = {"bufferView": view, "count": array.size if index else len(array),
                    "componentType": 5125 if index else 5126, "type": "SCALAR" if index else "VEC3"}
        if bounds:
            accessor.update(min=array.min(0).tolist(), max=array.max(0).tolist())
        doc["accessors"].append(accessor)
        return len(doc["accessors"]) - 1

    bridges, slots = read_mesh(folder / "bridges.bin")
    outer = np.abs(bridges["xyz"][:, 1]) > 20
    parts = [
        ("body", "Manifold", [.046, .064, .088], .42),
        ("rotor", "Selector", [.63, .67, .72], .65),
        ("hardware", "Fasteners and collars", [.93, .69, .34], .7),
        ("core", "Aluminium sheet gyroid", [.58, .63, .67], .57),
        ("warm", "Warm circuit", [1, .14, .013], .05),
        ("cool", "Cool circuit", [.004, .36, .86], .05),
    ]
    for i, (part, name, rgb, metal) in enumerate(parts):
        is_fluid = part in ("warm", "cool")
        points, triangles = read_mesh(dest.parent / (part + "-cut.bin") if is_fluid else folder / (part + ".bin"))
        if is_fluid:
            # Partition the four moving fills by their connected circuit.
            mask = outer if part == "warm" else ~outer
            selected = slots[mask[slots[:, 0]]]
            assert mask[selected].all()
            remap = np.cumsum(mask, dtype="<u4") - 1 + len(points)
            triangles = np.concatenate((triangles, remap[selected]))
            points = np.concatenate((points, bridges[mask]))

        # Z-up millimetres to Y-up metres, preserving winding.
        positions = points["xyz"][:, [0, 2, 1]] * np.array([.001, .001, -.001], dtype="<f4")
        normals = points["normal"][:, [0, 2, 1]].astype("<f4")
        normals[:, 2] *= -1
        length = np.linalg.norm(normals, axis=1)
        normals[length == 0] = [0, 1, 0]
        normals /= np.maximum(length[:, None], 1)
        attrib = {"POSITION": store(positions, bounds=True), "NORMAL": store(normals)}
        doc["meshes"].append({"name": name, "primitives": [
            {"attributes": attrib, "indices": store(triangles, index=True), "material": i}]})
        doc["materials"].append({"name": name, "pbrMetallicRoughness": {
            "baseColorFactor": rgb+[1], "metallicFactor": metal, "roughnessFactor": .37}})
        doc["nodes"].append({"name": name, "mesh": i})
        doc["scenes"][0]["nodes"].append(i)

    doc["buffers"] = [{"byteLength": len(data)}]
    header = json.dumps(doc, separators=(",", ":")).encode()
    header += b" " * (-len(header) % 4)
    with dest.open("wb") as stream:
        stream.write(struct.pack("<4sIII4s", b"glTF", 2, 28+len(header)+len(data), len(header), b"JSON"))
        stream.write(header)
        stream.write(struct.pack("<I4s", len(data), b"BIN\0"))
        stream.write(data)
    print(f"{dest} ({dest.stat().st_size/2**20:.1f} MiB)")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pitch", choices=["0.4", "0.2"], nargs="?", default="0.4")
    export(parser.parse_args().pitch)
