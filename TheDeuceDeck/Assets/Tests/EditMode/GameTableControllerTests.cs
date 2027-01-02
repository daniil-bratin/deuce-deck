using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.UI;

namespace TheDeucesDeck.Tests.EditMode
{
    public class GameTableControllerTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        // See TestDecks.Stacked for the cards.
        private static GameTableController Stacked(params int[] rollsAfterSetup)
        {
            GameTableController controller = StackedHidden(rollsAfterSetup);
            controller.Press(TableAction.Ready);
            controller.ToggleHands();
            return controller;
        }

        private static GameTableController StackedHidden(params int[] rollsAfterSetup)
        {
            var rolls = new Queue<int>(new[] { 6, 1 }.Concat(rollsAfterSetup));
            var controller = new GameTableController(_ => new GameSession(
                TestDecks.Stacked(), rolls.Dequeue));
            controller.Press(TableAction.TwoPlayers);
            return controller;
        }

        [Test]
        public void ClickingCards_PlaysAttackAndDefence()
        {
            GameTableController controller = Stacked();
            int changes = 0;
            controller.Changed += () => changes++;
            Assert.That(controller.Display.Status, Is.EqualTo("Player 1's turn: attack"));

            controller.ClickCard(C(CardRank.Nine));
            Assert.That(controller.Display.Status, Is.EqualTo("Player 2's turn: defend"));
            Assert.That(controller.Display.ActivePlayer, Is.EqualTo(P2));
            controller.ClickCard(C(CardRank.Ten));

            Assert.That(changes, Is.EqualTo(2));
            Assert.That(controller.Display.Table.Plays, Has.Count.EqualTo(2));
            Assert.That(controller.Display.Log.Skip(2), Is.EqualTo(new[]
            {
                "Player 1 attacks with 9 of hearts", "Player 2 defends with 10 of hearts"
            }));
            Assert.That(controller.Display.Actions, Does.Contain(TableAction.Beaten));
        }

        [Test]
        public void ClicksThatAreNotAllowed_AreIgnored()
        {
            GameTableController controller = Stacked();
            TableDisplay before = controller.Display;

            controller.ClickCard(C(CardRank.King));
            controller.ClickCard(C(CardRank.Ace, CardSuit.Spades));
            controller.ClickPair(99);
            controller.Press(TableAction.Beaten);
            controller.Press(TableAction.Continue);

            Assert.That(controller.Display, Is.SameAs(before));
        }

