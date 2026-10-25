using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// Puts an authored model where a procedural piece was built, if the model library has one for it.
    ///
    /// The piece is built first, as always, and then only its renderers are switched off: colliders, seat
    /// points, storage surfaces and anything else a builder hung on it stay exactly where they were, so a
    /// model can never change how the game plays. The model is sized to the procedural piece - which is
    /// what the colliders were made for - stood on its floor and centred on its footprint, so a generated
    /// model of any scale or pivot drops in without hand placement.
    /// </summary>
    public static class ModelSwap
    {
        /// <summary>Switched off by the showcase while it builds its "as built" row.</summary>
        public static bool Enabled = true;

        private static readonly List<Renderer> Scratch = new List<Renderer>();
        private static readonly Vector3[] Corners = new Vector3[8];

        /// <summary>Replaces the look of a piece named after its library id.</summary>
        public static Transform Dress(Transform root) => root != null ? Dress(root, root.name) : null;

        public static Transform Dress(Transform root, string id)
        {
            if (!Enabled || root == null)
            {
                return root;
            }

            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            ModelLibrary library = registry != null ? registry.Models : null;
            if (library == null || !library.TryGet(id, out ModelEntry entry))
            {
                return root;
            }

            root.GetComponentsInChildren(true, Scratch);
            bool measured = TryLocalBounds(root, Scratch, out Bounds target);
            if (measured)
            {
                foreach (Renderer renderer in Scratch)
                {
                    renderer.enabled = false;
                }
            }

            Scratch.Clear();
            if (!measured)
            {
                return root;
            }

            // The model goes into a holder and keeps its own root transform: generators convert axes and units
            // there (a Meshy FBX roots at -90 degrees about X and a scale of 100), and overwriting it lays the model on
            // its face at the wrong size. Only the holder is turned, scaled and moved.
            var holder = new GameObject("Model").transform;
            holder.SetParent(root, false);
            holder.localRotation = Quaternion.Euler(0f, entry.yawOffset, 0f);
            Transform placed = holder;

            GameObject model = Object.Instantiate(entry.prefab, holder, false);
            model.name = entry.prefab.name;

            // Pure look, like everything in this namespace: what is solid is the builder's business.
            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(collider);
            }

            model.GetComponentsInChildren(true, Scratch);
            if (TryLocalBounds(root, Scratch, out Bounds natural))
            {
                // Measured with the model at the piece's origin, so scaling it scales its bounds about that
                // origin too, and the shift that follows lands it on the procedural footprint.
                float scale = FitScale(entry, target.size, natural.size);
                placed.localScale = Vector3.one * scale;
                Vector3 centre = natural.center * scale;
                placed.localPosition = new Vector3(
                    target.center.x - centre.x,
                    target.min.y - natural.min.y * scale,
                    target.center.z - centre.z) + entry.offset;
            }

            Scratch.Clear();
            return root;
        }

        private static float FitScale(ModelEntry entry, Vector3 target, Vector3 natural)
        {
            float extra = entry.scale > 0f ? entry.scale : 1f;
            switch (entry.fit)
            {
                case ModelFit.Height:
                    return natural.y > 0.0001f ? target.y / natural.y * extra : extra;

                case ModelFit.Bounds:
                    float fit = float.MaxValue;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if (natural[axis] > 0.0001f && target[axis] > 0.0001f)
                        {
                            fit = Mathf.Min(fit, target[axis] / natural[axis]);
                        }
                    }

                    return fit < float.MaxValue ? fit * extra : extra;

                default:
                    return extra;
            }
        }

        /// <summary>The box around every renderer, in the root's own frame - not the world's, which a turned piece would skew.</summary>
        private static bool TryLocalBounds(Transform root, List<Renderer> renderers, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || renderer is ParticleSystemRenderer)
                {
                    continue;
                }

                Bounds local = renderer.localBounds;
                Vector3 min = local.min;
                Vector3 max = local.max;
                Corners[0] = new Vector3(min.x, min.y, min.z);
                Corners[1] = new Vector3(max.x, min.y, min.z);
                Corners[2] = new Vector3(min.x, max.y, min.z);
                Corners[3] = new Vector3(max.x, max.y, min.z);
                Corners[4] = new Vector3(min.x, min.y, max.z);
                Corners[5] = new Vector3(max.x, min.y, max.z);
                Corners[6] = new Vector3(min.x, max.y, max.z);
                Corners[7] = new Vector3(max.x, max.y, max.z);

                Transform from = renderer.transform;
                foreach (Vector3 corner in Corners)
                {
                    Vector3 point = root.InverseTransformPoint(from.TransformPoint(corner));
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            return any;
        }
    }
}
