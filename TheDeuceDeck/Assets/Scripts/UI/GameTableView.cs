using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>Draws a TableDisplay on the table layout and reports clicks.</summary>
    public sealed class GameTableView
    {
        private readonly VisualElement _deck;
        private readonly Label _deckCount;
        private readonly VisualElement _discard;
        private readonly Label _discardCount;
        private readonly Label _opponentName;
        private readonly CardStrip _opponentHand;
        private readonly Label _status;
        private readonly VisualElement _play;

        // The cards in the play area in the order of TableSnapshot.Plays.
        private readonly List<CardView> _playedCards = new();
        private readonly Label _playerName;
        private readonly CardStrip _playerHand;
        private readonly VisualElement _actions;
        private readonly VisualElement _log;
        private readonly Button _handsSwitch;
        private readonly VisualElement _screen;
        private readonly Label _screenTitle;
        private readonly VisualElement _screenMessages;
        private readonly VisualElement _screenActions;
        private readonly Button _screenHandsSwitch;

        private readonly VisualElement _settings;
        private readonly SettingRow _handSize;
        private readonly SettingRow _deucedPairs;

        private readonly VisualElement _root;
        private readonly CardMover _mover;
        private readonly DieRoller _roller;
        private readonly DieRoller _secondRoller;
        private readonly Label _dieOwner;
        private readonly Label _secondDieOwner;
        private readonly Label _rollOutcome;
        private readonly VisualElement _screenCard;
        private object _shownRoll;

        private TableDisplay _display;
        private SeenTable _seen;

        /// <summary>The last table the players could see, and where its cards were drawn.</summary>
        private sealed class SeenTable
        {
            public TableDisplay Display;
            public Dictionary<PlayerId, List<(Card? Card, Rect Rect)>> Hands;

            /// <summary>The DEUCED halves in each hand, in the order of UnplayedPairs.</summary>
            public Dictionary<PlayerId, List<Rect>> Halves;
            public List<Rect> Plays;
        }

        /// <summary>How long a card takes to slide to its place. Zero turns this off.</summary>
        public float CardMoveSeconds
        {
            get => _mover.MoveSeconds;
            set => _mover.MoveSeconds = value;
        }

        /// <summary>How long the dice on a screen roll. Zero shows the result at once.</summary>
        public float DieRollSeconds
        {
            get => _roller.RollSeconds;
            set
            {
                _roller.RollSeconds = value;
                _secondRoller.RollSeconds = value * 1.2f; // Two dice never stop together.
            }
        }

        /// <summary>How long the cards moved by the latest Render will take.</summary>
        public float MovementSeconds => _mover.TotalSeconds;

        public event Action<Card> CardClicked;
        public event Action<int> PairClicked;
        public event Action<TableAction> ActionClicked;
        public event Action HandsSwitchClicked;
        public event Action NewGameRequested;

        /// <summary>Raised with 1 or -1 when a number on the Settings screen is changed.</summary>
        public event Action<int> HandSizeClicked;
        public event Action<int> DeucedPairsClicked;

        /// <summary>A number with a button on each side.</summary>
        private sealed class SettingRow
        {
            private readonly Button _less;
            private readonly Label _value;
            private readonly Button _more;

            public SettingRow(VisualElement row, Action<int> onClick)
            {
                _less = Find<Button>(row, "less");
                _value = Find<Label>(row, "value");
                _more = Find<Button>(row, "more");
                _less.clicked += () => onClick(-1);
                _more.clicked += () => onClick(1);
            }

            public void Show(int value, int minimum, int maximum)
            {
                _value.text = value.ToString();
                _less.SetEnabled(value > minimum);
                _more.SetEnabled(value < maximum);
            }
        }

        public GameTableView(VisualElement root)
        {
            _root = root;
            _mover = new CardMover(root);
            _deck = Find<VisualElement>(root, "deck");
            _deckCount = Find<Label>(root, "deck-count");
            _discard = Find<VisualElement>(root, "discard");
            _discardCount = Find<Label>(root, "discard-count");
            _opponentName = Find<Label>(root, "opponent-name");
            _opponentHand = Find<CardStrip>(root, "opponent-hand");
            _status = Find<Label>(root, "status");
            _dieOwner = Find<Label>(root, "screen-die-owner");
            _secondDieOwner = Find<Label>(root, "screen-second-die-owner");
            _rollOutcome = Find<Label>(root, "screen-outcome");
            _screenCard = Find<VisualElement>(root, "screen-card");
            _play = Find<VisualElement>(root, "play-area");
            _playerName = Find<Label>(root, "player-name");
            _playerHand = Find<CardStrip>(root, "player-hand");
            _actions = Find<VisualElement>(root, "actions");
            _log = Find<VisualElement>(root, "log");
            _handsSwitch = Find<Button>(root, "hands-switch");
            _screen = Find<VisualElement>(root, "screen");
            _screenTitle = Find<Label>(root, "screen-title");
            _screenMessages = Find<VisualElement>(root, "screen-messages");
            _roller = new DieRoller(Find<DieView>(root, "screen-die"));
            _secondRoller = new DieRoller(Find<DieView>(root, "screen-second-die"));
            _screenActions = Find<VisualElement>(root, "screen-actions");
            _screenHandsSwitch = Find<Button>(root, "screen-hands-switch");
            _settings = Find<VisualElement>(root, "settings");
            _handSize = new SettingRow(Find<VisualElement>(root, "hand-size"),
                difference => HandSizeClicked?.Invoke(difference));
            _deucedPairs = new SettingRow(Find<VisualElement>(root, "deuced-pairs"),
                difference => DeucedPairsClicked?.Invoke(difference));
            Find<Button>(root, "restart").clicked += () => NewGameRequested?.Invoke();
            _handsSwitch.clicked += () => HandsSwitchClicked?.Invoke();
            _screenHandsSwitch.clicked += () => HandsSwitchClicked?.Invoke();
        }

        public void Render(TableDisplay display)
        {
            RememberCards();
            _mover.Clear();
            _display = display;
            TableSnapshot table = display.Table;
            PlayerId opponent =
                display.Viewer == PlayerId.Player1 ? PlayerId.Player2 : PlayerId.Player1;

            RenderPile(_deck, _deckCount, table.DrawPileCount, CardView.FaceDown);
            RenderPile(_discard, _discardCount, table.DiscardPile.Count,
                () => CardView.FaceUp(table.DiscardPile[^1]));
            RenderLabels(_log, display.Log.Reverse(), "log__line");

            RenderHand(_opponentHand, _opponentName, opponent);
            RenderHand(_playerHand, _playerName, display.Viewer);
            _status.text = display.Status;
            RenderPlays(table);

            RenderActions();
            RenderScreen();
            MoveCards(opponent);
        }

        // The start, settings, roll and pass screens hide the table completely. Movement waits
        // until they are gone, so the next player sees what the last one did.
        private static bool ShowsTable(TableDisplay display) =>
            display.Screen is not (TableScreen.Start or TableScreen.Settings or
                TableScreen.Roll or TableScreen.Pass);

        private void RememberCards()
        {
            if (_display == null || !ShowsTable(_display) || _root.panel == null)
                return;

            List<(Card? Card, Rect Rect)> opponentHand = CurrentRects(CardsIn(_opponentHand));
            List<(Card? Card, Rect Rect)> playerHand = CurrentRects(CardsIn(_playerHand));
            List<(Card? Card, Rect Rect)> opponentHalves = CurrentRects(HalvesIn(_opponentHand));
            List<(Card? Card, Rect Rect)> playerHalves = CurrentRects(HalvesIn(_playerHand));
            List<(Card? Card, Rect Rect)> plays = CurrentRects(_playedCards);
            if (opponentHand == null || playerHand == null || opponentHalves == null ||
                playerHalves == null || plays == null)
                return; // Redrawn before it was ever on screen.

            PlayerId viewer = _display.Viewer;
            PlayerId opponent = viewer == PlayerId.Player1 ? PlayerId.Player2 : PlayerId.Player1;
            _seen = new SeenTable
            {
                Display = _display,
                Hands = new Dictionary<PlayerId, List<(Card?, Rect)>>
                {
                    [viewer] = playerHand,
                    [opponent] = opponentHand
                },
                Halves = new Dictionary<PlayerId, List<Rect>>
                {
                    [viewer] = playerHalves.Select(half => half.Rect).ToList(),
                    [opponent] = opponentHalves.Select(half => half.Rect).ToList()
                },
                Plays = plays.Select(card => card.Rect).ToList()
            };
        }

        private List<(Card?, Rect)> CurrentRects(IEnumerable<CardView> cards)
        {
            var rects = new List<(Card?, Rect)>();
            foreach (CardView card in cards)
            {
                Rect? rect = _mover.CurrentRect(card);
                if (!rect.HasValue)
                    return null;
                rects.Add((card.Card, rect.Value));
            }
            return rects;
        }

        private static List<CardView> CardsIn(CardStrip hand) =>
            hand.Query<CardView>().Where(card => !card.IsHalf).ToList();

        private static List<CardView> HalvesIn(CardStrip hand) =>
            hand.Query<CardView>().Where(card => card.IsHalf).ToList();

        private void MoveCards(PlayerId opponent)
        {
            if (CardMoveSeconds <= 0 || _root.panel == null || !ShowsTable(_display))
                return;

            SeenTable seen = _seen?.Display.GameNumber == _display.GameNumber ? _seen : null;
            TableSnapshot before = seen?.Display.Table;

            MoveHand(_playerHand, _display.Viewer, seen);
            MoveHand(_opponentHand, opponent, seen);

            // CardOrigin.TableCards lists the DEUCED halves first, then the plays.
            IReadOnlyList<CardOrigin> origins = CardOrigin.OfTableCards(before, _display.Table);
            MoveHalves(_playerHand, _display.Viewer, origins, seen);
            MoveHalves(_opponentHand, opponent, origins, seen);

            List<CardView> plays = _playedCards;
            int firstPlay = origins.Count - plays.Count;
            for (int i = 0; i < plays.Count; i++)
            {
                CardOrigin origin = origins[firstPlay + i];
                if (WasPlayed(origin, before))
                    _mover.Shift(plays[i], seen.Plays[PlayIndex(origin, before)]);
                else
                    MoveFrom(origin, plays[i], plays[i].Card, seen);
            }

            MoveDiscards(seen);
        }

        private void MoveHand(CardStrip strip, PlayerId player, SeenTable seen)
        {
            TableSnapshot before = seen?.Display.Table;
            bool isHidden = !_display.VisibleHands.Contains(player);
            bool isSameSide = seen?.Display.Viewer == _display.Viewer;
            IReadOnlyList<CardOrigin> hiddenOrigins = isHidden
                ? CardOrigin.OfHiddenHand(before, _display.Table, player)
                : null;

            List<CardView> cards = CardsIn(strip);
            for (int i = 0; i < cards.Count; i++)
            {
                CardOrigin origin = isHidden
                    ? hiddenOrigins[i]
                    : CardOrigin.OfHandCard(before, player, cards[i].Card.Value);
                if (!origin.IsHandOf(player))
                {
                    MoveFrom(origin, cards[i], isHidden ? null : cards[i].Card, seen);
                    continue;
                }

                // When the players change sides, their hands are simply redrawn.
                if (!isSameSide)
                    continue;
                int previous = isHidden
                    ? i
                    : seen.Hands[player].FindIndex(card => Equals(card.Card, cards[i].Card));
                if (previous >= 0)
                    _mover.Shift(cards[i], seen.Hands[player][previous].Rect);
            }
        }

        // Both players hold every DEUCED card, so it is drawn and moved in both hands.
        private void MoveHalves(
            CardStrip hand, PlayerId player, IReadOnlyList<CardOrigin> origins, SeenTable seen)
        {
            TableSnapshot before = seen?.Display.Table;
            List<CardView> halves = HalvesIn(hand);
            for (int i = 0; i < halves.Count; i++)
            {
                if (origins[i].Place != CardPlace.Table || WasPlayed(origins[i], before))
                    MoveFrom(origins[i], halves[i], halves[i].Card, seen);
                else if (seen.Display.Viewer == _display.Viewer)
                    _mover.Shift(halves[i], seen.Halves[player][origins[i].TableIndex]);
            }
        }

        private static int PlayIndex(CardOrigin origin, TableSnapshot before) =>
            origin.TableIndex - 2 * before.UnplayedPairs.Count;

        /// <summary>True for a card from the play area, false for a DEUCED card in hand.</summary>
        private static bool WasPlayed(CardOrigin origin, TableSnapshot before) =>
            origin.Place == CardPlace.Table && PlayIndex(origin, before) >= 0;

        private void MoveDiscards(SeenTable seen)
        {
            TableSnapshot before = seen?.Display.Table;
            IReadOnlyList<(Card Card, CardOrigin Origin)> discards =
                CardOrigin.OfDiscards(before, _display.Table);
            if (discards.Count == 0)
                return;

            // Only the top card stays drawn. The others, and the old top card
            // they land on, are needed just until everything has arrived.
            VisualElement top = _discard[0];
            if (before.DiscardPile.Count > 0)
                AddTemporaryDiscard(before.DiscardPile[^1]);
            Card topCard = _display.Table.DiscardPile[^1];
            foreach ((Card card, CardOrigin origin) in discards)
                MoveFrom(origin, card.Equals(topCard) ? top : AddTemporaryDiscard(card), card, seen);
            top.BringToFront();
        }

        private CardView AddTemporaryDiscard(Card card)
        {
            CardView view = CardView.FaceUp(card);
            view.AddToClassList("card--stacked");
            _discard.Add(view);
            _mover.RemoveAfterwards(view);
            return view;
        }

        /// <param name="card">Null for a hidden card.</param>
        private void MoveFrom(CardOrigin origin, VisualElement view, Card? card, SeenTable seen)
        {
            switch (origin.Place)
            {
                case CardPlace.Deck:
                    _mover.Deal(view, () => _deck.worldBound);
                    break;
                case CardPlace.Table:
                    TableSnapshot before = seen.Display.Table;
                    if (WasPlayed(origin, before))
                    {
                        Rect playRect = seen.Plays[PlayIndex(origin, before)];
                        _mover.Move(view, () => playRect);
                        break;
                    }

                    // A DEUCED card leaves the hand of whoever has just played it.
                    PlayerId player = _display.Table.Plays[^1].PlayedBy;
                    if (seen.Display.Viewer == _display.Viewer)
                    {
                        Rect halfRect = seen.Halves[player][origin.TableIndex];
                        _mover.Move(view, () => halfRect);
                    }
                    else
                    {
                        _mover.Move(view, () => MiddleOf(HandOf(player)));
                    }
                    break;
                case CardPlace.Hand:
                    // A hidden card starts from the middle of the hand: its real
                    // place would tell something about the cards beside it.
                    int index = card.HasValue && seen.Display.Viewer == _display.Viewer
                        ? seen.Hands[origin.Player].FindIndex(c => Equals(c.Card, card))
                        : -1;
                    if (index >= 0)
                    {
                        Rect handRect = seen.Hands[origin.Player][index].Rect;
                        _mover.Move(view, () => handRect);
                    }
                    else
                    {
                        _mover.Move(view, () => MiddleOf(HandOf(origin.Player)));
                    }
                    break;
            }
        }

        private CardStrip HandOf(PlayerId player) =>
            player == _display.Viewer ? _playerHand : _opponentHand;

        private Rect MiddleOf(VisualElement area)
        {
            Rect card = _deck.worldBound; // The deck slot is as large as a card.
            card.center = area.worldBound.center;
            return card;
        }

        private void RenderScreen()
        {
            _handsSwitch.text = GameText.HandsSwitch(_display.ShowBothHands);
            _screenHandsSwitch.text = _handsSwitch.text;

            bool isOpen = _display.Screen != TableScreen.None;
            bool showsTable = _display.Screen is 
                TableScreen.ConfirmNewGame or TableScreen.Hex or TableScreen.HandOfGod or TableScreen.Won;
            _screen.style.display = isOpen ? DisplayStyle.Flex : DisplayStyle.None;
            _screen.EnableInClassList("screen--over-table", showsTable);
            _screenHandsSwitch.style.display = showsTable || _display.Screen == TableScreen.Settings
                ? DisplayStyle.None
                : DisplayStyle.Flex;
            _status.style.visibility = isOpen ? Visibility.Hidden : Visibility.Visible;
            RenderLabels(_screenMessages, _display.ScreenMessages, "screen__message");
            RenderSettings();
            RollDice();
            RenderScreenTitle();
        }

        private void RenderSettings()
        {
            bool isOpen = _display.Screen == TableScreen.Settings;
            _settings.style.display = isOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (!isOpen)
                return;

            GameRules rules = _display.Rules;
            _handSize.Show(rules.HandSize, GameRules.MinimumHandSize, GameRules.MaximumHandSize);
            _deucedPairs.Show(rules.DeucedPairs, 0, rules.HandSize);
        }

        private void RollDice()
        {
            HexRoll hex = _display.HexRoll;
            HandOfGodThrow god = _display.HandOfGod;
            IReadOnlyList<int> start = _display.StartRolls;
            object roll = (object)hex ?? (object)god ?? start;
            _screen.EnableInClassList("screen--dice", roll != null);
            _screen.EnableInClassList("screen--two-dice", start != null || god != null);
            _screenCard.Clear();
            _screenCard.style.display = god != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (god != null)
                _screenCard.Add(CreatePair(god.Duel.DefendingPair, isPlayable: false));
            if (roll == _shownRoll)
                return; // Still rolling, or already shown.

            _shownRoll = roll;
            _roller.Cancel();
            _secondRoller.Cancel();
            if (hex != null)
                _roller.Roll(hex.Rolled, RenderScreenTitle);
            if (god != null)
            {
                _dieOwner.text = GameText.HandOfGodDie(god, god.Defender, _display.Names);
                _secondDieOwner.text = GameText.HandOfGodDie(god, god.Attacker, _display.Names);
                _roller.Roll(god.DefenderRoll, RenderScreenTitle);
                _secondRoller.Roll(god.AttackerRoll, RenderScreenTitle);
            }
            if (start != null)
            {
                _dieOwner.text = "Player 1";
                _secondDieOwner.text = "Player 2";
                _roller.Roll(start[0], RenderScreenTitle);
                _secondRoller.Roll(start[1], RenderScreenTitle);
            }
        }

        // The result and the buttons appear when the dice have stopped.
        private void RenderScreenTitle()
        {
            HexRoll hex = _display.HexRoll;
            bool isRolling = _roller.IsRolling || _secondRoller.IsRolling;
            if (!isRolling)
                _screenTitle.text = _display.Status;
            else if (hex != null)
                _screenTitle.text = GameText.HexRolling(hex.Player, _display.Names);
            else if (_display.HandOfGod != null)
                _screenTitle.text = GameText.HandOfGodRolling;
            else
                _screenTitle.text = GameText.StartRolling;
            // The half that lost the roll fades. After a tie both are still in the fight.
            HandOfGodThrow god = _display.HandOfGod;
            _screenCard.Query<CardView>().ForEach(half => half.EnableInClassList("card--lost",
                !isRolling && god is { IsTie: false } && !half.Card.Equals(god.Duel.StayingCard)));
            // Hidden rather than removed, so that the panel keeps its size.
            _rollOutcome.text = _display.RollOutcome;
            _rollOutcome.style.display = _display.RollOutcome == null ? DisplayStyle.None : DisplayStyle.Flex;
            _rollOutcome.style.visibility = isRolling ? Visibility.Hidden : Visibility.Visible;
            _screenTitle.EnableInClassList("screen__title--success", !isRolling && hex?.Succeeded == true);
            _screenTitle.EnableInClassList("screen__title--failure", !isRolling && hex?.Succeeded == false);
            _screenActions.style.visibility = isRolling ? Visibility.Hidden : Visibility.Visible;
        }

        private static void RenderPile(
            VisualElement slot, Label countLabel, int count, Func<CardView> createTopCard)
        {
            slot.Clear();
            if (count > 0)
                slot.Add(createTopCard());
            countLabel.text = count.ToString();
        }

        private static void RenderLabels(
            VisualElement container, IEnumerable<string> texts, string className)
        {
            container.Clear();
            foreach (string text in texts)
            {
                var label = new Label(text);
                label.AddToClassList(className);
                container.Add(label);
            }
        }

        private void RenderHand(CardStrip strip, Label nameLabel, PlayerId player)
        {
            bool faceUp = _display.VisibleHands.Contains(player);
            IReadOnlyList<Card> hand = _display.Table.GetHand(player);
            IReadOnlyList<DeucedPair> pairs = _display.Table.UnplayedPairs;
            int total = hand.Count + pairs.Count; // A DEUCED card is one card in each hand.
            string count = total == 1 ? "1 card" : $"{total} cards";
            nameLabel.text = $"{_display.Names[player]}  ·  {count}";
            nameLabel.EnableInClassList("heading--active", player == _display.ActivePlayer);

            strip.Clear();
            foreach (Card card in hand.OrderBy(card => card.Rank).ThenBy(card => card.Suit))
            {
                CardView view = faceUp ? CardView.FaceUp(card) : CardView.FaceDown();
                if (faceUp && _display.PlayableCards.Contains(card))
                    MakeClickable(view, () => CardClicked?.Invoke(card));
                view.EnableInClassList("selected", _display.SelectedCards.Contains(card));
                strip.AddItem(view);
            }
            foreach (DeucedPair pair in pairs)
                strip.AddItem(CreatePair(pair, isPlayable: player == _display.Viewer));
        }

        private void RenderActions()
        {
            _actions.Clear();
            _screenActions.Clear();
            foreach (TableAction action in _display.Actions)
            {
                var button = new Button(() => ActionClicked?.Invoke(action))
                {
                    text = GameText.Button(action),
                    name = action.ToString()
                };
                button.AddToClassList("action");
                VisualElement area = _display.Screen != TableScreen.None
                    ? _screenActions
                    : _actions;
                area.Add(button);
            }
        }

        private static void MakeClickable(VisualElement element, Action onClick)
        {
            element.AddToClassList("playable");
            // One target for the whole card. A tap that touched one half of a DEUCED
            // card and ended on the other would not count as a click.
            element.Query<VisualElement>().Where(part => part != element)
                .ForEach(part => part.pickingMode = PickingMode.Ignore);
            element.RegisterCallback<ClickEvent>(_ => onClick());
        }

        private void RenderPlays(TableSnapshot table)
        {
            _play.Clear();
            _playedCards.Clear();
            // Each attacking card starts a group, and its defence overlaps it.
            var groups = new Dictionary<Card, VisualElement>();
            VisualElement latest = null;
            foreach (AttackPlay play in table.Plays)
            {
                if (play.IsAttack || latest == null)
                    latest = AddGroup();
                if (play.IsAttack && !play.IsLinkedPair)
                    groups[play.Cards[0].Card] = latest;
                VisualElement group = play.Target.HasValue ? groups[play.Target.Value] : latest;
                VisualElement view = CreatePlay(play);
                view.AddToClassList(play.IsAttack ? "play--attack" : "play--defence");
                group.Add(view);
            }
        }

        private VisualElement AddGroup()
        {
            var group = new VisualElement();
            group.AddToClassList("play-group");
            _play.Add(group);
            return group;
        }

        private VisualElement CreatePlay(AttackPlay play)
        {
            var view = new VisualElement();
            view.AddToClassList("play");
            view.EnableInClassList("pair", play.IsLinkedPair);
            for (int i = 0; i < play.Cards.Count; i++)
            {
                PlayedCard played = play.Cards[i];
                CardView card = CardView.FaceUp(played.Card);
                _playedCards.Add(card);
                if (_display.PlayableCards.Contains(played.Card))
                    MakeClickable(card, () => CardClicked?.Invoke(played.Card));
                view.Add(play.IsLinkedPair ? card.AsPairHalf(_display.Names.Number(played.Owner), i == 0) : card);
            }
            if (play.IsLinkedPair)
                MakePairClickable(view, play.PairId.Value);
            return view;
        }

        private VisualElement CreatePair(DeucedPair pair, bool isPlayable)
        {
            var view = new VisualElement();
            view.AddToClassList("pair");
            PlayerNames names = _display.Names;
            view.Add(CardView.FaceUp(pair.FirstHalf).AsPairHalf(names.Number(pair.FirstOwner), true));
            view.Add(CardView.FaceUp(pair.SecondHalf).AsPairHalf(names.Number(pair.SecondOwner), false));
            if (isPlayable)
                MakePairClickable(view, pair.Id);
            return view;
        }

        private void MakePairClickable(VisualElement view, int pairId)
        {
            if (_display.PlayablePairs.Contains(pairId))
                MakeClickable(view, () => PairClicked?.Invoke(pairId));
        }

        private static T Find<T>(VisualElement root, string name) where T : VisualElement =>
            root.Q<T>(name) ?? throw new InvalidOperationException(
                $"The table layout has no {typeof(T).Name} named '{name}'.");
    }
}
