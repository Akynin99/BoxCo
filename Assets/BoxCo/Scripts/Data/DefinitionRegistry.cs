using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// The single entry point to every content definition in the game.
    ///
    /// Lists are authored in the inspector, but lookup tables are rebuilt from ids sorted ordinally, so
    /// the same set of assets always produces the same index on every machine. That is what lets the
    /// network describe a parcel type with one integer instead of a string, and it is why reordering the
    /// lists in the inspector can never desync two clients.
    ///
    /// The catalog hash covers those same sorted ids: a joining client compares it against the host and
    /// bails out early instead of silently mismatching content.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Definition Registry", fileName = "DefinitionRegistry")]
    public sealed class DefinitionRegistry : ScriptableObject
    {
        [SerializeField] private List<ParcelDefinition> parcels = new List<ParcelDefinition>();
        [SerializeField] private List<DestinationDefinition> destinations = new List<DestinationDefinition>();
        [SerializeField] private List<DefectDefinition> defects = new List<DefectDefinition>();
        [SerializeField] private BalanceConfig balance;
        [SerializeField] private DepotGreyboxConfig greybox;
        [SerializeField] private AudioConfig audio;

        [Tooltip("The one prefab every parcel in the game is spawned from. Which parcel it becomes is data.")]
        [SerializeField] private GameObject parcelPrefab;

        [Tooltip("Carries the shift: phases, the truck's route, the money and the report. Spawned by the " +
                 "host, so a depot running without a network manager simply has no shift.")]
        [SerializeField] private GameObject sessionPrefab;

        [Tooltip("One prefab for everyone who turns up at a window. What they want is data, like a parcel.")]
        [SerializeField] private GameObject customerPrefab;

        private ParcelDefinition[] _parcelTable;
        private DestinationDefinition[] _destinationTable;
        private DefectDefinition[] _defectTable;

        private readonly Dictionary<string, int> _parcelIndexById = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _destinationIndexById = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _defectIndexById = new Dictionary<string, int>();

        public BalanceConfig Balance => balance;
        public DepotGreyboxConfig Greybox => greybox;
        public AudioConfig Audio => audio;
        public GameObject ParcelPrefab => parcelPrefab;
        public GameObject SessionPrefab => sessionPrefab;
        public GameObject CustomerPrefab => customerPrefab;

        public IReadOnlyList<ParcelDefinition> Parcels => _parcelTable;
        public IReadOnlyList<DestinationDefinition> Destinations => _destinationTable;
        public IReadOnlyList<DefectDefinition> Defects => _defectTable;

        /// <summary>Identifies the content catalog a build was made with. Compared on join.</summary>
        public string CatalogHash { get; private set; } = string.Empty;

        /// <summary>
        /// Builds the index tables.
        ///
        /// Deliberately without a "already built" latch. A registry is a ScriptableObject asset, and an asset
        /// keeps its runtime fields across a play session in the editor: a latch means that adding a parcel
        /// leaves the tables describing the content that existed when the editor last rebuilt them, while the
        /// serialized lists describe the content that exists now. Sorting thirty assets costs nothing next to
        /// a lookup table that silently disagrees with the list it came from.
        /// </summary>
        public void Build()
        {
            _parcelTable = BuildTable(parcels, _parcelIndexById, nameof(parcels));
            _destinationTable = BuildTable(destinations, _destinationIndexById, nameof(destinations));
            _defectTable = BuildTable(defects, _defectIndexById, nameof(defects));
            CatalogHash = ComputeCatalogHash();

            if (balance == null)
            {
                Debug.LogError("[BOXCO] Definition registry has no balance config assigned.", this);
            }
        }

        public ParcelDefinition GetParcel(int index) => Get(_parcelTable, index);
        public DestinationDefinition GetDestination(int index) => Get(_destinationTable, index);
        public DefectDefinition GetDefect(int index) => Get(_defectTable, index);

        public int IndexOfParcel(ParcelDefinition definition) => IndexOf(_parcelIndexById, definition);
        public int IndexOfDestination(DestinationDefinition definition) => IndexOf(_destinationIndexById, definition);
        public int IndexOfDefect(DefectDefinition definition) => IndexOf(_defectIndexById, definition);

        public ParcelDefinition FindParcel(string id) => Find(_parcelTable, _parcelIndexById, id);
        public DestinationDefinition FindDestination(string id) => Find(_destinationTable, _destinationIndexById, id);
        public DefectDefinition FindDefect(string id) => Find(_defectTable, _defectIndexById, id);

        private static T[] BuildTable<T>(List<T> source, Dictionary<string, int> indexById, string label)
            where T : ContentDefinition
        {
            indexById.Clear();

            var valid = new List<T>(source?.Count ?? 0);
            if (source != null)
            {
                foreach (T entry in source)
                {
                    // Compared as a UnityEngine.Object on purpose. `entry == null` on a generic parameter is
                    // plain reference equality, so a definition whose asset went missing would sail through
                    // the check and only fail later, somewhere that cannot say which list it came from.
                    if ((Object)entry == null)
                    {
                        Debug.LogError($"[BOXCO] Empty slot in registry list '{label}'.");
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(entry.Id))
                    {
                        Debug.LogError($"[BOXCO] Definition '{entry.name}' in '{label}' has no id.", entry);
                        continue;
                    }

                    valid.Add(entry);
                }
            }

            // Ordinal sort by id: the network index must depend on content only, never on inspector order.
            valid.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

            var table = new T[valid.Count];
            for (int i = 0; i < valid.Count; i++)
            {
                T entry = valid[i];
                if (indexById.ContainsKey(entry.Id))
                {
                    Debug.LogError($"[BOXCO] Duplicate id '{entry.Id}' in registry list '{label}'.", entry);
                    continue;
                }

                indexById.Add(entry.Id, i);
                table[i] = entry;
            }

            return table;
        }

        private static T Get<T>(T[] table, int index) where T : ContentDefinition
        {
            if (table == null || index < 0 || index >= table.Length)
            {
                Debug.LogError($"[BOXCO] Content index {index} is outside the {typeof(T).Name} table.");
                return null;
            }

            return table[index];
        }

        /// <summary>
        /// The index a definition travels over the network as. A miss is always a content bug rather than a
        /// runtime condition, so it says which asset and what the table does hold - the old message named
        /// only the type, which is the one thing that was never in doubt.
        /// </summary>
        private static int IndexOf<T>(Dictionary<string, int> indexById, T definition) where T : ContentDefinition
        {
            if ((Object)definition == null)
            {
                Debug.LogError($"[BOXCO] A missing {typeof(T).Name} was asked for its registry index.");
                return -1;
            }

            if (indexById.TryGetValue(definition.Id, out int index))
            {
                return index;
            }

            Debug.LogError(
                $"[BOXCO] {typeof(T).Name} '{definition.Id}' ({definition.name}) is not in the registry. "
                + $"It holds {indexById.Count}: {string.Join(", ", indexById.Keys)}. "
                + "A definition that exists but is not listed means the registry asset was not rebuilt.",
                definition);

            return -1;
        }

        private static T Find<T>(T[] table, Dictionary<string, int> indexById, string id) where T : ContentDefinition
        {
            return id != null && indexById.TryGetValue(id, out int index) ? table[index] : null;
        }

        /// <summary>
        /// FNV-1a over every id in table order. This is a mismatch check between two builds, not a
        /// security measure, so a short non-cryptographic hash is exactly the right tool.
        /// </summary>
        private string ComputeCatalogHash()
        {
            const ulong offsetBasis = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;

            ulong hash = offsetBasis;
            var buffer = new StringBuilder();

            AppendIds(buffer, "parcel", _parcelTable);
            AppendIds(buffer, "destination", _destinationTable);
            AppendIds(buffer, "defect", _defectTable);

            string payload = buffer.ToString();
            foreach (char c in payload)
            {
                hash ^= c;
                hash *= prime;
            }

            return hash.ToString("x16");
        }

        private static void AppendIds<T>(StringBuilder buffer, string prefix, T[] table) where T : ContentDefinition
        {
            if (table == null)
            {
                return;
            }

            foreach (T entry in table)
            {
                buffer.Append(prefix).Append(':').Append(entry != null ? entry.Id : "null").Append(';');
            }
        }
    }
}
