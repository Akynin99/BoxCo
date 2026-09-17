using System;
using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// What the ledger on the base desk sells. The equipment kinds are also what an equipment record
    /// is made of - a bought rack is a record with this kind - and the packing kit is the one thing
    /// here that is a consumable rather than a piece of the depot.
    /// </summary>
    public enum EquipmentKind : byte
    {
        PackingKit = 0,
        Rack = 1,
        Fridge = 2,
        Scales = 3,
        FittingCabin = 4
    }

    /// <summary>
    /// One line of the ledger. A designer-facing row in the balance config rather than an asset of
    /// its own, because a shop of five lines does not earn a folder; the network sends the row's
    /// index, the id is for saves and for people.
    /// </summary>
    [Serializable]
    public struct ShopEntry
    {
        [Tooltip("Stable lowercase id, for saves and designers. The network sends the index.")]
        public string id;

        [Tooltip("What the ledger calls it.")]
        public string title;

        public EquipmentKind kind;

        [Tooltip("The price. Fixed: GDD v2.2 §04 says a consumable's price never depends on reputation, " +
                 "and nothing here does.")]
        public int price;

        [Tooltip("Progress needed before the line appears for sale at all. Zero means from day one.")]
        public int progressRequired;

        [Tooltip("How many may be owned in total. Ignored for the kit, whose limit is the bench shelf.")]
        public int maxOwned;
    }
}
