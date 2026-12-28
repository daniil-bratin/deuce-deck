using System;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    // A new GameState has an empty draw pile, so these start in the endgame.
    public class VictoryTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private GameState _state;
        private int _roll;
        private AttackManager _manager;

        [SetUp]
        public void SetUp()
        {
            _roll = 1;
            UseState(new GameState());
        }

        private void UseState(GameState state)
        {
            _state = state;
            _manager = new AttackManager(_state, new CardComparisonEngine(),
                new ComparisonResultApplier(), () => _roll);
        }

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        private DeucedPair AddHandPair(int id, CardRank first, CardRank second)
        {
            var pair = new DeucedPair(
                id, C(first, CardSuit.Clubs), P1, C(second, CardSuit.Spades), P2);
            _state.AddDeucedPairToBothHands(pair);
            return pair;
        }

        private AttackFinalizationResult FinalizeCurrentAttack() =>
            new AttackFinalizationService(new ReplenishmentManager(_state)).FinalizeAttack(_manager);

        private void AssertWinner(AttackFinalizationResult result, PlayerId? expected)
        {
            Assert.That(result.Winner, Is.EqualTo(expected));
            Assert.That(_state.Winner, Is.EqualTo(expected));
            Assert.That(_state.IsGameOver, Is.EqualTo(expected.HasValue));
        }

        [Test]
        public void AttackerWinsWhenLastCardIsNotBeaten()
        {
            _state.Player1.AddCard(C(CardRank.Ace));
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ace));
            _manager.DefenderCannotBeat(P2);

            AssertWinner(FinalizeCurrentAttack(), P1);
            Assert.Throws<InvalidOperationException>(() => _manager.BeginAttack(P1, P2));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AttackerWinsWithLastCardEvenWhenBeaten(bool defenderKeepsCard)
        {
            _state.Player1.AddCard(C(CardRank.Ten));
            _state.Player2.AddCard(C(CardRank.Jack));
            if (defenderKeepsCard)
                _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ten));
            _manager.PlayDefendingCard(P2, C(CardRank.Jack));
            if (defenderKeepsCard)
                _manager.StopAttack(P1);

            AssertWinner(FinalizeCurrentAttack(), P1);
        }

        [Test]
        public void DefenderWinsByBeatingWithLastCardWhileAttackerHasCards()
        {
            _state.Player1.AddCard(C(CardRank.Ten));
            _state.Player1.AddCard(C(CardRank.Six));
            _state.Player2.AddCard(C(CardRank.Jack));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ten));
            _manager.PlayDefendingCard(P2, C(CardRank.Jack));

            AssertWinner(FinalizeCurrentAttack(), P2);
        }

        [Test]
        public void GameContinuesWhileBothPlayersHaveCards()
        {
            _state.Player1.AddCard(C(CardRank.Ace));
            _state.Player1.AddCard(C(CardRank.Seven));
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ace));
            _manager.DefenderCannotBeat(P2);

            AssertWinner(FinalizeCurrentAttack(), null);
            Assert.DoesNotThrow(() => _manager.BeginAttack(P1, P2));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LinkedPairCountsAsACardAndPreventsVictory(bool pairOnTable)
        {
            DeucedPair pair = AddHandPair(1, CardRank.Seven, CardRank.Eight);
            if (pairOnTable)
                _state.PlayDeucedPair(pair.Id);
            _state.Player1.AddCard(C(CardRank.Ace));
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ace));
            _manager.DefenderCannotBeat(P2);

            AssertWinner(FinalizeCurrentAttack(), null);

            // The attacker's only remaining card is the pair, and it is playable.
            _manager.BeginAttack(P1, P2);
            Assert.That(_manager.TryPlayAttackingDeucedPair(P1, pair.Id).Succeeded, Is.True);
        }

        [Test]
        public void NoWinnerWhileDrawPileHasCards()
        {
            var state = new GameState();
            new DeckManager(1).InitializeDeck(state);
            UseState(state);
            _state.TryDrawTopCard(out Card attack);
            _state.Player1.AddCard(attack);
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, attack);
            _manager.DefenderCannotBeat(P2);

            AssertWinner(FinalizeCurrentAttack(), null);
        }

        [Test]
        public void VictoryIsCheckedAfterTheLastCardsAreDrawn()
        {
            // One card remains. The attacker, who played their last card, draws
            // it first; the defender is left with nothing and wins.
            var state = new GameState();
            new DeckManager(upperBound => upperBound - 1).InitializeDeck(state);
            UseState(state);
            while (_state.DrawPileCount > 1)
            {
                _state.TryDrawTopCard(out Card card);
                if (card.Equals(C(CardRank.Ten)))
                    _state.Player1.AddCard(card);
                else if (card.Equals(C(CardRank.Jack)))
                    _state.Player2.AddCard(card);
                else
                    _state.AddToDiscardPile(card);
            }

            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ten));
            _manager.PlayDefendingCard(P2, C(CardRank.Jack));

            AssertWinner(FinalizeCurrentAttack(), P2);
            Assert.That(_state.Player1.NormalCards.Single(),
                Is.EqualTo(C(CardRank.Ace, CardSuit.Spades)));
        }

        [Test]
        public void RepeatedFinalization_KeepsTheSameWinner()
        {
            _state.Player1.AddCard(C(CardRank.Ace));
            _state.Player2.AddCard(C(CardRank.Six));
            _manager.BeginAttack(P1, P2);
            _manager.PlayAttackingCard(P1, C(CardRank.Ace));
            _manager.DefenderCannotBeat(P2);
            var service = new AttackFinalizationService(new ReplenishmentManager(_state));

            AttackFinalizationResult first = service.FinalizeAttack(_manager);

            Assert.That(service.FinalizeAttack(_manager), Is.SameAs(first));
            Assert.That(_state.Winner, Is.EqualTo(P1));
        }
    }
}
