"""Offline reference for Depot customer traffic and service events. No Unity or FishNet runtime."""
import heapq
import math
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
cfg = (ROOT/'Assets/BoxCo/Content/Config/DepotGreyboxConfig.asset').read_text(encoding='utf-8-sig')
balance = (ROOT/'Assets/BoxCo/Content/Config/BalanceConfig.asset').read_text(encoding='utf-8-sig')
def value(key, text=cfg):
    return float(re.search(rf'^  {key}: ([-.\d]+)', text, re.M)[1])
def xy(key):
    return tuple(map(float, re.search(rf'{key}: {{x: ([-.\d]+), y: ([-.\d]+)}}', cfg).groups()))
R, margin = .28, .025
cx, cz = xy('serviceCounterSpot')
cell = value('cellSize', balance)
depth, length = (value(k)*cell for k in ('serviceCounterDepthCells', 'serviceCounterLengthCells'))
front = cx-depth/2-value('customerStandOffset'), cz+value('customerQueueStart')
second = front[0]-value('customerQueueSpacing'), front[1]
returned = front[0], front[1]+length*.55
street_z = front[1]+value('customerApproachDistance')
entry = front[0]-value('entranceWidth')*.22, street_z
exit_at = front[0]+value('entranceWidth')*.22, street_z
east, north = -xy('warehouseSize')[0]/2, xy('warehouseSize')[1]/2
west, south = east-xy('clientZoneSize')[0], north-xy('clientZoneSize')[1]
chairs = [(xy('waitingChairsStart')[0]+.02, xy('waitingChairsStart')[1]-i*value('waitingChairSpacing'))
          for i in range(int(value('waitingChairCount')))]
cabins = [tuple(map(float, pair)) for pair in re.findall(r'position: \{x: ([-.\d]+), y: ([-.\d]+)\}', cfg.split('  cabinSpots:')[1].split('  fittingCabinSize:')[0])]
def rect(x,z,w,d,p=R):
    return x-w/2-p,z-d/2-p,x+w/2+p,z+d/2+p
halfdoor = value('entranceWidth')/2
walls = [rect(cx,cz,depth,length), rect(cx,cz+length/2+.25,depth,.5),
         rect(west,(south+north)/2,.3,north-south), rect(east,(south+north)/2,.3,north-south),
         rect((west+east)/2,south,east-west,.3), rect(*xy('coolerSpot'),.36,.36),
         rect(*xy('clientBinSpot'),.5,.5)]
for lo,hi in [(west,front[0]-halfdoor),(front[0]+halfdoor,east)]:
    walls.append(rect((lo+hi)/2,north,hi-lo,.3))
def cabin_walls(count):
    source = (ROOT/'Assets/BoxCo/Scripts/Gameplay/FittingRoom.cs').read_text(encoding='utf-8-sig')
    retracted = float(re.search(r'RetractedWidth = ([\d.]+)f', source)[1])
    width, _, depth = map(float, re.search(
        r'fittingCabinSize: \{x: ([\d.]+), y: ([\d.]+), z: ([\d.]+)\}', cfg).groups())
    wall = float(re.search(r'float wall = ([\d.]+)f', source)[1])
    leaf = width - 2*wall
    blocks = []
    for x,z in cabins[:count]:
        dx, dz = (width-wall)/2, (depth-wall)/2
        # Authored booths face north (yaw 180). Include the actual open door and both jambs.
        blocks.extend([rect(x,z-dz,width,wall), rect(x-dx,z,wall,depth), rect(x+dx,z,wall,depth),
                       rect(x-leaf*(1-retracted)/2,z+dz,leaf*retracted,wall)])
    return blocks
def overlaps(a,b,r):
    low,high = 0.,1.
    for i in (0,1):
        d = b[i]-a[i]
        if abs(d)<1e-8:
            if not r[i] <= a[i] <= r[i+2]: return False
        else:
            u,v = sorted(((r[i]-a[i])/d,(r[i+2]-a[i])/d))
            low,high = max(low,u),min(high,v)
            if low>high: return False
    return True
def clear(a,b,blocks): return not any(overlaps(a,b,r) for r in blocks)
def plan(start, goal, blocks):
    if clear(start,goal,blocks): return [goal]
    nodes = [start,goal]
    for x,z,X,Z in blocks:
        for point in ((x-margin,z-margin),(X+margin,z-margin),(x-margin,Z+margin),(X+margin,Z+margin)):
            if west < point[0] < east and south < point[1] < street_z+1 and clear(point,point,blocks):
                nodes.append(point)
    costs={0:0}; parents={}; fringe=[(0,0)]
    while fringe:
        _,i=heapq.heappop(fringe)
        if i==1:
            path=[]
            while i:
                path.append(nodes[i]); i=parents[i]
            return path[::-1]
        for j in range(1,len(nodes)):
            cost=costs[i]+math.dist(nodes[i],nodes[j])
            if cost < costs.get(j,math.inf) and clear(nodes[i],nodes[j],blocks):
                costs[j]=cost; parents[j]=i
                heapq.heappush(fringe,(cost+math.dist(nodes[j],goal),j))
    return []

