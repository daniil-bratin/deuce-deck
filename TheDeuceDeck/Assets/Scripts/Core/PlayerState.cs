
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TheDeucesDeck.Core
{
    public sealed class PlayerState
    {
        private readonly List<Card> _normalCards;
        private readonly List<DeucedPair> _deucedCards;

        private readonly ReadOnlyCollection<Card> _normalCardsView;
        private readonly ReadOnlyCollection<DeucedPair> _deucedCardsView;

        public PlayerId Id { get; }

        // Read-only access to the player's cards.
        public IReadOnlyList<Card> NormalCards => _normalCardsView;

        public IReadOnlyList<DeucedPair> DeucedCards => _deucedCardsView;

        // Card counts.
        public int NormalCardCount => _normalCards.Count;

        public int DeucedCardCount => _deucedCards.Count;

        // A DEUCED pair counts as one card.
        public int CardCount => NormalCardCount + DeucedCardCount;

        public PlayerState(PlayerId id)
        {
            Id = id;

            _normalCards = new List<Card>();
            _deucedCards = new List<DeucedPair>();

            _normalCardsView = _normalCards.AsReadOnly();
            _deucedCardsView = _deucedCards.AsReadOnly();
        }

        // NORMAL CARDS

        public void AddCard(Card card)
        {
            if (_normalCards.Contains(card))
            {
                throw new InvalidOperationException(
                    "This card is already in the player's hand.");
            }

            _normalCards.Add(card);
        }

        public bool RemoveCard(Card card)
        {
            return _normalCards.Remove(card);
        }

        public bool HasNormalCard(Card card)
        {
            return _normalCards.Contains(card);
        }

        // DEUCED CARDS

        public void AddDeucedPair(DeucedPair pair)
        {
            if (pair == null)
            {
                throw new ArgumentNullException(nameof(pair));
            }

            bool isOwner =
                pair.FirstOwner == Id ||
                pair.SecondOwner == Id;

            if (!isOwner)
            {
                throw new InvalidOperationException(
                    "Player does not own either half of this DEUCED pair.");
            }

            if (HasDeucedPair(pair.Id))
            {
                throw new InvalidOperationException(
                    "This DEUCED pair is already in the player's hand.");
            }

            _deucedCards.Add(pair);
        }

        public bool RemoveDeucedPair(int pairId)
        {
            int index = _deucedCards.FindIndex(
                pair => pair.Id == pairId);

            if (index < 0)
                return false;

            _deucedCards.RemoveAt(index);
            return true;
        }

        public bool HasDeucedPair(int pairId)
        {
            return _deucedCards.Exists(
                pair => pair.Id == pairId);
        }
    }
}
