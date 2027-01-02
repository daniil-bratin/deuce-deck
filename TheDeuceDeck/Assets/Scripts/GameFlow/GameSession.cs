using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.GameFlow
{
    /// <summary>
    /// Runs one complete game and is the only class a UI or AI needs. Ask for
    /// LegalMoves, pass one to Play, and use the returned events to show what
    /// happened. Automatic HAND OF GOD, cleanup, drawing and the start of the
    /// next round all happen inside Play.
    /// </summary>
    public sealed class GameSession
    {
        private readonly GameState _state;
        private readonly AttackManager _attackManager;
        private readonly AttackFinalizationService _finalizationService;
        private readonly Func<int> _rollD6;

        private List<GameEvent> _events = new();
        private Func<PlayerId> _nextRoller;

        /// <summary>Raised after each move, once the game has settled, with everything it caused.</summary>
        public event Action<IReadOnlyList<GameEvent>> MoveCompleted;

        /// <summary>The setup rolls and which participant became Player 1.</summary>
        public GameSetupResult Setup { get; }

        public GameRules Rules { get; }

        public int RoundNumber { get; private set; }
        public PlayerId Attacker { get; private set; }
        public PlayerId Defender { get; private set; }

        /// <summary>The player who must move, or null once the game is over.</summary>
        public PlayerId? ActivePlayer => IsGameOver
            ? null
            : _attackManager.Phase == AttackPhase.AwaitingAttackerPlay ? Attacker : Defender;

        /// <summary>Every move the active player can make. Empty only when the game is over.</summary>
        public IReadOnlyList<GameMove> LegalMoves { get; private set; }

        public bool IsGameOver => _state.IsGameOver;
        public PlayerId? Winner => _state.Winner;

        public int DrawPileCount => _state.DrawPileCount;
        public IReadOnlyList<Card> DiscardPile => _state.DiscardPile;
        public IReadOnlyList<TablePlayEntry> Table => _state.TablePlayOrder;
        public IReadOnlyList<DeucedPair> TablePairs => _state.TableDeucedPairs;
        public IReadOnlyList<DeucedPair> FuzzyPairs => _state.FuzzyPairs;

        /// <summary>
        /// The attacks and defences of the current attack, in order. Empty at
        /// the start of a round and once the game is over; the AttackEnded
        /// event carries the final table of the attack that just finished.
        /// </summary>
        public IReadOnlyList<AttackPlay> Plays { get; private set; } = Array.Empty<AttackPlay>();

        /// <summary>Linked pairs on the table that have not been played in this attack.</summary>
        public IEnumerable<DeucedPair> UnplayedTablePairs =>
            _state.TableDeucedPairs.Where(pair => Plays.All(play => play.PairId != pair.Id));

        /// <summary>Linked pairs held in hand. They always belong to both players.</summary>
        public IReadOnlyList<DeucedPair> HandPairs => _state.Player1.DeucedCards;

        /// <summary>Attacking cards the defender still has to beat. Empty for a DEUCED attack.</summary>
        public IReadOnlyList<Card> UnbeatenCards => _attackManager.UnbeatenCards;

        /// <summary>The attack to beat: a normal card (the first of several) or a pair, never both.</summary>
        public Card? LatestAttackingCard => _attackManager.LatestAttackingCard;
        public DeucedPair LatestAttackingPair => _attackManager.LatestAttackingPair;

        /// <param name="seed">Makes the shuffle and every die roll repeatable.</param>
        /// <param name="rules">The standard rules if null.</param>
        public static GameSession CreateNew(int? seed = null, GameRules rules = null)
        {
            var random = seed.HasValue ? new Random(seed.Value) : new Random();
            return new GameSession(new DeckManager(random.Next), () => random.Next(1, 7), rules);
        }

        public GameSession(DeckManager deckManager, Func<int> rollD6, GameRules rules = null)
        {
            _rollD6 = rollD6 ?? throw new ArgumentNullException(nameof(rollD6));
            Rules = rules ?? GameRules.Default;
            Setup = new GameSetupManager(deckManager, rollD6, Rules).CreateNewGame();
            _state = Setup.GameState;
            _attackManager = new AttackManager(
                _state, new CardComparisonEngine(), new ComparisonResultApplier(), RollAndReport);
            _finalizationService = new AttackFinalizationService(new ReplenishmentManager(_state, Rules));
            StartRound(_state.InitialAttacker.Value, _state.InitialDefender.Value);
        }

        /// <summary>Copies everything visible on the table, which later moves will not change.</summary>
        public TableSnapshot CaptureTable() => new(this);

        /// <summary>The player's normal cards. Linked pairs are in HandPairs.</summary>
        public IReadOnlyList<Card> GetHand(PlayerId player) => _state.GetPlayer(player).NormalCards;

        /// <summary>Cards held for the victory rule, counting linked pairs in hand and on the table.</summary>
        public int GetCardCount(PlayerId player) =>
            _state.GetPlayerCardCountIncludingTableDeucedParticipation(player);

        public bool IsLegal(GameMove move) => move != null && LegalMoves.Contains(move);

        /// <summary>
        /// Plays a legal move and everything that follows automatically, and
        /// returns the resulting events in order. An illegal move throws and
        /// changes nothing.
        /// </summary>
        public IReadOnlyList<GameEvent> Play(GameMove move)
        {
            if (move == null)
                throw new ArgumentNullException(nameof(move));
            if (!IsLegal(move))
                throw new InvalidOperationException($"Illegal move: {move}.");

            _events = new List<GameEvent> { GameEvent.MovePlayed(move) };
            _nextRoller = () => move.Player;
            ReportCardMoves(() => Execute(move));

            if (_attackManager.Phase == AttackPhase.PendingAutoHandOfGod)
                ResolveAutoHandOfGod();
            Plays = AttackPlay.Capture(_attackManager.AttackHistory, _state);
            if (_attackManager.Phase == AttackPhase.Ended)
                EndRound();
            else
                LegalMoves = _attackManager.GetLegalMoves();

            IReadOnlyList<GameEvent> events = _events.AsReadOnly();
            MoveCompleted?.Invoke(events);
            return events;
        }

        /// <summary>The attacking card this defence or HEX is played against.</summary>
        public Card? AttackToBeat(GameMove move) => move.Target ?? LatestAttackingCard;

        private void Execute(GameMove move)
        {
            if (move.Target.HasValue)
                _attackManager.SelectAttackToBeat(move.Target.Value);

            switch (move.Type)
            {
                case GameMoveType.AttackWithCard:
                    _attackManager.PlayAttackingCard(move.Player, move.Card.Value);
                    break;
                case GameMoveType.AttackWithCards:
                    _attackManager.PlayAttackingCards(move.Player, move.Cards);
                    break;
                case GameMoveType.AttackWithPair:
                    _attackManager.PlayAttackingDeucedPair(move.Player, move.PairId.Value);
                    break;
                case GameMoveType.StopAttack:
                    _attackManager.StopAttack(move.Player);
                    break;
                case GameMoveType.DefendWithCard:
                    _attackManager.PlayDefendingCard(move.Player, move.Card.Value);
                    break;
                case GameMoveType.DefendWithPair:
                    if (_state.TableDeucedPairs.Any(pair => pair.Id == move.PairId))
                        _attackManager.PlayDefendingTableDeucedPair(move.Player, move.PairId.Value);
                    else
                        _attackManager.PlayDefendingDeucedPair(move.Player, move.PairId.Value);
                    break;
                case GameMoveType.Hex:
                    HexResult hex = _attackManager.AttemptHex(move.Player, move.Card.Value);
                    if (!hex.Attempted)
                        throw new InvalidOperationException(hex.Reason);
                    _events.Add(GameEvent.HexResolved(
                        move.Player, hex.Difficulty.Value, hex.Succeeded));
                    break;
                case GameMoveType.TakeCards:
                    _attackManager.TakeCards(move.Player);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(move));
            }
        }

        private void ResolveAutoHandOfGod()
        {
            Plays = AttackPlay.Capture(_attackManager.AttackHistory, _state);
            GameEvent started = GameEvent.AutoHandOfGodStarted(CaptureTable());
            _events.Add(started);

            // Each duel, and each re-roll of a tie, is defender first, then attacker.
            bool defenderRolls = false;
            _nextRoller = () =>
            {
                defenderRolls = !defenderRolls;
                return defenderRolls ? Defender : Attacker;
            };
            ReportCardMoves(() => started.Duels = _attackManager.ExecuteAutoHandOfGod(duel =>
            {
                Plays = AttackPlay.Capture(_attackManager.AttackHistory, _state);
                duel.Tables = duel.Tables.Append(CaptureTable()).ToArray();
            }));
        }

        private void EndRound()
        {
            _events.Add(GameEvent.AttackEnded(
                _state.CurrentAttackOutcome.Value, CaptureTable()));

            AttackFinalizationResult result = null;
            ReportCardMoves(() => result = _finalizationService.FinalizeAttack(_attackManager));
            Plays = Array.Empty<AttackPlay>();

            if (result.Winner.HasValue)
            {
                LegalMoves = Array.Empty<GameMove>();
                _events.Add(GameEvent.GameWon(result.Winner.Value));
                return;
            }

            StartRound(result.NextAttacker, result.NextDefender);
            _events.Add(GameEvent.RoundStarted(Attacker, RoundNumber));
        }

        private void StartRound(PlayerId attacker, PlayerId defender)
        {
            _attackManager.BeginAttack(attacker, defender);
            Attacker = attacker;
            Defender = defender;
            RoundNumber++;
            LegalMoves = _attackManager.GetLegalMoves();
        }

        private int RollAndReport()
        {
            int roll = _rollD6();
            _events.Add(GameEvent.DiceRolled(_nextRoller(), roll));
            return roll;
        }

        // Comparing where every card is before and after a step reports all
        // movement without each rule having to announce its own.
        private void ReportCardMoves(Action step)
        {
            List<(Card Card, CardLocation Location)> before = LocateCards();
            step();
            Dictionary<Card, CardLocation> after =
                LocateCards().ToDictionary(entry => entry.Card, entry => entry.Location);

            foreach ((Card card, CardLocation from) in before)
            {
                CardLocation to = after[card];
                if (from.Zone != to.Zone || from.Player != to.Player)
                    _events.Add(GameEvent.CardMoved(card, from, to));
            }
        }

        // Table first and draw pile last, so cleanup is reported before draws.
        private List<(Card Card, CardLocation Location)> LocateCards()
        {
            var cards = new List<(Card, CardLocation)>(DeckManager.TotalDeckSize);

            void AddCards(IEnumerable<Card> source, CardZone zone, PlayerId? player = null)
            {
                foreach (Card card in source)
                    cards.Add((card, new CardLocation(zone, player)));
            }

            void AddPairs(IEnumerable<DeucedPair> source, CardZone zone) =>
                AddCards(source.SelectMany(pair => new[] { pair.FirstHalf, pair.SecondHalf }), zone);

            AddCards(_state.TableNormalCards, CardZone.Table);
            AddPairs(_state.TableDeucedPairs, CardZone.TablePair);
            AddCards(_state.Player1.NormalCards, CardZone.Hand, PlayerId.Player1);
            AddCards(_state.Player2.NormalCards, CardZone.Hand, PlayerId.Player2);
            AddPairs(_state.Player1.DeucedCards, CardZone.HandPair);
            AddCards(_state.DiscardPile, CardZone.DiscardPile);
            AddCards(_state.DrawPile, CardZone.DrawPile);
            return cards;
        }
    }
}
