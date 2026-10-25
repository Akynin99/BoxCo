using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// The single entry point to the game's configs and networked prefabs, loaded by name at startup.
    ///
    /// Under GDD v1 this held content lists - parcel types, destinations, defects - and a catalog hash
    /// for join-time mismatch checks. GDD v2 has no parcel types: a parcel is its instance data, so the
    /// registry is down to configs and prefabs. The content lists come back the day content returns as
    /// assets (world events, client archetypes, replies), which is why the class and its loading path
    /// survive the slimming.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Definition Registry", fileName = "DefinitionRegistry")]
    public sealed class DefinitionRegistry : ScriptableObject
    {
        [SerializeField] private BalanceConfig balance;
        [SerializeField] private DepotGreyboxConfig greybox;
        [SerializeField] private AudioConfig audio;
        [SerializeField] private VisualTheme theme;

        [Tooltip("What clients say at each moment. Lines are text, so adding one needs no programmer.")]
        [SerializeField] private CustomerLinesConfig customerLines;

        [Tooltip("Authored models that replace procedural pieces (Docs/MODELS.md). Filled by the import " +
                 "pipeline; referenced here so every listed model ends up in a build.")]
        [SerializeField] private ModelLibrary models;

        [Tooltip("Every world event that can be the morning's news. Order here does not matter: the network " +
                 "index is the position in this list sorted by id.")]
        [SerializeField] private WorldEventDefinition[] worldEvents;

        [System.NonSerialized] private List<WorldEventDefinition> _sortedEvents;

        [Tooltip("The one prefab every parcel in the game is spawned from. What a parcel is, is data.")]
        [SerializeField] private GameObject parcelPrefab;

        [Tooltip("Carries the day: phases, the money, the meters and the svodka. Spawned by the host, " +
                 "so a depot running without a network manager simply has no day.")]
        [SerializeField] private GameObject sessionPrefab;

        [Tooltip("One prefab for everyone who turns up at a window. What they want is data.")]
        [SerializeField] private GameObject customerPrefab;

        public BalanceConfig Balance => balance;
        public DepotGreyboxConfig Greybox => greybox;
        public AudioConfig Audio => audio;
        public VisualTheme Theme => theme;
        public CustomerLinesConfig CustomerLines => customerLines;
        public ModelLibrary Models => models;

        /// <summary>The world events sorted ordinally by id, so an index means the same event on every machine.</summary>
        public IReadOnlyList<WorldEventDefinition> WorldEvents
        {
            get
            {
                if (_sortedEvents == null)
                {
                    _sortedEvents = new List<WorldEventDefinition>();
                    if (worldEvents != null)
                    {
                        foreach (WorldEventDefinition definition in worldEvents)
                        {
                            if (definition != null && !_sortedEvents.Contains(definition))
                            {
                                _sortedEvents.Add(definition);
                            }
                        }
                    }

                    _sortedEvents.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                }

                return _sortedEvents;
            }
        }

        public WorldEventDefinition EventAt(int index) =>
            index >= 0 && index < WorldEvents.Count ? WorldEvents[index] : null;

        private void OnValidate() => _sortedEvents = null;
        public GameObject ParcelPrefab => parcelPrefab;
        public GameObject SessionPrefab => sessionPrefab;
        public GameObject CustomerPrefab => customerPrefab;

        /// <summary>Validates the wiring. Kept as a method so the loading path never changes shape.</summary>
        public void Build()
        {
            // The asset outlives play sessions in the editor; a list edited in between must be re-sorted.
            _sortedEvents = null;

            if (balance == null)
            {
                Debug.LogError("[BOXCO] Definition registry has no balance config assigned.", this);
            }

            if (greybox == null)
            {
                Debug.LogError("[BOXCO] Definition registry has no greybox config assigned.", this);
            }
        }
    }
}
