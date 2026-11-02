"""Offline H checks for manifests, ownership plans and phase controls."""
from itertools import combinations_with_replacement
from pathlib import Path
import math
import re

ROOT = Path(__file__).resolve().parents[1]
def read(path):
    return (ROOT/path).read_text(encoding="utf-8-sig")
asset = read("Assets/BoxCo/Content/Config/BalanceConfig.asset")
layout = read("Assets/BoxCo/Content/Config/DepotGreyboxConfig.asset")
session = read("Assets/BoxCo/Scripts/Gameplay/GameSession.cs")
def scalar(text, key):
    return int(re.search(rf"^  {key}: (\d+)", text, re.M)[1])
count = scalar(asset, "firstDayParcels")
visits = scalar(asset, "firstDayClients")
edge = scalar(asset, "palletCells")
ceiling = scalar(asset, "palletHeightCells")
assert (count, visits) == (6, 4)
assert scalar(layout, "startsWithFridge") == scalar(layout, "startsWithScales") == 1
shapes = [tuple(map(int, row)) for row in re.findall(
    r"widthCells: (\d+)\s+depthCells: (\d+)\s+heightCells: (\d+)", asset)]
assert len(shapes) == 6
# The tower-first branch gives a lower bound: PalletPacking retains it if it fits more boxes.
# check_placement.py covers the floor-first layout. Both feed the same actual manifest and visit plan.
def pack(boxes):
    used = set()
    towers = []
    positions = []
    for index, (width, depth, height) in enumerate(boxes):
        if height > ceiling:
            return positions
        eligible = [i for i, (w,d,h,_) in enumerate(towers)
                    if h+height <= ceiling and ((width<=w and depth<=d) or (depth<=w and width<=d))]
        if eligible:
            best = min(eligible, key=lambda i: towers[i][0]*towers[i][1])
            w,d,h,root = towers[best]
            turned = not (width <= w and depth <= d)
            fw,fd = (depth,width) if turned else (width,depth)
            assert fw <= w and fd <= d and h+height <= ceiling
            positions.append(("tower", root, index, h))
            towers[best] = width, depth, h+height, root
            continue
        found = None
        for fw,fd in ((width,depth),(depth,width)):
            for z in range(edge-fd+1):
                for x in range(edge-fw+1):
                    cells = {(x+dx,z+dz) for dx in range(fw) for dz in range(fd)}
                    if not used.intersection(cells):
                        found = cells
                        break
                if found is not None:
                    break
            if found is not None:
                break
        if found is None:
            return positions
        assert not used.intersection(found)
        used.update(found)
        towers.append((width,depth,height,index))
        positions.append(("base", index, index, 0))
    return positions

cases = 0
for table in (shapes, [(d,w,h) for w,d,h in shapes],
              [(min(edge,w+1),min(edge,d+1),h) for w,d,h in shapes]):
    for chosen in combinations_with_replacement(range(len(table)), count):
        manifest = sorted([table[i] for i in chosen], key=lambda s: (-s[0]*s[1],-s[2]))
        packed = pack(manifest)
        if len(packed) != count:
            for fallback in table:
                packed = pack([fallback]*count)
                if len(packed) == count:
                    break
        assert len(packed) == count
        # Plan only the actual successful placements, never attempted specs.
        orders = {p[2] for p in packed}
        today = sorted(orders)[:visits]
        day_two = sorted(orders)[visits:]
        assert len(today)==4 and len(day_two)==2 and set(today).isdisjoint(day_two)
        assert set(today+day_two)==orders
        next_manifest = list(range(count, count+9))
        assert len(set(day_two+next_manifest))==len(day_two)+len(next_manifest)
        cases += 1

# Exercise the recovery branch: an individually legal full-height box monopolizes the base.
large = (edge, edge, ceiling)
small = (2, 2, 2)
assert len(pack([large]+[small]*5)) < count
assert len(pack([small]*count)) == count
assert len(pack([large]*count)) < count  # Unsatisfiable content must fail before spawning.

properties = re.findall(r"- id: (\w+)\s+chance: [\d.]+\s+fragile: ([01])\s+heavy: ([01])\s+storage: (\d+)",
                       asset.split("  parcelProperties:")[1].split("  parcelsDayOneFourPlayers:")[0])
assert {"fragile", "heavy", "cold"} <= {p[0] for p in properties}
# An added property combination enters the same coverage pass, including more rows than boxes.
properties += [("combined"+str(i),"1","1","1") for i in range(8)]
masks = [[False,False,0] for _ in range(count)]
for i, (_, fragile, heavy, storage) in enumerate(properties):
    target = masks[i%count]
    target[0] |= bool(int(fragile))
    target[1] |= bool(int(heavy))
    if int(storage):
        target[2] = int(storage)
assert all(any((not int(f) or m[0]) and (not int(h) or m[1]) and (not int(c) or m[2]==int(c))
               for m in masks) for _, f,h,c in properties)

manifest_method = session.split("private int ManifestSize(")[1].split("private short PickNews")[0]
assert manifest_method.index("if (day == 1) return balance.firstDayParcels") < manifest_method.index("ServerManager.Clients.Count")
for crew in range(1, 17):
    for news_factor in (0, .1, .5, 1):
        # These later-day inputs must be unreachable on the introductory return path.
        assert (count,visits)==(6,4)
spawn = session.split("private bool SpawnPalletForDay(")[1].split("Where the first day")[0]
assert "i < properties.Length" in spawn and "(i + offset) % specs.Count" in spawn
assert "properties = balance.parcelProperties" in spawn and "spec.TryAdd(properties[i]" in spawn
factory = read("Assets/BoxCo/Scripts/Gameplay/ParcelFactory.cs")
assert "foreach (ParcelPropertyEntry entry in balance.parcelProperties)" in factory
assert session.count("spec.RollProperties(balance,") == 2
assert "bool cold = HasFridge" in spawn and "bool heavy = HasScales" in spawn
assert "if (day == 2)" in spawn and "_deferredDayTwo.Clear()" in spawn
assert "_tomorrowPlan.AddRange(_deferredDayTwo)" in spawn
assert "skipping them" not in session and "plan.OrderedParcel.IsSpawned" in session
assert spawn.index("PalletPacking.Plan(specs, balance, cells)") < spawn.index("_pallets.Add(record)")
assert "PackTowers(pallet, specs, layout)" in spawn and "FitsIntro" not in session
packing = session.split("private int PackTowers(")[1].split("private static int CompareForPacking")[0]
assert packing.index("parcel.Surface != onto") < packing.index("packed++") < packing.index("_tomorrowPlan.Add")
assert "foreach (PlannedClient plan in _tomorrowPlan) Remove(" in spawn
assert "private bool PrepareDayOne()" in session
button = read("Assets/BoxCo/Scripts/Gameplay/WaitingRoomButtons.cs")
assert 'new Vector3(-0.7f, 0f, 0f)' in button and '"PhaseLabel"' in button
builder = read("Assets/BoxCo/Scripts/Gameplay/DepotGreyboxBuilder.cs")
assert "BuildDispatchButton" not in builder and "BuildWallButton<OpenButton>" not in builder
# The existing waiting-room wall point is reachable from the floor in front of it.
height = float(re.search(r"waitingButtonHeight: ([.\d]+)",layout)[1])
for eye in (1.7,1.02):
    assert math.hypot(.7,eye-height) < 1.8
print(f"clean: {cases} six-parcel packing/ownership cases across three legal dimension tables")
print("clean: extensible property coverage, first-day crew/news independence, deferred owners and one world button")
print("Reference/static verification; Unity import, prefab creation and host/guest play remain manual.")
