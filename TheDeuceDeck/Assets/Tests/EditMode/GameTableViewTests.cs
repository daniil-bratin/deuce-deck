using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TheDeucesDeck.Tests.EditMode
{
    public class GameTableViewTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private VisualElement _root;
        private GameTableView _view;
        private GameSession _session;
        private int _seed;

        // See TestDecks.Stacked for the cards.
        [SetUp]
        public void SetUp()
        {
            _root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/GameTable.uxml")
                .CloneTree();
            _view = new GameTableView(_root);
            var rolls = new Queue<int>(new[] { 2, 6 });
            _session = new GameSession(
                TestDecks.Stacked(), rolls.Dequeue);
        }

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        private TableDisplay Display(PlayerId viewer, bool showBothHands = false) => new()
        {
            Table = _session.CaptureTable(),
            Viewer = viewer,
            ShowBothHands = showBothHands,
            VisibleHands = showBothHands ? new[] { P1, P2 } : new[] { viewer },
            ScreenMessages = Array.Empty<string>(),
            Status = "Status",
            Log = new[] { "Line" },
            PlayableCards = new HashSet<Card>(),
            PlayablePairs = new HashSet<int>(),
            Actions = Array.Empty<TableAction>()
        };

        private List<CardView> Cards(string area) =>
            _root.Q(area).Query<CardView>().Where(card => !card.IsHalf || area is "play-area" or "screen-card").ToList();

        private List<VisualElement> Pairs(string hand) =>
            _root.Q(hand).Query<VisualElement>(className: "pair").ToList();

        private string Text(string label) => _root.Q<Label>(label).text;

        [Test]
        public void StartingDeal_FillsEveryArea()
        {
            _view.Render(Display(P1));

            Assert.That(Cards("player-hand").Select(card => card.Card), Is.EqualTo(new Card?[]
            {
                C(CardRank.Six), C(CardRank.Seven), C(CardRank.Nine)
            }));
            Assert.That(Cards("opponent-hand"), Has.Count.EqualTo(3));
            Assert.That(Pairs("player-hand"), Has.Count.EqualTo(4));
            Assert.That(Text("player-name"), Does.EndWith("7 cards"));
            Assert.That(Cards("play-area"), Is.Empty);
            Assert.That(Cards("deck"), Has.Count.EqualTo(1));
            Assert.That(Cards("discard"), Is.Empty);
            Assert.That(Text("deck-count"), Is.EqualTo("22"));
            Assert.That(Text("discard-count"), Is.EqualTo("0"));
            Assert.That(Text("status"), Is.EqualTo("Status"));
            VisualElement right = _root.Q("right");
            Assert.That(right.Q("status"), Is.Not.Null);
            Assert.That(right.Q("log"), Is.Not.Null);
        }

        [Test]
        public void PlayableDeucedCard_TakesTapsAsOnePiece()
        {
            TableDisplay display = Display(P1);
            display.PlayablePairs = new[] { 1 };
            _view.Render(display);

            VisualElement pair = _root.Q("player-hand").Query(className: "playable").First();
            Assert.That(pair.ClassListContains("pair"), Is.True);
            Assert.That(pair.pickingMode, Is.EqualTo(PickingMode.Position));
            List<VisualElement> parts = pair.Query<VisualElement>().Where(part => part != pair).ToList();
            Assert.That(parts, Is.Not.Empty);
            Assert.That(parts.All(part => part.pickingMode == PickingMode.Ignore), Is.True);
        }

        [Test]
        public void RollScreen_ShowsBothDice()
        {
            TableDisplay display = Display(P1);
            display.Screen = TableScreen.Roll;
            display.StartRolls = new[] { 3, 6 };
            _view.Render(display);

            Assert.That(_root.Q("screen").ClassListContains("screen--two-dice"), Is.True);
            Assert.That(_root.Q("screen").ClassListContains("screen--over-table"), Is.False);
            Assert.That(_root.Query<Label>(className: "screen__die-owner").ToList().Select(l => l.text),
                Is.EqualTo(new[] { "Player 1", "Player 2" }));
            Assert.That(_root.Q<DieView>("screen-die").Value, Is.EqualTo(3));
            Assert.That(_root.Q<DieView>("screen-second-die").Value, Is.EqualTo(6));
        }

        [Test]
        public void HandOfGodScreen_ShowsBothDiceWithTheirHalvesAndTheOutcome()
        {
            _view.Render(Display(P1));
            Assert.That(_root.Q("screen-outcome").style.display.value, Is.EqualTo(DisplayStyle.None));

            var attacking = new DeucedPair(2, C(CardRank.Six), P1, C(CardRank.Eight), P2);
            var defending = new DeucedPair(1, C(CardRank.Ace), P1, C(CardRank.Seven), P2);
            TableDisplay display = Display(P1);
            display.Screen = TableScreen.HandOfGod;
            display.HandOfGod = new HandOfGodThrow
            {
                Duel = new HandOfGodDuel(attacking, defending, new[] { (5, 2) }, C(CardRank.Seven), true),
                Defender = P2, Attacker = P1, DefenderRoll = 5, AttackerRoll = 2
            };
            display.RollOutcome = "Outcome";
            _view.Render(display);

            VisualElement screen = _root.Q("screen");
            Assert.That(screen.ClassListContains("screen--two-dice"), Is.True);
            Assert.That(screen.ClassListContains("screen--over-table"), Is.True);
            Assert.That(_root.Query<Label>(className: "screen__die-owner").ToList().Select(l => l.text),
                Is.EqualTo(new[] { "Player 2: 7 of hearts", "Player 1: A of hearts" }));
            Assert.That(_root.Q<DieView>("screen-die").Value, Is.EqualTo(5));
            Assert.That(_root.Q<DieView>("screen-second-die").Value, Is.EqualTo(2));
            Assert.That(Text("screen-outcome"), Is.EqualTo("Outcome"));

            // The defending DEUCED is shown, and the half that lost has faded.
            Assert.That(Cards("screen-card").Select(half => half.Card),
                Is.EqualTo(new Card?[] { C(CardRank.Ace), C(CardRank.Seven) }));
            Assert.That(Cards("screen-card").Select(half => half.ClassListContains("card--lost")),
                Is.EqualTo(new[] { true, false }));
            display.HandOfGod = new HandOfGodThrow
            {
                Duel = display.HandOfGod.Duel,
                Defender = P2, Attacker = P1, DefenderRoll = 3, AttackerRoll = 3
            };
            _view.Render(display);
            Assert.That(Cards("screen-card").Any(half => half.ClassListContains("card--lost")), Is.False);
            Assert.That(_root.Q("screen-outcome").style.visibility.value, Is.EqualTo(Visibility.Visible));

            _view.Render(Display(P1));
            Assert.That(Cards("screen-card"), Is.Empty);
        }

        [Test]
        public void HexScreen_ShowsTheRolledDieAndResultOverTheTable()
        {
            _view.Render(Display(P1));
            VisualElement screen = _root.Q("screen");
            Assert.That(screen.ClassListContains("screen--dice"), Is.False);

            TableDisplay display = Display(P1);
            display.Screen = TableScreen.Hex;
            display.HexRoll = new HexRoll { Player = P1, Needed = 4, Rolled = 5, Succeeded = true };
            display.Actions = new[] { TableAction.Continue };
            _view.Render(display);

            Assert.That(screen.ClassListContains("screen--dice"), Is.True);
            Assert.That(screen.ClassListContains("screen--over-table"), Is.True);
            Assert.That(_root.Q<DieView>("screen-die").Value, Is.EqualTo(5));
            Assert.That(Text("screen-title"), Is.EqualTo("Status"));
            Assert.That(_root.Q("screen-actions").Q<Button>("Continue"), Is.Not.Null);

            _view.Render(Display(P1));
            Assert.That(screen.ClassListContains("screen--dice"), Is.False);
        }

        [Test]
        public void OpponentHandAndDeck_AreFaceDownUnlessBothHandsAreShown()
        {
            _view.Render(Display(P2));
            Assert.That(Cards("player-hand")[0].Card, Is.EqualTo(C(CardRank.Ten)));
            Assert.That(Cards("opponent-hand").All(card => card.Card == null), Is.True);
            Assert.That(Cards("deck").Single().Card, Is.Null);

            _view.Render(Display(P2, showBothHands: true));
            Assert.That(Cards("opponent-hand").All(card => card.Card != null), Is.True);
            Assert.That(Cards("opponent-hand"), Has.Count.EqualTo(3));
        }

        [Test]
        public void PlayArea_ShowsTheHalfThatStayedAsANormalCard()
        {
            _session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            _session.Play(GameMove.DefendWithPair(P2, 1));

            _view.Render(Display(P1));

            VisualElement group = _root.Q("play-area").Children().Single();
            Assert.That(group.childCount, Is.EqualTo(2));
            Assert.That(Cards("play-area").Select(card => card.Card), Is.EqualTo(new Card?[]
            {
                C(CardRank.Nine), C(CardRank.Ace)
            }));
            Assert.That(Cards("play-area").Any(card => card.ClassListContains("card--half")), Is.False);
            Assert.That(Pairs("player-hand"), Has.Count.EqualTo(3));
            Assert.That(Pairs("opponent-hand"), Has.Count.EqualTo(3));
        }

        [Test]
        public void SeveralAttackingCards_EachGetTheirOwnDefence()
        {
            GameMove defence;
            do // Until the second of two attacking cards has been beaten first.
            {
                _session = GameSession.CreateNew(_seed++);
                GameMove attack = _session.LegalMoves
                    .FirstOrDefault(m => m.Type == GameMoveType.AttackWithCards);
                if (attack != null)
                    _session.Play(attack);
                defence = _session.LegalMoves.FirstOrDefault(m =>
                    m.Type == GameMoveType.DefendWithCard && Equals(m.Target, (Card?)attack?.Cards[1]));
            }
            while (defence == null || _session.UnbeatenCards.Count != 2);
            _session.Play(defence);
            TableDisplay display = Display(P2);
            Card unbeaten = _session.UnbeatenCards.Single();
            display.PlayableCards = new[] { unbeaten };
            display.SelectedCards = new[] { _session.GetHand(P2)[0] };

            _view.Render(display);

            List<VisualElement> groups = _root.Q("play-area").Children().ToList();
            Assert.That(groups.Select(group => group.childCount), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(groups[1].Query<CardView>().ToList().Select(card => card.Card),
                Is.EqualTo(new[] { defence.Target, defence.Card }));
            Assert.That(Cards("play-area").Single(card => card.ClassListContains("playable")).Card,
                Is.EqualTo((Card?)unbeaten));
            Assert.That(Cards("player-hand").Count(card => card.ClassListContains("selected")), Is.EqualTo(1));
        }

        [Test]
        public void DeucedPair_IsOneCardWithATopAndABottomHalf()
        {
            _view.Render(Display(P1));

            VisualElement pair = Pairs("player-hand")[0];
            List<CardView> halves = pair.Query<CardView>().ToList();
            Assert.That(halves.Select(half => half.Card), Is.EqualTo(new Card?[]
            {
                C(CardRank.Ace), C(CardRank.Seven, CardSuit.Diamonds)
            }));
            Assert.That(halves.All(half => half.ClassListContains("card--half")), Is.True);
            Assert.That(halves[0].ClassListContains("card--top"), Is.True);
            Assert.That(halves[1].ClassListContains("card--bottom"), Is.True);
            Assert.That(halves.Select(half => half.Q<Label>(className: "card__owner").text),
                Is.EqualTo(new[] { "P1", "P2" }));
        }

        [Test]
        public void DeucedPairs_AreFaceUpInBothHands()
        {
            _view.Render(Display(P1)); // The opponent's other cards are hidden.

            foreach (string hand in new[] { "player-hand", "opponent-hand" })
                Assert.That(Pairs(hand).SelectMany(pair => pair.Query<CardView>().ToList())
                    .Select(half => half.Card), Is.EqualTo(new Card?[]
                {
                    C(CardRank.Ace), C(CardRank.Seven, CardSuit.Diamonds),
                    C(CardRank.Six, CardSuit.Diamonds), C(CardRank.Eight, CardSuit.Diamonds),
                    C(CardRank.Six, CardSuit.Clubs), C(CardRank.Seven, CardSuit.Clubs),
                    C(CardRank.Six, CardSuit.Spades), C(CardRank.Seven, CardSuit.Spades)
                }));
            Assert.That(Text("opponent-name"), Does.EndWith("7 cards"));
        }

        [Test]
        public void ButtonsAndHighlights_FollowTheDisplay()
        {
            var controller = new GameTableController(_ => _session);
            controller.Press(TableAction.TwoPlayers);
            controller.Press(TableAction.Ready);
            _view.Render(controller.Display);

            Assert.That(Cards("player-hand").All(card => card.ClassListContains("playable")), Is.True);
            Assert.That(Cards("opponent-hand").Any(card => card.ClassListContains("playable")), Is.False);
            Assert.That(Pairs("player-hand").All(pair => pair.ClassListContains("playable")), Is.True);
            Assert.That(Pairs("opponent-hand").Any(pair => pair.ClassListContains("playable")), Is.False);
            Assert.That(_root.Q("actions").childCount, Is.Zero);
        }

        [Test]
        public void StartAndConfirmScreens_ShowTheirButtons()
        {
            var controller = new GameTableController(_ => _session);
            _view.Render(controller.Display);
            Assert.That(Text("screen-title"), Is.EqualTo("The Deuce's Deck"));
            Assert.That(ScreenButtons(), Is.EqualTo(new[] { "Play the computer", "Two players", "Settings" }));
            Assert.That(Cards("player-hand").All(card => card.Card == null), Is.True);
            Assert.That(_root.Q("screen").ClassListContains("screen--over-table"), Is.False);

            controller.Press(TableAction.TwoPlayers);
            controller.Press(TableAction.Ready);
            controller.RequestNewGame();
            _view.Render(controller.Display);
            Assert.That(Text("screen-title"), Is.EqualTo("Start a new game?"));
            Assert.That(ScreenButtons(), Is.EqualTo(new[] { "New game", "Menu", "Cancel" }));
            Assert.That(_root.Q("screen").ClassListContains("screen--over-table"), Is.True);
            Assert.That(Cards("opponent-hand").All(card => card.Card == null), Is.True);
        }

        private IEnumerable<string> ScreenButtons() =>
            _root.Q("screen-actions").Query<Button>().ToList().Select(button => button.text);

        [Test]
        public void PassScreen_CoversTheTableAndNoHandIsReadable()
        {
            var controller = new GameTableController(_ => _session);
            controller.Press(TableAction.TwoPlayers);
            controller.Press(TableAction.Ready);
            controller.ClickCard(C(CardRank.Nine));
            controller.Press(TableAction.Continue);
            _view.Render(controller.Display);

            Assert.That(_root.Q("screen").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(Text("screen-title"), Is.EqualTo("Pass to Player 1"));
            Assert.That(_root.Q("screen-actions").Q<Button>().text, Is.EqualTo("Ready"));
            Assert.That(_root.Q<Button>("screen-hands-switch").text, Is.EqualTo("Show both hands"));
            Assert.That(Cards("player-hand").Concat(Cards("opponent-hand"))
                .All(card => card.Card == null), Is.True);

            controller.Press(TableAction.Ready);
            _view.Render(controller.Display);

            Assert.That(_root.Q("screen").style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(Cards("player-hand").All(card => card.Card != null), Is.True);
            Assert.That(Cards("opponent-hand").All(card => card.Card == null), Is.True);
        }

        [TestCase(CardRank.Six, "6")]
        [TestCase(CardRank.Ten, "10")]
        [TestCase(CardRank.Jack, "J")]
        [TestCase(CardRank.Queen, "Q")]
        [TestCase(CardRank.King, "K")]
        [TestCase(CardRank.Ace, "A")]
        public void RankText_UsesClassicLabels(CardRank rank, string expected)
        {
            Assert.That(GameText.Rank(rank), Is.EqualTo(expected));
        }

        [Test]
        public void EveryCard_ShowsItsColour([Values] CardSuit suit)
        {
            CardView view = CardView.FaceUp(C(CardRank.Queen, suit));
            bool isRed = suit is CardSuit.Hearts or CardSuit.Diamonds;
            Assert.That(view.ClassListContains("card--red"), Is.EqualTo(isRed));
            Assert.That(view.ClassListContains("card--black"), Is.EqualTo(!isRed));
        }

        [Test]
        public void GameTableScene_HasLayoutPanelAndTheme()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/GameTable.unity");
            try
            {
                UIDocument document = scene.GetRootGameObjects()
                    .Select(root => root.GetComponent<UIDocument>())
                    .Single(component => component != null);
                Assert.That(document.GetComponent<GameTable>() != null, Is.True);
                Assert.That(document.visualTreeAsset != null, Is.True);
                Assert.That(document.panelSettings != null, Is.True);
                Assert.That(document.panelSettings.themeStyleSheet != null, Is.True);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void Builds_OpenTheGameTable()
        {
            Assert.That(EditorBuildSettings.scenes.First(scene => scene.enabled).path,
                Is.EqualTo("Assets/Scenes/GameTable.unity"));
        }

        [Test]
        public void Layout_WithMissingArea_IsRejected()
        {
            Assert.Throws<InvalidOperationException>(() => new GameTableView(new VisualElement()));
        }
    }
}
