namespace BoxCo.Gameplay
{
    /// <summary>
    /// Something the player can aim at and act on. Implemented by parcels (pick up) and slot groups
    /// (put down); trucks, the shop terminal and the pickup window join later.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>
        /// Text for the on-screen prompt, or false when this target offers nothing in the current state.
        /// Returning true with a refusal message is fine and preferred over silence - "no free slot" tells
        /// the player something, an empty screen does not.
        /// </summary>
        bool TryGetPrompt(PlayerInteractor interactor, out string prompt);

        void Interact(PlayerInteractor interactor);
    }
}
