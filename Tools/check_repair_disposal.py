"""Package G offline state/geometry reference checks; does not execute C# or FishNet."""
from dataclasses import dataclass, field
from itertools import permutations
from pathlib import Path
import math
import re

ROOT = Path(__file__).resolve().parents[1]
def read(p): return (ROOT/p).read_text(encoding='utf-8-sig')

@dataclass
class Bench:
    tokens: list = field(default_factory=lambda: [1, 2, 3])
    version: int = 1
    target: int = 10
    damaged: bool = True
    repairs: int = 0
    def request(self, parcel=10, kit=0, token=1, version=1, sender=True, free=True, visible=True):
        if not (sender and free and visible and self.damaged and parcel == self.target and version == self.version
                and 0 <= kit < len(self.tokens) and token and token == self.tokens[kit]): return False
        self.tokens[kit] = 0
        self.version += 1
        self.damaged = False
        self.repairs += 1
        return True

# Two players and two different kits racing to repair the same box: exactly one repair.
for order in permutations((dict(kit=0, token=1), dict(kit=1, token=2))):
    bench = Bench()
    assert sum(bench.request(**r) for r in order) == 1
    assert bench.repairs == 1 and bench.tokens.count(0) == 1
bench = Bench()
assert bench.request() and not bench.request()
# A removed/replaced box, and a pickup/return of the same box, both invalidate old clicks.
for replacement in (10, 20):
    bench = Bench(version=3, target=replacement)
    assert not bench.request()
bench = Bench(tokens=[4, 2, 3])
assert not bench.request()  # Same slot/count after refill, different one-shot token.
for invalid in (dict(sender=False), dict(free=False), dict(visible=False), dict(token=0), dict(kit=-1), dict(kit=99)):
    bench = Bench()
    assert not bench.request(**invalid) and bench.repairs == 0 and bench.tokens == [1, 2, 3]

# A disposal can pay only while the sender still holds the live spoiled singleton.
def dispose(state, owner, damaged=True, stacked=False, visible=True, full=False):
    if not (state['live'] and state['owner'] == owner and damaged and not stacked and visible and not full): return False
    state.update(live=False, owner=None, pay=state['pay']+3)
    return True
for invalid in (dict(owner=2), dict(owner=1, damaged=False), dict(owner=1, stacked=True),
                dict(owner=1, visible=False), dict(owner=1, full=True)):
    state = dict(live=True, owner=1, pay=0)
    assert not dispose(state, **invalid) and state['pay'] == 0
state = dict(live=True, owner=1, pay=0)
assert dispose(state, 1) and not dispose(state, 1) and state['pay'] == 3

# Slab intersection measures ordinary rays against actual authored kit/shelf/table dimensions.
def ray_box(eye, direction, center, size):
    low, high = 0.0, float('inf')
    for e, d, c, s in zip(eye, direction, center, size):
        if abs(d) < 1e-12:
            if abs(e-c) > s/2: return float('inf')
        else:
            a, b = sorted(((c-s/2-e)/d, (c+s/2-e)/d))
            low, high = max(low, a), min(high, b)
            if high < low: return float('inf')
    return low

layout = read('Assets/BoxCo/Content/Config/DepotGreyboxConfig.asset')
balance = read('Assets/BoxCo/Content/Config/BalanceConfig.asset')
cell = float(re.search(r'^  cellSize: ([\d.]+)', balance, re.M)[1])
cells = re.search(r'benchCells: \{x: (\d+), y: (\d+)\}', layout)
w, depth = (int(cells[i])*cell for i in (1, 2))
capacity = int(re.search(r'kitShelfCapacity: (\d+)', layout)[1])
height = float(re.search(r'benchHeight: ([\d.]+)', layout)[1])
reach = float(re.search(r'interactReach: ([\d.]+)', balance)[1])
for i in range(capacity):
    x = -w/2+(i+0.5)*w/capacity
    kit = (x, 0.35, -depth/2-0.16)
    for eye_height in (1.7, 1.02):
        eye = (x, eye_height, -depth/2-0.7)
        delta = tuple(a-b for a, b in zip(kit, eye))
        length = math.sqrt(sum(d*d for d in delta))
        direction = tuple(d/length for d in delta)
        hit = ray_box(eye, direction, kit, (0.2, 0.14, 0.22))
        assert hit <= reach
        assert hit < ray_box(eye, direction, (0, height-0.04, 0), (w+0.12, 0.08, depth+0.12))
        assert hit < ray_box(eye, direction, (0, 0.28, -depth/2-0.16), (w+0.12, 0.06, 0.3))

# Container side walls are directly targetable; neither action requires a ray into an open top.
skip = re.search(r'skipSize: \{x: ([\d.]+), y: ([\d.]+), z: ([\d.]+)\}', layout)
skip_size = tuple(float(skip[i]) for i in (1, 2, 3))
base = float(re.search(r'palletBaseHeight: ([\d.]+)', layout)[1])
for center, size in (((0, skip_size[1]/2, 0), skip_size), ((0, base+0.6, 0), (0.96, 1.2, 0.76))):
    for eye_height in (1.7, 1.02):
        eye = (0, eye_height, -size[2]/2-0.7)
        delta = tuple(a-b for a, b in zip(center, eye))
        length = math.sqrt(sum(d*d for d in delta))
        direction = tuple(d/length for d in delta)
        assert ray_box(eye, direction, center, size) <= reach

session = read('Assets/BoxCo/Scripts/Gameplay/GameSession.cs')
bench_source = read('Assets/BoxCo/Scripts/Gameplay/PackingBench.cs')
builder = read('Assets/BoxCo/Scripts/Gameplay/DepotGreyboxBuilder.cs')
rubbish = read('Assets/BoxCo/Scripts/Gameplay/Rubbish.cs')
surface = read('Assets/BoxCo/Scripts/Gameplay/StorageSurface.cs')
assert 'ServerRestoreOnBench' not in session+bench_source
assert 'BuildUtiliser' not in builder and 'class Utiliser' not in bench_source
assert 'Object.Destroy(kit.GetComponent<Collider>())' not in builder
for guard in ('version != BenchVersion', 'RepairCharge(kit) != charge', '!HandsFree(sender.ClientId)',
              'parcel.Surface != bench.Surface', 'bench.RepairTarget() != parcel', '!parcel.IsSpawned',
              'player.Carrier.Carried != parcel', 'PackingBench.CanReach(player, target, Balance.interactReach)'):
    assert guard in session, guard
assert session.index('_repairCharges[kit] = 0;') < session.index('parcel.ServerRestore();')
assert surface.count('GetComponentInParent<PackingBench>()?.ContentsChanged();') == 2
for path in ('RequestUtilise(parcel, false)', 'RequestUtilise(parcel, true)',
             'RequestBinRubbish(heap.Number, true)', 'RequestEmptyBin()', 'RequestDisposePallet(pallet.Number)'):
    assert path in rubbish, path
assert 'SkipBin.Instance?.GetComponentInChildren<Collider>()' in session
assert 'Physics.Raycast(eye, gap.normalized, out RaycastHit hit, reach,' in bench_source
print(f'clean: concurrent/stale/refill/ownership guards; {capacity*2} unobstructed ordinary kit rays, 4 container rays; film/bin/pallet routes')
print('Reference/static checks only; Unity compilation and two-player behavior remain manual.')
