namespace BoxCo.Gameplay
{
    /// <summary>
    /// The one place the shelf id space is divided up.
    ///
    /// Shelf ids are what a placement sends over the wire, so two surfaces that end up sharing an id put
    /// cargo in the wrong building on someone else's screen. Racks derive theirs from the rack and shelf
    /// index, which keeps them stable across rebuilds but also means they grow with the number of racks;
    /// everything that is not a rack therefore starts far above where racks could ever reach.
    /// </summary>
    public static class SurfaceIds
    {
        /// <summary>Ids below this belong to racks, sixteen per rack.</summary>
        public const int RackIdCeiling = 1000;

        public const int TruckBed = 1000;
        public const int ServiceWindow = 1100;

        /// <summary>Pallet bases: rotating slots, 1200-1389 (pallets outlive their cargo, so many can stand).</summary>
        public const int Pallet = 1200;

        public const int Fridge = 1400;
        public const int PackingBench = 1450;

        /// <summary>The two instruments cargo is read on before it is shelved.</summary>
        public const int Scanner = 1500;

        public const int Scales = 1510;

        /// <summary>The shelf inside each fitting cabin, 1520 up.</summary>
        public const int FittingCabin = 1520;
    }
}
