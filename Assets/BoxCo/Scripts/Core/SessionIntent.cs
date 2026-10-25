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
    /// somewhere outside both scenes. Connection failures travel back along the same path.
    ///
    /// Mode None is not an error - it is what pressing Play directly in the depot looks like, and the
    /// launcher reads it as "decide for yourself", which is what keeps the developer loop working without a
    /// menu in the way.
    /// </summary>
    public static class SessionIntent
    {
        public static SessionMode Mode { get; private set; } = SessionMode.None;

        public static string JoinCode { get; private set; } = "";
        public static string Error { get; private set; } = "";

        public static void Host()
        {
            Mode = SessionMode.Host;
            Error = "";
        }

        public static void Join(string code)
        {
            Mode = SessionMode.Join;
            JoinCode = NormaliseCode(code);
            Error = "";
        }

        public static string NormaliseCode(string code) => (code ?? "").Trim().ToUpperInvariant();

        public static bool IsValidCode(string code)
        {
            code = NormaliseCode(code);
            if (code.Length < 6 || code.Length > 12)
            {
                return false;
            }

            foreach (char character in code)
            {
                if (!(character >= 'A' && character <= 'Z') && !(character >= '0' && character <= '9'))
                {
                    return false;
                }
            }

            return true;
        }

        public static void Fail(string message)
        {
            Clear();
            Error = message;
        }

        /// <summary>
        /// Called on the way back to the menu. Without it, a player who hosted once and then returned would
        /// silently host again the next time they entered the depot by any route.
        /// </summary>
        public static void Clear()
        {
            Mode = SessionMode.None;
            Error = "";
        }
    }
}
