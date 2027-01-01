namespace TheDeucesDeck.GameFlow
{
    /// <summary>Numbers from the rulebook that are used in several places.</summary>
    public static class GameRules
    {
        /// <summary>
        /// Cards a player starts with and draws up to after an attack. Each DEUCED
        /// counts as one card for both players.
        /// </summary>
        public const int HandSize = 7;

        /// <summary>
        /// DEUCED cards dealt at the start. After every attack new ones are made
        /// until there are this many again, while the deck lasts.
        /// </summary>
        public const int DeucedPairs = 4;

        /// <summary>Normal cards dealt to each player at the start.</summary>
        public const int InitialNormalCards = HandSize - DeucedPairs;
    }
}
