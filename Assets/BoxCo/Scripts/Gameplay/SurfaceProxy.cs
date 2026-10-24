using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Says "this solid is that surface" to the player's aim.
    ///
    /// THE RULE. The aim finds a storage surface through the collider it hits, and finds it in exactly two
    /// ways: the collider is inside the surface's own hierarchy (a shelf's board is a child of the shelf's
    /// anchor), or it carries a proxy that names the surface. So whatever solid the player sees as the top of
    /// a surface and could be pointing at must be one or the other. A station that builds its visible top as a
    /// sibling of the anchor - the packing bench's table, the scanner's body, a pallet's base board, the scales'
    /// pan - is a surface the aim cannot find: no ghost, and a click that does nothing, because there is no
    /// floor to fall back on. Parent the top under the anchor when you can; otherwise mark it here, right
    /// after the surface exists. In editor and development builds every surface checks itself at start
    /// (<see cref="Audit"/>) and says which solid it could not vouch for.
    ///
    /// Put it on the solids and never on a root that boxes are parented under: a box standing on a marked
    /// root would be taken for the surface below it, when what the player means is the top of that box.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SurfaceProxy : MonoBehaviour
    {
        public StorageSurface Target { get; private set; }

        /// <summary>Makes each of these solids stand for the surface when it is aimed at.</summary>
        public static void Mark(StorageSurface target, params Transform[] solids)
        {
            foreach (Transform solid in solids)
            {
                if (solid == null)
                {
                    continue;
                }

                SurfaceProxy proxy = solid.GetComponent<SurfaceProxy>();
                if (proxy == null)
                {
                    proxy = solid.gameObject.AddComponent<SurfaceProxy>();
                }

                proxy.Target = target;
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// Looks straight down at the middle of a surface and complains about any solid whose top is the
        /// surface itself yet is neither inside it nor marked for it - the failure that is invisible until
        /// somebody tries to put a box down (see the rule above). A surface with nothing solid under it says
        /// nothing: a cabin's locked shelf is meant to be that.
        /// </summary>
        public static void Audit(StorageSurface surface)
        {
            if (surface == null || surface.Owner != null)
            {
                return;
            }

            // Colliders made in this very frame are not in the physics scene until it is told.
            Physics.SyncTransforms();

            Transform plane = surface.transform;
            Vector3 centre = plane.TransformPoint(
                new Vector3(surface.Cells.x, 0f, surface.Cells.y) * (surface.CellSize * 0.5f));
            RaycastHit[] hits = Physics.RaycastAll(
                centre + plane.up * 0.3f, -plane.up, 0.6f, ~0, QueryTriggerInteraction.Ignore);

            foreach (RaycastHit hit in hits)
            {
                Collider solid = hit.collider;
                float depth = Vector3.Dot(hit.point - plane.position, plane.up);
                if (Mathf.Abs(depth) > 0.03f || solid.transform.IsChildOf(plane)
                    || solid.GetComponentInParent<Parcel>() != null)
                {
                    continue;
                }

                SurfaceProxy proxy = solid.GetComponentInParent<SurfaceProxy>();
                if (proxy != null && proxy.Target == surface)
                {
                    continue;
                }

                Debug.LogWarning(
                    $"[BOXCO] '{solid.name}' is the top of surface '{surface.name}' but is not under it and is "
                    + "not marked for it, so the aim will never find the surface there. Parent it under the "
                    + "anchor or SurfaceProxy.Mark it.", solid);
            }
        }
#endif
    }
}
