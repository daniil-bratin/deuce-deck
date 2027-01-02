using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    /// <summary>Attacks with several cards of the same rank at once.</summary>
    public class GroupAttackTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private static readonly Card NineOfHearts = C(CardRank.Nine);
        private static readonly Card NineOfSpades = C(CardRank.Nine, CardSuit.Spades);
        private static readonly Card JackOfHearts = C(CardRank.Jack);
        private static readonly Card QueenOfSpades = C(CardRank.Queen, CardSuit.Spades);
        private static readonly Card SixOfClubs = C(CardRank.Six, CardSuit.Clubs);

        private GameState _state;
        private AttackManager _manager;
        private Queue<int> _rolls;

        [SetUp]
        public void SetUp()
        {
            _state = new GameState();
            _rolls = new Queue<int>();
            _manager = new AttackManager(
                _state, new CardComparisonEngine(), new ComparisonResultApplier(), _rolls.Dequeue);
        }

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        private void Begin(Card[] attacker, params Card[] defender)
        {
            foreach (Card card in attacker)
                _state.Player1.AddCard(card);
            foreach (Card card in defender)
                _state.Player2.AddCard(card);
            _manager.BeginAttack(P1, P2);
        }

        private void AttackWithNines(params Card[] defender)
        {
            Begin(new[] { NineOfHearts, NineOfSpades, C(CardRank.King, CardSuit.Clubs) }, defender);
            _manager.PlayAttackingCards(P1, new[] { NineOfHearts, NineOfSpades });
        }

        [Test]
        public void DefenderMustBeatEveryCardBeforeTheAttackerMovesAgain()
        {
            AttackWithNines(JackOfHearts, QueenOfSpades, SixOfClubs);
            Assert.That(_manager.UnbeatenCards, Is.EqualTo(new[] { NineOfHearts, NineOfSpades }));

            // In any order.
            _manager.SelectAttackToBeat(NineOfSpades);
            Assert.That(_manager.PlayDefendingCard(P2, QueenOfSpades).IsValidDefence, Is.True);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingDefenderPlay));
            Assert.That(_manager.UnbeatenCards, Is.EqualTo(new[] { NineOfHearts }));

            Assert.That(_manager.PlayDefendingCard(P2, JackOfHearts).IsValidDefence, Is.True);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_manager.UnbeatenCards, Is.Empty);
        }

        [Test]
        public void GroupThatBreaksARule_IsRejectedWithoutMutation()
        {
            Card nineOfClubs = C(CardRank.Nine, CardSuit.Clubs), king = C(CardRank.King);
            Begin(new[] { NineOfHearts, NineOfSpades, nineOfClubs, king }, JackOfHearts, SixOfClubs);

            foreach (Card[] cards in new[]
            {
                new[] { NineOfHearts, king }, // Different ranks.
                new[] { NineOfHearts, NineOfHearts },
                new[] { NineOfHearts, C(CardRank.Nine, CardSuit.Diamonds) }, // Not in hand.
                new[] { NineOfHearts, NineOfSpades, nineOfClubs }, // The defender has two cards.
                new Card[0]
            })
                Assert.That(_manager.TryPlayAttackingCards(P1, cards).Succeeded, Is.False);

            Assert.That(_state.Player1.CardCount, Is.EqualTo(4));
            Assert.That(_state.TablePlayOrder, Is.Empty);
            Assert.That(_manager.AttackHistory, Is.Empty);
            Assert.That(_manager.GetLegalMoves().Count(m => m.Type == GameMoveType.AttackWithCards),
                Is.EqualTo(3)); // Every two of the three nines.
        }

        [Test]
        public void LaterGroup_MustMatchARankOnTheTable()
        {
            Card jackOfClubs = C(CardRank.Jack, CardSuit.Clubs), jackOfSpades = C(CardRank.Jack, CardSuit.Spades);
            Card sevenOfClubs = C(CardRank.Seven, CardSuit.Clubs), sevenOfSpades = C(CardRank.Seven, CardSuit.Spades);
            Begin(new[] { NineOfHearts, jackOfClubs, jackOfSpades, sevenOfClubs, sevenOfSpades },
                JackOfHearts, SixOfClubs, QueenOfSpades);
            _manager.PlayAttackingCard(P1, NineOfHearts);
            _manager.PlayDefendingCard(P2, JackOfHearts);

            Assert.That(_manager.TryPlayAttackingCards(P1, new[] { sevenOfClubs, sevenOfSpades }).Succeeded, Is.False);
            Assert.That(_manager.TryPlayAttackingCards(P1, new[] { jackOfClubs, jackOfSpades }).Succeeded, Is.True);
        }

        [Test]
        public void EachDefenceNamesItsTarget_AndHexIsOnlyForWhatCannotBeBeaten()
        {
            AttackWithNines(JackOfHearts, SixOfClubs);

            Assert.That(_manager.GetLegalMoves(), Is.EquivalentTo(new[]
            {
                GameMove.DefendWithCard(P2, JackOfHearts, NineOfHearts),
                GameMove.Hex(P2, JackOfHearts, NineOfSpades),
                GameMove.Hex(P2, SixOfClubs, NineOfSpades),
                GameMove.TakeCards(P2)
            }));

            // With one card left to beat there is nothing to choose.
            _manager.PlayDefendingCard(P2, JackOfHearts);
            Assert.That(_manager.GetLegalMoves(), Is.EquivalentTo(new[]
            {
                GameMove.Hex(P2, SixOfClubs), GameMove.TakeCards(P2)
            }));
        }

        [Test]
        public void CardsCanBeTakenWhileEveryAttackCanBeBeaten()
        {
            AttackWithNines(JackOfHearts, QueenOfSpades);
            Assert.That(_manager.GetLegalMoves(), Does.Contain(GameMove.TakeCards(P2)));

            // Also after beating only one of them.
            _manager.PlayDefendingCard(P2, JackOfHearts);
            Assert.That(_manager.GetLegalMoves(), Does.Contain(GameMove.TakeCards(P2)));
            _manager.TakeCards(P2);

            new AttackFinalizationService(new ReplenishmentManager(_state)).FinalizeAttack(_manager);
            Assert.That(_state.Player2.NormalCards, Is.EquivalentTo(
                new[] { QueenOfSpades, JackOfHearts, NineOfHearts, NineOfSpades }));
        }

        [Test]
        public void DefenderWhoFailsAgainstOneCard_TakesAllOfThem()
        {
            AttackWithNines(JackOfHearts, SixOfClubs);
            _manager.PlayDefendingCard(P2, JackOfHearts);
            _manager.TakeCards(P2);

            new AttackFinalizationService(new ReplenishmentManager(_state)).FinalizeAttack(_manager);

            Assert.That(_state.Player2.NormalCards, Is.EquivalentTo(
                new[] { SixOfClubs, JackOfHearts, NineOfHearts, NineOfSpades }));
        }

        [TestCase(6, AttackPhase.AwaitingDefenderPlay)]
        [TestCase(1, AttackPhase.Ended)]
        public void Hex_SettlesOnlyItsTargetUnlessItFails(int roll, AttackPhase phaseAfter)
        {
            AttackWithNines(JackOfHearts, SixOfClubs);
            _rolls.Enqueue(roll);
            _manager.SelectAttackToBeat(NineOfSpades);

            _manager.AttemptHex(P2, SixOfClubs); // Needs 6.

            Assert.That(_manager.Phase, Is.EqualTo(phaseAfter));
            if (phaseAfter == AttackPhase.AwaitingDefenderPlay)
                Assert.That(_manager.UnbeatenCards, Is.EqualTo(new[] { NineOfHearts }));
            else
                Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
        }

        [Test]
        public void DeucedDefence_BeatsOneCardOfTheGroup()
        {
            var pair = new DeucedPair(1, C(CardRank.Ten), P1, C(CardRank.Ten, CardSuit.Spades), P2);
            _state.AddDeucedPairToBothHands(pair);
            AttackWithNines(SixOfClubs);

            Assert.That(_manager.GetLegalMoves().Where(m => m.PairId.HasValue), Is.EquivalentTo(new[]
            {
                GameMove.DefendWithPair(P2, 1, NineOfHearts), GameMove.DefendWithPair(P2, 1, NineOfSpades)
            }));
            _manager.SelectAttackToBeat(NineOfSpades);
            _manager.PlayDefendingDeucedPair(P2, 1);

            Assert.That(_manager.UnbeatenCards, Is.EqualTo(new[] { NineOfHearts }));
            Assert.That(_state.TableNormalCards, Does.Contain(pair.SecondHalf));
            Assert.That(_state.Player1.NormalCards, Does.Contain(pair.FirstHalf));
        }

        [Test]
        public void AttackerWhoPlaysTheLastCardsTogether_Wins()
        {
            Begin(new[] { NineOfHearts, NineOfSpades }, JackOfHearts, SixOfClubs, QueenOfSpades);
            _manager.PlayAttackingCards(P1, new[] { NineOfHearts, NineOfSpades });
            _manager.PlayDefendingCard(P2, JackOfHearts);
            _manager.PlayDefendingCard(P2, QueenOfSpades);
            _manager.StopAttack(P1);

            AttackFinalizationResult result = new AttackFinalizationService(
                new ReplenishmentManager(_state)).FinalizeAttack(_manager);

            Assert.That(result.Winner, Is.EqualTo(P1));
        }
    }
}
