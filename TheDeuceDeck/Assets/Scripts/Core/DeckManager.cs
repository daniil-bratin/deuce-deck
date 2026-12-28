
using System;
using System.Collections.Generic;

namespace TheDeucesDeck.Core
{
    public sealed class DeckManager
    {
        public const int TotalDeckSize = 36;

        private readonly Func<int, int> _nextRandom;
        private GameState _gameState;

        public IReadOnlyList<Card> DrawPile => _gameState?.DrawPile ?? Array.Empty<Card>();

        public int RemainingDrawPileCount => _gameState?.DrawPileCount ?? 0;

        public DeckManager(int? seed = null)
        {
            var random = seed.HasValue
                ? new System.Random(seed.Value)
                : new System.Random();
            _nextRandom = random.Next;
        }

        public DeckManager(Func<int, int> nextRandom)
        {
            _nextRandom = nextRandom ??
                throw new ArgumentNullException(nameof(nextRandom));
        }

        public void InitializeDeck(GameState gameState)
        {
            if (gameState == null)
                throw new ArgumentNullException(nameof(gameState));

            if (gameState.DrawPileCount > 0)
                throw new InvalidOperationException("The draw pile has already been initialized.");

            List<Card> cards = GenerateStandardDeck();

            Shuffle(cards);
            gameState.InitializeDrawPile(cards);
            _gameState = gameState;
        }

        public bool TryDrawNextCard(out Card card)
        {
            if (_gameState == null)
                throw new InvalidOperationException("The deck has not been initialized.");

            return _gameState.TryDrawTopCard(out card);
        }

        private static List<Card> GenerateStandardDeck()
        {
            var cards = new List<Card>(TotalDeckSize);

            CardRank[] ranks =
            {
                CardRank.Six,
                CardRank.Seven,
                CardRank.Eight,
                CardRank.Nine,
                CardRank.Ten,
                CardRank.Jack,
                CardRank.Queen,
                CardRank.King,
                CardRank.Ace
            };

            CardSuit[] suits =
            {
                CardSuit.Hearts,
                CardSuit.Diamonds,
                CardSuit.Clubs,
                CardSuit.Spades
            };

            foreach (CardSuit suit in suits)
            {
                foreach (CardRank rank in ranks)
                {
                    cards.Add(new Card(rank, suit));
                }
            }

            return cards;
        }

        private void Shuffle<T>(IList<T> items)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = NextRandom(i + 1);

                T temporary = items[i];
                items[i] = items[j];
                items[j] = temporary;
            }
        }

        private int NextRandom(int exclusiveUpperBound)
        {
            int value = _nextRandom(exclusiveUpperBound);
            if (value < 0 || value >= exclusiveUpperBound)
                throw new InvalidOperationException(
                    $"The injected random provider must return a value from 0 through {exclusiveUpperBound - 1}.");
            return value;
        }
    }
}
