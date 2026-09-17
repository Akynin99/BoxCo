namespace BoxCo.Gameplay
{
    /// <summary>
    /// What the day came to - the svodka's numbers. One value rather than a row of counters, for the
    /// same reason a parcel's placement is one value: the numbers are read together, and a report that
    /// arrives half updated would show a total that matches none of its lines.
    ///
    /// These are the depot's totals. Who did what is in the event log next to it, because attribution
    /// is a list of incidents rather than a column of numbers.
    /// </summary>
    public struct ShiftReport
    {
        public int DayNumber;

        /// <summary>Parcels collected by their clients, and the commission they paid.</summary>
        public int DeliveredCount;

        public int DeliveredPay;

        /// <summary>Returns taken in over the counter.</summary>
        public int TakenInCount;

        /// <summary>Outbound parcels the evening vehicle carried away, and what that paid.</summary>
        public int ShippedCount;

        public int ShippedPay;

        /// <summary>Clients a player refused. Costs reputation, never money.</summary>
        public int RefusedCount;

        /// <summary>Parcels we broke, and what buying them off the aggregator cost.</summary>
        public int SpoiledCount;

        public int SpoiledPenalty;

        /// <summary>Parcels a packing kit saved.</summary>
        public int RestoredCount;

        /// <summary>Parcels written off down the utiliser, and the pittance they returned.</summary>
        public int UtilisedCount;

        public int UtilisedPay;

        /// <summary>Lines bought from the ledger during the night, and what they cost together.</summary>
        public int PurchaseCount;

        public int PurchaseSpend;

        /// <summary>Parcels handed to a client in a state we would rather they had not seen.</summary>
        public int HandedOverSpoiledCount;

        /// <summary>Progress earned today. Progress only ever goes up.</summary>
        public int ProgressGained;

        /// <summary>Reputation movement today, refusals and the clean-day bonus combined.</summary>
        public int ReputationDelta;

        public int MoneyAfter;

        public int Net => DeliveredPay + ShippedPay + UtilisedPay - SpoiledPenalty - PurchaseSpend;
    }
}
