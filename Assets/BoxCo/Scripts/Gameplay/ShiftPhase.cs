namespace BoxCo.Gameplay
{
    /// <summary>
    /// What part of the day the depot is in. The truck is the clock: it arrives full, and the moment the last
    /// parcel comes off its bed it stops being cargo to unload and starts being space to fill.
    ///
    /// This is also the gate on what the host will accept at all - a request that makes no sense in the
    /// current phase is refused rather than defended against everywhere it could go wrong.
    /// </summary>
    public enum ShiftPhase : byte
    {
        /// <summary>Nothing has started. The value a session holds before its first decision.</summary>
        Idle = 0,

        /// <summary>
        /// The crew is in the waiting room and the depot is empty.
        ///
        /// This is where a session sits between being created and being started, however long that takes -
        /// which is the whole reason the room exists. Somebody who joins later skips it entirely.
        /// </summary>
        Waiting = 4,

        /// <summary>
        /// The mail car is pulling in: scenery outside its windows slows to a stop, and its door opens at
        /// the end. Only ever happens once per session - later shifts start from the depot floor.
        /// </summary>
        TrainArriving = 7,

        /// <summary>
        /// The truck is driving in, loaded, and the garage door is rising to meet it.
        ///
        /// Nothing is scored and nothing can be reached; this is the shift starting where the crew can see
        /// it happen instead of a manifest appearing out of nowhere.
        /// </summary>
        TruckArriving = 5,

        /// <summary>The truck is loaded and has to be emptied.</summary>
        Unloading = 1,

        /// <summary>The bed is clear and takes outbound cargo until someone sends the truck away.</summary>
        Loading = 2,

        /// <summary>The door is coming down and the truck is pulling away. The day is already counted.</summary>
        TruckLeaving = 6,

        /// <summary>The truck has gone. The day's money is on the wall and the next shift has not begun.</summary>
        Report = 3
    }
}
