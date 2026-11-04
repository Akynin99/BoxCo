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


def crush(point, size):
    # Reference deformation from MeshKit.CrushPoint, before the decal's normal lift.
    x, y, z = point
    height = min(1, max(0, y/size[1] + 0.5))
    bow = math.sin(height*math.pi)*0.085 + height*0.045
    radial = min(1, max(abs(x)/(size[0]*0.5), abs(z)/(size[2]*0.5)))
    uneven = math.sin(x/size[0]*7 + z/size[2]*5)*0.018
    return (x*(1-bow), y-size[1]*height*height*(0.015+0.07*(1-radial)+uneven), z*(1-bow*0.85))


def check_patch(size, center, across, up, normal, side, bounds, steps, crushed):
    left, right, bottom, top = bounds
    points, vertices, uv = [], [], []
    for row in range(steps+1):
        for column in range(steps+1):
            dx = left + (right-left)*column/steps
            dy = bottom + (top-bottom)*row/steps
            point = add(center, add(mul(across, dx), mul(up, dy)))
            points.append(point)
            vertices.append(crush(point, size) if crushed else point)
            uv.append((0.5-dx/side, 0.5+dy/side))
            assert all(abs(p) <= s/2+1e-10 for p, s in zip(point, size))
            assert all(-1e-10 <= value <= 1+1e-10 for value in uv[-1])

    triangles = []
    for row in range(steps):
        for column in range(steps):
            a = row*(steps+1)+column
            b, c, d = a+1, a+steps+1, a+steps+2
            triangles.extend(((a, b, c), (b, d, c)))
    assert len(vertices) == (steps+1)**2 and len(triangles) == 2*steps*steps
    area = 0
    for a, b, c in triangles:
        edge_b = add(vertices[b], mul(vertices[a], -1))
        edge_c = add(vertices[c], mul(vertices[a], -1))
        assert dot(cross(edge_b, edge_c), normal) > 0, "Inward or degenerate triangle"
        flat_b = add(points[b], mul(points[a], -1))
        flat_c = add(points[c], mul(points[a], -1))
        area += dot(cross(flat_b, flat_c), normal)/2
        uv_b = add(uv[b], mul(uv[a], -1))
        uv_c = add(uv[c], mul(uv[a], -1))
        assert uv_b[0]*uv_c[1] - uv_b[1]*uv_c[0] < 0, "Outward ink must mirror U"
    assert math.isclose(area, (right-left)*(top-bottom), rel_tol=1e-10, abs_tol=1e-12)
    corners = (0, steps, steps*(steps+1), (steps+1)**2-1)
    return [points[i] for i in corners], [uv[i] for i in corners]


mesh_source = read("Assets/BoxCo/Scripts/Visual/ParcelPrintKit.cs")
step_choice = re.search(r"int steps = crushed \? (\d+) : (\d+);", mesh_source)
crushed_steps, flat_steps = map(int, step_choice.groups())
assert (crushed_steps, flat_steps) == (6, 1)

stamp = read("Assets/BoxCo/Scripts/Gameplay/StampPrint.cs")
fields = re.findall(r"public (byte|short|sbyte) (\w+);", stamp)
assert fields == [("byte", "Slot"), ("byte", "Revision"), ("byte", "Face"), ("short", "U"), ("short", "V")]
assert "CoordinateScale = short.MaxValue" in stamp
scale = 32767
limit = int(re.search(r"TechnicalLimit = (\d+)", stamp)[1])
assert struct.calcsize("<BBBhh") == 7

asset = read("Assets/BoxCo/Content/Config/BalanceConfig.asset")
balance_source = read("Assets/BoxCo/Scripts/Data/BalanceConfig.cs")
stamp_values = {}
for name in ("stampEraserWidth", "stampPrintSize", "stampPrintScale"):
    stamp_values[name] = float(re.search(rf"^  {name}: ([\d.]+)", asset, re.M)[1])
    default = float(re.search(rf"public float {name} = ([\d.]+)f;", balance_source)[1])
    assert default == stamp_values[name], f"{name} differs between C# and the asset"
