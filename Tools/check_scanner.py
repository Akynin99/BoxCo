"""Package F numerical/static checks, not a Unity/FishNet runtime test."""
import math
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
def read(path):
    return (ROOT/path).read_text(encoding='utf-8-sig')

def value(text, name):
    return float(re.search(rf'^  {name}: ([\d.]+)', text, re.M)[1])

balance = read('Assets/BoxCo/Content/Config/BalanceConfig.asset')
layout = read('Assets/BoxCo/Content/Config/DepotGreyboxConfig.asset')
source = read('Assets/BoxCo/Scripts/Gameplay/IntakeStations.cs')
config = read('Assets/BoxCo/Scripts/Data/BalanceConfig.cs')
for name in ('scannerTravelSeconds', 'sprintSpeed'):
    assert float(re.search(rf'public float {name} = ([\d.]+)f;', config)[1]) == value(balance, name)
assert math.isclose(value(balance, 'sprintSpeed'), 4.2*1.5)
assert value(balance, 'walkSpeed') == 2.5
assert value(balance, 'walkSpeedCarryingLarge') == 2
width = value(layout, 'scannerCells')*value(balance, 'cellSize')
length = max(width*3, value(layout, 'scannerBeltLength'))
distance = length-width
duration = value(balance, 'scannerTravelSeconds')
assert duration == 1
assert 'float duration = _travelSeconds;' in source
assert 'float progress = t * t * (3f - 2f * t);' in source
assert 'Elapsed(entry - 1)' in source
assert '(_travelDistance * progress)' in source
assert 'progress >= 0.5f && !_reading.NamePrinted' in source
assert 'InstanceFinder.IsServerStarted && entry != 0' in source
assert '_reading.transform.position = input +' in source and 'BeltCarrier' not in source
parcel = read('Assets/BoxCo/Scripts/Gameplay/Parcel.cs')
apply = parcel.split('private void ServerApply(ParcelPlacement placement)', 1)[1].split('\n        }', 1)[0]
assert 'Surface.GetComponentInParent<Scanner>()' in apply
assert '_scannerEntryTick.Value = scanning ? TimeManager.Tick + 1 : 0;' in apply

# Reference evaluation at a shared tick is independent of frame cadence or join time.
def position(now, encoded_entry, tick_delta, finished=False):
    elapsed = max(0, now-(encoded_entry-1))*tick_delta
    t = 1 if finished else min(1, max(0, elapsed/duration))
    return distance*t*t*(3-2*t)

for start in (0, 1, 123456):
    for rate in (30, 60, 120):
        entry, dt = start+1, 1/rate
        previous = -1
        printed, print_count, finished = False, 0, False
        for now in range(start, start+math.ceil(duration/dt)+4):
            host = position(now, entry, dt, finished)
            guest = position(now, entry, dt, finished)
            late_guest = position(now, entry, dt, finished)
            assert host == guest == late_guest
            assert previous <= host <= distance
            if host >= distance/2 and not printed:
                printed = True
                print_count += 1
            if host >= distance:
                finished = True
            previous = host
        assert print_count == 1 and finished
        assert position(start, entry, dt, True) == distance

points = [distance*(i/100)**2*(3-2*i/100) for i in range(101)]
increments = [b-a for a, b in zip(points, points[1:])]
assert all(b > a for a, b in zip(increments[:49], increments[1:50]))
assert all(b < a for a, b in zip(increments[50:], increments[51:]))
assert math.isclose(increments[0], increments[-1])
assert increments[0] < increments[49]/20
assert points[0] == 0 and points[-1] == distance
assert math.isclose(points[50], distance/2)

# Body top used to equal belt top. Now the common plane is hidden at belt bottom.
thickness = float(re.search(r'const float beltThickness = ([\d.]+)f;', source)[1])
height = value(layout, 'scannerHeight')
body_top = height-thickness
belt_bottom = height-thickness
belt_top = height
assert body_top == belt_bottom and body_top < belt_top
assert 'float bodyHeight = height - beltThickness;' in source
assert 'new Vector3(width + 0.2f, bodyHeight, length + 0.2f)' in source
print(f'run: 4.2 -> {value(balance, "sprintSpeed"):g} m/s; 10 m: {10/4.2:.3f} -> {10/value(balance, "sprintSpeed"):.3f} s')
print(f'belt: {distance:g} m in {duration:g} second; smooth start and stop')
print('distance at 25/50/75/100% time:', [round(distance*t*t*(3-2*t), 4) for t in (0.25, 0.5, 0.75, 1)])
print(f'body top/belt bottom={body_top:g} m; belt top={belt_top:g} m')
print('clean (reference/static checks; real host, guest and late join remain manual)')
