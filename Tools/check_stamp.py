"""Numerical stamp-format/geometry checks; does not compile or run Unity C#.

Exercises a reference model of the documented face coordinate contract against
authored parcel dimensions. Runtime physics, FishNet codegen and rendering still
need the host/guest playtest. Run: python Tools/check_stamp.py
"""
import math
from pathlib import Path
import random
import re
import struct
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def add(a, b):
    return tuple(x + y for x, y in zip(a, b))


def mul(a, n):
    return tuple(x * n for x in a)


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def rotation(rng):
    # An orthonormal matrix from a unit quaternion, independent of Unity's Euler convention.
    q = [rng.uniform(-1, 1) for _ in range(4)]
    length = math.sqrt(sum(x * x for x in q))
    x, y, z, w = [n / length for n in q]
    return ((1 - 2 * (y*y + z*z), 2 * (x*y - z*w), 2 * (x*z + y*w)),
            (2 * (x*y + z*w), 1 - 2 * (x*x + z*z), 2 * (y*z - x*w)),
            (2 * (x*z - y*w), 2 * (y*z + x*w), 1 - 2 * (x*x + y*y)))


def transform(matrix, point):
    return tuple(dot(row, point) for row in matrix)


stamp = read("Assets/BoxCo/Scripts/Gameplay/StampPrint.cs")
fields = re.findall(r"public (byte|short|sbyte) (\w+);", stamp)
assert fields == [("byte", "Slot"), ("byte", "Revision"), ("byte", "Face"), ("short", "U"), ("short", "V")]
assert "CoordinateScale = short.MaxValue" in stamp
scale = 32767
limit = int(re.search(r"TechnicalLimit = (\d+)", stamp)[1])
assert struct.calcsize("<BBBhh") == 7

asset = read("Assets/BoxCo/Content/Config/BalanceConfig.asset")
shape_rows = re.findall(r"widthCells: (\d+)\s+depthCells: (\d+)\s+heightCells: (\d+)", asset)
cell_size = float(re.search(r"cellSize: ([\d.]+)", asset)[1])
sizes = [(int(w)*cell_size, int(h)*cell_size, int(d)*cell_size) for w, d, h in shape_rows]
assert len(sizes) == 6
normals = ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))
axes = (((0, 0, 1), (0, 1, 0)),) * 2 + (((1, 0, 0), (0, 0, 1)),) * 2 + (((1, 0, 0), (0, 1, 0)),) * 2
rng = random.Random(1823)
cases = 0
maximum_error = 0.0
for size in sizes:
    for face, normal in enumerate(normals):
        across, up = axes[face]
        half_a, half_b, half_n = [abs(dot(size, axis)) / 2 for axis in (across, up, normal)]
        # Includes corners shared by three faces: the ray-hit normal must keep the selected face.
        samples = [(u, v) for u in (-1, 0, 1) for v in (-1, 0, 1)]
        samples += [(rng.uniform(-1, 1), rng.uniform(-1, 1)) for _ in range(300)]
        for u, v in samples:
            point = add(add(mul(across, u*half_a), mul(up, v*half_b)), mul(normal, half_n))
            matrix = rotation(rng)
            transpose = tuple(zip(*matrix))
            translation = tuple(rng.uniform(-30, 30) for _ in range(3))
            # Include nonuniform scale: inverse point and transpose normal must agree on the face.
            stretch = tuple(rng.uniform(0.5, 2) for _ in range(3))
            world = add(transform(matrix, tuple(p*s for p, s in zip(point, stretch))), translation)
            local = tuple(p/s for p, s in zip(transform(transpose, add(world, mul(translation, -1))), stretch))
            world_n = transform(matrix, tuple(n/s for n, s in zip(normal, stretch)))
            local_n = tuple(n*s for n, s in zip(transform(transpose, world_n), stretch))
            dominant = max(range(3), key=lambda i: abs(local_n[i]))
            assert dominant*2 + (local_n[dominant] < 0) == face
            packed = struct.pack("<BBBhh", 3, 255, face,
                                 round(dot(local, across)/half_a*scale), round(dot(local, up)/half_b*scale))
            slot, revision, decoded_face, pu, pv = struct.unpack("<BBBhh", packed)
            assert (slot, revision, decoded_face) == (3, 255, face)
            restored = add(add(mul(across, pu/scale*half_a), mul(up, pv/scale*half_b)), mul(normal, half_n))
            error = math.dist(restored, point)
            maximum_error = max(maximum_error, error)
            assert error <= math.hypot(half_a, half_b)/(2*scale) + 1e-10
            # Footprints must remain on this face at both candidate FB-22 scales.
            for multiplier in (1, math.sqrt(2), 2):
                side = min(size)*0.33*multiplier
                visual_across = cross(up, normal)
                x, y = dot(restored, visual_across), dot(restored, up)
                left, right = max(-side/2, -half_a-x), min(side/2, half_a-x)
                bottom, top = max(-side/2, -half_b-y), min(side/2, half_b-y)
                assert left <= right and bottom <= top
                for dx in (left, right):
                    for dy in (bottom, top):
                        vertex = add(restored, add(mul(visual_across, dx), mul(up, dy)))
                        assert all(abs(p) <= s/2 + 1e-10 for p, s in zip(vertex, size))
                        assert -1e-10 <= 0.5-dx/side <= 1+1e-10
                        assert -1e-10 <= 0.5+dy/side <= 1+1e-10
                assert dot(cross(visual_across, up), normal) > 0
            cases += 1

mesh_source = read("Assets/BoxCo/Scripts/Visual/ParcelPrintKit.cs")
steps = int(re.search(r"const int steps = (\d+);", mesh_source)[1])
assert limit * (steps+1)**2 < 65536, "One material batch exceeds Unity's default 16-bit mesh index range"


def packed_int_size(value):
    # FishNet Writer.WriteInt32: ZigZag, then unsigned 7-bit groups.
    value *= 2
    return max(1, (value.bit_length()+6)//7)


full_list_bytes = 1 + packed_int_size(limit) + sum(
    1 + packed_int_size(i) + packed_int_size(i+1) + 7 for i in range(limit))
slots = int(re.search(r"^  stampSlots: (\d+)", asset, re.M)[1])
print(f"reference geometry: {cases} cases, six faces/shapes, edges/corners, rotations/nonuniform scales")
print(f"maximum local coordinate error: {maximum_error*1000:.6f} mm (excludes decal surface lift)")
print(f"{limit} prints: {limit*7} record bytes; {full_list_bytes} SyncList bytes before outer headers")
print(f"one material batch: {limit*(steps+1)**2} vertices, {limit*steps*steps*6} indices")
print(f"drawing history: at most {slots*255*128} mask bytes for {slots} slots (255 edits per slot)")

# The toolbar must remain outside the gameplay HUD hidden while editing.
tree = ET.fromstring(read("Assets/BoxCo/UI/HudScreen.uxml"))
toolbar = next(child for child in tree if child.attrib.get("name") == "stamp-editor-controls")
assert any(child.attrib.get("name") == "stamp-clear" and child.attrib.get("text") == "Удалить всё" for child in toolbar)
print("clean (reference/static checks; Unity and network playtest remain manual)")
