namespace BoxCo.Core
{
    /// <summary>What the player asked the main menu for.</summary>
    public enum SessionMode
    {
        /// <summary>Nobody asked for anything - the depot scene was entered directly.</summary>
        None = 0,

        Host = 1,
        Join = 2
    }

    /// <summary>
    /// The one thing that survives the walk from the main menu into the depot.
    ///
    /// A scene load destroys everything else, so the choice of hosting or joining has to be written down
    /// somewhere outside both scenes. It is deliberately two fields and no behaviour: this is a note passed
    /// between scenes, not a service, and anything more would become a second place where session state
    /// lives.
    ///
    /// Mode None is not an error - it is what pressing Play directly in the depot looks like, and the
    /// launcher reads it as "decide for yourself", which is what keeps the developer loop working without a
    /// menu in the way.
    /// </summary>
    public static class SessionIntent
    {
        public static SessionMode Mode { get; private set; } = SessionMode.None;

        public static string Address { get; private set; } = "localhost";

        public static void Host()
        {
            Mode = SessionMode.Host;
        }

        public static void Join(string address)
        {
            Mode = SessionMode.Join;
            Address = string.IsNullOrWhiteSpace(address) ? "localhost" : address.Trim();
        }

        /// <summary>
        /// Called on the way back to the menu. Without it, a player who hosted once and then returned would
        /// silently host again the next time they entered the depot by any route.
        /// </summary>
        public static void Clear()
        {
            Mode = SessionMode.None;
        }
    }
}
