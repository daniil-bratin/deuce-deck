using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.AI;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.Tests.EditMode
{
    public class ComputerPlayerTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        // See TestDecks.Stacked for the cards.
        private static GameSession Stacked(params int[] rollsAfterSetup)
        {
            var rolls = new Queue<int>(new[] { 6, 1 }.Concat(rollsAfterSetup));
            return new GameSession(TestDecks.Stacked(), rolls.Dequeue);
        }

        [Test]
        public void OpensWithItsLowestCard()
        {
            Assert.That(ComputerPlayer.ChooseMove(Stacked()),
                Is.EqualTo(GameMove.AttackWithCard(P1, C(CardRank.Six))));
        }

        [Test]
        public void DefendsWithTheLowestCardThatBeatsTheAttack()
        {
            GameSession session = Stacked();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));

            Assert.That(ComputerPlayer.ChooseMove(session),
                Is.EqualTo(GameMove.DefendWithCard(P2, C(CardRank.Ten))));
        }

        [Test]
        public void UsesTheEasiestHexWhenNothingBeatsTheAttack()
        {
            GameSession session = Stacked();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            session.Play(GameMove.DefendWithPair(P2, 1));
            session.Play(GameMove.StopAttack(P1));
            // Player1 holds 6 and 7 of hearts and J of diamonds. The Jack needs 5
            // even in another suit; the Seven needs 6.
            session.Play(GameMove.AttackWithCard(P2, C(CardRank.King)));

            Assert.That(ComputerPlayer.ChooseMove(session),
                Is.EqualTo(GameMove.Hex(P1, C(CardRank.Jack, CardSuit.Diamonds))));
        }

        [Test]
        public void ChoosesOnlyLegalMovesAndBeatsRandomPlay()
        {
            const int games = 200;
            int wins = 0;
            for (int i = 0; i < games; i++)
            {
                GameSession session = GameSession.CreateNew(i / 2);
                var random = new Random(i);
                PlayerId computer = i % 2 == 0 ? P1 : P2; // Each deal is played from both sides.
                int moves = 0;
                while (!session.IsGameOver)
                {
                    Assert.That(++moves, Is.LessThan(5000), $"Game {i} did not finish.");
                    session.Play(session.ActivePlayer == computer
                        ? ComputerPlayer.ChooseMove(session)
                        : session.LegalMoves[random.Next(session.LegalMoves.Count)]);
                }
                if (session.Winner == computer)
                    wins++;
            }

            Assert.That(wins, Is.GreaterThan(games * 7 / 10));
        }

        [Test]
        public void TwoComputersAlwaysFinishAGame()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                GameSession session = GameSession.CreateNew(seed);
                int moves = 0;
                while (!session.IsGameOver)
                {
                    Assert.That(++moves, Is.LessThan(5000), $"Seed {seed} did not finish.");
                    session.Play(ComputerPlayer.ChooseMove(session));
                }
            }
        }
    }
}
