using System;
using System.Collections.Generic;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.GameFlow
{
    /// <summary>One DEUCED fight that HAND OF GOD settled. The winner's half of the defending pair defends alone.</summary>
    public sealed class HandOfGodDuel
    {
        public DeucedPair AttackingPair { get; }
        public DeucedPair DefendingPair { get; }

        /// <summary>Every throw in order. All but the last are ties.</summary>
        public IReadOnlyList<(int Defender, int Attacker)> Throws { get; }

        /// <summary>The half of the defending pair that the winner keeps in the fight.</summary>
        public Card StayingCard { get; }

        /// <summary>Whether that half beats the attacking pair.</summary>
        public bool IsBeaten { get; }

        /// <summary>
        /// The table after the defending pair was settled and then, if it is
        /// beaten, after the attacking pair was. Filled in by GameSession.
        /// </summary>
        public IReadOnlyList<TableSnapshot> Tables { get; internal set; } = Array.Empty<TableSnapshot>();

        public HandOfGodDuel(
            DeucedPair attackingPair,
            DeucedPair defendingPair,
            IReadOnlyList<(int Defender, int Attacker)> throws,
            Card stayingCard,
            bool isBeaten)
        {
            AttackingPair = attackingPair;
            DefendingPair = defendingPair;
            Throws = throws;
            StayingCard = stayingCard;
            IsBeaten = isBeaten;
        }
    }
}
