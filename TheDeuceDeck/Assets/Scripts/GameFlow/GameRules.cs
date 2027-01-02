using System;

namespace TheDeucesDeck.GameFlow
{
    /// <summary>The numbers in the rules that players can choose. They stay the same during a game.</summary>
    public sealed class GameRules
    {
        public const int MinimumHandSize = 4;

        /// <summary>Leaves a third of the deck to draw from.</summary>
        public const int MaximumHandSize = 12;

        public static readonly GameRules Default = new(handSize: 7, deucedPairs: 4);

        /// <summary>
        /// Cards a player starts with and draws up to after an attack. Each DEUCED
        /// counts as one card for both players.
        /// </summary>
        public int HandSize { get; }

        /// <summary>
        /// DEUCED cards dealt at the start. After every attack new ones are made
        /// until there are this many again, while the deck lasts. Zero plays
        /// without them, and there are never more than fit in a hand.
        /// </summary>
        public int DeucedPairs { get; }

        /// <summary>Normal cards dealt to each player at the start.</summary>
        public int InitialNormalCards => HandSize - DeucedPairs;

        public GameRules(int handSize, int deucedPairs)
        {
            if (handSize < MinimumHandSize || handSize > MaximumHandSize)
                throw new ArgumentOutOfRangeException(nameof(handSize));
            if (deucedPairs < 0 || deucedPairs > handSize)
                throw new ArgumentOutOfRangeException(nameof(deucedPairs));
            HandSize = handSize;
            DeucedPairs = deucedPairs;
        }

        /// <summary>The nearest allowed rules. A small hand also limits the DEUCED cards.</summary>
        public static GameRules Nearest(int handSize, int deucedPairs)
        {
            int hand = Math.Clamp(handSize, MinimumHandSize, MaximumHandSize);
            return new GameRules(hand, Math.Clamp(deucedPairs, 0, hand));
        }
    }
}