shape_rows = re.findall(r"widthCells: (\d+)\s+depthCells: (\d+)\s+heightCells: (\d+)", asset)
cell_size = float(re.search(r"cellSize: ([\d.]+)", asset)[1])
sizes = [(int(w)*cell_size, int(h)*cell_size, int(d)*cell_size) for w, d, h in shape_rows]
assert len(sizes) == 6
normals = ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))
axes = (((0, 0, 1), (0, 1, 0)),) * 2 + (((1, 0, 0), (0, 0, 1)),) * 2 + (((1, 0, 0), (0, 1, 0)),) * 2
rng = random.Random(1823)
cases = 0
patch_pairs = 0
maximum_error = 0.0
for size in sizes:
    for face, normal in enumerate(normals):
        across, up = axes[face]
        half_a, half_b, half_n = [abs(dot(size, axis)) / 2 for axis in (across, up, normal)]
        # Includes corners shared by three faces: the ray-hit normal must keep the selected face.
        samples = [(u, v) for u in (-1, 0, 1) for v in (-1, 0, 1)]
        samples += [(rng.uniform(-1, 1), rng.uniform(-1, 1)) for _ in range(300)]
        for sample_index, (u, v) in enumerate(samples):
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
            # Check both the original footprint and the authored linear scale, including its cropped edges.
            for multiplier in (1, stamp_values["stampPrintScale"]):
                side = min(size)*stamp_values["stampPrintSize"]*multiplier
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
                if sample_index < 12:
                    bounds = (left, right, bottom, top)
                    flat = check_patch(size, restored, visual_across, up, normal, side, bounds, flat_steps, False)
                    crushed = check_patch(size, restored, visual_across, up, normal, side, bounds, crushed_steps, True)
                    # Both paths must crop the same image region before deformation, including at edges/corners.
                    assert all(math.dist(a, b) < 1e-12 for a, b in zip(flat[0], crushed[0]))
                    assert all(math.dist(a, b) < 1e-12 for a, b in zip(flat[1], crushed[1]))
                    patch_pairs += 1
            cases += 1

for steps in (flat_steps, crushed_steps):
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
print(f"flat/crushed patches: {patch_pairs} pairs checked for winding, UV, clipping and coverage")
for label, steps in (("flat", flat_steps), ("crushed", crushed_steps)):
    print(f"{label} material batch: {limit*(steps+1)**2} vertices, {limit*steps*steps*2} triangles")
print(f"drawing history: at most {slots*255*128} mask bytes for {slots} slots (255 edits per slot)")
print(f"authored eraser width: {stamp_values['stampEraserWidth']:g} pixels; "
      f"print side: {stamp_values['stampPrintSize']*stamp_values['stampPrintScale']:g} of the smallest box dimension")

# The toolbar must remain outside the gameplay HUD hidden while editing.
tree = ET.fromstring(read("Assets/BoxCo/UI/HudScreen.uxml"))
toolbar = next(child for child in tree if child.attrib.get("name") == "stamp-editor-controls")
assert any(child.attrib.get("name") == "stamp-clear" and child.attrib.get("text") == "Удалить всё" for child in toolbar)
print("clean (reference/static checks; Unity and network playtest remain manual)")

# Check layer separation numerically; visible winding requires the in-game rendering check.
shared = read("Assets/BoxCo/Scripts/Gameplay/SharedTool.cs")
layout = read("Assets/BoxCo/Content/Config/DepotGreyboxConfig.asset")
size = float(re.search(r"^  editorFieldSize: ([\d.]+)", layout, re.M)[1])
field_y = float(re.search(r"fieldRoot.localPosition = new Vector3\([^,]+, ([\d.]+)f,", shared)[1])
angle = float(re.search(r"fieldRoot.localRotation = Quaternion.Euler\(([-\d.]+)f,", shared)[1])
backing_thickness = float(re.search(r"new Vector3\(config.editorFieldSize \* 1.12f, ([\d.]+)f,", shared)[1])
paper_offset = float(re.search(r'"Paper", new Vector3\(0f, 0f, ([-\d.]+)f\)', shared)[1])
normal_y = -math.sin(math.radians(angle))
paper_y = field_y + paper_offset*size*normal_y
assert field_y > paper_y > backing_thickness/2
print("editor ink > paper > backing, without coplanar surfaces; visibility remains a runtime check")
