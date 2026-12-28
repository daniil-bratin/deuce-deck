using TheDeucesDeck.Core;

namespace TheDeucesDeck.Rules
{
    /// <summary>Decides whether a resolved attack has ended the game.</summary>
    public static class VictoryEvaluator
    {
        /// <summary>
        /// Returns the winner once the draw pile is empty and a player has no
        /// cards left, or null while the game continues. A linked DEUCED pair
        /// counts as a card for both owners, in hand or on the table. If both
        /// players are out of cards, the attacker wins: the defender wins only
        /// while the attacker still has cards.
        /// </summary>
        public static PlayerId? FindWinner(
            GameState gameState,
            PlayerId attacker,
            PlayerId defender)
        {
            if (!gameState.IsDrawPileEmpty)
                return null;
            if (gameState.GetPlayerCardCountIncludingTableDeucedParticipation(attacker) == 0)
                return attacker;
            if (gameState.GetPlayerCardCountIncludingTableDeucedParticipation(defender) == 0)
                return defender;
            return null;
        }
    }
}
