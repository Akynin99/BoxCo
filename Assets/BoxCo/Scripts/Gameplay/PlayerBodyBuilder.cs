using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds a placeholder body for a player avatar: a capsule and a snout that shows which way it faces.
    ///
    /// Generated rather than authored so the player prefab stays something a person can assemble by hand in
    /// under a minute. Real characters come from a Synty pack during the polish milestone and this goes away
    /// with the rest of the greybox.
    ///
    /// Colour comes from the owner id, because the first thing anyone does in a two player test is ask which
    /// one they are.
    /// </summary>
    public static class PlayerBodyBuilder
    {
        private static readonly Color[] OwnerColors =
        {
            new Color(0.85f, 0.62f, 0.25f),
            new Color(0.30f, 0.60f, 0.85f),
            new Color(0.45f, 0.75f, 0.40f),
            new Color(0.80f, 0.40f, 0.65f),
            new Color(0.70f, 0.70f, 0.35f),
            new Color(0.55f, 0.45f, 0.80f)
        };

        public static Renderer[] Build(Transform parent, int ownerId, float height, float radius)
        {
            Color color = OwnerColors[Mathf.Abs(ownerId) % OwnerColors.Length];
            var renderers = new List<Renderer>(2);

            // Unity's capsule primitive is two units tall with a half unit radius, so the scale is the size
            // divided by that rather than the size itself.
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            StripCollider(body);
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            body.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            renderers.Add(Paint(body, color));

            // Without something asymmetric a capsule gives no hint of facing, and "which way is he looking"
            // is most of what you read off another player in this game.
            GameObject snout = GameObject.CreatePrimitive(PrimitiveType.Cube);
            snout.name = "Facing";
            StripCollider(snout);
            snout.transform.SetParent(parent, false);
            snout.transform.localPosition = new Vector3(0f, height * 0.82f, radius * 0.9f);
            snout.transform.localScale = new Vector3(0.18f, 0.12f, 0.22f);
            renderers.Add(Paint(snout, color * 0.6f));

            return renderers.ToArray();
        }

        private static void StripCollider(GameObject go)
        {
            // The character controller is the avatar's only collider. A second one would fight it.
            Collider collider = go.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
        }

        private static Renderer Paint(GameObject go, Color color)
        {
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GreyboxMaterials.Shared(color);
            return renderer;
        }
    }
}
