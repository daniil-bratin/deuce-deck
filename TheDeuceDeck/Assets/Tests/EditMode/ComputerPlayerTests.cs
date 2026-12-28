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

        // Unshuffled deck: Player1 holds 6-9 of hearts, Player2 10-K of hearts,
        // pair 1 is A hearts / 7 diamonds, pair 2 is 6 / 8 of diamonds.
        private static GameSession Unshuffled(params int[] rollsAfterSetup)
        {
            var rolls = new Queue<int>(new[] { 6, 1 }.Concat(rollsAfterSetup));
            return new GameSession(new DeckManager(upperBound => upperBound - 1), rolls.Dequeue);
        }

        [Test]
        public void OpensWithItsLowestCard()
        {
            Assert.That(ComputerPlayer.ChooseMove(Unshuffled()),
                Is.EqualTo(GameMove.AttackWithCard(P1, C(CardRank.Six))));
        }

        [Test]
        public void DefendsWithTheLowestCardThatBeatsTheAttack()
        {
            GameSession session = Unshuffled();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));

            Assert.That(ComputerPlayer.ChooseMove(session),
                Is.EqualTo(GameMove.DefendWithCard(P2, C(CardRank.Ten))));
        }

        [Test]
        public void UsesTheEasiestHexWhenNothingBeatsTheAttack()
        {
            GameSession session = Unshuffled();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            session.Play(GameMove.DefendWithPair(P2, 1));
            session.Play(GameMove.StopAttack(P1));
            // Player1 holds 6-8 of hearts and 9-10 of diamonds.
            session.Play(GameMove.AttackWithCard(P2, C(CardRank.King)));

            Assert.That(ComputerPlayer.ChooseMove(session),
                Is.EqualTo(GameMove.Hex(P1, C(CardRank.Eight))));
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
