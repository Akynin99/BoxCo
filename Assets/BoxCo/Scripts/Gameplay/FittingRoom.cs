using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One fitting cabin on the customer side of the window: a booth with a door that shuts.
    ///
    /// Scenery, like every other fixture - the door is driven from the replicated state of whoever is
    /// inside, so every machine shuts it at the same moment without the door itself being on the wire.
    /// What makes it worth building at all is that there are not enough of them: §05 wants the second
    /// cabin to be an obvious thing to want, and a queue backed up behind one closed door is what
    /// makes somebody want it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FittingCabin : MonoBehaviour
    {
        private Transform _door;
        private const float RetractedWidth = 0.12f;
        private float _closedX;
        private float _openX;
        private float _shut;
        private AudioSource _rustle;
        private Customer _heard;
        internal float ExitClearance { get; private set; }

        /// <summary>Which cabin this is, so the replicated occupant can name it.</summary>
        public int Index { get; private set; }

        /// <summary>Where the client stands while trying the thing on.</summary>
        public Transform Inside { get; private set; }

        /// <summary>The shelf the parcel sits on in there. An ordinary surface, so nothing is special-cased.</summary>
        public StorageSurface Shelf { get; private set; }

        public void Configure(int index, Transform door, Transform inside, StorageSurface shelf, float leafWidth)
        {
            Index = index;
            _door = door;
            Inside = inside;
            Shelf = shelf;
            ExitClearance = Mathf.Abs(door.localPosition.z) + 0.6f;
            _closedX = door != null ? door.localPosition.x : 0f;
            // The door folds against its jamb, inside its own booth's footprint.
            _openX = _closedX + leafWidth * (1f - RetractedWidth) * 0.5f;
        }

        private void OnDestroy() => FittingRooms.Unregister(this);

        private void Update()
        {
            if (_door == null)
            {
                return;
            }

            Customer inside = FittingRooms.OccupantOf(Index);
            bool occupied = inside != null && inside.Fitting == FitStep.Inside;
            UpdateSound(inside);
            _shut = Mathf.MoveTowards(_shut, occupied ? 1f : 0f, 2.2f * Time.deltaTime);

            Vector3 at = _door.localPosition;
            _door.localPosition = new Vector3(Mathf.Lerp(_openX, _closedX, _shut), at.y, at.z);
            _door.localScale = new Vector3(Mathf.Lerp(RetractedWidth, 1f, _shut), 1f, 1f);
        }

        /// <summary>
        /// What can be heard through the door. The rustle runs the whole time somebody is in there;
        /// the pleased noise plays once, and only for a client who is keeping it - which is exactly
        /// the tell §05 wants the crew to learn to listen for.
        /// </summary>
        private void UpdateSound(Customer inside)
        {
            AudioConfig audio = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio
                : null;
            if (audio == null)
            {
                return;
            }

            if (inside != null && inside.Fitting == FitStep.Inside)
            {
                if (_rustle == null)
                {
                    _rustle = Sfx.CreateLoop(transform, "Rustle", audio.fittingRustle,
                        audio.fittingMinDistance, audio.fittingMaxDistance);
                }

                if (_rustle != null)
                {
                    _rustle.volume = audio.fittingVolume * GameSettings.VolumeOf(AudioBus.Effects);
                }

                if (_heard != inside)
                {
                    _heard = inside;
                    if (inside.KeepsIt)
                    {
                        Sfx.PlayAt(audio.fittingPleased, transform.position, audio.fittingVolume,
                            audio.fittingMinDistance, audio.fittingMaxDistance);
                    }
                }

                return;
            }

            _heard = null;
            if (_rustle != null)
            {
                Destroy(_rustle.gameObject);
                _rustle = null;
            }
        }
    }

    /// <summary>
    /// Every cabin in the depot, and who is in which.
    ///
    /// The register is local and derived: a customer already replicates the cabin they went into, so
    /// asking "who is in cabin 1" is a question about customers, not a second thing to keep in step.
    /// </summary>
    public static class FittingRooms
    {
        private static readonly List<FittingCabin> Cabins = new List<FittingCabin>();

        public static int Count => Cabins.Count;

        public static void Register(FittingCabin cabin)
        {
            if (!Cabins.Contains(cabin))
            {
                Cabins.Add(cabin);
            }
        }

        public static void Clear() => Cabins.Clear();

        public static void Unregister(FittingCabin cabin) => Cabins.Remove(cabin);

        public static FittingCabin At(int index)
        {
            foreach (FittingCabin cabin in Cabins)
            {
                if (cabin != null && cabin.Index == index)
                {
                    return cabin;
                }
            }

            return null;
        }

        /// <summary>Who is in this cabin, or null. Read off the customers, who are the truth.</summary>
        public static Customer OccupantOf(int index)
        {
            foreach (Customer customer in Customer.All)
            {
                if (customer != null && customer.Cabin == index && customer.IsFitting
                    && (customer.Fitting == FitStep.ToCabin || customer.Fitting == FitStep.Inside
                        || (At(index) != null && Vector3.Distance(customer.transform.position,
                            At(index).transform.position) < At(index).ExitClearance)))
                {
                    return customer;
                }
            }

            return null;
        }

        /// <summary>The first cabin nobody is in, or -1 when they are all busy.</summary>
        public static int FirstFree()
        {
            int best = -1;
            foreach (FittingCabin cabin in Cabins)
            {
                if (cabin != null && OccupantOf(cabin.Index) == null && (best < 0 || cabin.Index < best))
                {
                    best = cabin.Index;
                }
            }

            return best;
        }
    }

    /// <summary>Builds cabins in the client zone - one per equipment record.</summary>
    public static class FittingRoomBuilder
    {
        /// <summary>
        /// Builds one cabin at the root's origin; the equipment keeper stands it where its record
        /// says. Registered on build and forgotten on destroy, so the count of cabins is the count
        /// of cabins that exist, bought ones included.
        /// </summary>
        public static Transform BuildCabin(Transform root, DepotGreyboxConfig config, BalanceConfig balance, int index)
        {
            Vector3 size = config.fittingCabinSize;
            float cell = balance.cellSize;

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            Material shell = GreyboxMaterials.Shared(config.fittingCabinColor);
            Material doorM = GreyboxMaterials.Shared(config.fittingDoorColor);

            var cabin = new GameObject($"FittingCabin_{index}").transform;
            cabin.SetParent(root, false);

            float halfX = size.x * 0.5f;
            float halfZ = size.z * 0.5f;
            float wall = 0.08f;

            CreateBox(cabin, "Back", new Vector3(0f, size.y * 0.5f, halfZ - wall * 0.5f),
                new Vector3(size.x, size.y, wall), shell);

            foreach (int s in new[] { -1, 1 })
            {
                CreateBox(cabin, "Side", new Vector3(s * (halfX - wall * 0.5f), size.y * 0.5f, 0f),
                    new Vector3(wall, size.y, size.z), shell);
            }

            CreateBox(cabin, "Roof", new Vector3(0f, size.y, 0f),
                new Vector3(size.x + 0.06f, wall, size.z + 0.06f), shell);

            // The door slides sideways out of the opening rather than swinging, so a client
            // standing in the doorway is never hit by it.
            var door = new GameObject("Door").transform;
            door.SetParent(cabin, false);
            door.localPosition = new Vector3(0f, size.y * 0.5f, -halfZ + wall * 0.5f);

            GameObject leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "Leaf";
            leaf.transform.SetParent(door, false);
            leaf.transform.localScale = new Vector3(size.x - wall * 2f, size.y - 0.1f, wall);
            leaf.GetComponent<MeshRenderer>().sharedMaterial = doorM;

            var inside = new GameObject("Inside").transform;
            inside.SetParent(cabin, false);
            inside.localPosition = new Vector3(0f, 0f, 0.1f);

            // A shelf in the corner for the box, which is an ordinary storage surface: the parcel
            // parks on it exactly as it would on a rack, so nothing about it is special-cased.
            // Eight cells square takes the widest shape; ten of headroom takes the tallest.
            const int shelfCells = 8;
            var anchor = new GameObject("Shelf").transform;
            anchor.SetParent(cabin, false);
            anchor.localPosition = new Vector3(-cell * shelfCells * 0.5f, config.fittingShelfHeight, -cell * shelfCells * 0.5f);

            var shelf = anchor.gameObject.AddComponent<StorageSurface>();
            shelf.Configure(new Vector2Int(shelfCells, shelfCells), 10, cell, "примерочная");
            shelf.AssignShelfId(SurfaceIds.FittingCabin + index);
            shelf.SetPlacementLocked("Это кабинка клиента");

            if (theme != null)
            {
                // A lamp over the door so a shut cabin reads as occupied from down the queue.
                PartKit.Box(cabin, "Lamp", new Vector3(0f, size.y - 0.12f, -halfZ - 0.04f),
                    new Vector3(0.12f, 0.05f, 0.04f), MaterialKit.Emissive(theme.hazard));
            }

            var component = cabin.gameObject.AddComponent<FittingCabin>();
            component.Configure(index, door, inside, shelf, leaf.transform.localScale.x);
            FittingRooms.Register(component);

            return cabin;
        }

        /// <summary>
        /// Where one cabin stands and which way its door faces: along the client zone's south wall, clear
        /// of the queue. A cabin past the end of the list carries on the row at the last two spots' step.
        /// </summary>
        public static FloorSpot CabinPlacement(DepotGreyboxConfig config, int index)
        {
            FloorSpot[] spots = config.cabinSpots;
            if (spots == null || spots.Length == 0)
            {
                return new FloorSpot(0f, 0f, 0f);
            }

            if (index < spots.Length)
            {
                return spots[Mathf.Max(0, index)];
            }

            FloorSpot last = spots[spots.Length - 1];
            Vector2 step = spots.Length > 1 ? last.position - spots[spots.Length - 2].position : new Vector2(-1.8f, 0f);
            return new FloorSpot(
                last.position.x + step.x * (index - spots.Length + 1),
                last.position.y + step.y * (index - spots.Length + 1),
                last.yaw);
        }

        /// <summary>Where one cabin stands, without its facing.</summary>
        public static Vector3 CabinSpot(DepotGreyboxConfig config, int index) => CabinPlacement(config, index).Point;

        private static void CreateBox(Transform parent, string name, Vector3 centre, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = centre;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
