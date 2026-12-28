using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.GameFlow
{
    public sealed class AttackFinalizationResult
    {
        public long AttackSequenceNumber { get; }
        public AttackOutcome Outcome { get; }
        public PlayerId PreviousAttacker { get; }
        public PlayerId PreviousDefender { get; }
        public PlayerId NextAttacker { get; }
        public PlayerId NextDefender { get; }
        public ReplenishmentResult Replenishment { get; }

        /// <summary>Set when this attack ended the game; there is no next attack then.</summary>
        public PlayerId? Winner { get; }

        internal AttackFinalizationResult(
            long attackSequenceNumber,
            AttackOutcome outcome,
            PlayerId previousAttacker,
            PlayerId previousDefender,
            PlayerId nextAttacker,
            PlayerId nextDefender,
            ReplenishmentResult replenishment,
            PlayerId? winner)
        {
            AttackSequenceNumber = attackSequenceNumber;
            Outcome = outcome;
            PreviousAttacker = previousAttacker;
            PreviousDefender = previousDefender;
            NextAttacker = nextAttacker;
            NextDefender = nextDefender;
            Replenishment = replenishment;
            Winner = winner;
        }
    }

    /// <summary>
    /// Cleans up an ended attack, replenishes, then checks for a winner. After a
    /// successful attack the defender takes everything played that is still on the
    /// table, each DEUCED pair as two normal cards. Otherwise it is discarded.
    /// </summary>
    public sealed class AttackFinalizationService
    {
        private sealed class NormalCardCleanup
        {
            public Card Card { get; }
            public bool Discard { get; }

            public NormalCardCleanup(Card card, bool discard)
            {
                Card = card;
                Discard = discard;
            }
        }

        private sealed class CleanupPlan
        {
            public List<int> DeucedPairIds { get; } = new();
            public List<NormalCardCleanup> NormalCards { get; } = new();
        }

        private readonly GameState _gameState;
        private readonly ReplenishmentManager _replenishmentManager;

        private AttackManager _lastFinalizedManager;
        private long _lastFinalizedSequence;
        private AttackFinalizationResult _lastResult;

        public AttackFinalizationService(ReplenishmentManager replenishmentManager)
        {
            _replenishmentManager = replenishmentManager ??
                throw new ArgumentNullException(nameof(replenishmentManager));
            _gameState = replenishmentManager.GameState;
        }

        public AttackFinalizationResult FinalizeAttack(AttackManager attackManager)
        {
            if (attackManager == null)
                throw new ArgumentNullException(nameof(attackManager));
            if (!ReferenceEquals(attackManager.GameState, _gameState))
                throw new ArgumentException(
                    "The attack manager and replenishment manager must use the same GameState.",
                    nameof(attackManager));

            long sequence = attackManager.AttackSequenceNumber;
            if (ReferenceEquals(attackManager, _lastFinalizedManager) &&
                sequence == _lastFinalizedSequence)
                return _lastResult;

            if (attackManager.Phase != AttackPhase.Ended)
                throw new InvalidOperationException(
                    "Only an ended attack with a definitive outcome can be finalized.");
            if (!_gameState.CurrentAttackOutcome.HasValue)
                throw new InvalidOperationException(
                    "The attack outcome is still provisional or unresolved.");
            if (_gameState.IsFuzzyState)
                throw new InvalidOperationException(
                    "The attack cannot be finalized while FUZZY STATE remains unresolved.");
            if (!_gameState.CurrentAttacker.HasValue ||
                !_gameState.CurrentDefender.HasValue)
                throw new InvalidOperationException(
                    "The ended attack is missing its player roles.");
            if (attackManager.AttackHistory.Count == 0)
                throw new InvalidOperationException(
                    "The ended attack has no history to finalize.");

            AttackOutcome outcome = _gameState.CurrentAttackOutcome.Value;
            PlayerId previousAttacker = _gameState.CurrentAttacker.Value;
            PlayerId previousDefender = _gameState.CurrentDefender.Value;
            PlayerId nextAttacker = outcome == AttackOutcome.Failed
                ? previousDefender
                : previousAttacker;
            PlayerId nextDefender = outcome == AttackOutcome.Failed
                ? previousAttacker
                : previousDefender;

            CleanupPlan plan = BuildCleanupPlan(
                attackManager.AttackHistory,
                outcome,
                previousDefender);

            ApplyCleanup(plan, outcome, previousDefender);

            ReplenishmentResult replenishment =
                _replenishmentManager.ReplenishAfterAttack(
                    outcome,
                    previousAttacker,
                    previousDefender);

            PlayerId? winner = VictoryEvaluator.FindWinner(
                _gameState, previousAttacker, previousDefender);
            if (winner.HasValue)
                _gameState.DeclareWinner(winner.Value);

            var result = new AttackFinalizationResult(
                sequence,
                outcome,
                previousAttacker,
                previousDefender,
                nextAttacker,
                nextDefender,
                replenishment,
                winner);

            attackManager.MarkAttackFinalized(sequence);
            _lastFinalizedManager = attackManager;
            _lastFinalizedSequence = sequence;
            _lastResult = result;
            return result;
        }

        private CleanupPlan BuildCleanupPlan(
            IReadOnlyList<AttackHistoryEntry> history,
            AttackOutcome outcome,
            PlayerId defender)
        {
            var latestByCard = new Dictionary<Card, AttackHistoryEntry>();
            var playedDeucedPairIds = new HashSet<int>();
            foreach (AttackHistoryEntry entry in history)
            {
                latestByCard[entry.Card] = entry;
                if (entry.IsDeucedHalf)
                {
                    if (!entry.DeucedPairId.HasValue)
                        throw new InvalidOperationException(
                            "A DEUCED history entry has no pair ID.");
                    playedDeucedPairIds.Add(entry.DeucedPairId.Value);
                }
            }

            var plan = new CleanupPlan();
            var liveTablePairIds = new HashSet<int>();
            foreach (DeucedPair pair in _gameState.TableDeucedPairs)
            {
                if (!playedDeucedPairIds.Contains(pair.Id))
                    continue;

                ValidatePairWasRecorded(pair, history);
                DeucedHalfDisposition disposition = outcome == AttackOutcome.Successful
                    ? DeucedHalfDisposition.ReturnToOwnerAsNormal
                    : DeucedHalfDisposition.Discard;
                _gameState.ValidateDeucedPairOutcomes(
                    pair.Id, disposition, disposition);
                plan.DeucedPairIds.Add(pair.Id);
                liveTablePairIds.Add(pair.Id);
            }

            foreach (Card card in _gameState.TableNormalCards)
            {
                if (!latestByCard.TryGetValue(card, out AttackHistoryEntry historyEntry))
                    throw new InvalidOperationException(
                        "A normal card on the table was not played in this attack.");

                int orderMatches = 0;
                PlayerId? currentOwner = null;
                foreach (TablePlayEntry tableEntry in _gameState.TablePlayOrder)
                {
                    if (tableEntry.Type != TablePlayType.NormalCard ||
                        !tableEntry.Card.HasValue ||
                        !tableEntry.Card.Value.Equals(card))
                        continue;

                    orderMatches++;
                    currentOwner = tableEntry.Owner;
                }

                if (orderMatches != 1 || !currentOwner.HasValue ||
                    currentOwner.Value != historyEntry.OriginalOwner)
                    throw new InvalidOperationException(
                        "An attack card still on the table has inconsistent table-order ownership.");

                foreach (DeucedPair pair in _gameState.TableDeucedPairs)
                    if (pair.FirstHalf.Equals(card) || pair.SecondHalf.Equals(card))
                        throw new InvalidOperationException(
                            "A card exists both as a normal table card and as a DEUCED half.");

                bool discard = outcome == AttackOutcome.Failed;

                if (discard)
                {
                    if (_gameState.DiscardPile.Contains(card))
                        throw new InvalidOperationException(
                            "A table card selected for failed cleanup is already discarded.");
                }
                else if (_gameState.GetPlayer(defender).HasNormalCard(card))
                {
                    throw new InvalidOperationException(
                        "A table card selected for successful cleanup already exists in its destination hand.");
                }

                plan.NormalCards.Add(new NormalCardCleanup(card, discard));
            }

            // If history references a pair still on the table, both exact halves
            // must be present in history. Historical pairs already resolved by a
            // comparison are intentionally left alone here.
            foreach (int pairId in playedDeucedPairIds)
            {
                if (!liveTablePairIds.Contains(pairId))
                    continue;
                DeucedPair pair = FindTablePair(pairId);
                ValidatePairWasRecorded(pair, history);
            }

            return plan;
        }

        private void ApplyCleanup(CleanupPlan plan, AttackOutcome outcome, PlayerId defender)
        {
            foreach (int pairId in plan.DeucedPairIds)
            {
                if (outcome == AttackOutcome.Successful)
                    _gameState.CollectDeucedPair(pairId, defender);
                else
                    _gameState.ResolveDeucedPairToOutcomes(
                        pairId, DeucedHalfDisposition.Discard, DeucedHalfDisposition.Discard);
            }

            foreach (NormalCardCleanup cleanup in plan.NormalCards)
            {
                bool moved = cleanup.Discard
                    ? _gameState.DiscardNormalCardFromTable(cleanup.Card)
                    : _gameState.ReturnNormalCardToHand(defender, cleanup.Card);
                if (!moved)
                    throw new InvalidOperationException(
                        "An attack card left the table after cleanup was validated.");
            }
        }

        private static void ValidatePairWasRecorded(
            DeucedPair pair,
            IReadOnlyList<AttackHistoryEntry> history)
        {
            bool firstRecorded = false;
            bool secondRecorded = false;
            foreach (AttackHistoryEntry entry in history)
            {
                if (!entry.IsDeucedHalf || entry.DeucedPairId != pair.Id)
                    continue;
                if (entry.Card.Equals(pair.FirstHalf) && entry.OriginalOwner == pair.FirstOwner)
                    firstRecorded = true;
                if (entry.Card.Equals(pair.SecondHalf) && entry.OriginalOwner == pair.SecondOwner)
                    secondRecorded = true;
            }

            if (!firstRecorded || !secondRecorded)
                throw new InvalidOperationException(
                    $"Attack history does not contain both original halves of DEUCED pair {pair.Id}.");
        }

        private DeucedPair FindTablePair(int pairId)
        {
            foreach (DeucedPair pair in _gameState.TableDeucedPairs)
                if (pair.Id == pairId)
                    return pair;
            return null;
        }
    }
}
