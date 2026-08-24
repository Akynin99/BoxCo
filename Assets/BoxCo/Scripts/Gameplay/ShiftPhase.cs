namespace BoxCo.Gameplay
{
    /// <summary>
    /// What part of the day the depot is in. No phase ends on a timer: each one ends with an event or a
    /// button, which is GDD v2's first law. The two vehicle phases and the mail car are theatre with a
    /// fixed length, which is pacing rather than pressure - nothing can be lost during them.
    ///
    /// This is also the gate on what the host will accept at all - a request that makes no sense in the
    /// current phase is refused rather than defended against everywhere it could go wrong.
    /// </summary>
    public enum ShiftPhase : byte
    {
        /// <summary>Nothing has started. The value a session holds before its first decision.</summary>
        Idle = 0,

        /// <summary>
        /// The crew is aboard the mail car and the depot is empty. This is where a session sits between
        /// being created and being started, however long that takes. Late joiners skip it entirely.
        /// </summary>
        Waiting = 4,

        /// <summary>
        /// The mail car is pulling in: scenery outside its windows slows to a stop, and its door opens
        /// at the end. Only ever happens once per session - later days start from the depot floor.
        /// </summary>
        TrainArriving = 7,

        /// <summary>
        /// The look-around beat: yesterday's pallet stands untouched, the night's consequences are on
        /// the floor (M6), the news is on the wall (M10). Ends automatically - it paces, it never costs.
        /// </summary>
        Morning = 1,

        /// <summary>
        /// The window is open and the day's finite list of clients is walking up, one at a time. Ends
        /// when the last of them has been served or refused - the list is the length of the day.
        /// </summary>
        Day = 2,

        /// <summary>
        /// The vehicle is driving in with tomorrow's pallet, and the garage door is rising to meet it.
        /// </summary>
        TruckArriving = 5,

        /// <summary>The vehicle is docked. Outbound cargo goes onto the bed; the red button sends it.</summary>
        Evening = 3,

        /// <summary>The door is coming down and the vehicle is pulling away. Shipping is already counted.</summary>
        TruckLeaving = 6,

        /// <summary>
        /// Free time with no clock at all: unpack, tidy, restore (M6), buy and rearrange (M9). The
        /// green button by the window ends it.
        /// </summary>
        Night = 8,

        /// <summary>
        /// The svodka is on every screen: totals and names. Deliberately one beat before the morning
        /// that shows the cost - accusation and consequence are split on purpose (GDD v2 §01).
        /// </summary>
        Summary = 9
    }
}
