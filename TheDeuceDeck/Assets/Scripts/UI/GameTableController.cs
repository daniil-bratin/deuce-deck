using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.AI;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.UI
{
    /// <summary>
    /// Turns clicks into moves and decides what the table shows. It knows
    /// nothing about visual elements, so it can be tested without a screen.
    /// Clicks that are not currently allowed are ignored.
    /// </summary>
    public sealed class GameTableController
    {
        private const int MaximumLogLines = 12;
        private const int MaximumPassMessages = 6;

        private readonly Func<GameRules, GameSession> _createSession;
        private readonly Func<GameSession, GameMove> _chooseComputerMove;
        private readonly List<string> _log = new();
        private readonly List<string> _sinceHandover = new();

        private GameSession _session;
        private int _gameNumber;
        private bool _showBothHands;
        private bool _hasStarted;
        private bool _isInSettings;
        private GameRules _rules;
        private bool _isConfirmingNewGame;

        // Set while two people are looking at the rolls that decide who starts.
        private IReadOnlyList<int> _startRolls;

        // Who the computer and its opponent are. Both are null with two people.
        private PlayerId? _computer;
        private PlayerId? _human;
        private PlayerNames _names;

        // The player holding the device, or null before anyone has taken it.
        private PlayerId? _viewer;

        // At most one of these is set: cards picked for an attack, defences that
        // differ only in the card they beat, a HEX waiting for confirmation, a
        // rolled HEX or HAND OF GOD waiting for Continue, or a finished attack
        // waiting for it. HAND OF GOD can also wait behind a HEX.
        private readonly List<Card> _selectedCards = new();
        private IReadOnlyList<GameMove> _targetChoices;
        private GameMove _pendingHex;
        private HexRoll _hexRoll;
        private readonly Queue<HandOfGodThrow> _handOfGod = new();
        private GameEvent _finishedAttack;

        // The tables still to be shown for the HAND OF GOD throw that has just been
        // seen, one settled DEUCED at a time. The move is announced after them.
        private readonly Queue<TableSnapshot> _settledSteps = new();
        private HandOfGodThrow _settledThrow;

        // True once the finished attack's cards have been discarded or taken.
        private bool _isAttackCleared;

        // True while the cards of an attack that HAND OF GOD ended stay on the
        // table until Continue, before they are discarded or taken.
        private bool _isShowingSettledCards;

        // True while a player looks at the card they played, before passing the device.
        private bool _isReviewingMove;
        private List<string> _linesAfterContinue = new();

        // The table and events of a move with rolls, to be announced after them.
        private TableSnapshot _tableBeforeMove;
        private TableSnapshot _tableBeforeHandOfGod;
        private IReadOnlyList<GameEvent> _moveEvents;

        // True until every roll of the last move and what it settled has been shown.
        private bool IsShowingRoll =>
            _hexRoll != null || _handOfGod.Count > 0 || _settledSteps.Count > 0;

        public TableDisplay Display { get; private set; }

        public event Action Changed;

        /// <summary>Raised when the players choose other rules, so that they can be saved.</summary>
        public event Action<GameRules> RulesChanged;

        /// <param name="chooseComputerMove">Replaces the standard computer player.</param>
        /// <param name="rules">The rules chosen earlier, or null for the standard ones.</param>
        public GameTableController(
            Func<GameRules, GameSession> createSession,
            Func<GameSession, GameMove> chooseComputerMove = null,
            GameRules rules = null)
        {
            _rules = rules ?? GameRules.Default;
            _chooseComputerMove = chooseComputerMove ?? ComputerPlayer.ChooseMove;
            _createSession = createSession ?? throw new ArgumentNullException(nameof(createSession));
            DealNewGame(); // Waits behind the start screen.
            Refresh();
        }

        public void ClickCard(Card card)
        {
            if (!Display.PlayableCards.Contains(card))
                return;

            if (_targetChoices != null)
            {
                GameMove choice = _targetChoices.First(m => Equals(m.Target, (Card?)card));
                _targetChoices = null;
                PlayOrConfirm(choice);
            }
            else if (_session.LegalMoves.Any(m => m.Cards.Contains(card)))
            {
                // It could attack together with others, so wait for Attack.
                if (!_selectedCards.Remove(card))
                    _selectedCards.Add(card);
                Refresh();
            }
            else
            {
                PlayOneOf(_session.LegalMoves.Where(m => Equals(m.Card, (Card?)card)).ToArray());
            }
        }

        // Asks which attacking card to beat if there is a choice.
        private void PlayOneOf(IReadOnlyList<GameMove> moves)
        {
            if (moves.Count == 1)
            {
                PlayOrConfirm(moves[0]);
                return;
            }

            _targetChoices = moves;
            Refresh();
        }

        private void PlayOrConfirm(GameMove move)
        {
            if (move.Type != GameMoveType.Hex)
            {
                Play(move);
                return;
            }

            _pendingHex = move;
            Refresh();
        }

        public void ClickPair(int pairId)
        {
            if (Display.PlayablePairs.Contains(pairId))
                PlayOneOf(_session.LegalMoves.Where(m => m.PairId == pairId).ToArray());
        }

        /// <summary>Switches between open hands and passing the device.</summary>
        public void ToggleHands()
        {
            _showBothHands = !_showBothHands;
            Refresh();
        }

        /// <summary>Makes the computer's next move. Ignored unless it is the computer's turn.</summary>
        public void PlayComputerMove()
        {
            if (Display.IsComputerTurn)
                Play(_chooseComputerMove(_session));
        }

        // After HAND OF GOD, settles the attacking DEUCED, and then discards or
        // hands over the cards.
        private void ShowNextSettledStep()
        {
            if (_settledSteps.Count > 0)
            {
                _tableBeforeHandOfGod = _settledSteps.Dequeue();
                if (!IsShowingRoll)
                    ReportHandOfGod();
            }
            else
            {
                _isShowingSettledCards = false;
                _isAttackCleared = true;
            }
        }

        private void QueueSettledSteps(HandOfGodThrow roll)
        {
            if (roll.IsTie)
                return;

            // The very last step is also the table of the finished attack, which
            // is shown once the move has been announced.
            _settledThrow = roll;
            IReadOnlyList<TableSnapshot> tables = roll.Duel.Tables;
            int count = _handOfGod.Count > 0 ? tables.Count : tables.Count - 1;
            foreach (TableSnapshot table in tables.Take(count))
                _settledSteps.Enqueue(table);
            if (!IsShowingRoll)
                ReportHandOfGod();
        }

        private void ReportHandOfGod()
        {
            Report(_moveEvents, _tableBeforeMove);
            _isShowingSettledCards = _isAttackCleared;
            _isAttackCleared = false;
        }

        /// <summary>Makes hands larger or smaller. Ignored outside the Settings screen.</summary>
        public void ChangeHandSize(int difference) =>
            ChangeRules(GameRules.Nearest(_rules.HandSize + difference, _rules.DeucedPairs));

        /// <summary>Changes the number of DEUCED cards. Ignored outside the Settings screen.</summary>
        public void ChangeDeucedPairs(int difference) =>
            ChangeRules(GameRules.Nearest(_rules.HandSize, _rules.DeucedPairs + difference));

        private void ChangeRules(GameRules rules)
        {
            if (Display.Screen != TableScreen.Settings ||
                (rules.HandSize == _rules.HandSize && rules.DeucedPairs == _rules.DeucedPairs))
                return;

            _rules = rules;
            DealNewGame(); // The game waiting behind the start screen has the old rules.
            RulesChanged?.Invoke(rules);
            Refresh();
        }

        /// <summary>Asks whether to abandon the game being played.</summary>
        public void RequestNewGame()
        {
            if (Display.Screen != TableScreen.None)
                return;
            _isConfirmingNewGame = true;
            Refresh();
        }

        public void Press(TableAction action)
        {
            if (!Display.Actions.Contains(action))
                return;

            switch (action)
            {
                case TableAction.Beaten when _finishedAttack != null:
                    _isAttackCleared = true;
                    Refresh();
                    break;
                case TableAction.Beaten:
                    Play(GameMove.StopAttack(_session.ActivePlayer.Value));
                    break;
                case TableAction.TakeCards:
                    Play(GameMove.TakeCards(_session.ActivePlayer.Value));
                    break;
                case TableAction.Attack:
                    Play(_selectedCards.Count == 1
                        ? GameMove.AttackWithCard(_session.ActivePlayer.Value, _selectedCards[0])
                        : GameMove.AttackWithCards(_session.ActivePlayer.Value, _selectedCards));
                    break;
                case TableAction.RollHex:
                    Play(_pendingHex);
                    break;
                case TableAction.Cancel:
                    if (_isConfirmingNewGame)
                        _isConfirmingNewGame = false;
                    else
                        ClearChoices();
                    Refresh();
                    break;
                case TableAction.Continue:
                    if (_settledSteps.Count > 0 || _isShowingSettledCards)
                    {
                        ShowNextSettledStep();
                    }
                    else if (IsShowingRoll)
                    {
                        if (_hexRoll == null)
                        {
                            QueueSettledSteps(_handOfGod.Dequeue());
                        }
                        else
                        {
                            _hexRoll = null;
                            if (!IsShowingRoll)
                                Report(_moveEvents, _tableBeforeMove);
                        }
                    }
                    else if (_isReviewingMove)
                    {
                        _isReviewingMove = false;
                    }
                    else
                    {
                        _finishedAttack = null;
                        foreach (string line in _linesAfterContinue)
                            AddToLog(line);
                    }
                    Refresh();
                    break;
                case TableAction.Ready:
                    _startRolls = null;
                    HandOverTo(_session.ActivePlayer.Value);
                    Refresh();
                    break;
                case TableAction.NewGame:
                    DealNewGame();
                    StartGame(_computer.HasValue);
                    break;
                case TableAction.PlayComputer:
                    StartGame(true);
                    break;
                case TableAction.TwoPlayers:
                    StartGame(false);
                    break;
                case TableAction.Menu:
                    DealNewGame();
                    _hasStarted = false;
                    Refresh();
                    break;
                case TableAction.Settings:
                    _isInSettings = true;
                    Refresh();
                    break;
                case TableAction.DefaultSettings:
                    ChangeRules(GameRules.Default);
                    break;
                case TableAction.Done:
                    _isInSettings = false;
                    Refresh();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        private void DealNewGame()
        {
            _session = _createSession(_rules);
            _gameNumber++;
            _log.Clear();
            _sinceHandover.Clear();
            _viewer = null;
            ClearChoices();
            _startRolls = null;
            _hexRoll = null;
            _handOfGod.Clear();
            _settledSteps.Clear();
            _isShowingSettledCards = false;
            _isReviewingMove = false;
            _isConfirmingNewGame = false;
            _finishedAttack = null;
        }

        private void ClearChoices()
        {
            _selectedCards.Clear();
            _targetChoices = null;
            _pendingHex = null;
        }

        private void StartGame(bool againstComputer)
        {
            // The left die, or the person playing the computer, rolls first.
            bool firstRollerWon = _session.Setup.Player1Participant == SetupParticipant.FirstRoller;
            _human = againstComputer
                ? firstRollerWon ? PlayerId.Player1 : PlayerId.Player2
                : null;
            _computer = againstComputer
                ? firstRollerWon ? PlayerId.Player2 : PlayerId.Player1
                : null;
            _names = new PlayerNames(_computer, isSwapped: !againstComputer && !firstRollerWon);
            _viewer = _human;
            _hasStarted = true;

            int first = _session.Setup.FirstRoll, second = _session.Setup.SecondRoll;
            if (!againstComputer)
                _startRolls = new[] { first, second };
            AddToLog($"{_names[PlayerId.Player1]} won the roll " +
                $"{Math.Max(first, second)} to {Math.Min(first, second)}");
            AddToLog($"Round 1: {_names[_session.Attacker]} attacks");
            Refresh();
        }

        private void AddToLog(string line)
        {
            _log.Add(line);
            _sinceHandover.Add(line);
        }

        private void HandOverTo(PlayerId player)
        {
            _viewer = player;
            _sinceHandover.Clear();
        }

        private void Play(GameMove move)
        {
            TableSnapshot before = _session.CaptureTable();
            Card? attackingCard = _session.AttackToBeat(move);
            IReadOnlyList<GameEvent> events = _session.Play(move);
            ClearChoices();
            _tableBeforeMove = before;
            _moveEvents = events;
            QueueHandOfGod(events);

            if (move.Type == GameMoveType.Hex)
            {
                GameEvent result = events.Single(e => e.Type == GameEventType.HexResolved);
                _hexRoll = new HexRoll
                {
                    Player = move.Player,
                    AttackingCard = attackingCard.Value,
                    DefendingCard = move.Card.Value,
                    Needed = result.Value.Value,
                    // HAND OF GOD may roll too, but only after the HEX.
                    Rolled = events.First(e => e.Type == GameEventType.DiceRolled).Value.Value,
                    Succeeded = result.Succeeded.Value
                };
            }
            else if (!IsShowingRoll)
            {
                Report(events, before);
                _isReviewingMove = _finishedAttack == null;
            }
            Refresh();
        }

        private void QueueHandOfGod(IReadOnlyList<GameEvent> events)
        {
            GameEvent started = events.FirstOrDefault(e => e.Type == GameEventType.AutoHandOfGodStarted);
            if (started == null)
                return;

            _tableBeforeHandOfGod = started.Table;
            foreach (HandOfGodDuel duel in started.Duels)
            {
                foreach ((int defender, int attacker) in duel.Throws)
                {
                    _handOfGod.Enqueue(new HandOfGodThrow
                    {
                        Duel = duel,
                        Defender = started.Table.Defender,
                        Attacker = started.Table.Attacker,
                        DefenderRoll = defender,
                        AttackerRoll = attacker
                    });
                }
            }
        }

        // Announces what a move did. The caller refreshes the display.
        private void Report(IReadOnlyList<GameEvent> events, TableSnapshot before)
        {
            GameMove move = events.First(e => e.Type == GameEventType.MovePlayed).Move;

            // What follows the end of an attack is announced after Continue.
            _linesAfterContinue = new List<string>();
            foreach (GameEvent e in events)
            {
                if (e.Type == GameEventType.RoundStarted &&
                    GameText.DescribeNewPairs(events) is string created)
                    _linesAfterContinue.Add(created);

                string returned = _finishedAttack == null
                    ? GameText.DescribeReturn(e, _names)
                    : null;
                string line = GameText.Describe(e, before, _names) ?? returned;
                if (line != null && _finishedAttack == null)
                    AddToLog(line);
                else if (line != null)
                    _linesAfterContinue.Add(line);
                if (e.Type == GameEventType.AttackEnded)
                    _finishedAttack = e;
            }

            // An attack can also be beaten by the defender's last card. Then that
            // card is shown first, and Beaten clears the table.
            _isAttackCleared = _finishedAttack != null &&
                (_finishedAttack.Outcome == AttackOutcome.Successful ||
                 move.Type == GameMoveType.StopAttack);
        }

        private void Refresh()
        {
            if (_log.Count > MaximumLogLines)
                _log.RemoveRange(0, _log.Count - MaximumLogLines);

            // The device changes hands only when the other player has to move,
            // so whoever rolled for HEX or ended an attack also sees the result.
            PlayerId? next = _hasStarted && _startRolls == null &&
                !IsShowingRoll && _finishedAttack == null
                ? _session.ActivePlayer
                : null;
            bool isComputerNext = next.HasValue && next == _computer;
            if (_computer.HasValue)
                next = null; // The person keeps the device.
            if (_showBothHands && next.HasValue && _viewer != next)
                HandOverTo(next.Value);

            // There is nothing to wait for unless the device is about to be passed.
            _isReviewingMove &= next.HasValue && _viewer != next;
            if (_isReviewingMove)
                next = null;

            TableScreen screen = CurrentScreen(next);
            bool isInPlay = screen == TableScreen.None && !IsShowingRoll &&
                _finishedAttack == null && !_isReviewingMove;
            bool isWaiting = !isInPlay || isComputerNext;
            IReadOnlyList<GameMove> moves = isWaiting ? Array.Empty<GameMove>() : _session.LegalMoves;

            Display = new TableDisplay
            {
                Table = CurrentTable(),
                GameNumber = _gameNumber,
                Viewer = next ?? _viewer ?? PlayerId.Player1,
                ShowBothHands = _showBothHands,
                VisibleHands = VisibleHands(screen),
                Screen = screen,
                ScreenMessages = ScreenMessages(screen),
                HexRoll = _hexRoll,
                HandOfGod = screen == TableScreen.HandOfGod ? _handOfGod.Peek() : null,
                RollOutcome = screen == TableScreen.HandOfGod
                    ? GameText.HandOfGodOutcome(_handOfGod.Peek())
                    : null,
                StartRolls = _startRolls,
                Rules = _rules,
                ActivePlayer = isInPlay ? _session.ActivePlayer : null,
                Names = _names,
                IsComputerTurn = isInPlay && isComputerNext,
                Status = StatusText(screen),
                Log = _log.ToArray(),
                PlayableCards = PlayableCards(moves),
                SelectedCards = SelectedCards(),
                PlayablePairs = moves
                    .Where(m => _pendingHex == null && _targetChoices == null &&
                        _selectedCards.Count == 0 && m.PairId.HasValue)
                    .Select(m => m.PairId.Value).ToHashSet(),
                Actions = AvailableActions(screen, moves)
            };
            Changed?.Invoke();
        }

        private IReadOnlyCollection<Card> SelectedCards()
        {
            Card? used = (_pendingHex ?? _targetChoices?[0])?.Card;
            return used.HasValue ? new[] { used.Value } : _selectedCards.ToArray();
        }

        private IReadOnlyCollection<Card> PlayableCards(IReadOnlyList<GameMove> moves)
        {
            if (moves.Count == 0 || _pendingHex != null)
                return Array.Empty<Card>();
            if (_targetChoices != null)
                return _targetChoices.Select(m => m.Target.Value).ToHashSet();
            if (_selectedCards.Count == 0)
                return moves.Where(m => m.Card.HasValue).Select(m => m.Card.Value).ToHashSet();

            // A picked card can be put back; others must fit the attack so far.
            return moves
                .Where(m => m.Cards.Count == _selectedCards.Count + 1 &&
                    _selectedCards.All(card => m.Cards.Contains(card)))
                .SelectMany(m => m.Cards).Concat(_selectedCards).ToHashSet();
        }

        // The discard pile changes only when an attack has been cleared.
        private TableSnapshot CurrentTable()
        {
            if (_hexRoll != null)
                return _tableBeforeMove;
            if (_settledSteps.Count > 0)
                return _settledSteps.Peek();
            if (_handOfGod.Count > 0)
                return _tableBeforeHandOfGod;
            if (_finishedAttack == null)
                return _session.CaptureTable();
            return _isAttackCleared
                ? _finishedAttack.Table.WithAttackCleared(
                    _finishedAttack.Outcome.Value, _session.DiscardPile)
                : _finishedAttack.Table;
        }

        private TableScreen CurrentScreen(PlayerId? next)
        {
            if (!_hasStarted)
                return _isInSettings ? TableScreen.Settings : TableScreen.Start;
            if (_startRolls != null)
                return TableScreen.Roll;
            if (_hexRoll != null)
                return TableScreen.Hex;
            if (_isConfirmingNewGame)
                return TableScreen.ConfirmNewGame;
            if (_settledSteps.Count > 0)
                return TableScreen.None;
            if (_handOfGod.Count > 0)
                return TableScreen.HandOfGod;
            if (next.HasValue && _viewer != next)
                return TableScreen.Pass;
            return _session.IsGameOver && _finishedAttack == null
                ? TableScreen.Won
                : TableScreen.None;
        }

        private IReadOnlyList<string> ScreenMessages(TableScreen screen)
        {
            switch (screen)
            {
                case TableScreen.Start:
                    return new[] { GameText.Introduction, GameText.RulesSummary(_rules) };
                case TableScreen.Settings:
                    return new[] { GameText.SettingsNote };
                case TableScreen.Roll:
                    return new[] { GameText.StartRollRule };
                case TableScreen.Pass:
                    return _sinceHandover
                        .Skip(_sinceHandover.Count - MaximumPassMessages).ToArray();
                case TableScreen.ConfirmNewGame:
                    return new[] { GameText.ConfirmNewGameWarning };
                case TableScreen.Hex:
                    return GameText.HexDetails(_hexRoll);
                case TableScreen.HandOfGod:
                    return GameText.HandOfGodDetails(_handOfGod.Peek());
                case TableScreen.Won:
                    PlayerId loser = _session.Winner == PlayerId.Player1
                        ? PlayerId.Player2
                        : PlayerId.Player1;
                    return GameText.GameSummary(
                        _session.RoundNumber, loser, _session.GetCardCount(loser), _names);
                default:
                    return Array.Empty<string>();
            }
        }

        private IReadOnlyCollection<PlayerId> VisibleHands(TableScreen screen)
        {
            if (screen is TableScreen.Start or TableScreen.Settings or TableScreen.Roll or TableScreen.Pass)
                return Array.Empty<PlayerId>();
            return _showBothHands || screen == TableScreen.Won
                ? new[] { PlayerId.Player1, PlayerId.Player2 }
                : new[] { _viewer.Value };
        }

        private string StatusText(TableScreen screen)
        {
            switch (screen)
            {
                case TableScreen.Start:
                    return GameText.Title;
                case TableScreen.Settings:
                    return GameText.Settings;
                case TableScreen.Roll:
                    return GameText.StartRollResult(_startRolls);
                case TableScreen.Pass:
                    return GameText.PassTo(_session.ActivePlayer.Value, _names);
                case TableScreen.ConfirmNewGame:
                    return GameText.ConfirmNewGame;
                case TableScreen.Hex:
                    return GameText.HexResult(_hexRoll);
                case TableScreen.HandOfGod:
                    return GameText.HandOfGodResult(_handOfGod.Peek(), _names);
                case TableScreen.Won:
                    return $"{_names[_session.Winner.Value]} wins!";
            }

            if (_settledSteps.Count > 0)
                return GameText.HandOfGodOutcome(_settledThrow);
            if (_finishedAttack != null)
                return GameText.AttackResult(_finishedAttack, _names);
            if (_pendingHex != null)
                return GameText.HexPrompt(_pendingHex.Card.Value,
                    AttackManager.CalculateHexDifficulty(
                        _session.AttackToBeat(_pendingHex).Value, _pendingHex.Card.Value));
            if (_targetChoices != null)
                return GameText.ChooseTarget;
            if (_selectedCards.Count > 0)
                return GameText.SelectAttack(_selectedCards[0].Rank, _selectedCards.Count);
            return GameText.Turn(
                _session.ActivePlayer.Value,
                _session.ActivePlayer == _session.Attacker,
                _names,
                _session.UnbeatenCards.Count);
        }

        private IReadOnlyList<TableAction> AvailableActions(
            TableScreen screen, IReadOnlyList<GameMove> moves)
        {
            switch (screen)
            {
                case TableScreen.Start:
                    return new[] { TableAction.PlayComputer, TableAction.TwoPlayers, TableAction.Settings };
                case TableScreen.Settings:
                    return new[] { TableAction.DefaultSettings, TableAction.Done };
                case TableScreen.Won:
                    return new[] { TableAction.NewGame, TableAction.Menu };
                case TableScreen.Roll:
                case TableScreen.Pass:
                    return new[] { TableAction.Ready };
                case TableScreen.Hex:
                case TableScreen.HandOfGod:
                    return new[] { TableAction.Continue };
                case TableScreen.ConfirmNewGame:
                    return new[] { TableAction.NewGame, TableAction.Menu, TableAction.Cancel };
            }

            if (_isShowingSettledCards || _settledSteps.Count > 0)
                return new[] { TableAction.Continue };
            if (_finishedAttack != null && !_isAttackCleared)
                return new[] { TableAction.Beaten };
            if (_finishedAttack != null || _isReviewingMove)
                return new[] { TableAction.Continue };
            if (_pendingHex != null)
                return new[] { TableAction.RollHex, TableAction.Cancel };
            if (_targetChoices != null)
                return new[] { TableAction.Cancel };
            if (_selectedCards.Count > 0)
                return new[] { TableAction.Attack, TableAction.Cancel };

            var actions = new List<TableAction>();
            if (moves.Any(m => m.Type == GameMoveType.StopAttack))
                actions.Add(TableAction.Beaten);
            if (moves.Any(m => m.Type == GameMoveType.TakeCards))
                actions.Add(TableAction.TakeCards);
            return actions;
        }
    }
}
