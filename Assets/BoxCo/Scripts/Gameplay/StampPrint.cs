using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One mark a player has stamped on a box: which drawing, which face, and where on it.
    ///
    /// Flat and small on purpose. It is a SyncList element, several can sit on one box and a busy depot
    /// has a hundred boxes, so the wire record is seven bytes. Signed 16-bit face coordinates keep
    /// an edge hit under the crosshair without sending world coordinates that go stale when a box moves.
    ///
    /// It says nothing about what the mark *means*. §02.1 is explicit: the player invents the symbols,
    /// the game never checks them, and there is no penalty for a wrong one or for none at all.
    /// </summary>
    public struct StampPrint
    {
        /// <summary>The drum slot this came off, or <see cref="Smudge"/> for what a rag leaves behind.</summary>
        public byte Slot;

        /// <summary>
        /// Which drawing that slot held at the time. Redrawing a slot must not change prints already
        /// made (§02.1), so a print remembers the version of the symbol it was, not just its number.
        /// </summary>
        public byte Revision;

        /// <summary>Which face of the box, in its own frame: 0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z.</summary>
        public byte Face;

        /// <summary>Where on the face, -CoordinateScale to CoordinateScale across each axis.</summary>
        public short U;

        public short V;

        public const int CoordinateScale = short.MaxValue;
        public const int TechnicalLimit = 1024;

        /// <summary>The slot number that means "this was rubbed off and left a mark".</summary>
        public const byte Smudge = 255;

        public bool IsSmudge => Slot == Smudge;

        /// <summary>The outward normal of a face, in the box's own frame.</summary>
        public static Vector3 NormalOf(byte face) => face switch
        {
            0 => Vector3.right,
            1 => Vector3.left,
            2 => Vector3.up,
            3 => Vector3.down,
            4 => Vector3.forward,
            _ => Vector3.back
        };

        /// <summary>The two axes across a face, so a point on it can be a pair of numbers.</summary>
        public static void AxesOf(byte face, out Vector3 across, out Vector3 up)
        {
            switch (face)
            {
                case 0:
                case 1:
                    across = Vector3.forward;
                    up = Vector3.up;
                    break;

                case 2:
                case 3:
                    across = Vector3.right;
                    up = Vector3.forward;
                    break;

                default:
                    across = Vector3.right;
                    up = Vector3.up;
                    break;
            }
        }

        /// <summary>
        /// Turns a point on the surface of a box into a face and a place on it.
        ///
        /// The face comes from the normal rather than from the point, because a point on an edge
        /// belongs to both faces and the normal says which one the player was actually looking at.
        /// </summary>
        public static bool FromLocalHit(Vector3 localPoint, Vector3 localNormal, Vector3 size, out StampPrint print)
        {
            print = default;

            if (!IsFinite(localPoint) || !IsFinite(localNormal) || !IsFinite(size)
                || localNormal.sqrMagnitude < 0.0001f || size.x <= 0f || size.y <= 0f || size.z <= 0f)
            {
                return false;
            }

            Vector3 n = localNormal.normalized;
            float ax = Mathf.Abs(n.x);
            float ay = Mathf.Abs(n.y);
            float az = Mathf.Abs(n.z);

            byte face;
            if (ax >= ay && ax >= az)
            {
                face = (byte)(n.x >= 0f ? 0 : 1);
            }
            else if (ay >= az)
            {
                face = (byte)(n.y >= 0f ? 2 : 3);
            }
            else
            {
                face = (byte)(n.z >= 0f ? 4 : 5);
            }

            AxesOf(face, out Vector3 across, out Vector3 up);
            float halfAcross = Mathf.Abs(Vector3.Dot(size, across)) * 0.5f;
            float halfUp = Mathf.Abs(Vector3.Dot(size, up)) * 0.5f;
            if (halfAcross <= 0.001f || halfUp <= 0.001f)
            {
                return false;
            }

            float u = Mathf.Clamp(Vector3.Dot(localPoint, across) / halfAcross, -1f, 1f);
            float v = Mathf.Clamp(Vector3.Dot(localPoint, up) / halfUp, -1f, 1f);

            print = new StampPrint
            {
                Face = face,
                U = (short)Mathf.RoundToInt(u * CoordinateScale),
                V = (short)Mathf.RoundToInt(v * CoordinateScale)
            };

            return true;
        }

        /// <summary>Where this print sits on a box of the given size, in the box's own frame.</summary>
        public Vector3 LocalPosition(Vector3 size, float skin)
        {
            AxesOf(Face, out Vector3 across, out Vector3 up);
            Vector3 normal = NormalOf(Face);

            float halfAcross = Mathf.Abs(Vector3.Dot(size, across)) * 0.5f;
            float halfUp = Mathf.Abs(Vector3.Dot(size, up)) * 0.5f;
            float halfOut = Mathf.Abs(Vector3.Dot(size, normal)) * 0.5f;

            return across * (U / (float)CoordinateScale * halfAcross)
                   + up * (V / (float)CoordinateScale * halfUp)
                   + normal * (halfOut + skin);
        }

        public static bool IsFinite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsInfinity(value.x)
            && !float.IsNaN(value.y) && !float.IsInfinity(value.y)
            && !float.IsNaN(value.z) && !float.IsInfinity(value.z);

        /// <summary>How far apart two prints on the same box are, for the rag to pick the nearest.</summary>
        public float DistanceTo(StampPrint other, Vector3 size)
        {
            if (other.Face != Face)
            {
                return float.MaxValue;
            }

            return (LocalPosition(size, 0f) - other.LocalPosition(size, 0f)).magnitude;
        }
    }
}
