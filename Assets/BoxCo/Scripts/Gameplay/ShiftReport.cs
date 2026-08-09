namespace BoxCo.Gameplay
{
    /// <summary>
    /// What the day came to. One value rather than a row of counters, for the same reason a parcel's
    /// placement is one value: the numbers are read together, and a report that arrives half updated would
    /// show a total that matches none of its lines.
    ///
    /// These are the depot's totals. Who did what is in the event log next to it, because attribution is a
    /// list of incidents rather than a column of numbers - "Player 2 gave B-14 to the wrong person" is the
    /// sentence the design is built around, and it cannot be summed.
    /// </summary>
    public struct ShiftReport
    {
        public int ShiftNumber;

        /// <summary>Parcels collected by their customers, and what they paid.</summary>
        public int DeliveredCount;

        public int DeliveredPay;

        /// <summary>Parcels taken in over the counter to be posted.</summary>
        public int TakenInCount;

        /// <summary>Parcels the truck carried to a town it was actually visiting.</summary>
        public int ShippedCount;

        public int ShippedPay;

        /// <summary>Parcels the truck carried somewhere they were not addressed to.</summary>
        public int MisroutedCount;

        public int MisroutePenalty;

        /// <summary>Defects nobody found before the truck left.</summary>
        public int MissedDefectCount;

        public int MissedDefectPenalty;

        /// <summary>
        /// Parcels fetched back out of an isolator and handed over anyway. Paid for like any other, because
        /// the customer got the thing they came for - but the day remembers who did it.
        /// </summary>
        public int DeliveredDefectiveCount;

        /// <summary>Defects that spent the night in the right pen and are ordinary cargo again.</summary>
        public int NeutralisedCount;

        /// <summary>Customers who ran out of patience and walked off.</summary>
        public int CustomersLeftCount;

        public int CustomersLeftPenalty;

        /// <summary>Customers who were told there was nothing for them.</summary>
        public int TurnedAwayCount;

        public int TurnedAwayPenalty;

        public int MoneyAfter;

        public int Penalties =>
            MisroutePenalty + CustomersLeftPenalty + MissedDefectPenalty + TurnedAwayPenalty;

        public int Net => DeliveredPay + ShippedPay - Penalties;
    }
}