        [Test]
        public void Beaten_ClearsTheTableAndContinueStartsTheNextTurn()
        {
            GameTableController controller = Stacked();
            controller.ClickCard(C(CardRank.Nine));
            controller.ClickCard(C(CardRank.Ten));

            controller.Press(TableAction.Beaten);

            TableDisplay finished = controller.Display;
            Assert.That(finished.Status, Is.EqualTo("Attack beaten by Player 2"));
            Assert.That(finished.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            Assert.That(finished.Table.Plays, Is.Empty);
            Assert.That(finished.Table.GetHand(P1).Count, Is.EqualTo(2)); // Nobody has drawn yet.
            Assert.That(finished.Table.DiscardPile,
                Is.EquivalentTo(new[] { C(CardRank.Nine), C(CardRank.Ten) }));
            Assert.That(finished.PlayableCards, Is.Empty);
            Assert.That(finished.PlayablePairs, Is.Empty);
            Assert.That(finished.Log.Last(), Is.EqualTo("Attack beaten by Player 2"));

            controller.Press(TableAction.Continue);

            Assert.That(controller.Display.Status, Is.EqualTo("Player 2's turn: attack"));
            Assert.That(controller.Display.Table.Plays, Is.Empty);
            Assert.That(controller.Display.Table.GetHand(P1).Count, Is.EqualTo(3));
            Assert.That(controller.Display.Table.DiscardPile.Count, Is.EqualTo(2));
            Assert.That(controller.Display.Log.Last(), Is.EqualTo("Round 2: Player 2 attacks"));
        }

        [Test]
        public void DiscardPile_StaysTheSameUntilBeaten()
        {
            GameTableController controller = Stacked();
            controller.ClickCard(C(CardRank.Nine));
            controller.ClickPair(1); // The ace half stays on the table as a normal card.
            Assert.That(controller.Display.Table.DiscardPile, Is.Empty);
            Assert.That(controller.Display.Table.Plays, Has.Count.EqualTo(2));

            controller.Press(TableAction.Beaten);
            Assert.That(controller.Display.Table.DiscardPile,
                Is.EquivalentTo(new[] { C(CardRank.Nine), C(CardRank.Ace) }));
        }

        [Test]
        public void TakingCards_PutsThemInTheHandBeforeContinue()
        {
            GameTableController controller = Stacked();
            controller.ClickCard(C(CardRank.Nine));
            controller.ClickPair(1);
            controller.Press(TableAction.Beaten);
            controller.Press(TableAction.Continue);
            controller.ClickCard(C(CardRank.Jack));
            TableSnapshot before = controller.Display.Table;

            controller.Press(TableAction.TakeCards);

            TableSnapshot taken = controller.Display.Table;
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            Assert.That(taken.Plays, Is.Empty);
            Assert.That(taken.GetHand(P1),
                Is.EquivalentTo(before.GetHand(P1).Append(C(CardRank.Jack))));
            Assert.That(taken.GetHand(P2), Is.EqualTo(before.GetHand(P2)));
            Assert.That(taken.DrawPileCount, Is.EqualTo(before.DrawPileCount)); // Nobody has drawn yet.

            controller.Press(TableAction.Continue);
            Assert.That(controller.Display.Status, Is.EqualTo("Player 2's turn: attack"));
        }

        [Test]
        public void TakeCards_IsOfferedOnEveryDefenceEvenWhenTheAttackCanBeBeaten()
        {
            GameTableController controller = Stacked();
            Assert.That(controller.Display.Actions, Has.No.Member(TableAction.TakeCards));
            controller.ClickCard(C(CardRank.Nine));
            Assert.That(controller.Display.PlayableCards, Does.Contain(C(CardRank.Ten)));
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.TakeCards }));

            controller.Press(TableAction.TakeCards);

            Assert.That(controller.Display.Status, Is.EqualTo("Attack succeeded: Player 2 takes the cards"));
            Assert.That(controller.Display.Log, Does.Contain("Player 2 stops defending"));
            Assert.That(controller.Display.Table.GetHand(P2), Does.Contain(C(CardRank.Nine)));
            controller.Press(TableAction.Continue);
            Assert.That(controller.Display.Status, Is.EqualTo("Player 1's turn: attack"));
        }

        // Follows the discard pile through whole games with every way to end an attack.
        [Test]
        public void DiscardPile_NeverChangesDuringAnAttack()
        {
            int endedByLastCard = 0, cleared = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                var random = new Random(seed);
                var controller = new GameTableController(_ => GameSession.CreateNew(seed));
                controller.Press(TableAction.TwoPlayers);
                controller.ToggleHands();
                while (controller.Display.Screen != TableScreen.Won)
                {
                    TableDisplay before = controller.Display;
                    bool isLastCard = !before.ActivePlayer.HasValue &&
                        before.Actions.Contains(TableAction.Beaten);
                    var choices = new List<Action>();
                    foreach (Card card in before.PlayableCards)
                        choices.Add(() => controller.ClickCard(card));
                    foreach (int pair in before.PlayablePairs)
                        choices.Add(() => controller.ClickPair(pair));
                    foreach (TableAction action in before.Actions)
                        choices.Add(() => controller.Press(action));
                    choices[random.Next(choices.Count)]();

                    TableSnapshot now = controller.Display.Table;
                    if (now.Plays.Count == 0)
                    {
                        // Clearing an attack neither loses nor repeats a card.
                        Card[] all = now.GetHand(P1).Concat(now.GetHand(P2)).Concat(now.DiscardPile)
                            .Concat(now.UnplayedPairs.SelectMany(p => new[] { p.FirstHalf, p.SecondHalf }))
                            .ToArray();
                        if (all.Distinct().Count() != all.Length ||
                            all.Length + now.DrawPileCount != DeckManager.TotalDeckSize)
                            Assert.Fail($"Seed {seed} shows {all.Length} cards and {now.DrawPileCount} to draw.");
                    }
                    if (isLastCard)
                    {
                        endedByLastCard++;
                        Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));
                    }
                    if (now.DiscardPile.SequenceEqual(before.Table.DiscardPile))
                        continue;
                    cleared++;
                    if (now.Plays.Count > 0 || before.Table.Plays.Count == 0)
                        Assert.Fail($"Seed {seed} changed the discard pile during an attack.");
                }
            }
            Assert.That(endedByLastCard, Is.GreaterThan(0));
            Assert.That(cleared, Is.GreaterThan(0));
        }

        [Test]
        public void Hex_ShowsNeededRollAndWaitsForConfirmation()
        {
            GameTableController controller = Stacked(3);
            controller.ClickCard(C(CardRank.Nine));
            controller.ClickPair(1);
            controller.Press(TableAction.Beaten);
            controller.Press(TableAction.Continue);
            controller.ClickCard(C(CardRank.Jack)); // Player1 has no higher heart.
            Assert.That(controller.Display.Actions, Does.Contain(TableAction.TakeCards));

            controller.ClickCard(C(CardRank.Seven));
            Assert.That(controller.Display.Status, Is.EqualTo("HEX with 7 of hearts: roll 4 or more"));
            Assert.That(controller.Display.Actions,
                Is.EqualTo(new[] { TableAction.RollHex, TableAction.Cancel }));
            controller.Press(TableAction.Cancel);
            Assert.That(controller.Display.Table.GetHand(P1), Does.Contain(C(CardRank.Seven)));

            controller.ClickCard(C(CardRank.Seven));
            TableDisplay before = controller.Display;
            controller.Press(TableAction.RollHex);

            // Only the overlay shows the result until Continue.
            TableDisplay rolled = controller.Display;
            Assert.That(rolled.Screen, Is.EqualTo(TableScreen.Hex));
            Assert.That(rolled.Status, Is.EqualTo("Rolled 3: HEX failed"));
            Assert.That(rolled.ScreenMessages, Is.EqualTo(new[]
            {
                "7 of hearts against J of hearts", "Needs 4 or more"
            }));
            Assert.That(rolled.HexRoll.Player, Is.EqualTo(P1));
            Assert.That(rolled.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            Assert.That(rolled.PlayableCards, Is.Empty);
            Assert.That(rolled.Table.GetHand(P1), Does.Contain(C(CardRank.Seven)));
            Assert.That(rolled.Log, Is.EqualTo(before.Log));

            controller.Press(TableAction.Continue);

            Assert.That(controller.Display.HexRoll, Is.Null);
            Assert.That(controller.Display.Log, Does.Contain("HEX needed 4: failed"));
            Assert.That(controller.Display.Status,
                Is.EqualTo("Attack succeeded: Player 1 takes the cards"));
            Assert.That(controller.Display.Table.Plays, Is.Empty);
            Assert.That(controller.Display.Table.GetHand(P1),
                Is.SupersetOf(new[] { C(CardRank.Seven), C(CardRank.Jack) }));
        }

        // Open hands, with the attacker holding exactly two cards of one rank.
        private static GameTableController WithTwoOfARank(out Card[] twins)
        {
            for (int seed = 0; ; seed++)
            {
                GameSession session = GameSession.CreateNew(seed);
                twins = session.GetHand(P1).GroupBy(card => card.Rank)
                    .Where(group => group.Count() == 2).SelectMany(group => group).ToArray();
                if (twins.Length != 2)
                    continue;
                var controller = new GameTableController(_ => session);
                controller.Press(TableAction.TwoPlayers);
                controller.Press(TableAction.Ready);
                controller.ToggleHands();
                return controller;
            }
        }

        [Test]
        public void CardsOfTheSameRank_AreSelectedAndAttackTogether()
        {
            GameTableController controller = WithTwoOfARank(out Card[] twins);

            controller.ClickCard(twins[0]);
            TableDisplay display = controller.Display;
            Assert.That(display.Table.Plays, Is.Empty);
            Assert.That(display.SelectedCards, Is.EqualTo(new[] { twins[0] }));
            Assert.That(display.PlayableCards, Is.EquivalentTo(twins));
            Assert.That(display.PlayablePairs, Is.Empty);
            Assert.That(display.Actions, Is.EqualTo(new[] { TableAction.Attack, TableAction.Cancel }));

            controller.ClickCard(twins[0]); // Puts it back.
            Assert.That(controller.Display.SelectedCards, Is.Empty);
            Assert.That(controller.Display.PlayableCards.Count, Is.GreaterThan(2));

            controller.ClickCard(twins[0]);
            controller.ClickCard(twins[1]);
            controller.Press(TableAction.Attack);
            Assert.That(controller.Display.Table.Plays.Select(play => play.Cards.Single().Card),
                Is.EquivalentTo(twins));
            Assert.That(controller.Display.SelectedCards, Is.Empty);
            Assert.That(controller.Display.Status, Is.EqualTo("Player 2's turn: defend, 2 cards to beat")
                .Or.EqualTo("Player 1's turn: defend, 2 cards to beat"));
        }

        [Test]
        public void OneOfSeveralCardsOfARank_CanAttackAlone()
        {
            GameTableController controller = WithTwoOfARank(out Card[] twins);

            controller.ClickCard(twins[1]);
            controller.Press(TableAction.Attack);

            Assert.That(controller.Display.Table.Plays.Single().Cards.Single().Card, Is.EqualTo(twins[1]));
            Assert.That(controller.Display.ActivePlayer, Is.EqualTo(P2));
        }

        // Plays whole games to reach a card or pair that fits several attacking cards.
        [Test]
        public void DefenceWithSeveralTargets_AsksWhichCardToBeat()
        {
            int asked = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                var random = new Random(seed);
                GameSession session = GameSession.CreateNew(seed);
                var controller = new GameTableController(_ => session);
                controller.Press(TableAction.TwoPlayers);
                controller.ToggleHands();
                while (controller.Display.Screen != TableScreen.Won)
                {
                    TableDisplay display = controller.Display;
                    if (display.Status == GameText.ChooseTarget)
                    {
                        asked++;
                        Card target = display.PlayableCards.First();
                        Assert.That(session.UnbeatenCards, Is.SupersetOf(display.PlayableCards));
                        controller.ClickCard(target);
                        if (controller.Display.Actions.Contains(TableAction.RollHex))
                            controller.Press(TableAction.RollHex);
                        AttackPlay defence = session.Plays.LastOrDefault();
                        if (defence != null && !Equals(defence.Target, (Card?)target))
                            Assert.Fail($"Seed {seed}: {target} was not the target.");
                        continue;
                    }

                    var choices = new List<Action>();
                    foreach (Card card in display.PlayableCards)
                        choices.Add(() => controller.ClickCard(card));
                    foreach (int pair in display.PlayablePairs)
                        choices.Add(() => controller.ClickPair(pair));
                    foreach (TableAction action in display.Actions)
                        choices.Add(() => controller.Press(action));
                    choices[random.Next(choices.Count)]();
                }
            }
            Assert.That(asked, Is.GreaterThan(0));
        }

        [Test]
        public void HexResult_IsShownToWhoeverRolledBeforePassing()
        {
            GameTableController controller = StackedHidden(4);
            void ReadyThen(Action click)
            {
                controller.Press(TableAction.Ready);
                click();
            }
            ReadyThen(() => controller.ClickCard(C(CardRank.Nine)));
            controller.Press(TableAction.Continue);
            ReadyThen(() => controller.ClickPair(1));
            controller.Press(TableAction.Continue);
            ReadyThen(() => controller.Press(TableAction.Beaten));
            controller.Press(TableAction.Continue);
            ReadyThen(() => controller.ClickCard(C(CardRank.Jack)));
            controller.Press(TableAction.Continue);
            ReadyThen(() => controller.ClickCard(C(CardRank.Seven)));

            controller.Press(TableAction.RollHex);
            AssertPlaying(controller, P1);
            Assert.That(controller.Display.HexRoll.Succeeded, Is.True);
            controller.ToggleHands();
            controller.ToggleHands();
            Assert.That(controller.Display.Viewer, Is.EqualTo(P1));
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Hex));

            controller.Press(TableAction.Continue);
            AssertPassing(controller, P2);
            Assert.That(controller.Display.ScreenMessages, Does.Contain("HEX needed 4: attack beaten"));
        }

        [Test]
        public void HandOfGod_ShowsEveryThrowBeforeTheResult()
        {
            // A tie, then Player 2's Seven wins and beats the Six.
            GameTableController controller = Stacked(3, 3, 5, 2);
            controller.ClickPair(2);
            controller.ClickPair(1);
            int logLines = controller.Display.Log.Count;

            controller.Press(TableAction.Beaten);

            TableDisplay tie = controller.Display;
            Assert.That(tie.Screen, Is.EqualTo(TableScreen.HandOfGod));
            Assert.That(tie.HandOfGod.IsTie, Is.True);
            Assert.That(tie.Status, Is.EqualTo("3 to 3: a tie"));
            Assert.That(tie.RollOutcome, Is.EqualTo("Both roll again"));
            Assert.That(tie.ScreenMessages[0], Is.EqualTo("DEUCED A/7 defends against DEUCED 6/8"));
            Assert.That(tie.Actions, Is.EqualTo(new[] { TableAction.Continue }));

            controller.Press(TableAction.Continue);

            TableDisplay won = controller.Display;
            Assert.That(won.HandOfGod, Is.Not.SameAs(tie.HandOfGod));
            Assert.That(won.Status, Is.EqualTo("Player 2 won 5 to 2"));
            Assert.That(won.RollOutcome, Is.EqualTo("7 of diamonds beats the DEUCED 6/8"));
            Assert.That(GameText.HandOfGodDie(won.HandOfGod, P1, won.Names),
                Is.EqualTo("Player 1: A of hearts"));
            Assert.That(GameText.HandOfGodDie(won.HandOfGod, P2, won.Names),
                Is.EqualTo("Player 2: 7 of diamonds"));
            // Neither the table nor the log gives the result away.
            Assert.That(won.Table.Plays.All(play => play.IsLinkedPair), Is.True);
            Assert.That(won.Log.Count, Is.EqualTo(logLines));

            controller.Press(TableAction.Continue);

            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.None));
            Assert.That(controller.Display.HandOfGod, Is.Null);
            Assert.That(controller.Display.RollOutcome, Is.Null);

            // First only the DEUCED that was rolled for is a normal card.
            TableDisplay defended = controller.Display;
            Assert.That(defended.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            Assert.That(defended.PlayableCards, Is.Empty);
            Assert.That(defended.ActivePlayer, Is.Null);
            Assert.That(defended.Status, Is.EqualTo("7 of diamonds beats the DEUCED 6/8"));
            Assert.That(defended.Log.Count, Is.EqualTo(logLines));
            Assert.That(defended.Table.Plays.Select(play => play.IsLinkedPair),
                Is.EqualTo(new[] { true, false }));
            Assert.That(defended.Table.GetHand(P1), Does.Contain(C(CardRank.Ace)));

            controller.Press(TableAction.Continue);
            Assert.That(controller.Display.Status, Is.EqualTo("Attack beaten by Player 2"));
            Assert.That(controller.Display.Log, Does.Contain("Player 2 rolled 5"));

            // Then the attacking DEUCED is settled too, and stays until Continue.
            TableDisplay settled = controller.Display;
            Assert.That(settled.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            Assert.That(settled.Table.Plays.Any(play => play.IsLinkedPair), Is.False);
            Assert.That(settled.Table.Plays[1].Cards.Single().Card,
                Is.EqualTo(C(CardRank.Seven, CardSuit.Diamonds)));
            Assert.That(settled.Table.GetHand(P1), Does.Contain(C(CardRank.Ace)));
            Assert.That(settled.Table.DiscardPile, Is.Empty);

            // Declining a new game comes back to the same step.
            controller.RequestNewGame();
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.ConfirmNewGame));
            controller.Press(TableAction.Cancel);
            Assert.That(controller.Display.Table.Plays, Has.Count.EqualTo(2));
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));

            controller.Press(TableAction.Continue);
            Assert.That(controller.Display.Table.Plays, Is.Empty);
            Assert.That(controller.Display.Table.DiscardPile.Count, Is.EqualTo(2));
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            controller.Press(TableAction.Continue);
            Assert.That(controller.Display.Status, Is.EqualTo("Player 2's turn: attack"));
        }

        [Test]
        public void HandOfGod_SaysWhenTheWinningHalfCannotDefend()
        {
            // Player 1 wins with the Ace of hearts, which beats no diamond.
            GameTableController controller = Stacked(1, 6);
            controller.ClickPair(2);
            controller.ClickPair(1);
            controller.Press(TableAction.Beaten);

            Assert.That(controller.Display.Status, Is.EqualTo("Player 1 won 6 to 1"));
            Assert.That(controller.Display.RollOutcome,
                Is.EqualTo("A of hearts cannot beat the DEUCED 6/8"));
            controller.Press(TableAction.Continue);
            Assert.That(controller.Display.Status, Does.StartWith("Attack succeeded"));
            // The attacking DEUCED is not beaten, so it stays whole and is taken.
            Assert.That(controller.Display.Table.Plays.Select(play => play.IsLinkedPair),
                Is.EqualTo(new[] { true, false }));
            controller.Press(TableAction.Continue);
            Assert.That(controller.Display.Table.Plays, Is.Empty);
            Assert.That(controller.Display.Table.DiscardPile, Is.Empty);
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));
        }

        [Test]
        public void PassingTheDevice_HidesHandsAndSwapsSides()
        {
            GameTableController controller = StackedHidden();
            AssertRolling(controller);
            controller.ClickCard(C(CardRank.Nine));
            AssertRolling(controller);

            controller.Press(TableAction.Ready);
            AssertPlaying(controller, P1);
            controller.ClickCard(C(CardRank.Nine));

            // The attacker sees the card on the table before passing the device.
            AssertPlaying(controller, P1);
            Assert.That(controller.Display.Table.Plays, Has.Count.EqualTo(1));
            Assert.That(controller.Display.PlayableCards, Is.Empty);
            Assert.That(controller.Display.PlayablePairs, Is.Empty);
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            controller.RequestNewGame();
            controller.Press(TableAction.Cancel);
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));
            controller.Press(TableAction.Continue);

            AssertPassing(controller, P2);
            Assert.That(controller.Display.ScreenMessages,
                Is.EqualTo(new[] { "Player 1 attacks with 9 of hearts" }));
            controller.Press(TableAction.Ready);
            AssertPlaying(controller, P2);
        }

        [Test]
        public void EndOfAttack_IsShownToWhoeverEndedItBeforePassing()
        {
            GameTableController controller = StackedHidden();
            controller.Press(TableAction.Ready);
            controller.ClickCard(C(CardRank.Nine));
            controller.Press(TableAction.Continue);
            controller.Press(TableAction.Ready);
            controller.ClickCard(C(CardRank.Ten));
            controller.Press(TableAction.Continue);
            controller.Press(TableAction.Ready);

            controller.Press(TableAction.Beaten);
            AssertPlaying(controller, P1);
            Assert.That(controller.Display.Actions, Is.EqualTo(new[] { TableAction.Continue }));

            controller.Press(TableAction.Continue);
            AssertPassing(controller, P2);
            Assert.That(controller.Display.ScreenMessages, Is.EqualTo(new[]
            {
                "Player 1 says: beaten", "Attack beaten by Player 2", "Round 2: Player 2 attacks"
            }));
        }

        [Test]
        public void ShowBothHands_SkipsPassScreenAndStaysOnForTheNextGame()
        {
            GameTableController controller = StackedHidden();
            controller.ToggleHands();
            AssertRolling(controller); // The dice are shown with open hands too.
            controller.Press(TableAction.Ready);
            Assert.That(controller.Display.IsPassing, Is.False);
            Assert.That(controller.Display.VisibleHands, Is.EquivalentTo(new[] { P1, P2 }));

            controller.ClickCard(C(CardRank.Nine));
            Assert.That(controller.Display.IsPassing, Is.False);
            Assert.That(controller.Display.Viewer, Is.EqualTo(P2));

            controller.ToggleHands();
            AssertPlaying(controller, P2);
            controller.ClickCard(C(CardRank.Ten));
            controller.Press(TableAction.Continue);
            AssertPassing(controller, P1);

            // Opening the hands while looking at a played card hands over at once.
            controller.Press(TableAction.Ready);
            controller.Press(TableAction.Beaten);
            controller.Press(TableAction.Continue);
            controller.Press(TableAction.Ready);
            controller.ClickCard(C(CardRank.Jack));
            AssertPlaying(controller, P2);
            controller.ToggleHands();
            Assert.That(controller.Display.Viewer, Is.EqualTo(P1));
            Assert.That(controller.Display.ActivePlayer, Is.EqualTo(P1));
        }

        // The person rolls first, so 6 and 1 make them Player1.
        private static GameTableController AgainstComputer(
            int personRoll, int computerRoll, params int[] rollsAfterSetup)
        {
            var rolls = new Queue<int>(new[] { personRoll, computerRoll }.Concat(rollsAfterSetup));
            var controller = new GameTableController(_ => new GameSession(
                TestDecks.Stacked(), rolls.Dequeue));
            controller.Press(TableAction.PlayComputer);
            return controller;
        }

        [Test]
        public void AgainstComputer_PersonKeepsTheDeviceAndComputerAnswers()
        {
            GameTableController controller = AgainstComputer(6, 1);
            AssertPlaying(controller, P1);
            TableDisplay before = controller.Display;
            controller.PlayComputerMove();
            Assert.That(controller.Display, Is.SameAs(before)); // Not its turn.

            controller.ClickCard(C(CardRank.Nine));
            AssertPlaying(controller, P1);
            Assert.That(controller.Display.IsComputerTurn, Is.True);
            Assert.That(controller.Display.Status, Is.EqualTo("Computer's turn: defend"));
            Assert.That(controller.Display.PlayableCards, Is.Empty);
            Assert.That(controller.Display.PlayablePairs, Is.Empty);
            Assert.That(controller.Display.Actions, Is.Empty);

            controller.PlayComputerMove();
            AssertPlaying(controller, P1);
            Assert.That(controller.Display.IsComputerTurn, Is.False);
            Assert.That(controller.Display.Log.Last(), Is.EqualTo("Computer defends with 10 of hearts"));
            Assert.That(controller.Display.Actions, Does.Contain(TableAction.Beaten));
        }

        [Test]
        public void AgainstComputer_HigherRollStartsAsPlayer1()
        {
            GameTableController controller = AgainstComputer(1, 6);

            AssertPlaying(controller, P2);
            Assert.That(controller.Display.IsComputerTurn, Is.True);
            Assert.That(controller.Display.Log, Is.EqualTo(new[]
            {
                "Computer won the roll 6 to 1", "Round 1: Computer attacks"
            }));
        }

        [Test]
        public void ComputerWaitsWhileThePersonDecidesWhetherToRestart()
        {
            GameTableController controller = AgainstComputer(1, 6);
            controller.RequestNewGame();
            TableDisplay asking = controller.Display;
            Assert.That(asking.IsComputerTurn, Is.False);
            controller.PlayComputerMove();
            Assert.That(controller.Display, Is.SameAs(asking));

            controller.Press(TableAction.Cancel);
            Assert.That(controller.Display.IsComputerTurn, Is.True);
        }

        [Test]
        public void Menu_LetsTheOpponentBeChangedAndNewGameKeepsIt()
        {
            int seed = 0;
            var controller = new GameTableController(_ => GameSession.CreateNew(seed++));
            controller.Press(TableAction.PlayComputer);
            controller.RequestNewGame();
            controller.Press(TableAction.NewGame);
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.None));
            Assert.That(controller.Display.Log[0], Does.Contain("won the roll"));

            controller.RequestNewGame();
            controller.Press(TableAction.Menu);
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Start));
            Assert.That(controller.Display.VisibleHands, Is.Empty);
            controller.Press(TableAction.TwoPlayers);
            AssertRolling(controller);
            Assert.That(controller.Display.IsComputerTurn, Is.False);
        }

        [Test]
        public void RandomClicking_AgainstTheComputerFinishesWithItsHandHidden()
        {
            for (int seed = 0; seed < 100; seed++)
            {
                var random = new Random(seed);
                var controller = new GameTableController(_ => GameSession.CreateNew(seed));
                controller.Press(TableAction.PlayComputer);
                PlayerId person = controller.Display.Viewer;
                int steps = 0;
                while (controller.Display.Screen != TableScreen.Won)
                {
                    Assert.That(++steps, Is.LessThan(20000), $"Seed {seed} did not finish.");
                    TableDisplay display = controller.Display;
                    if (display.Screen is not (TableScreen.None or TableScreen.Hex or TableScreen.HandOfGod) || display.Viewer != person ||
                        display.VisibleHands.Count != 1 || display.VisibleHands.First() != person)
                        Assert.Fail($"Seed {seed} did not keep the person's view.");
                    if (display.IsComputerTurn)
                    {
                        controller.PlayComputerMove();
                        continue;
                    }

                    var choices = new List<Action>();
                    foreach (Card card in display.PlayableCards)
                        choices.Add(() => controller.ClickCard(card));
                    foreach (int pair in display.PlayablePairs)
                        choices.Add(() => controller.ClickPair(pair));
                    foreach (TableAction action in display.Actions)
                        choices.Add(() => controller.Press(action));
                    Assert.That(choices, Is.Not.Empty, $"Seed {seed} is stuck.");
                    choices[random.Next(choices.Count)]();
                }
            }
        }

        private static void AssertPassing(GameTableController controller, PlayerId next)
        {
            TableDisplay display = controller.Display;
            Assert.That(display.IsPassing, Is.True);
            Assert.That(display.Status, Is.EqualTo(GameText.PassTo(next)));
            Assert.That(display.Viewer, Is.EqualTo(next));
            Assert.That(display.VisibleHands, Is.Empty);
            Assert.That(display.PlayableCards, Is.Empty);
            Assert.That(display.PlayablePairs, Is.Empty);
            Assert.That(display.Actions, Is.EqualTo(new[] { TableAction.Ready }));
        }

        private static void AssertRolling(GameTableController controller)
        {
            TableDisplay display = controller.Display;
            Assert.That(display.Screen, Is.EqualTo(TableScreen.Roll));
            Assert.That(display.StartRolls, Has.Length.EqualTo(2));
            Assert.That(display.VisibleHands, Is.Empty);
            Assert.That(display.PlayableCards, Is.Empty);
            Assert.That(display.PlayablePairs, Is.Empty);
            Assert.That(display.Actions, Is.EqualTo(new[] { TableAction.Ready }));
        }

        [Test]
        public void TwoPlayers_KeepTheNamesTheyRolledUnder()
        {
            var rolls = new Queue<int>(new[] { 1, 6 });
            var controller = new GameTableController(_ => new GameSession(
                TestDecks.Stacked(), rolls.Dequeue));
            controller.Press(TableAction.TwoPlayers);
            Assert.That(controller.Display.StartRolls, Is.EqualTo(new[] { 1, 6 }));
            Assert.That(controller.Display.Status, Is.EqualTo("Player 2 wins 6 to 1"));

            // The rules call the winner Player1; on screen it stays Player 2.
            controller.Press(TableAction.Ready);
            Assert.That(controller.Display.ActivePlayer, Is.EqualTo(P1));
            Assert.That(controller.Display.Status, Is.EqualTo("Player 2's turn: attack"));
            Assert.That(controller.Display.Names.Number(P1), Is.EqualTo(2));
            Assert.That(controller.Display.Log, Is.EqualTo(new[]
            {
                "Player 2 won the roll 6 to 1", "Round 1: Player 2 attacks"
            }));
        }

        [Test]
        public void StartRollResult_NamesTheWinningDie()
        {
            Assert.That(GameText.StartRollResult(new[] { 6, 1 }), Is.EqualTo("Player 1 wins 6 to 1"));
            Assert.That(GameText.StartRollResult(new[] { 2, 5 }), Is.EqualTo("Player 2 wins 5 to 2"));
        }

        private static void AssertPlaying(GameTableController controller, PlayerId viewer)
        {
            Assert.That(controller.Display.IsPassing, Is.False);
            Assert.That(controller.Display.Viewer, Is.EqualTo(viewer));
            Assert.That(controller.Display.VisibleHands, Is.EqualTo(new[] { viewer }));
        }

        [Test]
        public void StartScreen_WaitsForNewGameAndDealsOnce()
        {
            int deals = 0;
            var controller = new GameTableController(_ =>
            {
                deals++;
                return GameSession.CreateNew(1);
            });
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Start));
            Assert.That(controller.Display.VisibleHands, Is.Empty);
            controller.ToggleHands();
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Start));
            Assert.That(controller.Display.VisibleHands, Is.Empty);
            controller.RequestNewGame();
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Start));

            controller.Press(TableAction.TwoPlayers);

            Assert.That(deals, Is.EqualTo(1));
            AssertRolling(controller);
            controller.Press(TableAction.Ready);
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.None));
        }

        [Test]
        public void Restart_AsksFirstAndCancelKeepsTheGame()
        {
            int deals = 0;
            var controller = new GameTableController(_ =>
            {
                deals++;
                return GameSession.CreateNew(1);
            });
            controller.Press(TableAction.TwoPlayers);
            controller.RequestNewGame();
            AssertRolling(controller); // Not offered while a screen is open.
            controller.Press(TableAction.Ready);

            controller.RequestNewGame();
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.ConfirmNewGame));
            Assert.That(controller.Display.PlayablePairs, Is.Empty);
            controller.Press(TableAction.Cancel);
            Assert.That(controller.Display.Status, Does.EndWith("'s turn: attack"));
            Assert.That(deals, Is.EqualTo(1));

            controller.RequestNewGame();
            controller.Press(TableAction.NewGame);
            Assert.That(deals, Is.EqualTo(2));
            AssertRolling(controller);
        }

        [Test]
        public void GameSummary_DescribesTheLoser()
        {
            Assert.That(GameText.GameSummary(9, P2, 1),
                Is.EqualTo(new[] { "Player 2 had 1 card left", "Rounds played: 9" }));
            Assert.That(GameText.GameSummary(9, P2, 0)[0],
                Is.EqualTo("Both players ran out of cards, so the attacker wins"));
        }

        [Test]
        public void HexPrompt_SaysWhenTheRollIsImpossible()
        {
            Assert.That(GameText.HexPrompt(C(CardRank.Six), 11),
                Is.EqualTo("HEX with 6 of hearts needs 11: a die cannot reach it"));
        }

        // Plays whole games using only what the screen offers, and checks that
        // the screen offers every legal move.
        [Test]
        public void RandomClicking_CanReachEveryMoveAndFinishGames()
        {
            int godThrows = 0, afterHex = 0, betweenThrows = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                var random = new Random(seed);
                GameSession session = null;
                var controller = new GameTableController(
                    _ => session = GameSession.CreateNew(seed));
                controller.Press(TableAction.TwoPlayers);
                bool isOpen = seed % 2 == 0;
                if (isOpen)
                    controller.ToggleHands();
                PlayerId? holder = null;
                int clicks = 0;
                TableScreen previous = TableScreen.None;
                HandOfGodThrow lastThrow = null;
                while (!controller.Display.Actions.Contains(TableAction.NewGame))
                {
                    Assert.That(++clicks, Is.LessThan(20000), $"Seed {seed} did not finish.");
                    TableDisplay display = controller.Display;
                    if (previous == TableScreen.HandOfGod && !lastThrow.IsTie)
                    {
                        // Only the defending DEUCED of this fight has been settled.
                        bool IsLinked(DeucedPair pair) =>
                            display.Table.Plays.Any(play => play.IsLinkedPair && play.PairId == pair.Id);
                        HandOfGodDuel duel = lastThrow.Duel;
                        if (IsLinked(duel.DefendingPair) || !IsLinked(duel.AttackingPair) ||
                            !display.Actions.SequenceEqual(new[] { TableAction.Continue }))
                            Assert.Fail($"Seed {seed} did not settle the defending DEUCED alone.");
                        controller.Press(TableAction.Continue);
                        display = controller.Display;
                        if (duel.IsBeaten && IsLinked(duel.AttackingPair))
                            Assert.Fail($"Seed {seed} did not settle the attacking DEUCED next.");
                        if (duel.IsBeaten && display.Actions.Contains(TableAction.Continue))
                            controller.Press(TableAction.Continue);
                        display = controller.Display;
                        if (display.Screen == TableScreen.HandOfGod)
                            betweenThrows++;
                    }
                    if (display.Screen == TableScreen.HandOfGod)
                    {
                        lastThrow = display.HandOfGod;
                        godThrows++;
                        if (previous == TableScreen.Hex)
                            afterHex++;
                    }
                    previous = display.Screen;
                    bool isPlainTurn = display.ActivePlayer.HasValue &&
                        !display.Actions.Contains(TableAction.Cancel);
                    if (isPlainTurn)
                        AssertOffersEveryMove(session, display);

                    // With hidden hands, only the player holding the device is face up.
                    if (isOpen && display.IsPassing)
                        Assert.Fail($"Seed {seed} passed the device with open hands.");
                    if (!isOpen && !display.IsPassing && display.Screen != TableScreen.Roll &&
                        (display.VisibleHands.Count != 1 || display.VisibleHands.First() != holder))
                        Assert.Fail($"Seed {seed} showed a hand to the wrong player.");
                    if (display.ActivePlayer.HasValue && display.ActivePlayer != display.Viewer)
                        Assert.Fail($"Seed {seed} did not put the active player at the bottom.");
                    if (display.IsPassing || display.Screen == TableScreen.Roll)
                        holder = display.Viewer;

                    var choices = new List<Action>();
                    foreach (Card card in display.PlayableCards)
                        choices.Add(() => controller.ClickCard(card));
                    foreach (int pair in display.PlayablePairs)
                        choices.Add(() => controller.ClickPair(pair));
                    foreach (TableAction action in display.Actions)
                        choices.Add(() => controller.Press(action));
                    Assert.That(choices, Is.Not.Empty, $"Seed {seed} is stuck.");
                    choices[random.Next(choices.Count)]();
                }

                Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Won));
                Assert.That(controller.Display.Status, Does.EndWith("wins!"));
                Assert.That(controller.Display.ScreenMessages.Last(),
                    Is.EqualTo($"Rounds played: {session.RoundNumber}"));
                Assert.That(controller.Display.VisibleHands.Count, Is.EqualTo(2));
                controller.Press(TableAction.NewGame);
                AssertRolling(controller);
                controller.Press(TableAction.Ready);
                Assert.That(controller.Display.Status, Does.EndWith("'s turn: attack"));
            }
            Assert.That(godThrows, Is.GreaterThan(0));
            Assert.That(betweenThrows, Is.GreaterThan(0));
            TestContext.WriteLine($"HAND OF GOD throws: {godThrows}, right after a HEX: {afterHex}, after another fight: {betweenThrows}");
        }

        private static void AssertOffersEveryMove(GameSession session, TableDisplay display)
        {
            foreach (GameMove move in session.LegalMoves)
            {
                bool isOffered = move.Type switch
                {
                    GameMoveType.StopAttack => display.Actions.Contains(TableAction.Beaten),
                    GameMoveType.TakeCards => display.Actions.Contains(TableAction.TakeCards),
                    GameMoveType.AttackWithPair or GameMoveType.DefendWithPair =>
                        display.PlayablePairs.Contains(move.PairId.Value),
                    GameMoveType.AttackWithCards => move.Cards.All(display.PlayableCards.Contains),
                    _ => display.PlayableCards.Contains(move.Card.Value)
                };
                if (!isOffered)
                    Assert.Fail($"The screen does not offer {move}.");
            }
        }
    }
}
