using System;
using System.Collections.Generic;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.GameFlow
{
    public enum DeucedMaintenanceStatus
    {
        Created,
        ExistingPairsPreserved,
        SkippedInsufficientCards
    }

    public sealed class ReplenishmentResult
    {
        public DeucedMaintenanceStatus DeucedStatus { get; }
        public int CreatedPairCount { get; }
        public int AttackerNormalCardsDrawn { get; }
        public int DefenderNormalCardsDrawn { get; }
        public int AttackerFinalCardCount { get; }
        public int DefenderFinalCardCount { get; }
        public int RemainingDrawPileCount { get; }
        public bool LimitedByDeckExhaustion { get; }

        internal ReplenishmentResult(
            DeucedMaintenanceStatus deucedStatus,
            int createdPairCount,
            int attackerNormalCardsDrawn,
            int defenderNormalCardsDrawn,
            int attackerFinalCardCount,
            int defenderFinalCardCount,
            int remainingDrawPileCount,
            bool limitedByDeckExhaustion)
        {
            DeucedStatus = deucedStatus;
            CreatedPairCount = createdPairCount;
            AttackerNormalCardsDrawn = attackerNormalCardsDrawn;
            DefenderNormalCardsDrawn = defenderNormalCardsDrawn;
            AttackerFinalCardCount = attackerFinalCardCount;
            DefenderFinalCardCount = defenderFinalCardCount;
            RemainingDrawPileCount = remainingDrawPileCount;
            LimitedByDeckExhaustion = limitedByDeckExhaustion;
        }
    }

    public sealed class ReplenishmentManager
    {
        private readonly GameState _gameState;
        private readonly GameRules _rules;

        internal GameState GameState => _gameState;

        public ReplenishmentManager(GameState gameState, GameRules rules = null)
        {
            _gameState = gameState ??
                throw new ArgumentNullException(nameof(gameState));
            _rules = rules ?? GameRules.Default;
        }

        public ReplenishmentResult ReplenishAfterAttack(
            PlayerId attacker,
            PlayerId defender)
        {
            if (!_gameState.CurrentAttackOutcome.HasValue)
                throw new InvalidOperationException(
                    "Replenishment cannot run while the attack outcome is provisional or unresolved.");

            return ReplenishAfterAttack(
                _gameState.CurrentAttackOutcome.Value,
                attacker,
                defender);
        }

        public ReplenishmentResult ReplenishAfterAttack(
            AttackOutcome outcome,
            PlayerId attacker,
            PlayerId defender)
        {
            ValidateAttackContext(attacker, defender);
            if (_gameState.CurrentAttackOutcome != outcome)
                throw new InvalidOperationException(
                    "The supplied outcome does not match the definitive attack outcome in GameState.");

            // Linked pairs in hand count too. Every pair is always in both hands.
            int existingPairs = _gameState.TableDeucedPairs.Count +
                _gameState.Player1.DeucedCards.Count;
            int missingPairs = Math.Max(0, _rules.DeucedPairs - existingPairs);
            int newPairs = Math.Min(missingPairs, _gameState.DrawPileCount / 2);
            DeucedMaintenanceStatus deucedStatus =
                missingPairs == 0
                    ? DeucedMaintenanceStatus.ExistingPairsPreserved
                    : newPairs > 0
                        ? DeucedMaintenanceStatus.Created
                        : DeucedMaintenanceStatus.SkippedInsufficientCards;

            int attackerCountBeforeDraws = newPairs +
                _gameState.GetPlayerCardCountIncludingTableDeucedParticipation(attacker);
            int defenderCountBeforeDraws = newPairs +
                _gameState.GetPlayerCardCountIncludingTableDeucedParticipation(defender);

            int attackerNeeded = Math.Max(0, _rules.HandSize - attackerCountBeforeDraws);
            int defenderNeeded = Math.Max(0, _rules.HandSize - defenderCountBeforeDraws);
            int availableAfterPairs = _gameState.DrawPileCount - 2 * newPairs;
            int attackerDrawCount = Math.Min(attackerNeeded, availableAfterPairs);
            int defenderDrawCount = Math.Min(
                defenderNeeded,
                availableAfterPairs - attackerDrawCount);

            int totalPlannedDraws =
                2 * newPairs + attackerDrawCount + defenderDrawCount;
            var plannedCards = new List<Card>(totalPlannedDraws);
            for (int i = 0; i < totalPlannedDraws; i++)
                plannedCards.Add(_gameState.DrawPile[i]);

            ValidatePlannedCards(plannedCards);

            int firstPairId = _gameState.NextDeucedPairId;
            for (int i = 0; i < newPairs; i++)
                ValidatePairIdAvailable(firstPairId + i);

            // All operations below are now known to have enough source cards and
            // valid destinations, so a failed precondition cannot leave partial state.
            int cardIndex = 0;
            for (int i = 0; i < newPairs; i++)
            {
                Card attackerHalf = DrawExpected(plannedCards[cardIndex++]);
                Card defenderHalf = DrawExpected(plannedCards[cardIndex++]);
                var pair = new DeucedPair(
                    firstPairId + i,
                    attackerHalf,
                    attacker,
                    defenderHalf,
                    defender);
                _gameState.AddDeucedPairToBothHands(pair);
                _gameState.PlayDeucedPair(pair.Id);
            }

            DrawNormalCards(attacker, plannedCards, ref cardIndex, attackerDrawCount);
            DrawNormalCards(defender, plannedCards, ref cardIndex, defenderDrawCount);

            bool limitedByDeckExhaustion =
                newPairs < missingPairs ||
                attackerDrawCount < attackerNeeded ||
                defenderDrawCount < defenderNeeded;

            return new ReplenishmentResult(
                deucedStatus,
                newPairs,
                attackerDrawCount,
                defenderDrawCount,
                _gameState.GetPlayerCardCountIncludingTableDeucedParticipation(attacker),
                _gameState.GetPlayerCardCountIncludingTableDeucedParticipation(defender),
                _gameState.DrawPileCount,
                limitedByDeckExhaustion);
        }

        private void ValidateAttackContext(PlayerId attacker, PlayerId defender)
        {
            _gameState.GetPlayer(attacker);
            _gameState.GetPlayer(defender);

            if (attacker == defender)
                throw new ArgumentException(
                    "Attacker and defender must be different players.");
            if (_gameState.CurrentAttacker != attacker ||
                _gameState.CurrentDefender != defender)
                throw new InvalidOperationException(
                    "Replenishment roles must match the attack that just ended.");
            if (!_gameState.CurrentAttackOutcome.HasValue)
                throw new InvalidOperationException(
                    "Replenishment cannot run while the attack outcome is provisional or unresolved.");
            if (_gameState.IsFuzzyState)
                throw new InvalidOperationException(
                    "Replenishment cannot run while FUZZY STATE is unresolved.");
        }

        private void ValidatePlannedCards(IReadOnlyList<Card> plannedCards)
        {
            var uniquePlannedCards = new HashSet<Card>();
            var cardsAlreadyAllocated = new HashSet<Card>();

            AddCards(cardsAlreadyAllocated, _gameState.Player1.NormalCards);
            AddCards(cardsAlreadyAllocated, _gameState.Player2.NormalCards);
            AddCards(cardsAlreadyAllocated, _gameState.TableNormalCards);
            AddCards(cardsAlreadyAllocated, _gameState.DiscardPile);

            var existingPairs = new HashSet<DeucedPair>();
            AddPairs(existingPairs, _gameState.Player1.DeucedCards);
            AddPairs(existingPairs, _gameState.Player2.DeucedCards);
            AddPairs(existingPairs, _gameState.TableDeucedPairs);
            foreach (DeucedPair pair in existingPairs)
            {
                cardsAlreadyAllocated.Add(pair.FirstHalf);
                cardsAlreadyAllocated.Add(pair.SecondHalf);
            }

            foreach (Card card in plannedCards)
            {
                if (!uniquePlannedCards.Add(card))
                    throw new InvalidOperationException(
                        "The draw pile contains a duplicate card in the replenishment plan.");
                if (cardsAlreadyAllocated.Contains(card))
                    throw new InvalidOperationException(
                        "A planned draw card is already allocated elsewhere in the game.");
            }
        }

        private void ValidatePairIdAvailable(int pairId)
        {
            foreach (DeucedPair pair in _gameState.Player1.DeucedCards)
                if (pair.Id == pairId)
                    throw new InvalidOperationException("The next DEUCED pair ID is already in use.");
            foreach (DeucedPair pair in _gameState.Player2.DeucedCards)
                if (pair.Id == pairId)
                    throw new InvalidOperationException("The next DEUCED pair ID is already in use.");
            foreach (DeucedPair pair in _gameState.TableDeucedPairs)
                if (pair.Id == pairId)
                    throw new InvalidOperationException("The next DEUCED pair ID is already in use.");
        }

        private Card DrawExpected(Card expected)
        {
            if (!_gameState.TryDrawTopCard(out Card drawn) || !drawn.Equals(expected))
                throw new InvalidOperationException(
                    "The draw pile changed after the replenishment plan was validated.");
            return drawn;
        }

        private void DrawNormalCards(
            PlayerId playerId,
            IReadOnlyList<Card> plannedCards,
            ref int cardIndex,
            int count)
        {
            PlayerState player = _gameState.GetPlayer(playerId);
            for (int i = 0; i < count; i++)
                player.AddCard(DrawExpected(plannedCards[cardIndex++]));
        }

        private static void AddCards(HashSet<Card> destination, IEnumerable<Card> source)
        {
            foreach (Card card in source)
                destination.Add(card);
        }

        private static void AddPairs(HashSet<DeucedPair> destination, IEnumerable<DeucedPair> source)
        {
            foreach (DeucedPair pair in source)
                destination.Add(pair);
        }
    }
}
