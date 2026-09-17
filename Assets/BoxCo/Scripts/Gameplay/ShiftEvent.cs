namespace BoxCo.Gameplay
{
    /// <summary>What one line of the svodka is about.</summary>
    public enum ShiftEventKind : byte
    {
        /// <summary>A client collected their parcel. Commission earned.</summary>
        Delivered = 0,

        /// <summary>A return taken in over the counter, now waiting to ship.</summary>
        TookIn = 1,

        /// <summary>An outbound parcel the evening vehicle carried away.</summary>
        Shipped = 2,

        /// <summary>A player refused a client (the E key). Reputation paid for it.</summary>
        Refused = 3,

        /// <summary>A parcel we broke. The money is the buyout - it is ours now.</summary>
        Spoiled = 4,

        /// <summary>A parcel a packing kit put back together.</summary>
        Restored = 5,

        /// <summary>A broken parcel put down the utiliser for a pittance.</summary>
        Utilised = 6,

        /// <summary>A broken parcel handed over anyway. The client took it and remembered.</summary>
        HandedOverSpoiled = 7,

        /// <summary>Something bought from the ledger at night. Amount is what it cost, negative.</summary>
        Purchased = 8
    }

    /// <summary>
    /// One thing that happened, and who it happened because of.
    ///
    /// The svodka is the whole point of the co-op design, and it is only interesting if it names
    /// people. So the log carries a client id rather than a name: names are presentation, they change
    /// with the lobby, and a number is what the host actually knows at the moment the thing is done.
    ///
    /// Nobody's fault is a real answer, and that is what a client id of -1 means.
    /// </summary>
    public struct ShiftEvent
    {
        public byte Kind;
        public int ClientId;

        /// <summary>Money the depot earned from this, zero when it was not about money.</summary>
        public int Amount;

        /// <summary>Reputation change, signed. The svodka separates money from standing.</summary>
        public int Reputation;
    }
}
