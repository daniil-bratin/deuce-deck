
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace TheDeucesDeck.Core
{
    public enum AttackOutcome
    {
        Successful,
        Failed
    }

    // Identifies the type of card played on the table.
    public enum TablePlayType
    {
        NormalCard,
        DeucedPair
    }

    public enum DeucedHalfDisposition
    {
        RemainOnTable,
        ReturnToOwnerAsNormal,
        Discard
    }

    // One entry in the chronological table sequence.
    public sealed class TablePlayEntry
    {
        public TablePlayType Type { get; }

        // Populated only for normal cards.
        public Card? Card { get; }

        public PlayerId? Owner { get; }

        // Populated only for DEUCED pairs.
        public DeucedPair Pair { get; }

        private TablePlayEntry(
            TablePlayType type,
            Card? card,
            PlayerId? owner,
            DeucedPair pair)
        {
            Type = type;
            Card = card;
            Owner = owner;
            Pair = pair;
        }

        public static TablePlayEntry ForNormalCard(
            Card card,
            PlayerId owner)
        {
            return new TablePlayEntry(
                TablePlayType.NormalCard,
                card,
                owner,
                null);
        }

        public static TablePlayEntry ForDeucedPair(
            DeucedPair pair)
        {
            if (pair == null)
                throw new ArgumentNullException(nameof(pair));

            return new TablePlayEntry(
                TablePlayType.DeucedPair,
                null,
                null,
                pair);
        }
    }

    public sealed class GameState
    {
        // PLAYERS

        public PlayerState Player1 { get; }
        public PlayerState Player2 { get; }

        // DECKS AND DISCARD PILE

        private readonly List<Card> _drawPile = new();
        private bool _drawPileInitialized;
        private long _nextDeucedPairId = 1;
        private readonly List<Card> _discardPile = new();

        private readonly ReadOnlyCollection<Card> _drawPileView;
        private readonly ReadOnlyCollection<Card> _discardPileView;

        public IReadOnlyList<Card> DrawPile => _drawPileView;

        public int DrawPileCount => _drawPile.Count;

        public bool IsDrawPileEmpty => _drawPile.Count == 0;

        public IReadOnlyList<Card> DiscardPile => _discardPileView;

        // TABLE

        private readonly List<Card> _tableNormalCards = new();
        private readonly List<DeucedPair> _tableDeucedPairs = new();
        private readonly List<DeucedPair> _fuzzyPairs = new();

        // Chronological sequence of cards currently on the table. Entries are
        // removed when cards leave; future nominal-rank matching needs a
        // separate per-attack history rather than changing this collection.
        private readonly List<TablePlayEntry> _tablePlayOrder = new();

        private readonly ReadOnlyCollection<Card> _tableNormalCardsView;
        private readonly ReadOnlyCollection<DeucedPair> _tableDeucedPairsView;
        private readonly ReadOnlyCollection<DeucedPair> _fuzzyPairsView;
        private readonly ReadOnlyCollection<TablePlayEntry> _tablePlayOrderView;

        public IReadOnlyList<Card> TableNormalCards =>
            _tableNormalCardsView;

        public IReadOnlyList<DeucedPair> TableDeucedPairs =>
            _tableDeucedPairsView;

        public IReadOnlyList<DeucedPair> FuzzyPairs =>
            _fuzzyPairsView;

        public IReadOnlyList<TablePlayEntry> TablePlayOrder =>
            _tablePlayOrderView;

        public bool IsFuzzyState => _fuzzyPairs.Count > 0;

        // ATTACK CONTEXT

        public PlayerId? CurrentAttacker { get; private set; }

        public PlayerId? CurrentDefender { get; private set; }

        public AttackOutcome? CurrentAttackOutcome { get; private set; }

        public PlayerId? InitialAttacker { get; private set; }

        public PlayerId? InitialDefender { get; private set; }

        // GAME RESULT

        public PlayerId? Winner { get; private set; }

        public bool IsGameOver => Winner.HasValue;

        // CONSTRUCTOR

        public GameState()
        {
            Player1 = new PlayerState(PlayerId.Player1);
            Player2 = new PlayerState(PlayerId.Player2);

            _drawPileView = _drawPile.AsReadOnly();
            _discardPileView = _discardPile.AsReadOnly();

            _tableNormalCardsView = _tableNormalCards.AsReadOnly();
            _tableDeucedPairsView = _tableDeucedPairs.AsReadOnly();
            _fuzzyPairsView = _fuzzyPairs.AsReadOnly();
            _tablePlayOrderView = _tablePlayOrder.AsReadOnly();
        }

        // PLAYER ACCESS

        public PlayerState GetPlayer(PlayerId playerId)
        {
            return playerId switch
            {
                PlayerId.Player1 => Player1,
                PlayerId.Player2 => Player2,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(playerId))
            };
        }

        public int GetPlayerCardCountIncludingTableDeucedParticipation(PlayerId playerId)
        {
            int count = GetPlayer(playerId).CardCount;
            foreach (DeucedPair pair in _tableDeucedPairs)
            {
                if (pair.FirstOwner == playerId || pair.SecondOwner == playerId)
                    count++;
            }

            return count;
        }

        public void SetInitialRoles(PlayerId attacker, PlayerId defender)
        {
            GetPlayer(attacker);
            GetPlayer(defender);
            if (attacker == defender)
                throw new ArgumentException(
                    "Initial attacker and defender must be different players.");
            if (InitialAttacker.HasValue || InitialDefender.HasValue ||
                CurrentAttacker.HasValue || CurrentDefender.HasValue)
                throw new InvalidOperationException(
                    "Initial player roles have already been assigned or an attack is active.");

            InitialAttacker = attacker;
            InitialDefender = defender;
        }

        // DRAW PILE

        internal void InitializeDrawPile(IReadOnlyList<Card> cards)
        {
            if (cards == null)
                throw new ArgumentNullException(nameof(cards));
            if (_drawPileInitialized)
                throw new InvalidOperationException(
                    "The draw pile has already been initialized.");

            _drawPile.AddRange(cards);
            _drawPileInitialized = true;
        }

        public bool TryDrawTopCard(out Card card)
        {
            if (_drawPile.Count == 0)
            {
                card = default;
                return false;
            }

            card = _drawPile[0];
            _drawPile.RemoveAt(0);
            return true;
        }

        // DISCARD PILE

        public void AddToDiscardPile(Card card)
        {
            _discardPile.Add(card);
        }

        // NORMAL CARDS: HAND -> TABLE

        public void PlayNormalCard(PlayerId playerId, Card card)
        {
            PlayerState player = GetPlayer(playerId);

            if (!player.HasNormalCard(card))
            {
                throw new InvalidOperationException(
                    "The player does not have this normal card.");
            }

            if (_tableNormalCards.Contains(card))
            {
                throw new InvalidOperationException(
                    "This card is already on the table.");
            }

            player.RemoveCard(card);
            _tableNormalCards.Add(card);

            // Record the card's position in the play sequence.
            _tablePlayOrder.Add(
                TablePlayEntry.ForNormalCard(card, playerId));
        }

        // NORMAL CARDS: TABLE -> HAND

        public bool ReturnNormalCardToHand(
            PlayerId playerId,
            Card card)
        {
            if (!_tableNormalCards.Contains(card))
                return false;

            PlayerState player = GetPlayer(playerId);

            if (player.HasNormalCard(card))
            {
                throw new InvalidOperationException(
                    "The player already has this card.");
            }

            int orderIndex = FindNormalCardOrderIndex(card);

            if (orderIndex < 0)
            {
                throw new InvalidOperationException(
                    "The card is missing from the table play order.");
            }

            _tableNormalCards.Remove(card);
            _tablePlayOrder.RemoveAt(orderIndex);

            player.AddCard(card);

            return true;
        }

        // NORMAL CARDS: TABLE -> DISCARD

        public bool DiscardNormalCardFromTable(Card card)
        {
            if (!_tableNormalCards.Contains(card))
                return false;

            int orderIndex = FindNormalCardOrderIndex(card);

            if (orderIndex < 0)
            {
                throw new InvalidOperationException(
                    "The card is missing from the table play order.");
            }

            _tableNormalCards.Remove(card);
            _tablePlayOrder.RemoveAt(orderIndex);
            _discardPile.Add(card);

            return true;
        }

        // DEUCED CARDS: SHARED HAND MANAGEMENT

        public void AddDeucedPairToBothHands(DeucedPair pair)
        {
            if (pair == null)
                throw new ArgumentNullException(nameof(pair));

            bool belongsToBothPlayers =
                (pair.FirstOwner == PlayerId.Player1 &&
                 pair.SecondOwner == PlayerId.Player2) ||
                (pair.FirstOwner == PlayerId.Player2 &&
                 pair.SecondOwner == PlayerId.Player1);

            if (!belongsToBothPlayers)
            {
                throw new InvalidOperationException(
                    "A DEUCED pair must belong to both players.");
            }

            if (Player1.HasDeucedPair(pair.Id) ||
                Player2.HasDeucedPair(pair.Id))
            {
                throw new InvalidOperationException(
                    "The DEUCED pair already exists in a player's hand.");
            }

            Player1.AddDeucedPair(pair);
            Player2.AddDeucedPair(pair);

            if (pair.Id >= _nextDeucedPairId)
                _nextDeucedPairId = (long)pair.Id + 1;
        }

        internal int NextDeucedPairId
        {
            get
            {
                if (_nextDeucedPairId > int.MaxValue)
                    throw new InvalidOperationException(
                        "No additional DEUCED pair IDs are available.");
                return (int)_nextDeucedPairId;
            }
        }

        public bool RemoveDeucedPairFromBothHands(int pairId)
        {
            DeucedPair pair1 = FindDeucedPair(Player1, pairId);
            DeucedPair pair2 = FindDeucedPair(Player2, pairId);

            if (pair1 == null && pair2 == null)
                return false;

            if (pair1 == null || pair2 == null ||
                !ReferenceEquals(pair1, pair2))
            {
                throw new InvalidOperationException(
                    "The shared DEUCED pair is inconsistent between hands.");
            }

            Player1.RemoveDeucedPair(pairId);
            Player2.RemoveDeucedPair(pairId);

            return true;
        }

        // DEUCED CARDS: HAND -> TABLE

        public void PlayDeucedPair(int pairId)
        {
            DeucedPair pair1 = FindDeucedPair(Player1, pairId);
            DeucedPair pair2 = FindDeucedPair(Player2, pairId);

            if (pair1 == null || pair2 == null ||
                !ReferenceEquals(pair1, pair2))
            {
                throw new InvalidOperationException(
                    "The shared DEUCED pair is not present consistently in both hands.");
            }

            if (FindTableDeucedPair(pairId) != null)
            {
                throw new InvalidOperationException(
                    "The DEUCED pair is already on the table.");
            }

            RemoveDeucedPairFromBothHands(pairId);
            _tableDeucedPairs.Add(pair1);

            // Record the pair's position in the play sequence.
            _tablePlayOrder.Add(
                TablePlayEntry.ForDeucedPair(pair1));
        }

        // DEUCED CARDS: TABLE -> BOTH HANDS

        public bool ReturnDeucedPairToBothHands(int pairId)
        {
            DeucedPair pair = FindTableDeucedPair(pairId);

            if (pair == null)
                return false;

            if (Player1.HasDeucedPair(pairId) ||
                Player2.HasDeucedPair(pairId))
            {
                throw new InvalidOperationException(
                    "The DEUCED pair already exists in a player's hand.");
            }

            int orderIndex = FindDeucedPairOrderIndex(pairId);

            if (orderIndex < 0)
            {
                throw new InvalidOperationException(
                    "The DEUCED pair is missing from the table play order.");
            }

            _tableDeucedPairs.Remove(pair);
            _fuzzyPairs.Remove(pair);
            _tablePlayOrder.RemoveAt(orderIndex);

            Player1.AddDeucedPair(pair);
            Player2.AddDeucedPair(pair);

            return true;
        }

        // DEUCED PAIR: TABLE -> END OF TABLE SEQUENCE

        /// <summary>
        /// Moves an available table pair to the current end of the table
        /// sequence without changing its identity or either half's owner.
        /// </summary>
        public DeucedPair MoveTableDeucedPairToEnd(int pairId)
        {
            DeucedPair pair = FindTableDeucedPair(pairId);
            if (pair == null)
                throw new InvalidOperationException(
                    "The DEUCED pair was not found on the table.");
            if (_fuzzyPairs.Contains(pair))
                throw new InvalidOperationException(
                    "A DEUCED pair in unresolved FUZZY STATE cannot be selected.");

            int orderIndex = FindDeucedPairOrderIndex(pairId);
            if (orderIndex < 0)
                throw new InvalidOperationException(
                    "The DEUCED pair is missing from the table play order.");

            TablePlayEntry entry = _tablePlayOrder[orderIndex];
            _tablePlayOrder.RemoveAt(orderIndex);
            _tablePlayOrder.Add(entry);
            return pair;
        }

        // DEUCED PAIR: TABLE -> ONE NORMAL CARD ON TABLE + ONE NORMAL CARD IN HAND

        // Resolves a DEUCED pair after a comparison against a normal card.
        // The selected remaining half becomes a normal card on the table;
        // the other half returns to its original owner's hand. The table-order
        // entry is replaced in place so chronological order is preserved.
        public void ResolveDeucedPairToNormalCard(
            int pairId,
            Card remainingCard,
            Card returnedCard,
            PlayerId returnedOwner)
        {
            DeucedPair pair = FindTableDeucedPair(pairId);

            if (pair == null)
                throw new InvalidOperationException(
                    "The DEUCED pair was not found on the table.");

            bool remainingIsFirst = pair.FirstHalf.Equals(remainingCard);
            bool remainingIsSecond = pair.SecondHalf.Equals(remainingCard);
            bool returnedIsFirst = pair.FirstHalf.Equals(returnedCard);
            bool returnedIsSecond = pair.SecondHalf.Equals(returnedCard);

            if ((!remainingIsFirst && !remainingIsSecond) ||
                (!returnedIsFirst && !returnedIsSecond) ||
                remainingCard.Equals(returnedCard))
            {
                throw new InvalidOperationException(
                    "The supplied cards are not the two distinct halves of this DEUCED pair.");
            }

            PlayerId expectedReturnedOwner = returnedIsFirst
                ? pair.FirstOwner
                : pair.SecondOwner;

            PlayerId remainingOwner = remainingIsFirst
                ? pair.FirstOwner
                : pair.SecondOwner;

            if (returnedOwner != expectedReturnedOwner)
                throw new InvalidOperationException(
                    "The returned card must go to its original owner.");

            if (_tableNormalCards.Contains(remainingCard) ||
                GetPlayer(remainingOwner).HasNormalCard(remainingCard) ||
                GetPlayer(returnedOwner).HasNormalCard(returnedCard))
            {
                throw new InvalidOperationException(
                    "A DEUCED half already exists in its destination.");
            }

            int orderIndex = FindDeucedPairOrderIndex(pairId);

            if (orderIndex < 0)
                throw new InvalidOperationException(
                    "The DEUCED pair is missing from the table play order.");

            _tableDeucedPairs.Remove(pair);
            _fuzzyPairs.Remove(pair);
            _tableNormalCards.Add(remainingCard);
            GetPlayer(returnedOwner).AddCard(returnedCard);

            _tablePlayOrder[orderIndex] =
                TablePlayEntry.ForNormalCard(remainingCard, remainingOwner);
        }

        // Resolves both halves independently and replaces the pair's table-order
        // entry with any halves that remain as normal cards, in pair order.
        public void ResolveDeucedPairToOutcomes(
            int pairId,
            DeucedHalfDisposition firstDisposition,
            DeucedHalfDisposition secondDisposition)
        {
            ValidateDeucedPairOutcomes(pairId, firstDisposition, secondDisposition);
            DeucedPair pair = FindTableDeucedPair(pairId);
            int orderIndex = FindDeucedPairOrderIndex(pairId);

            var replacementEntries = new List<TablePlayEntry>(2);
            AddDeucedHalfToDestination(
                pair.FirstHalf, pair.FirstOwner, firstDisposition, replacementEntries);
            AddDeucedHalfToDestination(
                pair.SecondHalf, pair.SecondOwner, secondDisposition, replacementEntries);

            _tableDeucedPairs.Remove(pair);
            _fuzzyPairs.Remove(pair);
            _tablePlayOrder.RemoveAt(orderIndex);
            _tablePlayOrder.InsertRange(orderIndex, replacementEntries);
        }

        /// <summary>Splits a table pair and gives both halves to one player as normal cards.</summary>
        public void CollectDeucedPair(int pairId, PlayerId collector)
        {
            ValidateDeucedPairOutcomes(
                pairId,
                DeucedHalfDisposition.ReturnToOwnerAsNormal,
                DeucedHalfDisposition.ReturnToOwnerAsNormal);
            DeucedPair pair = FindTableDeucedPair(pairId);
            PlayerState player = GetPlayer(collector);

            _tablePlayOrder.RemoveAt(FindDeucedPairOrderIndex(pairId));
            _tableDeucedPairs.Remove(pair);
            _fuzzyPairs.Remove(pair);
            player.AddCard(pair.FirstHalf);
            player.AddCard(pair.SecondHalf);
        }

        public void ValidateDeucedPairOutcomes(
            int pairId,
            DeucedHalfDisposition firstDisposition,
            DeucedHalfDisposition secondDisposition)
        {
            DeucedPair pair = FindTableDeucedPair(pairId);
            if (pair == null)
                throw new InvalidOperationException("The DEUCED pair was not found on the table.");
            if (pair.FirstHalf.Equals(pair.SecondHalf))
                throw new InvalidOperationException("The DEUCED pair contains the same card twice.");
            if (Player1.HasDeucedPair(pairId) || Player2.HasDeucedPair(pairId))
                throw new InvalidOperationException("The DEUCED pair also exists in a player's hand.");
            if (FindDeucedPairOrderIndex(pairId) < 0)
                throw new InvalidOperationException("The DEUCED pair is missing from the table play order.");

            ValidateDeucedHalfDestination(pair.FirstHalf, pair.FirstOwner, firstDisposition);
            ValidateDeucedHalfDestination(pair.SecondHalf, pair.SecondOwner, secondDisposition);
        }

        private void ValidateDeucedHalfDestination(
            Card card,
            PlayerId owner,
            DeucedHalfDisposition disposition)
        {
            if (disposition != DeucedHalfDisposition.RemainOnTable &&
                disposition != DeucedHalfDisposition.ReturnToOwnerAsNormal &&
                disposition != DeucedHalfDisposition.Discard)
                throw new ArgumentOutOfRangeException(nameof(disposition));

            if (_tableNormalCards.Contains(card) ||
                Player1.HasNormalCard(card) || Player2.HasNormalCard(card) ||
                _discardPile.Contains(card) || _drawPile.Contains(card))
                throw new InvalidOperationException("A DEUCED half already exists outside its pair.");

            if (disposition == DeucedHalfDisposition.ReturnToOwnerAsNormal &&
                GetPlayer(owner).HasNormalCard(card))
                throw new InvalidOperationException("The DEUCED half already exists in its owner's hand.");
        }

        private void AddDeucedHalfToDestination(
            Card card,
            PlayerId owner,
            DeucedHalfDisposition disposition,
            List<TablePlayEntry> replacementEntries)
        {
            switch (disposition)
            {
                case DeucedHalfDisposition.RemainOnTable:
                    _tableNormalCards.Add(card);
                    replacementEntries.Add(TablePlayEntry.ForNormalCard(card, owner));
                    break;
                case DeucedHalfDisposition.ReturnToOwnerAsNormal:
                    GetPlayer(owner).AddCard(card);
                    break;
                case DeucedHalfDisposition.Discard:
                    _discardPile.Add(card);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(disposition));
            }
        }

        // FUZZY STATE

        public void MarkPairAsFuzzy(int pairId)
        {
            DeucedPair pair = FindTableDeucedPair(pairId);

            if (pair == null)
            {
                throw new InvalidOperationException(
                    "Only a DEUCED pair on the table can enter FUZZY STATE.");
            }

            if (!_fuzzyPairs.Contains(pair))
                _fuzzyPairs.Add(pair);
        }

        public bool ResolveFuzzyPair(int pairId)
        {
            DeucedPair pair = FindFuzzyPair(pairId);

            if (pair == null)
                return false;

            _fuzzyPairs.Remove(pair);
            return true;
        }

        // GAME RESULT

        internal void DeclareWinner(PlayerId winner)
        {
            GetPlayer(winner);
            if (IsGameOver)
                throw new InvalidOperationException("The game already has a winner.");

            Winner = winner;
        }

        // ATTACK MANAGEMENT

        public void BeginAttack(
            PlayerId attacker,
            PlayerId defender)
        {
            if (attacker == defender)
            {
                throw new ArgumentException(
                    "Attacker and defender must be different players.");
            }

            if (IsGameOver)
            {
                throw new InvalidOperationException(
                    "Cannot begin a new attack after the game has ended.");
            }

            if (IsFuzzyState)
            {
                throw new InvalidOperationException(
                    "Cannot begin a new attack while FUZZY STATE is unresolved.");
            }

            CurrentAttacker = attacker;
            CurrentDefender = defender;
            CurrentAttackOutcome = null;
        }

        public void SetAttackOutcome(AttackOutcome outcome)
        {
            if (CurrentAttacker == null ||
                CurrentDefender == null)
            {
                throw new InvalidOperationException(
                    "There is no active attack.");
            }

            CurrentAttackOutcome = outcome;
        }

        public void ClearAttackContext()
        {
            if (IsFuzzyState)
            {
                throw new InvalidOperationException(
                    "Cannot clear attack context while FUZZY STATE is unresolved.");
            }

            CurrentAttacker = null;
            CurrentDefender = null;
            CurrentAttackOutcome = null;
        }

        // TABLE PLAY ORDER LOOKUP HELPERS

        private int FindNormalCardOrderIndex(Card card)
        {
            for (int i = 0; i < _tablePlayOrder.Count; i++)
            {
                TablePlayEntry entry = _tablePlayOrder[i];

                if (entry.Type == TablePlayType.NormalCard &&
                    entry.Card.HasValue &&
                    entry.Card.Value.Equals(card))
                {
                    return i;
                }
            }

            return -1;
        }

        private int FindDeucedPairOrderIndex(int pairId)
        {
            for (int i = 0; i < _tablePlayOrder.Count; i++)
            {
                TablePlayEntry entry = _tablePlayOrder[i];

                if (entry.Type == TablePlayType.DeucedPair &&
                    entry.Pair != null &&
                    entry.Pair.Id == pairId)
                {
                    return i;
                }
            }

            return -1;
        }

        // PRIVATE LOOKUP HELPERS

        private static DeucedPair FindDeucedPair(
            PlayerState player,
            int pairId)
        {
            foreach (DeucedPair pair in player.DeucedCards)
            {
                if (pair.Id == pairId)
                    return pair;
            }

            return null;
        }

        private DeucedPair FindTableDeucedPair(int pairId)
        {
            foreach (DeucedPair pair in _tableDeucedPairs)
            {
                if (pair.Id == pairId)
                    return pair;
            }

            return null;
        }

        private DeucedPair FindFuzzyPair(int pairId)
        {
            foreach (DeucedPair pair in _fuzzyPairs)
            {
                if (pair.Id == pairId)
                    return pair;
            }

            return null;
        }
    }
}
