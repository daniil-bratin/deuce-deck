using System;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class TableDeucedAttackTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private GameState _state;
        private AttackManager _manager;

        [SetUp]
        public void SetUp()
        {
            UseState(new GameState());
        }

        private void UseState(GameState state)
        {
            _state = state;
            _manager = new AttackManager(
                _state, new CardComparisonEngine(), new ComparisonResultApplier(), () => 1);
        }

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        private DeucedPair AddTablePair(
            int id, CardRank first, CardRank second, CardSuit secondSuit = CardSuit.Spades)
        {
            var pair = new DeucedPair(
                id, C(first, CardSuit.Clubs), P1, C(second, secondSuit), P2);
            _state.AddDeucedPairToBothHands(pair);
            _state.PlayDeucedPair(id);
            return pair;
        }

        [Test]
        public void InitialSetup_AttackerCanOpenWithEitherTablePair([Values(0, 1)] int pairIndex)
        {
            int roll = 7;
            UseState(new GameSetupManager(new DeckManager(1), () => --roll)
                .CreateNewGame().GameState);
            DeucedPair pair = _state.TableDeucedPairs[pairIndex];
            _manager.BeginAttack(P1, P2);

            AttackPlayResult result = _manager.TryPlayAttackingDeucedPair(P1, pair.Id);

            Assert.That(result.Succeeded, Is.True, result.Reason);
            Assert.That(_manager.LatestAttackingPair, Is.SameAs(pair));
            Assert.That(_state.TableDeucedPairs, Has.Count.EqualTo(2));
            Assert.That(_state.TablePlayOrder.Last().Pair, Is.SameAs(pair));
            Assert.That(_manager.AttackHistory.Select(entry => entry.Card),
                Is.EqualTo(new[] { pair.FirstHalf, pair.SecondHalf }));
            Assert.That(_manager.AttackHistory.All(entry =>
                entry.WasAttackingPlay && entry.PlayedBy == P1), Is.True);
        }

        [Test]
        public void TablePairAgainstTablePair_CreatesFuzzyState()
        {
            DeucedPair attacking = AddTablePair(1, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddTablePair(2, CardRank.Ten, CardRank.Jack);
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingDeucedPair(P1, attacking.Id);

            ComparisonResult result = _manager.PlayDefendingTableDeucedPair(P2, defending.Id);

            Assert.That(result.CreatesFuzzyState, Is.True);
            Assert.That(_state.FuzzyPairs, Is.EquivalentTo(new[] { attacking, defending }));
        }

        [Test]
        public void FollowUpTablePair_MustMatchPlayedRankAndNotBeFuzzy()
        {
            DeucedPair attacking = AddTablePair(1, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddTablePair(2, CardRank.Ten, CardRank.Jack);
            DeucedPair unrelated = AddTablePair(3, CardRank.Queen, CardRank.King);
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingDeucedPair(P1, attacking.Id);
            _manager.PlayDefendingTableDeucedPair(P2, defending.Id);
            TablePlayEntry[] order = _state.TablePlayOrder.ToArray();

            Assert.That(_manager.TryPlayAttackingDeucedPair(P1, unrelated.Id).Succeeded, Is.False);
            Assert.That(_manager.TryPlayAttackingDeucedPair(P1, attacking.Id).Succeeded, Is.False);

            Assert.That(_state.TablePlayOrder, Is.EqualTo(order));
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(4));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
        }

        [Test]
        public void AttackingPairCannotDefendAgainstItself()
        {
            // The King half would beat the Six half of the same pair.
            DeucedPair attacking = AddTablePair(1, CardRank.Six, CardRank.King, CardSuit.Clubs);
            AddTablePair(2, CardRank.Six, CardRank.Six);
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingDeucedPair(P1, attacking.Id);
            TablePlayEntry[] order = _state.TablePlayOrder.ToArray();

            Assert.Throws<InvalidOperationException>(() =>
                _manager.PlayDefendingTableDeucedPair(P2, attacking.Id));

            Assert.That(_state.TablePlayOrder, Is.EqualTo(order));
            Assert.That(_state.IsFuzzyState, Is.False);
            Assert.DoesNotThrow(() => _manager.DefenderCannotBeat(P2));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
        }

        [Test]
        public void DefenderCannotBeat_IsRejectedWhenTablePairCanDefend()
        {
            AddTablePair(1, CardRank.King, CardRank.Ace);
            _state.Player1.AddCard(C(CardRank.Ten, CardSuit.Clubs));
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ten, CardSuit.Clubs));

            Assert.Throws<InvalidOperationException>(() => _manager.DefenderCannotBeat(P2));

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingDefenderPlay));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
        }

        [Test]
        public void UnbeatenTablePair_IsTakenByTheDefenderAsTwoNormalCards()
        {
            DeucedPair attacking = AddTablePair(1, CardRank.King, CardRank.Ace);
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingDeucedPair(P1, attacking.Id);
            _manager.DefenderCannotBeat(P2);

            new AttackFinalizationService(new ReplenishmentManager(_state)).FinalizeAttack(_manager);

            Assert.That(_state.TableDeucedPairs, Is.Empty);
            Assert.That(_state.Player1.NormalCards, Is.Empty);
            Assert.That(_state.Player2.NormalCards,
                Is.EquivalentTo(new[] { C(CardRank.Six), attacking.FirstHalf, attacking.SecondHalf }));
        }
    }
}
