namespace BoxCo.Gameplay
{
    /// <summary>
    /// What the day came to. One value rather than a row of counters, for the same reason a parcel's
    /// placement is one value: the numbers are read together, and a report that arrives half updated would
    /// show a total that matches none of its lines.
    ///
    /// Attribution by player is what makes this screen the point of the game, and it is not here yet - these
    /// are depot totals. The event log that names who did what lands with the customers.
    /// </summary>
    public struct ShiftReport
    {
        public int ShiftNumber;

        /// <summary>Parcels collected by their customers, and what they paid.</summary>
        public int DeliveredCount;

        public int DeliveredPay;

        /// <summary>Parcels the truck carried to a town it was actually visiting.</summary>
        public int ShippedCount;

        public int ShippedPay;

        /// <summary>Parcels the truck carried somewhere they were not addressed to.</summary>
        public int MisroutedCount;

        public int MisroutePenalty;

        public int MoneyAfter;

        public int Net => DeliveredPay + ShippedPay - MisroutePenalty;
    }
}
