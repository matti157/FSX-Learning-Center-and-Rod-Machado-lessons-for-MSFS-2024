"""Generates the hoop model of the Student 6a ILS lesson (FSX "EFIS hoops", drawn by the FSX engine: no model file in
FSX to copy). Our own geometry: a flat 12-sided yellow band, like the FSX hoops (screenshot of 19/11/2026).
Writes PackageSources/SimObjects/Misc/RML_Hoop/model/RML_Hoop.gltf + .bin (glTF 2.0, no textures).
The ring lies in the X-Y plane (Y up), its axis is Z (the model's forward axis): the object's heading is the
direction of flight through it.
Usage: python generate_hoop.py [outer_radius_m] [band_m] [depth_m]
"""
import json, math, os, struct, sys

SIDES = 12
outer = float(sys.argv[1]) if len(sys.argv) > 1 else 20.0   # m (FSX hoops were roughly 40 m across)
band = float(sys.argv[2]) if len(sys.argv) > 2 else 2.0     # m, radial width of the band
depth = float(sys.argv[3]) if len(sys.argv) > 3 else 1.0    # m, along the axis
inner = outer - band

pos, nrm, idx = [], [], []

def quad(a, b, c, d, n):
    base = len(pos)
    for p in (a, b, c, d):
        pos.append(p); nrm.append(n)
    idx.extend([base, base + 1, base + 2, base, base + 2, base + 3])

def ring_point(r, k, z):
    # a vertex at 3 and 9 o'clock, as in the FSX hoops
    a = 2 * math.pi * k / SIDES
    return (r * math.cos(a), r * math.sin(a), z)

zf, zb = depth / 2, -depth / 2
for k in range(SIDES):
    o0f, o1f = ring_point(outer, k, zf), ring_point(outer, k + 1, zf)
    i0f, i1f = ring_point(inner, k, zf), ring_point(inner, k + 1, zf)
    o0b, o1b = ring_point(outer, k, zb), ring_point(outer, k + 1, zb)
    i0b, i1b = ring_point(inner, k, zb), ring_point(inner, k + 1, zb)
    mid = 2 * math.pi * (k + 0.5) / SIDES
    out_n = (math.cos(mid), math.sin(mid), 0.0)
    quad(o0f, o1f, i1f, i0f, (0.0, 0.0, 1.0))                 # front face
    quad(i0b, i1b, o1b, o0b, (0.0, 0.0, -1.0))                # back face
    quad(o0b, o1b, o1f, o0f, out_n)                           # outer side
    quad(i0f, i1f, i1b, i0b, (-out_n[0], -out_n[1], 0.0))     # inner side

pbytes = b"".join(struct.pack("<3f", *p) for p in pos)
nbytes = b"".join(struct.pack("<3f", *n) for n in nrm)
ibytes = b"".join(struct.pack("<H", i) for i in idx)
while len(ibytes) % 4: ibytes += b"\0"
blob = pbytes + nbytes + ibytes

here = os.path.dirname(os.path.abspath(__file__))
out_dir = os.path.join(here, "PackageSources", "SimObjects", "Misc", "RML_Hoop", "model")
os.makedirs(out_dir, exist_ok=True)
open(os.path.join(out_dir, "RML_Hoop.bin"), "wb").write(blob)
mins = [min(p[i] for p in pos) for i in range(3)]
maxs = [max(p[i] for p in pos) for i in range(3)]
gltf = {
    "asset": {"version": "2.0", "generator": "RodMachadoLessons generate_hoop.py"},
    "scene": 0,
    "scenes": [{"nodes": [0]}],
    "nodes": [{"name": "RML_Hoop", "mesh": 0}],
    "meshes": [{"name": "RML_Hoop", "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1}, "indices": 2, "material": 0}]}],
    "materials": [{
        "name": "RML_Hoop_Yellow",
        "pbrMetallicRoughness": {"baseColorFactor": [0.86, 0.82, 0.05, 1.0], "metallicFactor": 0.0, "roughnessFactor": 0.9},
        # a little self-lit, so the hoops stay visible in haze and against the ground as in FSX
        "emissiveFactor": [0.45, 0.42, 0.0],
        "doubleSided": True,
    }],
    "buffers": [{"uri": "RML_Hoop.bin", "byteLength": len(blob)}],
    "bufferViews": [
        {"buffer": 0, "byteOffset": 0, "byteLength": len(pbytes), "target": 34962},
        {"buffer": 0, "byteOffset": len(pbytes), "byteLength": len(nbytes), "target": 34962},
        {"buffer": 0, "byteOffset": len(pbytes) + len(nbytes), "byteLength": len(idx) * 2, "target": 34963},
    ],
    "accessors": [
        {"bufferView": 0, "componentType": 5126, "count": len(pos), "type": "VEC3", "min": mins, "max": maxs},
        {"bufferView": 1, "componentType": 5126, "count": len(nrm), "type": "VEC3"},
        {"bufferView": 2, "componentType": 5123, "count": len(idx), "type": "SCALAR"},
    ],
}
json.dump(gltf, open(os.path.join(out_dir, "RML_Hoop.gltf"), "w"), indent=1)
print(f"{len(pos)} vertices, {len(idx) // 3} triangles, outer radius {outer} m, band {band} m -> {out_dir}")
