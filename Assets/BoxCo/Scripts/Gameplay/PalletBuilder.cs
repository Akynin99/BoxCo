using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds one pallet from its record: the base board, one storage surface per layer, and the shrink
    /// film. Deterministic - every machine that holds the same record builds the same pallet, which is
    /// why the record can stay three numbers.
    ///
    /// Layer surfaces are placement-locked: parcels come off a pallet and never go back on (GDD v2
    /// §04), and the lock is what enforces it on host and prediction alike.
    /// </summary>
    public static class PalletBuilder
    {
        /// <summary>Surface ids rotate through a window of slots so live pallets can never collide.</summary>
        private const int IdSlots = 16;
        private const int LayersPerSlot = 8;

        public static Pallet Build(
            DepotGreyboxConfig config, BalanceConfig balance, PalletRecord record, Transform parent)
        {
            float cell = balance.cellSize;
            int cells = Mathf.Max(2, balance.palletCells);
            float width = cells * cell;
            float baseTop = config.palletBaseHeight;

            var root = new GameObject($"Pallet_{record.Number}").transform;
            root.SetParent(parent, false);
            root.localPosition = PalletSpot(config, balance, record.Spot);

            var pallet = root.gameObject.AddComponent<Pallet>();

            CreateBox(root, "Base",
                new Vector3(0f, baseTop * 0.5f, 0f),
                new Vector3(width + 0.1f, baseTop, width + 0.1f),
                GreyboxMaterials.Shared(config.palletBaseColor));

            var layers = new List<PalletLayer>();
            float y = baseTop;
            int layerCount = record.LayerCount;
            for (int i = 0; i < layerCount; i++)
            {
                int heightCells = record.HeightOf(i);

                // The anchor sits at the corner where cell (0,0) begins, on the layer's standing plane.
                var anchor = new GameObject($"Layer_{i}").transform;
                anchor.SetParent(root, false);
                anchor.localPosition = new Vector3(-width * 0.5f, y, -width * 0.5f);
                anchor.localRotation = Quaternion.identity;

                var surface = anchor.gameObject.AddComponent<StorageSurface>();
                surface.Configure(new Vector2Int(cells, cells), heightCells, cell, "паллет");
                surface.AssignShelfId(LayerId(record.Number, i));
                surface.SetPlacementLocked("Обратно на паллет не ставят");

                var layer = anchor.gameObject.AddComponent<PalletLayer>();
                layer.Configure(pallet, i, surface, y);
                layers.Add(layer);

                y += heightCells * cell;
            }

            // The film: a translucent shell the Pallet resizes to cover everything below the open layer.
            GameObject film = GameObject.CreatePrimitive(PrimitiveType.Cube);
            film.name = "Film";
            Object.Destroy(film.GetComponent<Collider>());
            film.transform.SetParent(root, false);
            film.transform.localScale = new Vector3(width + 0.12f, y - baseTop, width + 0.12f);
            film.GetComponent<MeshRenderer>().sharedMaterial =
                GreyboxMaterials.Translucent(config.palletFilmColor);

            pallet.Configure(record.Number, layers, film.transform, baseTop, cell);
            return pallet;
        }

        /// <summary>The surface id one layer replicates placements against.</summary>
        public static int LayerId(ushort palletNumber, int layer) =>
            SurfaceIds.Pallet + (palletNumber % IdSlots) * LayersPerSlot + layer;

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
