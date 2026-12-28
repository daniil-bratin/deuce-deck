using System;

namespace TheDeucesDeck.Core
{
    public readonly struct Card : IEquatable<Card>
    {
        public CardRank Rank { get; }
        public CardSuit Suit { get; }

        public Card(CardRank rank, CardSuit suit)
        {
            Rank = rank;
            Suit = suit;
        }

        public bool Equals(Card other)
        {
            return Rank == other.Rank && Suit == other.Suit;
        }

        public override bool Equals(object obj)
        {
            return obj is Card other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Rank, Suit);
        }

        public override string ToString()
        {
            return $"{Rank} of {Suit}";
        }
    }
}