namespace BoxCo.Gameplay
{
    /// <summary>What one line of the end of shift report is about.</summary>
    public enum ShiftEventKind : byte
    {
        Delivered = 0,
        TookIn = 1,
        Shipped = 2,
        Misrouted = 3,
        CustomerLeft = 4,

        /// <summary>A defect that was still loose in the depot when the day ended.</summary>
        MissedDefect = 5,

        /// <summary>A parcel that was handed over while it was still making a noise. Paid, and recorded.</summary>
        DeliveredDefective = 6,

        /// <summary>A defect that spent the night in the right pen and stopped being one.</summary>
        Neutralised = 7,

        /// <summary>A customer who was told to go home.</summary>
        TurnedAway = 8
    }

    /// <summary>
    /// One thing that happened, and who it happened because of.
    ///
    /// The report is the whole point of the co-op design, and a report is only interesting if it names
    /// people. So the log carries a client id rather than a name: names are presentation, they change with
    /// the lobby, and a number is what the host actually knows at the moment the mistake is made.
    ///
    /// Nobody's fault is a real answer - a customer who ran out of patience is on the whole crew - and that
    /// is what a client id of -1 means.
    /// </summary>
    public struct ShiftEvent
    {
        public byte Kind;
        public int ClientId;

        /// <summary>Signed money: what the depot earned, or minus what it was charged.</summary>
        public int Amount;

        /// <summary>Registry index of the parcel type involved, or -1 when there was none.</summary>
        public int DefinitionIndex;
    }
}
