"""Offline placement contracts and packing reference checks. Unity physics/rendering remain manual."""
from pathlib import Path
from itertools import combinations_with_replacement
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
BOX = ROOT / "Assets/BoxCo"


def read(path):
    return path.read_text(encoding="utf-8-sig")


def code(name):
    path, = (BOX / "Scripts").rglob(name + ".cs")
    return read(path)


BALANCE = read(BOX / "Content/Config/BalanceConfig.asset")
SHAPES = [tuple(map(int, m)) for m in re.findall(
    r"widthCells: (\d+)\s+depthCells: (\d+)\s+heightCells: (\d+)", BALANCE)]
CELLS = int(re.search(r"palletCells: (\d+)", BALANCE)[1])
HEIGHT = int(re.search(r"palletHeightCells: (\d+)", BALANCE)[1])


def pack(manifest, floor_first):
    used, slots = set(), []
    def floor(size, next_size=None):
        best = None
        score = float('inf')
        for turn, (w, d) in enumerate((size[:2], size[:2][::-1])):
            for y in range(CELLS - d + 1):
                for x in range(CELLS - w + 1):
                    cells = {(u, v) for u in range(x, x+w) for v in range(y, y+d)}
                    if cells & used:
                        continue
                    if floor_first:
                        left = x == 0 or any((x-1, v) in used for v in range(y, y+d))
                        below = y == 0 or any((u, y-1) in used for u in range(x, x+w))
                        if not left or not below:
                            continue
                    width = 0
                    while x + width < CELLS and (x + width, y) not in used:
                        width += 1
                    depth = 0
                    while y + depth < CELLS and all((u, y + depth) not in used for u in range(x, x + w)):
                        depth += 1
                    waste = min(width - w, depth - d)
                    if floor_first and next_size:
                        used.update(cells)
                        leaves_room = floor(next_size) is not None
                        used.difference_update(cells)
                        if not leaves_room:
                            waste += CELLS * CELLS
                    if not floor_first:
                        return x, y, turn, cells
                    if waste < score:
                        best, score = (x, y, turn, cells), waste
        return best
    for index, shape in enumerate(manifest):
        w, d, h = SHAPES[shape]
        at = floor((w, d, h), SHAPES[manifest[index+1]] if index+1 < len(manifest) else None)
        candidates = []
        if not floor_first or at is None:
            for i, slot in enumerate(slots):
                sw, sd, _ = SHAPES[slot["shape"]]
                if slot["child"] or slot["height"] + h > HEIGHT:
                    continue
                for turn, (rw, rd) in enumerate(((w, d), (d, w))):
                    if rw <= sw and rd <= sd:
                        candidates.append((sw*sd, slot["root"], i, turn))
                        break
        if candidates:
            _, _, parent, turn = min(candidates)
            slots[parent]["child"] = True
        elif at:
            parent = -1
            _, _, turn, cells = at
            used.update(cells)
        else:
            continue
        slots.append(dict(shape=shape, parent=parent, child=False,
                          height=h + (slots[parent]["height"] if parent >= 0 else 0),
                          root=slots[parent]["root"] if parent >= 0 else len(slots)))
    return slots, used, floor


class PlacementChecks(unittest.TestCase):
    def test_selected_turn_and_red_preview(self):
        surface = code("StorageSurface").split("public Placement FindPlacement", 1)[1].split("/// <summary>", 1)[0]
        self.assertIn("byte turn = carrier.PlacementTurn(this)", surface)
        self.assertNotIn("for (", surface)
        self.assertIn("CanPlace(parcel, origin, turn)", surface)
        self.assertIn("turn >= ParcelOrientation.Count", code("Parcel"))
        self.assertIn("placement.Fits", code("PlayerInteractor"))
        self.assertIn("!fits ||", code("PlacementGhost"))
        self.assertIn("!fits && GameSettings.HideInvalidGhost", code("PlacementGhost"))
        self.assertIn("GetInt(InvalidGhostKey, 0)", code("GameSettings"))
        ET.parse(BOX / "UI/SettingsScreen.uxml")
        self.assertIn("Скрывать недопустимый призрак", read(BOX / "UI/SettingsScreen.uxml"))

    def test_rack_and_shape_palette(self):
        self.assertIn("limit + config.rackShelfThickness * 0.5f", code("RackBuilder"))
        self.assertIn("Quaternion.Angle(held, Table[i])", code("ParcelOrientation"))
        self.assertIn("_theme.ParcelColor(_parcel.Shape)", code("ParcelView"))
        asset = read(BOX / "Content/Config/VisualTheme.asset")
        colors = re.findall(r"- \{r: ([\d.]+), g: ([\d.]+), b: ([\d.]+), a: 1\}",
                            asset.split("parcelShapeColors:", 1)[1].split("cardboardWet:", 1)[0])
        self.assertEqual(len(colors), 6)
        self.assertEqual(len(set(colors)), 6)
        for r, g, b in colors:
            self.assertGreater(float(r), float(b))
        self.assertIn("_theme.cardboardWet", code("ParcelView"))

    def test_six_shapes_and_floor_before_towers(self):
        self.assertEqual(len(SHAPES), 6)
        manifests = [tuple(range(6))]
        manifests.extend(combinations_with_replacement(range(6), 6))
        for manifest in manifests:
            manifest = sorted(manifest, key=lambda i: (-SHAPES[i][0]*SHAPES[i][1], -SHAPES[i][2], i))
            fresh, used, floor = pack(manifest, True)
            old, _, _ = pack(manifest, False)
            chosen = fresh if len(fresh) >= len(old) else old
            self.assertEqual(len(chosen), 6)
            self.assertGreaterEqual(len(chosen), len(old))
            self.assertTrue(all(s["height"] <= HEIGHT for s in chosen))
        slots, used, _ = pack([0] * 8, True)
        self.assertTrue(all(s["parent"] == -1 for s in slots))
        wide, _, _ = pack([4] * 4, True)
        self.assertTrue(all(s["parent"] == -1 for s in wide))
        planner = code("PalletPacking")
        self.assertIn("floorFirst.Count >= legacy.Count", planner)
        self.assertIn("slot.Support = -1", planner)
        session = code("GameSession").split("private int PackTowers", 1)[1].split("private static int CompareForPacking", 1)[0]
        self.assertIn("Recipient = (short)parcel.Recipient", session)
        self.assertIn("OrderedParcel = parcel", session)
        self.assertIn("placed.Add(parcel)", session)


if __name__ == "__main__":
    unittest.main(verbosity=2)
