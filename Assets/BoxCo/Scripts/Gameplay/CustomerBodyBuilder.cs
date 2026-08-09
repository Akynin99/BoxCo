using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// A placeholder person: a capsule with a coloured head, facing the window.
    ///
    /// The colour is the errand, not the individual. A queue at a window is read at a glance from across the
    /// room - who is collecting and who is posting decides whether a player runs for a rack or comes empty
    /// handed - and that is worth a colour long before anyone deserves a face.
    /// </summary>
    internal static class CustomerBodyBuilder
    {
        private static readonly Color CollectColor = new Color(0.78f, 0.74f, 0.58f);
        private static readonly Color PostColor = new Color(0.42f, 0.6f, 0.72f);

        public static void Build(Transform parent, CustomerErrand errand)
        {
            const float height = 1.7f;
            const float radius = 0.28f;

            Color color = errand == CustomerErrand.Post ? PostColor : CollectColor;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            body.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            body.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);

            // The one collider on a customer, and it is what the aim probe finds. Sized to the whole person
            // rather than the head, because a player leaning at the window must be able to hit it.
            var probe = parent.gameObject.AddComponent<CapsuleCollider>();
            probe.height = height;
            probe.radius = radius;
            probe.center = new Vector3(0f, height * 0.5f, 0f);

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = "Head";
            Object.Destroy(head.GetComponent<Collider>());
            head.transform.SetParent(parent, false);
            head.transform.localPosition = new Vector3(0f, height + 0.16f, 0f);
            head.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
            head.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color * 1.2f);
        }
    }
}
