using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds one pallet from its record: the base board with its one storage surface, and the shrink
    /// film around the space the cargo will stand in. Deterministic - every machine that holds the same
    /// record builds the same pallet, which is why the record can stay three numbers.
    ///
    /// The base is placement-locked: parcels come off a pallet and never go back on (GDD v2 §04), and
    /// the lock is what enforces it on host and prediction alike. The towers of boxes on it are not
    /// built here - they are parcels the host parks on the base and on each other.
    /// </summary>
    public static class PalletBuilder
    {
        /// <summary>Surface ids rotate through a window of slots so live pallets can never collide.</summary>
        private const int IdSlots = 16;

        public static Pallet Build(
            DepotGreyboxConfig config, BalanceConfig balance, PalletRecord record, Transform parent)
        {
            float cell = balance.cellSize;
            int cells = Mathf.Max(2, balance.palletCells);
            int heightCells = Mathf.Max(1, balance.palletHeightCells);
            float width = cells * cell;
            float baseTop = config.palletBaseHeight;
            float filmHeight = heightCells * cell;

            var root = new GameObject($"Pallet_{record.Number}").transform;
            root.SetParent(parent, false);
            root.localPosition = PalletSpot(config, balance, record.Spot);

            var pallet = root.gameObject.AddComponent<Pallet>();

            CreateBox(root, "Base",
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
            surface.SetPlacementLocked("Обратно на паллет не ставят");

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

            pallet.Configure(record.Number, surface, film.transform, baseTop, filmHeight);

            if (record.IsCut)
            {
                pallet.SetCut(animate: false);
            }

            return pallet;
        }

        /// <summary>The surface id the base replicates placements against.</summary>
        public static int BaseId(ushort palletNumber) => SurfaceIds.Pallet + palletNumber % IdSlots;

        /// <summary>
        /// Where a pallet spot is: the hall side of the bay, spread along it. Derived from the bay so
        /// the layout question (B7) stays a config question.
        /// </summary>
        public static Vector3 PalletSpot(DepotGreyboxConfig config, BalanceConfig balance, int spot)
        {
            float bayCentreX = -(config.hallSize.x * 0.5f + config.truckBaySize.x * 0.5f);
            float x = bayCentreX + config.truckBaySize.x * 0.28f;
            int slots = Mathf.Max(1, balance.palletMaxCount);
            float z = (spot - (slots - 1) * 0.5f) * config.palletSpotSpacing;
            return new Vector3(x, 0f, z);
        }

        private static void CreateBox(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = center;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
