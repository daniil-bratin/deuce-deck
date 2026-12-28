using TheDeucesDeck.Core;

namespace TheDeucesDeck.UI
{
    /// <summary>
    /// What each player is called. The rules call whoever won the starting roll
    /// Player1. Two people keep the names they rolled under, whoever won.
    /// </summary>
    public readonly struct PlayerNames
    {
        private readonly PlayerId? _computer;
        private readonly bool _isSwapped;

        /// <param name="computer">The computer's side, or null with two people.</param>
        /// <param name="isSwapped">True if the person called Player 2 won the starting roll.</param>
        public PlayerNames(PlayerId? computer, bool isSwapped = false)
        {
            _computer = computer;
            _isSwapped = isSwapped;
        }

        public string this[PlayerId player] =>
            player == _computer ? "Computer" : $"Player {Number(player)}";

        /// <summary>1 or 2, as used in the name and on DEUCED cards.</summary>
        public int Number(PlayerId player) => player == PlayerId.Player1 != _isSwapped ? 1 : 2;
    }
}
