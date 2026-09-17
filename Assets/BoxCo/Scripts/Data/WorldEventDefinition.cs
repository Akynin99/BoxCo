using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>What a world event changes. GDD §09: "текст и один системный флаг" - one per event.</summary>
    public enum WorldEventEffect : byte
    {
        /// <summary>News and nothing else: the world is talking, the depot works as usual.</summary>
        None = 0,

        /// <summary>The day's cargo, and so its clients, is multiplied by the magnitude (below one).</summary>
        FewerClients = 1
    }

    /// <summary>
    /// One piece of morning news and the one thing it changes about the day it is announced for.
    ///
    /// Content, so an asset: a designer adds an event by duplicating one of these and adding it to the
    /// registry's list. The network sends the event's index in that list sorted by id, never the asset.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/World Event", fileName = "WorldEvent")]
    public sealed class WorldEventDefinition : ScriptableObject
    {
        [Tooltip("Stable lowercase id, for saves and designers.")]
        [SerializeField] private string id = "event";

        [Tooltip("The headline on the board and on the screen in the morning.")]
        [SerializeField] private string headline = "";

        [Tooltip("A sentence or two under the headline.")]
        [TextArea(2, 5)]
        [SerializeField] private string body = "";

        [SerializeField] private WorldEventEffect effect = WorldEventEffect.None;

        [Tooltip("How strong the effect is. For FewerClients, the share of the usual cargo that still comes.")]
        [SerializeField] private float magnitude = 1f;

        [Tooltip("Relative chance of being the day's news. Zero never comes up.")]
        [SerializeField] private int weight = 1;

        [Tooltip("Whether this can be the news on the very first morning. Off for anything with an effect: " +
                 "a first day that starts short would read as the game being broken, not the world moving.")]
        [SerializeField] private bool allowedOnDayOne;

        public string Id => id;
        public string Headline => headline;
        public string Body => body;
        public WorldEventEffect Effect => effect;
        public float Magnitude => magnitude;
        public int Weight => weight;
        public bool AllowedOnDayOne => allowedOnDayOne;
    }
}
