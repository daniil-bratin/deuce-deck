using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.GameFlow
{
    public enum AttackPhase
    {
        Inactive,
        AwaitingAttackerPlay,
        AwaitingDefenderPlay,
        PendingAutoHandOfGod,
        ResolvingAutoHandOfGod,
        Ended
    }

    public readonly struct AttackHistoryEntry
    {
        public Card Card { get; }
        public PlayerId OriginalOwner { get; }
        public PlayerId PlayedBy { get; }
        public bool IsDeucedHalf { get; }
        public int? DeucedPairId { get; }
        public bool WasAttackingPlay { get; }

        /// <summary>The card a defence was played against, or null against a DEUCED pair.</summary>
        public Card? Target { get; }

        internal AttackHistoryEntry(
            Card card,
            PlayerId originalOwner,
            PlayerId playedBy,
            bool isDeucedHalf,
            int? deucedPairId,
            bool wasAttackingPlay,
            Card? target)
        {
            Card = card;
            OriginalOwner = originalOwner;
            PlayedBy = playedBy;
            IsDeucedHalf = isDeucedHalf;
            DeucedPairId = deucedPairId;
            WasAttackingPlay = wasAttackingPlay;
            Target = target;
        }
    }

    public readonly struct AttackPlayResult
    {
        public bool Succeeded { get; }
        public string Reason { get; }

        private AttackPlayResult(bool succeeded, string reason)
        {
            Succeeded = succeeded;
            Reason = reason;
        }

        internal static AttackPlayResult Success() => new(true, null);
        internal static AttackPlayResult Invalid(string reason) => new(false, reason);
    }

    public readonly struct HexResult
    {
        public bool Attempted { get; }
        public bool Succeeded { get; }
        public int? Difficulty { get; }
        public int? DiceRoll { get; }
        public string Reason { get; }

        private HexResult(
            bool attempted,
            bool succeeded,
            int? difficulty,
            int? diceRoll,
            string reason)
        {
            Attempted = attempted;
            Succeeded = succeeded;
            Difficulty = difficulty;
            DiceRoll = diceRoll;
            Reason = reason;
        }

        internal static HexResult Invalid(string reason) =>
            new(false, false, null, null, reason);

        internal static HexResult Resolved(int difficulty, int diceRoll, bool succeeded) =>
            new(true, succeeded, difficulty, diceRoll, null);
    }

    /// <summary>Coordinates attack turns using the domain state and rules services.</summary>
    public sealed class AttackManager
    {
        private sealed class FuzzyComparison
        {
            public DeucedPair AttackingPair { get; }
            public DeucedPair DefendingPair { get; }

            public FuzzyComparison(DeucedPair attackingPair, DeucedPair defendingPair)
            {
                AttackingPair = attackingPair;
                DefendingPair = defendingPair;
            }
        }

        private sealed class AutoResolutionPlan
        {
            public DeucedPair AttackingPair { get; }
            public DeucedPair DefendingPair { get; }
            public Card SurvivingCard { get; }
            public Card ReturnedCard { get; }
            public PlayerId ReturnedOwner { get; }
            public ComparisonResult Comparison { get; }

            public AutoResolutionPlan(
                FuzzyComparison comparison,
                Card survivingCard,
                Card returnedCard,
                PlayerId returnedOwner,
                ComparisonResult result)
            {
                AttackingPair = comparison.AttackingPair;
                DefendingPair = comparison.DefendingPair;
                SurvivingCard = survivingCard;
                ReturnedCard = returnedCard;
                ReturnedOwner = returnedOwner;
                Comparison = result;
            }
        }

        private readonly GameState _gameState;
        private readonly CardComparisonEngine _comparisonEngine;
        private readonly ComparisonResultApplier _resultApplier;
        private readonly Func<int> _rollD6;
        private readonly List<FuzzyComparison> _fuzzyComparisons = new();

        // Normal cards of the latest attack that still have to be beaten. Empty
        // when the latest attack is a DEUCED pair.
        private readonly List<Card> _unbeatenCards = new();
        private readonly List<AttackHistoryEntry> _attackHistory = new();
        private readonly System.Collections.ObjectModel.ReadOnlyCollection<AttackHistoryEntry>
            _attackHistoryView;

        private bool _hasSuccessfulDefence;
        private bool _isExecutingAutoHandOfGod;
        private bool _attackFinalized;
        private PlayerId? _latestAttackingCardOwner;

        public AttackPhase Phase { get; private set; } = AttackPhase.Inactive;
        public long AttackSequenceNumber { get; private set; }

        /// <summary>The card the next defence is played against. See SelectAttackToBeat.</summary>
        public Card? LatestAttackingCard { get; private set; }

        /// <summary>Normal cards of the latest attack that the defender still has to beat.</summary>
        public IReadOnlyList<Card> UnbeatenCards => _unbeatenCards;
        public DeucedPair LatestAttackingPair { get; private set; }
        public Card? LatestDefendingCard { get; private set; }
        public DeucedPair LatestDefendingPair { get; private set; }
        public IReadOnlyList<AttackHistoryEntry> AttackHistory => _attackHistoryView;

        internal GameState GameState => _gameState;

        public AttackManager(
            GameState gameState,
            CardComparisonEngine comparisonEngine,
            ComparisonResultApplier resultApplier)
            : this(gameState, comparisonEngine, resultApplier, CreateRandomD6Roller())
        {
        }

        public AttackManager(
            GameState gameState,
            CardComparisonEngine comparisonEngine,
            ComparisonResultApplier resultApplier,
            Func<int> rollD6)
        {
            _gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
            _comparisonEngine = comparisonEngine ?? throw new ArgumentNullException(nameof(comparisonEngine));
            _resultApplier = resultApplier ?? throw new ArgumentNullException(nameof(resultApplier));
            _rollD6 = rollD6 ?? throw new ArgumentNullException(nameof(rollD6));
            _attackHistoryView = _attackHistory.AsReadOnly();
        }

        public void BeginAttack(PlayerId attacker, PlayerId defender)
        {
            if (Phase != AttackPhase.Inactive && Phase != AttackPhase.Ended)
                throw new InvalidOperationException("An attack is already active.");
            if (Phase == AttackPhase.Ended && !_attackFinalized)
                throw new InvalidOperationException(
                    "The ended attack must be finalized before another attack can begin.");

            if (_gameState.IsGameOver)
                throw new InvalidOperationException(
                    "Cannot begin a new attack after the game has ended.");

            // Validate both IDs before any state change.
            _gameState.GetPlayer(attacker);
            _gameState.GetPlayer(defender);

            if (attacker == defender)
                throw new ArgumentException("Attacker and defender must be different players.");

            if (Phase == AttackPhase.Ended)
            {
                _gameState.ClearAttackContext();
            }
            else if (_gameState.CurrentAttacker.HasValue || _gameState.CurrentDefender.HasValue)
            {
                throw new InvalidOperationException("GameState already has an active attack context.");
            }

            _gameState.BeginAttack(attacker, defender);
            AttackSequenceNumber++;
            _attackFinalized = false;
            LatestAttackingCard = null;
            LatestAttackingPair = null;
            LatestDefendingCard = null;
            LatestDefendingPair = null;
            _latestAttackingCardOwner = null;
            _hasSuccessfulDefence = false;
            _fuzzyComparisons.Clear();
            _unbeatenCards.Clear();
            _attackHistory.Clear();
            Phase = AttackPhase.AwaitingAttackerPlay;
        }

        internal void MarkAttackFinalized(long attackSequenceNumber)
        {
            if (Phase != AttackPhase.Ended ||
                attackSequenceNumber != AttackSequenceNumber)
                throw new InvalidOperationException(
                    "Only the current ended attack can be marked finalized.");

            _attackHistory.Clear();
            _attackFinalized = true;
        }

        public void PlayAttackingCard(PlayerId playerId, Card card)
        {
            AttackPlayResult result = TryPlayAttackingCard(playerId, card);
            if (!result.Succeeded)
                throw new InvalidOperationException(result.Reason);
        }

        public AttackPlayResult TryPlayAttackingCard(PlayerId playerId, Card card) =>
            TryPlayAttackingCards(playerId, new[] { card });

        public void PlayAttackingCards(PlayerId playerId, IReadOnlyList<Card> cards)
        {
            AttackPlayResult result = TryPlayAttackingCards(playerId, cards);
            if (!result.Succeeded)
                throw new InvalidOperationException(result.Reason);
        }

        /// <summary>
        /// Attacks with one or more normal cards of the same rank at once. The
        /// defender has to beat all of them, so there cannot be more than the
        /// defender has cards.
        /// </summary>
        public AttackPlayResult TryPlayAttackingCards(PlayerId playerId, IReadOnlyList<Card> cards)
        {
            if (cards == null || cards.Count == 0)
                return AttackPlayResult.Invalid("An attack needs at least one card.");

            try
            {
                RequirePhase(AttackPhase.AwaitingAttackerPlay);
                RequirePlayer(playerId, _gameState.CurrentAttacker.Value, "attacker");
                foreach (Card card in cards)
                {
                    if (!_gameState.GetPlayer(playerId).HasNormalCard(card))
                        return AttackPlayResult.Invalid("The attacker does not have this normal card.");
                    if (card.Rank != cards[0].Rank)
                        return AttackPlayResult.Invalid("Cards played together must have the same rank.");
                }
                if (cards.Distinct().Count() != cards.Count)
                    return AttackPlayResult.Invalid("A card can be played only once.");
                if (cards.Count > MaximumAttackSize())
                    return AttackPlayResult.Invalid("The defender has too few cards to beat this attack.");
                if (!CanAttackRank(cards[0].Rank, out string reason))
                    return AttackPlayResult.Invalid(reason);

                foreach (Card card in cards)
                {
                    _gameState.PlayNormalCard(playerId, card);
                    RecordHistory(card, playerId, playerId, false, null, true);
                }
            }
            catch (Exception exception) when (
                exception is InvalidOperationException ||
                exception is ArgumentException)
            {
                return AttackPlayResult.Invalid(exception.Message);
            }

            _unbeatenCards.Clear();
            _unbeatenCards.AddRange(cards);
            LatestAttackingCard = cards[0];
            LatestAttackingPair = null;
            _latestAttackingCardOwner = playerId;
            LatestDefendingCard = null;
            LatestDefendingPair = null;
            _hasSuccessfulDefence = false;
            Phase = AttackPhase.AwaitingDefenderPlay;
            return AttackPlayResult.Success();
        }

        // One card can always be played: an attack ends when the defender has none.
        private int MaximumAttackSize() => Math.Max(
            1, _gameState.GetPlayer(_gameState.CurrentDefender.Value).CardCount);

        /// <summary>Chooses which of several attacking cards the next defence is played against.</summary>
        public void SelectAttackToBeat(Card card)
        {
            RequirePhase(AttackPhase.AwaitingDefenderPlay);
            if (!_unbeatenCards.Contains(card))
                throw new InvalidOperationException("This is not an unbeaten attacking card.");
            LatestAttackingCard = card;
        }

        public void PlayAttackingDeucedPair(PlayerId playerId, int pairId)
        {
            AttackPlayResult result = TryPlayAttackingDeucedPair(playerId, pairId);
            if (!result.Succeeded)
                throw new InvalidOperationException(result.Reason);
        }

        /// <summary>
        /// Attacks with a DEUCED pair from the table, where pairs normally live,
        /// or with one held in both hands.
        /// </summary>
        public AttackPlayResult TryPlayAttackingDeucedPair(PlayerId playerId, int pairId)
        {
            DeucedPair pair;
            try
            {
                RequirePhase(AttackPhase.AwaitingAttackerPlay);
                RequirePlayer(playerId, _gameState.CurrentAttacker.Value, "attacker");
                DeucedPair tablePair = FindTablePair(pairId);
                pair = tablePair ?? FindSharedPair(pairId);
                if (_gameState.FuzzyPairs.Contains(pair))
                    return AttackPlayResult.Invalid(
                        "A DEUCED pair in unresolved FUZZY STATE cannot be selected.");
                if (!CanAttackRank(pair.FirstHalf.Rank, pair.SecondHalf.Rank, out string reason))
                    return AttackPlayResult.Invalid(reason);

                if (tablePair != null)
                    _gameState.MoveTableDeucedPairToEnd(pairId);
                else
                    _gameState.PlayDeucedPair(pairId);
                RecordHistory(pair.FirstHalf, pair.FirstOwner, playerId, true, pair.Id, true);
                RecordHistory(pair.SecondHalf, pair.SecondOwner, playerId, true, pair.Id, true);
            }
            catch (Exception exception) when (
                exception is InvalidOperationException ||
                exception is ArgumentException)
            {
                return AttackPlayResult.Invalid(exception.Message);
            }

            _unbeatenCards.Clear();
            LatestAttackingCard = null;
            LatestAttackingPair = pair;
            _latestAttackingCardOwner = null;
            LatestDefendingCard = null;
            LatestDefendingPair = null;
            _hasSuccessfulDefence = false;
            Phase = AttackPhase.AwaitingDefenderPlay;
            return AttackPlayResult.Success();
        }

        public ComparisonResult PlayDefendingCard(PlayerId playerId, Card card)
        {
            RequirePhase(AttackPhase.AwaitingDefenderPlay);
            RequirePlayer(playerId, _gameState.CurrentDefender.Value, "defender");
            if (!_gameState.GetPlayer(playerId).HasNormalCard(card))
                throw new InvalidOperationException("The defender does not have this normal card.");

            ComparisonResult result = CompareAttackAgainstNormal(LatestAttackingCard, card);

            if (!result.IsValidDefence)
                return result;

            _gameState.PlayNormalCard(playerId, card);
            _resultApplier.Apply(_gameState, result);
            RecordHistory(card, playerId, playerId, false, null, false);
            LatestDefendingCard = card;
            LatestDefendingPair = null;
            CompleteDefence();
            return result;
        }

        /// <summary>
        /// Plays a weaker or irrelevant normal defence and resolves HEX against
        /// the latest normal attacking card.
        /// </summary>
        public HexResult AttemptHex(PlayerId playerId, Card defendingCard)
        {
            if (Phase != AttackPhase.AwaitingDefenderPlay)
                return HexResult.Invalid(
                    $"HEX requires phase {AttackPhase.AwaitingDefenderPlay}; current phase is {Phase}.");

            if (!_gameState.CurrentDefender.HasValue ||
                playerId != _gameState.CurrentDefender.Value)
                return HexResult.Invalid("Only the current defender may invoke HEX.");

            if (!LatestAttackingCard.HasValue || LatestAttackingPair != null)
                return HexResult.Invalid("HEX is available only against a normal attacking card.");

            PlayerState defender = _gameState.GetPlayer(playerId);
            if (!defender.HasNormalCard(defendingCard))
                return HexResult.Invalid("The defender does not have this normal card.");

            if (CardComparisonEngine.Beats(defendingCard, LatestAttackingCard.Value))
                return HexResult.Invalid(
                    "HEX requires a weaker or irrelevant card; this card can beat the attack normally.");

            if (HasProperDefenceAvailable(defender, LatestAttackingCard))
                return HexResult.Invalid(
                    "HEX is unavailable while the defender has a legal card or DEUCED defence.");

            int difficulty = CalculateHexDifficulty(
                LatestAttackingCard.Value, defendingCard);

            int roll = _rollD6();
            if (roll < 1 || roll > 6)
                throw new InvalidOperationException(
                    "The injected D6 roller must return a value from 1 through 6.");

            _gameState.PlayNormalCard(playerId, defendingCard);
            RecordHistory(defendingCard, playerId, playerId, false, null, false);
            LatestDefendingCard = defendingCard;
            LatestDefendingPair = null;

            bool succeeded = roll >= difficulty;
            if (succeeded)
            {
                CompleteDefence();
            }
            else
            {
                EndAsSuccessful();
            }

            return HexResult.Resolved(difficulty, roll, succeeded);
        }

        /// <summary>
        /// The roll HEX needs: how many ranks the defending card is below the
        /// attacking card, plus 3 if the suits differ. The rank gap is 0 when
        /// the defending card is higher.
        /// </summary>
        public static int CalculateHexDifficulty(Card attackingCard, Card defendingCard)
        {
            int rankDifference = Math.Max(
                0, (int)attackingCard.Rank - (int)defendingCard.Rank);
            int suitPenalty = attackingCard.Suit == defendingCard.Suit ? 0 : 3;
            return rankDifference + suitPenalty;
        }

        public ComparisonResult PlayDefendingDeucedPair(PlayerId playerId, int pairId)
        {
            RequirePhase(AttackPhase.AwaitingDefenderPlay);
            RequirePlayer(playerId, _gameState.CurrentDefender.Value, "defender");
            DeucedPair pair = FindSharedPair(pairId);

            ComparisonResult result = CompareAttackAgainstDeuced(LatestAttackingCard, pair);

            if (!result.IsValidDefence)
                return result;

            _gameState.PlayDeucedPair(pairId);
            _resultApplier.Apply(_gameState, result);
            RecordHistory(pair.FirstHalf, pair.FirstOwner, playerId, true, pair.Id, false);
            RecordHistory(pair.SecondHalf, pair.SecondOwner, playerId, true, pair.Id, false);
            if (result.CreatesFuzzyState)
            {
                _fuzzyComparisons.Add(
                    new FuzzyComparison(LatestAttackingPair, pair));
            }
            LatestDefendingCard = null;
            LatestDefendingPair = _gameState.TableDeucedPairs.Contains(pair) ? pair : null;
            CompleteDefence();
            return result;
        }

        /// <summary>
        /// Uses an available table DEUCED pair as the current defensive play.
        /// Either player may make this selection; the pair's half owners are
        /// preserved while the selecting player is recorded in attack history.
        /// </summary>
        public ComparisonResult PlayDefendingTableDeucedPair(PlayerId playerId, int pairId)
        {
            RequirePhase(AttackPhase.AwaitingDefenderPlay);
            _gameState.GetPlayer(playerId);

            DeucedPair pair = FindTablePair(pairId);
            if (pair == null)
                throw new InvalidOperationException(
                    "The DEUCED pair is not available on the table.");
            if (_gameState.FuzzyPairs.Contains(pair))
                throw new InvalidOperationException(
                    "A DEUCED pair in unresolved FUZZY STATE cannot be selected.");
            if (ReferenceEquals(pair, LatestAttackingPair))
                throw new InvalidOperationException(
                    "The attacking DEUCED pair cannot defend against itself.");

            ComparisonResult result = CompareAttackAgainstDeuced(LatestAttackingCard, pair);
            if (!result.IsValidDefence)
                return result;

            // Validate and move only after comparison succeeds, so an invalid
            // defence leaves table chronology and attack history untouched.
            pair = _gameState.MoveTableDeucedPairToEnd(pairId);
            _resultApplier.Apply(_gameState, result);
            RecordHistory(pair.FirstHalf, pair.FirstOwner, playerId, true, pair.Id, false);
            RecordHistory(pair.SecondHalf, pair.SecondOwner, playerId, true, pair.Id, false);

            if (result.CreatesFuzzyState)
                _fuzzyComparisons.Add(new FuzzyComparison(LatestAttackingPair, pair));

            LatestDefendingCard = null;
            LatestDefendingPair = _gameState.TableDeucedPairs.Contains(pair) ? pair : null;
            CompleteDefence();
            return result;
        }

        /// <summary>
        /// The defender gives up and takes the cards, which ends the attack. Allowed
        /// on any of their turns, even when they could beat the attack.
        /// </summary>
        public void TakeCards(PlayerId playerId)
        {
            RequirePhase(AttackPhase.AwaitingDefenderPlay);
            RequirePlayer(playerId, _gameState.CurrentDefender.Value, "defender");

            EndAsSuccessful();
        }

        /// <summary>Settles the open DEUCED fights and returns them in the order they were rolled for.</summary>
        /// <param name="pairSettled">
        /// Called with the fight after its defending pair is settled, and again
        /// after its attacking pair is, if that one is beaten.
        /// </param>
        public IReadOnlyList<HandOfGodDuel> ExecuteAutoHandOfGod(
            Action<HandOfGodDuel> pairSettled = null)
        {
            RequirePhase(AttackPhase.PendingAutoHandOfGod);
            if (_isExecutingAutoHandOfGod)
                throw new InvalidOperationException("AUTO HAND OF GOD is already being resolved.");
            if (!_gameState.IsFuzzyState)
                throw new InvalidOperationException("There are no unresolved FUZZY STATE pairs.");

            _isExecutingAutoHandOfGod = true;
            try
            {
                var duels = new List<HandOfGodDuel>();
                List<AutoResolutionPlan> plans = BuildAutoResolutionPlans(duels);
                Phase = AttackPhase.ResolvingAutoHandOfGod;

                for (int i = 0; i < plans.Count; i++)
                {
                    AutoResolutionPlan plan = plans[i];
                    _gameState.ResolveDeucedPairToNormalCard(
                        plan.DefendingPair.Id,
                        plan.SurvivingCard,
                        plan.ReturnedCard,
                        plan.ReturnedOwner);
                    pairSettled?.Invoke(duels[i]);

                    if (!plan.Comparison.IsValidDefence)
                    {
                        EndAsSuccessful();
                        return duels;
                    }

                    _resultApplier.Apply(_gameState, plan.Comparison);
                    pairSettled?.Invoke(duels[i]);
                }

                if (_gameState.IsFuzzyState)
                {
                    throw new InvalidOperationException(
                        "AUTO HAND OF GOD left unresolved FUZZY STATE pairs without a comparison.");
                }

                _fuzzyComparisons.Clear();
                _gameState.SetAttackOutcome(AttackOutcome.Failed);
                Phase = AttackPhase.Ended;
                return duels;
            }
            finally
            {
                _isExecutingAutoHandOfGod = false;
            }
        }

        /// <summary>
        /// Lists every move the player whose turn it is can make. Empty when
        /// no player decision is pending.
        /// </summary>
        public IReadOnlyList<GameMove> GetLegalMoves()
        {
            var moves = new List<GameMove>();
            if (Phase == AttackPhase.AwaitingAttackerPlay)
                AddAttackerMoves(moves, _gameState.GetPlayer(_gameState.CurrentAttacker.Value));
            else if (Phase == AttackPhase.AwaitingDefenderPlay)
                AddDefenderMoves(moves, _gameState.GetPlayer(_gameState.CurrentDefender.Value));
            return moves.AsReadOnly();
        }

        private void AddAttackerMoves(List<GameMove> moves, PlayerState attacker)
        {
            foreach (Card card in attacker.NormalCards)
                if (CanAttackRank(card.Rank, out _))
                    moves.Add(GameMove.AttackWithCard(attacker.Id, card));

            foreach (IGrouping<CardRank, Card> group in attacker.NormalCards.GroupBy(card => card.Rank))
                if (CanAttackRank(group.Key, out _))
                    AddGroupAttacks(moves, attacker.Id, group.ToArray());

            foreach (DeucedPair pair in attacker.DeucedCards.Concat(_gameState.TableDeucedPairs))
                if (!_gameState.FuzzyPairs.Contains(pair) &&
                    CanAttackRank(pair.FirstHalf.Rank, pair.SecondHalf.Rank, out _))
                    moves.Add(GameMove.AttackWithPair(attacker.Id, pair.Id));

            if (_hasSuccessfulDefence)
                moves.Add(GameMove.StopAttack(attacker.Id));
        }

        // Every choice of two or more of these cards, each a bit of the number.
        private void AddGroupAttacks(List<GameMove> moves, PlayerId attacker, Card[] sameRank)
        {
            int maximum = MaximumAttackSize();
            for (int choice = 1; choice < 1 << sameRank.Length; choice++)
            {
                Card[] cards = sameRank.Where((_, i) => (choice & 1 << i) != 0).ToArray();
                if (cards.Length > 1 && cards.Length <= maximum)
                    moves.Add(GameMove.AttackWithCards(attacker, cards));
            }
        }

        // The cards still to be beaten, or a single null for a DEUCED pair.
        private IReadOnlyList<Card?> AttacksToBeat() => LatestAttackingPair != null
            ? new Card?[] { null }
            : _unbeatenCards.Select(card => (Card?)card).ToArray();

        private void AddDefenderMoves(List<GameMove> moves, PlayerState defender)
        {
            // A target is needed only when there is a choice.
            IReadOnlyList<Card?> attacks = AttacksToBeat();
            foreach (Card? attack in attacks)
                AddDefencesAgainst(attack, attacks.Count > 1 ? attack : null, moves, defender);
            moves.Add(GameMove.TakeCards(defender.Id));
        }

        private void AddDefencesAgainst(
            Card? attack, Card? target, List<GameMove> moves, PlayerState defender)
        {
            int movesBefore = moves.Count;
            foreach (Card card in defender.NormalCards)
                if (CompareAttackAgainstNormal(attack, card).IsValidDefence)
                    moves.Add(GameMove.DefendWithCard(defender.Id, card, target));

            foreach (DeucedPair pair in defender.DeucedCards.Concat(_gameState.TableDeucedPairs))
                if (!_gameState.FuzzyPairs.Contains(pair) &&
                    !ReferenceEquals(pair, LatestAttackingPair) &&
                    CompareAttackAgainstDeuced(attack, pair).IsValidDefence)
                    moves.Add(GameMove.DefendWithPair(defender.Id, pair.Id, target));

            // HEX is open only when nothing can beat the attack.
            if (moves.Count == movesBefore && LatestAttackingPair == null)
                foreach (Card card in defender.NormalCards)
                    moves.Add(GameMove.Hex(defender.Id, card, target));
        }

        public void StopAttack(PlayerId playerId)
        {
            RequirePhase(AttackPhase.AwaitingAttackerPlay);
            RequirePlayer(playerId, _gameState.CurrentAttacker.Value, "attacker");
            if (!_hasSuccessfulDefence)
                throw new InvalidOperationException("The attacker can stop only after a successful defence.");

            EndAsFailedOrPendingAutoHandOfGod();
        }

        private void CompleteDefence()
        {
            if (LatestAttackingCard.HasValue)
                _unbeatenCards.Remove(LatestAttackingCard.Value);
            if (_unbeatenCards.Count > 0)
            {
                LatestAttackingCard = _unbeatenCards[0];
                return;
            }

            _hasSuccessfulDefence = true;

            if (_gameState.GetPlayer(_gameState.CurrentDefender.Value).CardCount == 0)
            {
                EndAsFailedOrPendingAutoHandOfGod();
                return;
            }

            Phase = AttackPhase.AwaitingAttackerPlay;
        }

        private void EndAsSuccessful()
        {
            AbandonFuzzyComparisons();
            _gameState.SetAttackOutcome(AttackOutcome.Successful);
            Phase = AttackPhase.Ended;
        }

        private bool HasProperDefenceAvailable(PlayerState defender, Card? attack)
        {
            foreach (Card card in defender.NormalCards)
            {
                if (CompareAttackAgainstNormal(attack, card).IsValidDefence)
                    return true;
            }

            foreach (DeucedPair pair in defender.DeucedCards)
            {
                if (CompareAttackAgainstDeuced(attack, pair).IsValidDefence)
                    return true;
            }

            foreach (DeucedPair pair in _gameState.TableDeucedPairs)
            {
                if (_gameState.FuzzyPairs.Contains(pair) ||
                    ReferenceEquals(pair, LatestAttackingPair))
                    continue;
                if (CompareAttackAgainstDeuced(attack, pair).IsValidDefence)
                    return true;
            }

            return false;
        }

        private void EndAsFailedOrPendingAutoHandOfGod()
        {
            if (_gameState.IsFuzzyState)
            {
                Phase = AttackPhase.PendingAutoHandOfGod;
                return;
            }

            _gameState.SetAttackOutcome(AttackOutcome.Failed);
            Phase = AttackPhase.Ended;
        }

        private List<AutoResolutionPlan> BuildAutoResolutionPlans(List<HandOfGodDuel> duels)
        {
            var unresolvedPairs = new HashSet<DeucedPair>(_gameState.FuzzyPairs);
            var associatedPairs = new HashSet<DeucedPair>();
            var comparisonsToResolve = new List<FuzzyComparison>();

            foreach (FuzzyComparison comparison in _fuzzyComparisons)
            {
                associatedPairs.Add(comparison.AttackingPair);
                associatedPairs.Add(comparison.DefendingPair);

                bool hasUnresolvedPair =
                    unresolvedPairs.Contains(comparison.AttackingPair) ||
                    unresolvedPairs.Contains(comparison.DefendingPair);

                if (!hasUnresolvedPair)
                    continue;

                if (!_gameState.TableDeucedPairs.Contains(comparison.AttackingPair) ||
                    !_gameState.TableDeucedPairs.Contains(comparison.DefendingPair))
                {
                    throw new InvalidOperationException(
                        "A fuzzy comparison pair is missing from the table.");
                }

                comparisonsToResolve.Add(comparison);
            }

            foreach (DeucedPair pair in unresolvedPairs)
            {
                if (!associatedPairs.Contains(pair))
                {
                    throw new InvalidOperationException(
                        $"Unresolved DEUCED pair {pair.Id} has no AUTO HAND OF GOD comparison.");
                }
            }

            // The rulebook resolves the latest comparison first.
            comparisonsToResolve.Reverse();

            var plans = new List<AutoResolutionPlan>();
            foreach (FuzzyComparison comparison in comparisonsToResolve)
            {
                List<(int Defender, int Attacker)> throws = RollAutoHandOfGodDuel();
                bool defenderWon = throws[^1].Defender > throws[^1].Attacker;
                PlayerId survivingOwner = defenderWon
                    ? _gameState.CurrentDefender.Value
                    : _gameState.CurrentAttacker.Value;
                PlayerId returnedOwner = defenderWon
                    ? _gameState.CurrentAttacker.Value
                    : _gameState.CurrentDefender.Value;
                Card survivingCard = GetHalfOwnedBy(
                    comparison.DefendingPair, survivingOwner);
                Card returnedCard = GetHalfOwnedBy(
                    comparison.DefendingPair, returnedOwner);

                ValidatePairCanBeResolved(comparison.DefendingPair);
                ValidatePairCanBeResolved(comparison.AttackingPair);

                ComparisonResult result = _comparisonEngine.CompareDeucedAgainstNormal(
                    comparison.AttackingPair,
                    survivingCard,
                    _gameState.CurrentDefender.Value);

                plans.Add(new AutoResolutionPlan(
                    comparison,
                    survivingCard,
                    returnedCard,
                    returnedOwner,
                    result));
                duels.Add(new HandOfGodDuel(
                    comparison.AttackingPair,
                    comparison.DefendingPair,
                    throws,
                    survivingCard,
                    result.IsValidDefence));

                // Once a comparison fails, the attack has succeeded and the
                // remaining ones are not rolled for.
                if (!result.IsValidDefence)
                    break;
            }

            return plans;
        }

        // Rolls until somebody wins.
        private List<(int Defender, int Attacker)> RollAutoHandOfGodDuel()
        {
            var throws = new List<(int Defender, int Attacker)>();
            do
            {
                int defenderRoll = RollAutoHandOfGodD6();
                int attackerRoll = RollAutoHandOfGodD6();
                throws.Add((defenderRoll, attackerRoll));
            }
            while (throws[^1].Defender == throws[^1].Attacker);
            return throws;
        }

        private int RollAutoHandOfGodD6()
        {
            int roll = _rollD6();
            if (roll < 1 || roll > 6)
                throw new InvalidOperationException(
                    "The injected D6 roller must return a value from 1 through 6.");
            return roll;
        }

        private void ValidatePairCanBeResolved(DeucedPair pair)
        {
            if (!_gameState.TableDeucedPairs.Contains(pair) ||
                _gameState.Player1.HasDeucedPair(pair.Id) ||
                _gameState.Player2.HasDeucedPair(pair.Id))
            {
                throw new InvalidOperationException(
                    $"DEUCED pair {pair.Id} is not in a resolvable table state.");
            }

            if (_gameState.Player1.HasNormalCard(pair.FirstHalf) ||
                _gameState.Player2.HasNormalCard(pair.FirstHalf) ||
                _gameState.TableNormalCards.Contains(pair.FirstHalf) ||
                _gameState.Player1.HasNormalCard(pair.SecondHalf) ||
                _gameState.Player2.HasNormalCard(pair.SecondHalf) ||
                _gameState.TableNormalCards.Contains(pair.SecondHalf))
            {
                throw new InvalidOperationException(
                    $"A half of DEUCED pair {pair.Id} already exists as a normal card.");
            }
        }

        private DeucedPair FindTablePair(int pairId)
        {
            foreach (DeucedPair pair in _gameState.TableDeucedPairs)
            {
                if (pair.Id == pairId)
                    return pair;
            }

            return null;
        }

        private static Card GetHalfOwnedBy(DeucedPair pair, PlayerId owner)
        {
            if (pair.FirstOwner == owner)
                return pair.FirstHalf;
            if (pair.SecondOwner == owner)
                return pair.SecondHalf;

            throw new InvalidOperationException(
                $"Player {owner} does not own a half of DEUCED pair {pair.Id}.");
        }

        private static Func<int> CreateRandomD6Roller()
        {
            var random = new Random();
            return () => random.Next(1, 7);
        }

        // A successful attack leaves DEUCED fights unsettled. The pairs stay on
        // the table for the defender to collect with the other cards.
        private void AbandonFuzzyComparisons()
        {
            foreach (DeucedPair pair in _gameState.FuzzyPairs.ToArray())
                _gameState.ResolveFuzzyPair(pair.Id);
            _fuzzyComparisons.Clear();
        }

        // The attack is one of AttacksToBeat.
        private ComparisonResult CompareAttackAgainstNormal(Card? attack, Card card)
        {
            return LatestAttackingPair != null
                ? _comparisonEngine.CompareDeucedAgainstNormal(
                    LatestAttackingPair, card, _gameState.CurrentDefender.Value)
                : _comparisonEngine.CompareNormalAgainstNormal(
                    attack.Value, _latestAttackingCardOwner.Value,
                    card, _gameState.CurrentDefender.Value);
        }

        private ComparisonResult CompareAttackAgainstDeuced(Card? attack, DeucedPair pair)
        {
            return LatestAttackingPair != null
                ? _comparisonEngine.CompareDeucedAgainstDeuced(LatestAttackingPair, pair)
                : _comparisonEngine.CompareNormalAgainstDeuced(
                    attack.Value, _latestAttackingCardOwner.Value, pair);
        }

        // Only cards still on the table count: the half of a DEUCED card that
        // returned to its owner's hand no longer does.
        private bool CanAttackRank(CardRank rank, out string reason)
        {
            if (_attackHistory.Count == 0)
            {
                reason = null;
                return true;
            }

            foreach (AttackHistoryEntry entry in _attackHistory)
            {
                if (entry.Card.Rank == rank && IsOnTable(entry.Card))
                {
                    reason = null;
                    return true;
                }
            }

            reason = $"No card of rank {rank} from this attack is on the table.";
            return false;
        }

        private bool IsOnTable(Card card)
        {
            if (_gameState.TableNormalCards.Contains(card))
                return true;
            foreach (DeucedPair pair in _gameState.TableDeucedPairs)
                if (pair.FirstHalf.Equals(card) || pair.SecondHalf.Equals(card))
                    return true;
            return false;
        }

        private bool CanAttackRank(CardRank firstRank, CardRank secondRank, out string reason)
        {
            if (_attackHistory.Count == 0 ||
                CanAttackRank(firstRank, out _) ||
                CanAttackRank(secondRank, out _))
            {
                reason = null;
                return true;
            }

            reason = $"Neither DEUCED half matches a rank from this attack on the table ({firstRank}, {secondRank}).";
            return false;
        }

        private void RecordHistory(
            Card card,
            PlayerId originalOwner,
            PlayerId playedBy,
            bool isDeucedHalf,
            int? pairId,
            bool wasAttackingPlay)
        {
            _attackHistory.Add(new AttackHistoryEntry(
                card, originalOwner, playedBy, isDeucedHalf, pairId, wasAttackingPlay,
                wasAttackingPlay ? null : LatestAttackingCard));
        }

        private DeucedPair FindSharedPair(int pairId)
        {
            DeucedPair first = FindPair(_gameState.Player1, pairId);
            DeucedPair second = FindPair(_gameState.Player2, pairId);
            if (first == null || second == null || !ReferenceEquals(first, second))
                throw new InvalidOperationException("The DEUCED pair is not available consistently in both players' hands.");
            return first;
        }

        private static DeucedPair FindPair(PlayerState player, int pairId)
        {
            foreach (DeucedPair pair in player.DeucedCards)
            {
                if (pair.Id == pairId)
                    return pair;
            }

            return null;
        }

        private static void RequirePlayer(PlayerId actual, PlayerId expected, string role)
        {
            if (actual != expected)
                throw new InvalidOperationException($"It is {expected}'s turn as {role}, not {actual}.");
        }

        private void RequirePhase(AttackPhase expected)
        {
            if (Phase != expected)
                throw new InvalidOperationException($"Expected phase {expected}, but current phase is {Phase}.");
        }
    }
}
