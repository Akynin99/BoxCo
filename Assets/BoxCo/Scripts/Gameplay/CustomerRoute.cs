using System.Collections.Generic;
using BoxCo.Data;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    // Host-side visibility graph in the walking plane. Corners of expanded obstacles are sufficient
    // for walking around the rectangular furniture in Depot, including the two ends of the counter.
    internal sealed class CustomerRoute
    {
        private const float Radius = 0.28f;
        private const float Margin = 0.025f;
        private readonly List<Rect> _blocks = new List<Rect>();
        private readonly List<Vector2> _nodes = new List<Vector2>();
        private readonly List<Vector2> _path = new List<Vector2>();
        private Vector3 _goal;
        private int _next;
        private Rect _room;
        private readonly RaycastHit[] _sweep = new RaycastHit[16];

        private static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
        private static Rect Box(Vector2 p, Vector2 half) => Rect.MinMaxRect(
            p.x - half.x, p.y - half.y, p.x + half.x, p.y + half.y);

        private static bool Clip(float p, float d, float min, float max, ref float enter, ref float leave)
        {
            if (Mathf.Abs(d) < 0.00001f) return p >= min && p <= max;
            float t0 = (min - p) / d;
            float t1 = (max - p) / d;
            enter = Mathf.Max(enter, Mathf.Min(t0, t1));
            leave = Mathf.Min(leave, Mathf.Max(t0, t1));
            return enter <= leave;
        }

        private static bool Crosses(Rect r, Vector2 a, Vector2 b)
        {
            float enter = 0f, leave = 1f;
            return Clip(a.x, b.x - a.x, r.xMin, r.xMax, ref enter, ref leave)
                && Clip(a.y, b.y - a.y, r.yMin, r.yMax, ref enter, ref leave);
        }

        private static Rect PersonalSpace(Customer other) =>
            Box(Flat(other.transform.position), Vector2.one * (2f * Radius + Margin));

        internal static bool ClearOfCustomers(Customer owner, Vector3 from, Vector3 to)
        {
            foreach (Customer other in Customer.All)
                if (other != owner && other != null && Crosses(PersonalSpace(other), Flat(from), Flat(to)))
                    return false;
            return true;
        }

        internal Vector3 Step(Customer owner, DepotGreyboxConfig cfg, Vector3 from, Vector3 goal, float distance)
        {
            if (distance <= 0f || (goal - from).sqrMagnitude < 0.000001f) return from;
            if (_next >= _path.Count || goal != _goal || !ClearOfCustomers(owner, from, Waypoint()))
            {
                _path.Clear();
                _next = 0;
                _goal = goal;
                if (!ClearOfCustomers(owner, goal, goal)) return from;
                Gather(owner, cfg, Flat(from), Flat(goal));
                Plan(Flat(from), Flat(goal));
            }
            return Advance(owner, from, distance);
        }

        private Vector3 Waypoint() => new Vector3(_path[_next].x, 0f, _path[_next].y);

        private Vector3 Advance(Customer owner, Vector3 at, float distance)
        {
            while (distance > 0f && _next < _path.Count)
            {
                Vector3 target = Waypoint();
                Vector3 next = Vector3.MoveTowards(at, target, distance);
                if (!ClearOfCustomers(owner, at, next) || NewObstacle(at, next))
                {
                    _path.Clear();
                    break;
                }
                distance -= Vector3.Distance(at, next);
                at = next;
                if (at != target) break;
                _next++;
            }
            return at;
        }

        // Furniture and loose cargo can move after the graph was built.
        private bool NewObstacle(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            if (delta.sqrMagnitude < 0.00000001f) return false;
            int count = Physics.CapsuleCastNonAlloc(from + Vector3.up * (Radius + 0.11f),
                from + Vector3.up * (1.69f - Radius), Radius, delta.normalized, _sweep,
                delta.magnitude, ~HeldItemView.Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = _sweep[i].collider;
                if (c.GetComponentInParent<Customer>() == null && c.GetComponentInParent<NetworkPlayer>() == null)
                    return true;
            }
            return count == _sweep.Length;
        }

        private void Gather(Customer owner, DepotGreyboxConfig cfg, Vector2 from, Vector2 goal)
        {
            float east = -cfg.warehouseSize.x * 0.5f;
            float north = cfg.warehouseSize.y * 0.5f;
            _room = Rect.MinMaxRect(east - cfg.clientZoneSize.x, north - cfg.clientZoneSize.y,
                east, Mathf.Max(north, Customer.Street(cfg, true).z) + 1f);
            Vector2 mid = _room.center;
            Collider[] solids = Physics.OverlapBox(new Vector3(mid.x, 0.9f, mid.y),
                new Vector3(_room.width * 0.5f, 0.79f, _room.height * 0.5f),
                Quaternion.identity, ~HeldItemView.Mask, QueryTriggerInteraction.Ignore);
            _blocks.Clear();
            foreach (Collider c in solids)
            {
                if (c.GetComponentInParent<Customer>() != null || c.GetComponentInParent<NetworkPlayer>() != null) continue;
                Bounds bounds = c.bounds;
                _blocks.Add(Box(Flat(bounds.center), Flat(bounds.extents) + Vector2.one * Radius));
            }
            for (int i = 0; i < cfg.waitingChairCount; i++)
            {
                Vector2 chair = Flat(DepotGreyboxBuilder.WaitingSeat(cfg, i).position);
                Rect r = Box(chair, Vector2.one * (0.25f + Radius));
                if (!r.Contains(from) && !r.Contains(goal)) _blocks.Add(r);
            }
            _blocks.Add(Box(cfg.clientBinSpot, Vector2.one * (0.25f + Radius)));
            foreach (Customer other in Customer.All)
                if (other != owner && other != null) _blocks.Add(PersonalSpace(other));
        }

        private bool Clear(Vector2 a, Vector2 b)
        {
            foreach (Rect block in _blocks)
                if (Crosses(block, a, b)) return false;
            return true;
        }

        private void Corner(float x, float z)
        {
            var p = new Vector2(x, z);
            if (_room.Contains(p) && Clear(p, p)) _nodes.Add(p);
        }

        private void Plan(Vector2 start, Vector2 goal)
        {
            if (Clear(start, goal))
            {
                _path.Add(goal);
                return;
            }
            _nodes.Clear();
            _nodes.Add(start);
            _nodes.Add(goal);
            foreach (Rect r in _blocks)
            {
                Corner(r.xMin - Margin, r.yMin - Margin);
                Corner(r.xMax + Margin, r.yMin - Margin);
                Corner(r.xMin - Margin, r.yMax + Margin);
                Corner(r.xMax + Margin, r.yMax + Margin);
            }

            int count = _nodes.Count;
            var cost = new float[count];
            var previous = new int[count];
            var done = new bool[count];
            for (int i = 1; i < count; i++) cost[i] = float.PositiveInfinity;
            for (int visit = 0; visit < count; visit++)
            {
                int best = -1;
                float lowest = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    float estimate = cost[i] + Vector2.Distance(_nodes[i], goal);
                    if (!done[i] && estimate < lowest) { lowest = estimate; best = i; }
                }
                if (best < 0) return;
                if (best == 1)
                {
                    for (int i = 1; i != 0; i = previous[i]) _path.Add(_nodes[i]);
                    _path.Reverse();
                    return;
                }
                done[best] = true;
                for (int i = 1; i < count; i++)
                {
                    float candidate = cost[best] + Vector2.Distance(_nodes[best], _nodes[i]);
                    if (!done[i] && candidate < cost[i] && Clear(_nodes[best], _nodes[i]))
                    {
                        cost[i] = candidate;
                        previous[i] = best;
                    }
                }
            }
        }
    }
}
