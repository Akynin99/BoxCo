namespace BoxCo.Data
{
    /// <summary>
    /// Physical size class of a parcel. Drives mesh dimensions, which slots accept it and the payout.
    /// </summary>
    public enum ParcelSize
    {
        Small = 0,
        Medium = 1,
        Large = 2,
        ExtraLarge = 3
    }

    /// <summary>
    /// Special handling a parcel needs on its way through the depot. Only Normal and Cold ship in the
    /// demo; Pen and Wide exist in data from day one so post-demo cargo needs no schema change.
    /// </summary>
    public enum ParcelRoute
    {
        Normal = 0,
        Cold = 1,
        Pen = 2,
        Wide = 3
    }

    /// <summary>
    /// What the host has to simulate for a defect and what the client has to present. Adding a defect
    /// asset needs no code; adding a new entry here does, which is why the list stays short.
    /// </summary>
    public enum DefectBehaviour
    {
        Ticking = 0,
        Leaking = 1,
        Alive = 2,
        Stinking = 3
    }
}