def simulate(reverse, booth_count):
    fixed = walls + cabin_walls(booth_count)
    people={}; queue=[]; seated=[]; targets={}; paths={}; stages={}; seat_index={}
    served=[]; returned_ids=[]; delayed=0; spawned=0; reserved={}; assigned={}; concurrent=False
    def target(i):
        stage=stages[i]
        if stage=='queue': return (front,second)[queue.index(i)]
        if stage=='chair': return chairs[seat_index[i]]
        if stage=='cabin':
            x,z=cabins[assigned[i]]
            return x,z-.1
        return returned if stage=='return' else exit_at
    for frame in range(4000):
        if spawned<6 and (not people or all(math.dist(people[i],target(i))<.2 for i in queue+seated)):
            if all(math.dist(entry,p)>.8 for p in people.values()):
                i=spawned; spawned+=1; people[i]=entry
                (queue if len(queue)<2 else seated).append(i)
                stages[i]='queue' if i in queue else 'chair'
                if i in seated:
                    seat_index[i]=next(n for n in range(len(chairs)) if n not in [seat_index[j] for j in seated if j!=i])
        for i in sorted(people,reverse=reverse):
            goal=target(i); start=people[i]
            others=[rect(*p,0,0,2*R+margin) for j,p in people.items() if j!=i]
            if not clear(goal,goal,others): continue
            blocks=fixed+[r for c in chairs if not overlaps(start,start,r:=rect(*c,.5,.5))
                          and not overlaps(goal,goal,r)]+others
            path=paths.get(i,[])
            if not path or targets.get(i)!=goal or not clear(start,path[0],others):
                path=paths[i]=plan(start,goal,blocks); targets[i]=goal
            if path:
                end=path[0]; d=math.dist(start,end); f=min(1,.16/max(d,1e-9))
                next_at=tuple(a+(b-a)*f for a,b in zip(start,end))
                assert clear(start,next_at,fixed+others), (i, start,next_at)
                people[i]=next_at
                if f==1: path.pop(0)
        # Start serving only once all chairs have filled, exercising promotion under peak occupancy.
        if spawned==6 and queue and len(reserved)<booth_count and math.dist(people[queue[0]],front)<.2:
            i=queue.pop(0); served.append(i); stages[i]='cabin'
            assigned[i]=next(k for k in range(booth_count) if k not in reserved)
            reserved[assigned[i]]=i
            if seated:
                promoted=seated.pop(0); queue.append(promoted); stages[promoted]='queue'
            concurrent |= any(s=='return' for s in stages.values())
        for i in list(people):
            if stages[i]=='cabin' and math.dist(people[i],target(i))<.3:
                stages[i]='return' if i%2==0 else 'exit'
            elif stages[i]=='return' and math.dist(people[i],returned)<.3:
                # Explicit test event: the worker clears a full counter after observing the waiting carrier.
                if i==0 and delayed<5: delayed+=1
                else: returned_ids.append(i); stages[i]='exit'
            elif stages[i]=='exit' and math.dist(people[i],exit_at)<.3:
                del people[i]; del stages[i]
        for k,i in list(reserved.items()):
            if stages.get(i)!='cabin' and math.dist(people[i],cabins[k])>1.28:
                del reserved[k]
        if spawned==6 and not people:
            assert served==list(range(6)) and sorted(returned_ids)==[0,2,4] and delayed==5 and concurrent
            return frame
    raise AssertionError((people, stages, queue, seated))
def check_handoff():
    # Pin the normal host placement and snapshot paths used by the numerical scenarios.
    gameplay = ROOT/'Assets/BoxCo/Scripts/Gameplay'
    parcel = (gameplay/'Parcel.cs').read_text(encoding='utf-8-sig')
    session = (gameplay/'GameSession.cs').read_text(encoding='utf-8-sig')
    customer = (gameplay/'Customer.cs').read_text(encoding='utf-8-sig')
    placement = parcel.split('public void ServerRequestPlace(')[1].split('[ServerRpc')[0]
    assert placement.index('ServerApply(') < placement.index('CollectorAt(surface)') < placement.index('OfferAuthor = sender.ClientId')
    assert 'ClearOffer();' in parcel.split('private void ServerApply(')[1].split('///')[0]
    service = session.split('private void WatchCounters(')[1].split('private void ServeBringer')[0]
    assert 'parcel.OfferRecipient != customer' in service and 'LastHandledBy' not in service
    carry = parcel.split('case ParcelState.WithCustomer:')[1].split('case ParcelState.Parked:')[0]
    assert carry.index('Customer.Find(') < carry.index('_placementPending = true') < carry.index('SetHeld(')
    assert 'State == ParcelState.Held || State == ParcelState.WithCustomer' in parcel
    assert 'SetStackCollidersEnabled(!InHands)' in parcel
    surface = (gameplay/'StorageSurface.cs').read_text(encoding='utf-8-sig')
    assert '!Owner.StackRoot.InHands' in surface
    assert 'ApplyPlacement(_placement.Value)' in parcel.split('if (_placementPending && !IsServerStarted)')[1]
    assert 'firstPose ? target' in customer and 'PublishPose();' in customer.split('public void ServerInitialize(')[1]
    verdict = session.split('private void ServerFinishFitting(')[1].split('private void TryReturnParcel')[0]
    assert 'parcel.ServerOpen()' in verdict and 'ServerPark(' not in verdict
    drop = session.split('private void TryReturnParcel(')[1].split('private Customer HeadOfQueue')[0]
    assert drop.index('!customer.AtStandPoint') < drop.index('!TryFindSlot(') < drop.index('parcel.ServerPark(')
    assert drop.index('parcel.Surface != counter') < drop.index('declined.TakenInCount++')
    assert 'ServerRelease' not in drop
    print('host handoff, delayed customer binding, late pose and once-only return paths checked')

if __name__=='__main__':
    check_handoff()
    for order in (False,True):
        for count in (1, len(cabins)):
            ticks=simulate(order, count)
            print(f'6 entered/served/exited, 3 returns, full counter cleared, reverse={order}, cabins={count}, steps={ticks}')
    print('clean (Depot reference geometry and crowd scheduling)')
