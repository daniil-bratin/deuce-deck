using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class AttackFinalizationServiceTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private GameState _state;
        private Queue<int> _rolls;
        private AttackManager _manager;
        private AttackFinalizationService _service;

        [SetUp]
        public void SetUp()
        {
            _rolls = new Queue<int>();
            UseState(new GameState());
        }

        private void UseState(GameState state)
        {
            _state = state;
            _manager = new AttackManager(_state, new CardComparisonEngine(),
                new ComparisonResultApplier(), () => _rolls.Dequeue());
            _service = new AttackFinalizationService(new ReplenishmentManager(_state));
        }

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        private DeucedPair AddHandPair(int id, Card player1Half, Card player2Half)
        {
            var pair = new DeucedPair(id, player1Half, P1, player2Half, P2);
            _state.AddDeucedPairToBothHands(pair);
            return pair;
        }

        private void Give(PlayerId player, params Card[] cards)
        {
            foreach (Card card in cards)
                _state.GetPlayer(player).AddCard(card);
        }

        private void PlayFuzzy(DeucedPair attacking, DeucedPair defending)
        {
            _manager.PlayAttackingDeucedPair(P1, attacking.Id);
            Assert.That(_manager.PlayDefendingDeucedPair(P2, defending.Id).CreatesFuzzyState, Is.True);
        }

        // An unshuffled full deck: the nine hearts leave the draw pile. Player1
        // holds 6 and Ace, Player2 holds 7 and 8, the other five are discarded.
        private void UseFullDeck()
        {
            var state = new GameState();
            new DeckManager(upperBound => upperBound - 1).InitializeDeck(state);
            UseState(state);
            for (int i = 0; i < 9; i++)
            {
                Assert.That(_state.TryDrawTopCard(out Card card), Is.True);
                if (card.Rank == CardRank.Six || card.Rank == CardRank.Ace)
                    Give(P1, card);
                else if (card.Rank == CardRank.Seven || card.Rank == CardRank.Eight)
                    Give(P2, card);
                else
                    _state.AddToDiscardPile(card);
            }

            _manager.BeginAttack(P1, P2);
        }

        private void AssertAllCardsAccountedFor()
        {
            var pairs = new HashSet<DeucedPair>(_state.TableDeucedPairs);
            pairs.UnionWith(_state.Player1.DeucedCards);
            pairs.UnionWith(_state.Player2.DeucedCards);
            List<Card> cards = _state.DrawPile
                .Concat(_state.DiscardPile)
                .Concat(_state.TableNormalCards)
                .Concat(_state.Player1.NormalCards)
                .Concat(_state.Player2.NormalCards)
                .Concat(pairs.SelectMany(pair => new[] { pair.FirstHalf, pair.SecondHalf }))
                .ToList();
            Assert.That(cards, Has.Count.EqualTo(DeckManager.TotalDeckSize));
            Assert.That(new HashSet<Card>(cards), Has.Count.EqualTo(cards.Count));
        }

        [Test]
        public void SuccessfulAttack_DefenderCollectsNormalCardsAndRolesRemain()
        {
            Give(P1, C(CardRank.Ten), C(CardRank.Jack, CardSuit.Spades));
            Give(P2, C(CardRank.Jack), C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ten));
            _manager.PlayDefendingCard(P2, C(CardRank.Jack));
            _manager.PlayAttackingCard(P1, C(CardRank.Jack, CardSuit.Spades));
            _manager.DefenderCannotBeat(P2);

            AttackFinalizationResult result = _service.FinalizeAttack(_manager);

            Assert.That(result.Outcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(result.NextAttacker, Is.EqualTo(P1));
            Assert.That(result.NextDefender, Is.EqualTo(P2));
            Assert.That(_state.Player2.NormalCards, Is.EquivalentTo(new[]
            {
                C(CardRank.Six), C(CardRank.Ten), C(CardRank.Jack),
                C(CardRank.Jack, CardSuit.Spades)
            }));
            Assert.That(_state.Player1.NormalCards, Is.Empty);
            Assert.That(_state.TablePlayOrder, Is.Empty);
            Assert.That(_state.DiscardPile, Is.Empty);
        }

        [Test]
        public void SuccessfulAttack_DefenderTakesBothHalvesOfUnbeatenPair()
        {
            DeucedPair pair = AddHandPair(1, C(CardRank.King), C(CardRank.Ace));
            Give(P2, C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingDeucedPair(P1, pair.Id);
            _manager.DefenderCannotBeat(P2);

            _service.FinalizeAttack(_manager);

            Assert.That(_state.Player1.NormalCards, Is.Empty);
            Assert.That(_state.Player2.NormalCards,
                Is.EquivalentTo(new[] { C(CardRank.Six), pair.FirstHalf, pair.SecondHalf }));
            Assert.That(_state.Player1.DeucedCards, Is.Empty);
            Assert.That(_state.Player2.DeucedCards, Is.Empty);
            Assert.That(_state.TableDeucedPairs, Is.Empty);
            Assert.That(_state.TablePlayOrder, Is.Empty);
        }

        [Test]
        public void SuccessfulAttack_LeavesUnplayedTablePairOnTable()
        {
            DeucedPair idle = AddHandPair(1, C(CardRank.Seven), C(CardRank.Eight));
            _state.PlayDeucedPair(idle.Id);
            Give(P1, C(CardRank.Ace));
            Give(P2, C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ace));
            _manager.DefenderCannotBeat(P2);

            AttackFinalizationResult result = _service.FinalizeAttack(_manager);

            Assert.That(_state.TableDeucedPairs, Is.EqualTo(new[] { idle }));
            Assert.That(_state.TablePlayOrder.Single().Pair, Is.SameAs(idle));
            Assert.That(result.Replenishment.DeucedStatus,
                Is.EqualTo(DeucedMaintenanceStatus.ExistingPairPreserved));
        }

        [Test]
        public void FailedAttack_DiscardsPlayedCardsWithoutTouchingHandsAndSwitchesRoles()
        {
            Give(P1, C(CardRank.Ten), C(CardRank.Six));
            Give(P2, C(CardRank.Jack), C(CardRank.Seven));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ten));
            _manager.PlayDefendingCard(P2, C(CardRank.Jack));
            _manager.StopAttack(P1);

            AttackFinalizationResult result = _service.FinalizeAttack(_manager);

            Assert.That(result.Outcome, Is.EqualTo(AttackOutcome.Failed));
            Assert.That(result.NextAttacker, Is.EqualTo(P2));
            Assert.That(result.NextDefender, Is.EqualTo(P1));
            Assert.That(_state.DiscardPile,
                Is.EquivalentTo(new[] { C(CardRank.Ten), C(CardRank.Jack) }));
            Assert.That(_state.Player1.NormalCards, Is.EqualTo(new[] { C(CardRank.Six) }));
            Assert.That(_state.Player2.NormalCards, Is.EqualTo(new[] { C(CardRank.Seven) }));
            Assert.That(_state.TablePlayOrder, Is.Empty);
        }

        [Test]
        public void ComparisonResults_AreNotProcessedAgainByFinalization()
        {
            // King beats only the Seven, so the Ace returns before
            // finalization ever runs.
            DeucedPair pair = AddHandPair(1, C(CardRank.Seven), C(CardRank.Ace));
            Give(P2, C(CardRank.King));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingDeucedPair(P1, pair.Id);
            _manager.PlayDefendingCard(P2, C(CardRank.King));
            _manager.StopAttack(P1);

            _service.FinalizeAttack(_manager);

            Assert.That(_state.DiscardPile,
                Is.EquivalentTo(new[] { C(CardRank.Seven), C(CardRank.King) }));
            Assert.That(_state.Player2.NormalCards, Is.EqualTo(new[] { C(CardRank.Ace) }));
            Assert.That(_state.Player1.CardCount, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SuccessfulAttack_DefenderAlsoTakesCardsOfADecidedDeucedFight(bool pairAttacks)
        {
            // Either way the Ten and the Jack decide the fight and the Six returns to Player2.
            Card normal = C(pairAttacks ? CardRank.Jack : CardRank.Ten);
            Card stays = C(pairAttacks ? CardRank.Ten : CardRank.Jack);
            Card returns = C(CardRank.Six, CardSuit.Clubs);
            Card last = C(CardRank.Ten, CardSuit.Spades);
            DeucedPair pair = AddHandPair(1, stays, returns);
            Give(pairAttacks ? P2 : P1, normal);
            Give(P1, last);
            Give(P2, C(CardRank.Seven));
            _manager.BeginAttack(P1, P2);
            if (pairAttacks)
            {
                _manager.PlayAttackingDeucedPair(P1, pair.Id);
                _manager.PlayDefendingCard(P2, normal);
            }
            else
            {
                _manager.PlayAttackingCard(P1, normal);
                _manager.PlayDefendingDeucedPair(P2, pair.Id);
            }
            _manager.PlayAttackingCard(P1, last);
            _manager.DefenderCannotBeat(P2);

            _service.FinalizeAttack(_manager);

            Assert.That(_state.Player2.NormalCards, Is.EquivalentTo(
                new[] { C(CardRank.Seven), normal, stays, returns, last }));
            Assert.That(_state.Player1.CardCount, Is.Zero);
            Assert.That(_state.DiscardPile, Is.Empty);
        }

        [Test]
        public void SuccessfulFuzzyExit_DefenderTakesEveryHalfAsNormalCard()
        {
            DeucedPair attacking = AddHandPair(1, C(CardRank.Seven), C(CardRank.Eight));
            DeucedPair defending = AddHandPair(2, C(CardRank.Ten), C(CardRank.Jack));
            Give(P1, C(CardRank.Ten, CardSuit.Spades));
            Give(P2, C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            PlayFuzzy(attacking, defending);
            _manager.PlayAttackingCard(P1, C(CardRank.Ten, CardSuit.Spades));
            _manager.DefenderCannotBeat(P2);

            _service.FinalizeAttack(_manager);

            Assert.That(_state.Player1.CardCount, Is.Zero);
            Assert.That(_state.Player2.DeucedCards, Is.Empty);
            Assert.That(_state.Player2.NormalCards, Is.EquivalentTo(new[]
            {
                C(CardRank.Six), C(CardRank.Ten, CardSuit.Spades), attacking.FirstHalf,
                attacking.SecondHalf, defending.FirstHalf, defending.SecondHalf
            }));
            Assert.That(_state.TablePlayOrder, Is.Empty);
        }

        [Test]
        public void UnfinishedAttack_IsRejectedWithoutMutation()
        {
            DeucedPair attacking = AddHandPair(1, C(CardRank.Seven), C(CardRank.Eight));
            DeucedPair defending = AddHandPair(2, C(CardRank.Ten), C(CardRank.Jack));
            Give(P2, C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            Assert.Throws<InvalidOperationException>(() => _service.FinalizeAttack(_manager));
            PlayFuzzy(attacking, defending);
            _manager.StopAttack(P1);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.PendingAutoHandOfGod));

            Assert.Throws<InvalidOperationException>(() => _service.FinalizeAttack(_manager));

            Assert.That(_state.FuzzyPairs, Is.EquivalentTo(new[] { attacking, defending }));
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(2));
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(4));
            Assert.That(_state.DiscardPile, Is.Empty);
        }

        [Test]
        public void AutoHandOfGod_SuccessfulDefenceFinalizesAsFailedAttack()
        {
            DeucedPair attacking = AddHandPair(1, C(CardRank.Seven), C(CardRank.Eight));
            DeucedPair defending = AddHandPair(2, C(CardRank.Ten), C(CardRank.Jack));
            Give(P2, C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            PlayFuzzy(attacking, defending);
            _manager.StopAttack(P1);
            _rolls.Enqueue(6);
            _rolls.Enqueue(1);
            _manager.ExecuteAutoHandOfGod();

            AttackFinalizationResult result = _service.FinalizeAttack(_manager);

            Assert.That(result.Outcome, Is.EqualTo(AttackOutcome.Failed));
            Assert.That(result.NextAttacker, Is.EqualTo(P2));
            Assert.That(_state.DiscardPile, Is.EquivalentTo(
                new[] { C(CardRank.Eight), C(CardRank.Jack) }));
            Assert.That(_state.Player1.NormalCards,
                Is.EquivalentTo(new[] { C(CardRank.Seven), C(CardRank.Ten) }));
            Assert.That(_state.Player2.NormalCards, Is.EqualTo(new[] { C(CardRank.Six) }));
            Assert.That(_state.TablePlayOrder, Is.Empty);
        }

        [Test]
        public void AutoHandOfGod_FailedDefenceFinalizesAsSuccessfulAttack()
        {
            DeucedPair attacking = AddHandPair(1, C(CardRank.Seven), C(CardRank.Eight));
            DeucedPair defending = AddHandPair(2, C(CardRank.Six), C(CardRank.Ten));
            Give(P2, C(CardRank.Nine));
            _manager.BeginAttack(P1, P2);
            PlayFuzzy(attacking, defending);
            _manager.StopAttack(P1);
            _rolls.Enqueue(1);
            _rolls.Enqueue(6);
            _manager.ExecuteAutoHandOfGod();

            AttackFinalizationResult result = _service.FinalizeAttack(_manager);

            Assert.That(result.Outcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(result.NextAttacker, Is.EqualTo(P1));
            // HAND OF GOD already returned the Ten; the defender takes the rest.
            Assert.That(_state.Player1.CardCount, Is.Zero);
            Assert.That(_state.Player2.NormalCards, Is.EquivalentTo(new[]
            {
                C(CardRank.Nine), C(CardRank.Ten), C(CardRank.Six), C(CardRank.Seven), C(CardRank.Eight)
            }));
            Assert.That(_state.TablePlayOrder, Is.Empty);
            Assert.That(_state.DiscardPile, Is.Empty);
        }

        [Test]
        public void SuccessfulAttack_ReplenishesOnceAndRepeatedCallChangesNothing()
        {
            UseFullDeck();
            _manager.PlayAttackingCard(P1, C(CardRank.Ace));
            _manager.DefenderCannotBeat(P2);

            AttackFinalizationResult first = _service.FinalizeAttack(_manager);

            // One pair (2), then four for the attacker and two for the defender.
            Assert.That(first.Replenishment.AttackerNormalCardsDrawn, Is.EqualTo(4));
            Assert.That(first.Replenishment.DefenderNormalCardsDrawn, Is.EqualTo(2));
            Assert.That(_state.DrawPileCount, Is.EqualTo(19));
            Assert.That(_manager.AttackHistory, Is.Empty);
            AssertAllCardsAccountedFor();
            Card[] hand1 = _state.Player1.NormalCards.ToArray();
            Card[] hand2 = _state.Player2.NormalCards.ToArray();
            Card[] discard = _state.DiscardPile.ToArray();

            AttackFinalizationResult second = _service.FinalizeAttack(_manager);

            Assert.That(second, Is.SameAs(first));
            Assert.That(_state.DrawPileCount, Is.EqualTo(19));
            Assert.That(_state.Player1.NormalCards, Is.EqualTo(hand1));
            Assert.That(_state.Player2.NormalCards, Is.EqualTo(hand2));
            Assert.That(_state.DiscardPile, Is.EqualTo(discard));
            Assert.That(_state.TableDeucedPairs, Has.Count.EqualTo(1));
        }

        [Test]
        public void FailedAttack_PreviousAttackerReplenishesFirst()
        {
            UseFullDeck();
            _manager.PlayAttackingCard(P1, C(CardRank.Six));
            _manager.PlayDefendingCard(P2, C(CardRank.Seven));
            _manager.StopAttack(P1);

            _service.FinalizeAttack(_manager);

            // Diamonds are next: 6 and 7 form the pair, 8 to Jack go to Player1.
            Assert.That(_state.Player1.NormalCards, Is.EqualTo(new[]
            {
                C(CardRank.Ace), C(CardRank.Eight, CardSuit.Diamonds),
                C(CardRank.Nine, CardSuit.Diamonds), C(CardRank.Ten, CardSuit.Diamonds),
                C(CardRank.Jack, CardSuit.Diamonds)
            }));
            Assert.That(_state.DrawPileCount, Is.EqualTo(17));
            AssertAllCardsAccountedFor();
        }

        [Test]
        public void MismatchedGameState_IsRejected()
        {
            var other = new AttackFinalizationService(new ReplenishmentManager(new GameState()));
            Assert.Throws<ArgumentException>(() => other.FinalizeAttack(_manager));
        }

        // Plays seeded random games until one of the players wins.
        [Test]
        public void RandomGames_KeepAll36CardsAndAlwaysProduceAWinner()
        {
            var wins = new Dictionary<PlayerId, int> { [P1] = 0, [P2] = 0 };
            int fuzzyDefences = 0, autoResolutions = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                var random = new Random(seed);
                Func<int> rollD6 = () => random.Next(1, 7);
                UseState(new GameSetupManager(new DeckManager(seed), rollD6)
                    .CreateNewGame().GameState);
                _manager = new AttackManager(_state, new CardComparisonEngine(),
                    new ComparisonResultApplier(), rollD6);

                PlayerId attacker = P1, defender = P2;
                int rounds = 0;
                while (!_state.IsGameOver)
                {
                    Assert.That(++rounds, Is.LessThan(500), $"Seed {seed} did not finish.");
                    _manager.BeginAttack(attacker, defender);
                    while (_manager.Phase != AttackPhase.Ended)
                    {
                        if (_manager.Phase == AttackPhase.PendingAutoHandOfGod)
                        {
                            _manager.ExecuteAutoHandOfGod();
                            autoResolutions++;
                            continue;
                        }

                        bool attacking = _manager.Phase == AttackPhase.AwaitingAttackerPlay;
                        if (attacking)
                            PlayRandomAttack(attacker, random);
                        else if (PlayRandomDefence(defender))
                            fuzzyDefences++;
                    }

                    AttackFinalizationResult result = _service.FinalizeAttack(_manager);
                    attacker = result.NextAttacker;
                    defender = result.NextDefender;
                    Assert.That(_state.TableNormalCards, Is.Empty, $"Seed {seed}");
                    AssertAllCardsAccountedFor();
                }

                PlayerId winner = _state.Winner.Value;
                wins[winner]++;
                Assert.That(_state.IsDrawPileEmpty, Is.True);
                Assert.That(_state.GetPlayerCardCountIncludingTableDeucedParticipation(winner),
                    Is.Zero);
            }

            Assert.That(wins.Values, Has.All.GreaterThan(0));

            Assert.That(fuzzyDefences, Is.GreaterThan(0));
            Assert.That(autoResolutions, Is.GreaterThan(0));
        }

        private void PlayRandomAttack(PlayerId attacker, Random random)
        {
            PlayerState player = _state.GetPlayer(attacker);
            bool mayStop = _manager.AttackHistory.Count > 0;
            if (!mayStop || random.Next(4) != 0)
            {
                foreach (DeucedPair pair in
                    player.DeucedCards.Concat(_state.TableDeucedPairs).ToList())
                    if (_manager.TryPlayAttackingDeucedPair(attacker, pair.Id).Succeeded)
                        return;
                foreach (Card card in player.NormalCards.ToList())
                    if (_manager.TryPlayAttackingCard(attacker, card).Succeeded)
                        return;
            }

            _manager.StopAttack(attacker);
        }

        // Returns true when the defence creates a FUZZY STATE.
        private bool PlayRandomDefence(PlayerId defender)
        {
            PlayerState player = _state.GetPlayer(defender);
            foreach (DeucedPair pair in player.DeucedCards.ToList())
            {
                ComparisonResult result = _manager.PlayDefendingDeucedPair(defender, pair.Id);
                if (result.IsValidDefence)
                    return result.CreatesFuzzyState;
            }

            foreach (Card card in player.NormalCards.ToList())
                if (_manager.PlayDefendingCard(defender, card).IsValidDefence)
                    return false;

            foreach (DeucedPair pair in _state.TableDeucedPairs.ToList())
            {
                if (_state.FuzzyPairs.Contains(pair) ||
                    ReferenceEquals(pair, _manager.LatestAttackingPair))
                    continue;
                ComparisonResult result = _manager.PlayDefendingTableDeucedPair(defender, pair.Id);
                if (result.IsValidDefence)
                    return result.CreatesFuzzyState;
            }

            if (player.NormalCardCount == 0 ||
                !_manager.AttemptHex(defender, player.NormalCards[0]).Attempted)
                _manager.DefenderCannotBeat(defender);
            return false;
        }
    }
}
