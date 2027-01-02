using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.AI;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.Tests.EditMode
{
    /// <summary>The hand size and DEUCED count that players choose on the Settings screen.</summary>
    public class GameRulesTests
    {
        private static IEnumerable<GameRules> AllRules() =>
            from hand in Enumerable.Range(GameRules.MinimumHandSize,
                GameRules.MaximumHandSize - GameRules.MinimumHandSize + 1)
            from pairs in Enumerable.Range(0, hand + 1)
            select new GameRules(hand, pairs);

        private static GameTableController CreateController(GameRules rules = null) =>
            new(r => GameSession.CreateNew(1, r), rules: rules);

        private static (int Hand, int Pairs) Numbers(GameRules rules) => (rules.HandSize, rules.DeucedPairs);

        [Test]
        public void Nearest_KeepsEveryNumberWithinItsLimits()
        {
            Assert.That(Numbers(GameRules.Nearest(99, 99)), Is.EqualTo((12, 12)));
            Assert.That(Numbers(GameRules.Nearest(-1, -1)), Is.EqualTo((4, 0)));
            Assert.That(Numbers(GameRules.Nearest(5, 6)), Is.EqualTo((5, 5)));
            Assert.That(Numbers(GameRules.Default), Is.EqualTo((7, 4)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameRules(13, 4));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameRules(5, 6));
        }

        [Test]
        public void EveryChoice_DealsAndTopsUpToItsOwnNumbers()
        {
            foreach (GameRules rules in AllRules())
            {
                GameSession session = GameSession.CreateNew(3, rules);
                string name = $"{Numbers(rules)}";
                Assert.That(session.TablePairs.Count, Is.EqualTo(rules.DeucedPairs), name);
                foreach (PlayerId player in new[] { PlayerId.Player1, PlayerId.Player2 })
                {
                    Assert.That(session.GetHand(player).Count, Is.EqualTo(rules.HandSize - rules.DeucedPairs), name);
                    Assert.That(session.GetCardCount(player), Is.EqualTo(rules.HandSize), name);
                }

                while (!session.IsGameOver && session.RoundNumber == 1)
                    session.Play(ComputerPlayer.ChooseMove(session));
                if (session.DrawPileCount == 0)
                    continue;
                Assert.That(session.TablePairs.Count + session.HandPairs.Count,
                    Is.EqualTo(rules.DeucedPairs), name);
                Assert.That(session.GetCardCount(PlayerId.Player1), Is.GreaterThanOrEqualTo(rules.HandSize), name);
                Assert.That(session.GetCardCount(PlayerId.Player2), Is.GreaterThanOrEqualTo(rules.HandSize), name);
            }
        }

        [Test]
        public void EveryChoice_CanBePlayedToTheEnd()
        {
            foreach (GameRules rules in AllRules())
                for (int seed = 0; seed < 6; seed++)
                {
                    var random = new System.Random(seed);
                    GameSession session = GameSession.CreateNew(seed, rules);
                    int moves = 0;
                    for (; !session.IsGameOver && moves < 5000; moves++)
                        session.Play(seed % 2 == 0
                            ? ComputerPlayer.ChooseMove(session)
                            : session.LegalMoves[random.Next(session.LegalMoves.Count)]);
                    Assert.That(session.IsGameOver, Is.True, $"{Numbers(rules)}, seed {seed}");
                }
        }

        [Test]
        public void Settings_ChangeTheNextGameAndReportTheChoice()
        {
            GameTableController controller = CreateController();
            var reported = new List<(int, int)>();
            controller.RulesChanged += rules => reported.Add(Numbers(rules));

            controller.ChangeHandSize(1); // Ignored until Settings is open.
            controller.Press(TableAction.Settings);
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Settings));
            Assert.That(controller.Display.VisibleHands, Is.Empty);
            controller.ChangeHandSize(1);
            controller.ChangeDeucedPairs(-1);
            controller.Press(TableAction.Done);

            Assert.That(reported, Is.EqualTo(new[] { (8, 4), (8, 3) }));
            Assert.That(controller.Display.Screen, Is.EqualTo(TableScreen.Start));
            Assert.That(controller.Display.ScreenMessages, Does.Contain("8 cards in hand, 3 DEUCED"));

            controller.Press(TableAction.PlayComputer);
            Assert.That(controller.Display.Table.GetHand(PlayerId.Player1).Count, Is.EqualTo(5));
            Assert.That(controller.Display.Table.UnplayedPairs.Count, Is.EqualTo(3));

            // A later game keeps the choice, and a game in progress cannot be changed.
            controller.ChangeHandSize(1);
            controller.RequestNewGame();
            controller.Press(TableAction.NewGame);
            Assert.That(controller.Display.Table.GetHand(PlayerId.Player1).Count, Is.EqualTo(5));
            Assert.That(reported, Has.Count.EqualTo(2));
        }

        [Test]
        public void Settings_StopAtTheLimitsAndReturnToTheDefaults()
        {
            GameTableController controller = CreateController(new GameRules(5, 5));
            controller.Press(TableAction.Settings);
            controller.ChangeDeucedPairs(1);
            Assert.That(Numbers(controller.Display.Rules), Is.EqualTo((5, 5)));
            controller.ChangeHandSize(-1); // Takes a DEUCED with it.
            controller.ChangeHandSize(-1);
            Assert.That(Numbers(controller.Display.Rules), Is.EqualTo((4, 4)));

            controller.Press(TableAction.DefaultSettings);
            Assert.That(Numbers(controller.Display.Rules), Is.EqualTo((7, 4)));
        }

        [Test]
        public void SettingsScreen_ShowsTheNumbersAndDisablesButtonsAtTheLimits()
        {
            VisualElement root = AssetDatabase
                .LoadAssetAtPath<VisualTreeAsset>("Assets/UI/GameTable.uxml").CloneTree();
            var view = new GameTableView(root);
            GameTableController controller = CreateController(new GameRules(4, 0));
            view.Render(controller.Display);
            Assert.That(root.Q("settings").style.display.value, Is.EqualTo(DisplayStyle.None));

            controller.Press(TableAction.Settings);
            view.Render(controller.Display);

            Assert.That(root.Q("settings").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            foreach ((string row, string value) in new[] { ("hand-size", "4"), ("deuced-pairs", "0") })
            {
                Assert.That(root.Q(row).Q<Label>("value").text, Is.EqualTo(value));
                Assert.That(root.Q(row).Q("less").enabledSelf, Is.False);
                Assert.That(root.Q(row).Q("more").enabledSelf, Is.True);
            }
        }

        [Test]
        public void SavedRules_AreLoadedAgainAndRepairedIfWrong()
        {
            const string prefix = "GameRulesTests.";
            void DeleteKeys()
            {
                PlayerPrefs.DeleteKey(prefix + "HandSize");
                PlayerPrefs.DeleteKey(prefix + "DeucedPairs");
                PlayerPrefs.Save();
            }

            DeleteKeys();
            try
            {
                Assert.That(Numbers(SavedRules.Load(prefix)), Is.EqualTo((7, 4)));
                SavedRules.Save(new GameRules(9, 2), prefix);
                Assert.That(Numbers(SavedRules.Load(prefix)), Is.EqualTo((9, 2)));
                PlayerPrefs.SetInt(prefix + "HandSize", 1000);
                Assert.That(Numbers(SavedRules.Load(prefix)), Is.EqualTo((12, 2)));
            }
            finally
            {
                DeleteKeys();
            }
        }
    }
}
