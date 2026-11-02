using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds one pallet from its record: the base board with its one storage surface, and the shrink
    /// film around the space the cargo will stand in. Deterministic - every machine that holds the same
    /// record builds the same pallet, which is why the record can stay a handful of numbers.
    ///
    /// Built at the origin and left there: where a pallet stands is the keeper's business, read off the
    /// record every frame, because a pallet is never in one place for long - it arrives on the vehicle,
    /// rides a jack, and stands wherever the crew found floor for it.
    ///
    /// The base is placement-locked while the film is on (§10.1: nothing goes on a wrapped pallet). The lock
    /// comes off in <see cref="Pallet.SetCut"/>, and from then on it is a surface like any shelf.
    /// </summary>
    public static class PalletBuilder
    {
        /// <summary>
        /// Surface ids rotate through a window of slots so live pallets can never collide. Pallets outlive
        /// their cargo now, so there can be many standing at once: the whole range up to the fridge.
        /// </summary>
        private const int IdSlots = 190;

        internal static int BaseCells(BalanceConfig balance) => Mathf.Max(2, balance.palletCells);

        public static Pallet Build(
            DepotGreyboxConfig config, BalanceConfig balance, PalletRecord record, Transform parent)
        {
            float cell = balance.cellSize;
            int cells = BaseCells(balance);
            int heightCells = Mathf.Max(1, balance.palletHeightCells);
            float width = cells * cell;
            float baseTop = config.palletBaseHeight;
            float filmHeight = heightCells * cell;

            var root = new GameObject($"Pallet_{record.Number}").transform;
            root.SetParent(parent, false);

            var pallet = root.gameObject.AddComponent<Pallet>();

            // The base keeps the primitive's collider: it is what the jack is aimed at, and what the
            // "is there floor here" test bumps into when another pallet is set down too close.
            GameObject baseBoard = CreateBox(root, "Base",
                new Vector3(0f, baseTop * 0.5f, 0f),
                new Vector3(width + 0.1f, baseTop, width + 0.1f),
                GreyboxMaterials.Shared(config.palletBaseColor));

            // The anchor sits at the corner where cell (0,0) begins, on the standing plane.
            var anchor = new GameObject("Base_Surface").transform;
            anchor.SetParent(root, false);
            anchor.localPosition = new Vector3(-width * 0.5f, baseTop, -width * 0.5f);
            anchor.localRotation = Quaternion.identity;

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cells, cells), heightCells, cell, "паллет");
            surface.AssignShelfId(BaseId(record.Number));
            surface.SetPlacementLocked("Пока плёнка не снята, на паллет не ставят");

            // What a ray resolves to a surface through: the base board belongs to the pallet (it is what the
            // jack is aimed at), so the surface gets a thin plate of its own a hair above it. A ray from above
            // meets the plate first when the surface has something to say, and falls through to the board - and
            // so to the pallet - when it has not.
            var plate = new GameObject("Base_Plate").transform;
            plate.SetParent(anchor, false);
            plate.localPosition = new Vector3(width * 0.5f, 0.008f, width * 0.5f);
            plate.gameObject.AddComponent<BoxCollider>().size = new Vector3(width, 0.012f, width);

            // The board is what the player sees and aims at, a sibling of the anchor: it stands for the surface
            // as much as the thin plate does, from its top, its lip and its sides.
            SurfaceProxy.Mark(surface, baseBoard.transform);

            anchor.gameObject.AddComponent<PalletLayer>().Configure(pallet, surface);

            // The film: a translucent shell around the whole load, with a collider so it can be aimed
            // at and cut. It sits a hair outside the cargo, and the cut takes it away entirely.
            GameObject film = GameObject.CreatePrimitive(PrimitiveType.Cube);
            film.name = "Film";
            film.transform.SetParent(root, false);
            film.transform.localPosition = new Vector3(0f, baseTop + filmHeight * 0.5f, 0f);
            film.transform.localScale = new Vector3(width + 0.12f, filmHeight, width + 0.12f);
            film.GetComponent<MeshRenderer>().sharedMaterial =
                GreyboxMaterials.Translucent(config.palletFilmColor);
            film.AddComponent<PalletFilm>().Configure(pallet);

            pallet.Configure(record.Number, surface, film.transform, baseTop, filmHeight,
                new Vector3(width + 0.1f, baseTop + filmHeight, width + 0.1f));

            if (record.IsCut)
            {
                pallet.SetCut(animate: false);
            }

            return pallet;
        }

        /// <summary>The surface id the base replicates placements against.</summary>
        public static int BaseId(ushort palletNumber) => SurfaceIds.Pallet + palletNumber % IdSlots;

        private static GameObject CreateBox(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = center;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            return box;
        }
    }
}
