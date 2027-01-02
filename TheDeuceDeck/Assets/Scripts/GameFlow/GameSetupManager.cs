using System;
using System.Collections.Generic;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.GameFlow
{
    public enum SetupParticipant
    {
        FirstRoller,
        SecondRoller
    }

    public sealed class GameSetupResult
    {
        public GameState GameState { get; }
        public SetupParticipant Player1Participant { get; }
        public SetupParticipant Player2Participant { get; }
        public int FirstRoll { get; }
        public int SecondRoll { get; }

        internal GameSetupResult(
            GameState gameState,
            SetupParticipant player1Participant,
            SetupParticipant player2Participant,
            int firstRoll,
            int secondRoll)
        {
            GameState = gameState;
            Player1Participant = player1Participant;
            Player2Participant = player2Participant;
            FirstRoll = firstRoll;
            SecondRoll = secondRoll;
        }
    }

    public sealed class GameSetupManager
    {
        // A roll attempt consists of one D6 roll from each participant.
        public const int MaximumTieRollAttempts = 100;

        private readonly DeckManager _deckManager;
        private readonly Func<int> _rollD6;
        private readonly GameRules _rules;

        public GameSetupManager(DeckManager deckManager, Func<int> rollD6, GameRules rules = null)
        {
            _deckManager = deckManager ??
                throw new ArgumentNullException(nameof(deckManager));
            _rollD6 = rollD6 ??
                throw new ArgumentNullException(nameof(rollD6));
            _rules = rules ?? GameRules.Default;
        }

        public GameSetupResult CreateNewGame()
        {
            // Build into a local state. A failed roll, draw, or validation never
            // exposes a partially initialized game to the caller.
            var gameState = new GameState();
            _deckManager.InitializeDeck(gameState);

            (SetupParticipant player1Participant, int firstRoll, int secondRoll) =
                RollForPlayerOne();
            SetupParticipant player2Participant =
                player1Participant == SetupParticipant.FirstRoller
                    ? SetupParticipant.SecondRoller
                    : SetupParticipant.FirstRoller;

            gameState.SetInitialRoles(PlayerId.Player1, PlayerId.Player2);

            DrawNormalCards(gameState, PlayerId.Player1, _rules.InitialNormalCards);
            DrawNormalCards(gameState, PlayerId.Player2, _rules.InitialNormalCards);

            // Player1 draws all of their halves first, then Player2.
            var player1Halves = new Card[_rules.DeucedPairs];
            for (int i = 0; i < player1Halves.Length; i++)
                player1Halves[i] = DrawNextCard();
            for (int i = 0; i < player1Halves.Length; i++)
                AddInitialTablePair(gameState, i + 1, player1Halves[i], DrawNextCard());

            ValidateInitialState(gameState);

            return new GameSetupResult(
                gameState,
                player1Participant,
                player2Participant,
                firstRoll,
                secondRoll);
        }

        private (SetupParticipant player1Participant, int firstRoll, int secondRoll)
            RollForPlayerOne()
        {
            for (int attempt = 1; attempt <= MaximumTieRollAttempts; attempt++)
            {
                int firstRoll = RollD6();
                int secondRoll = RollD6();
                if (firstRoll == secondRoll)
                {
                    if (attempt == MaximumTieRollAttempts)
                        throw new InvalidOperationException(
                            $"The players tied in all {MaximumTieRollAttempts} role-roll attempts; game setup was aborted.");

                    continue;
                }

                return (
                    firstRoll > secondRoll
                        ? SetupParticipant.FirstRoller
                        : SetupParticipant.SecondRoller,
                    firstRoll,
                    secondRoll);
            }

            throw new InvalidOperationException(
                "Game setup could not determine the initial player roles.");
        }

        private int RollD6()
        {
            int roll = _rollD6();
            if (roll < 1 || roll > 6)
                throw new InvalidOperationException(
                    "The injected D6 roller must return a value from 1 through 6.");
            return roll;
        }

        private void DrawNormalCards(GameState gameState, PlayerId playerId, int count)
        {
            for (int i = 0; i < count; i++)
                gameState.GetPlayer(playerId).AddCard(DrawNextCard());
        }

        private Card DrawNextCard()
        {
            if (!_deckManager.TryDrawNextCard(out Card card))
                throw new InvalidOperationException(
                    "The draw pile ran out during initial setup.");
            return card;
        }

        private static void AddInitialTablePair(
            GameState gameState,
            int pairId,
            Card player1Card,
            Card player2Card)
        {
            var pair = new DeucedPair(
                pairId,
                player1Card,
                PlayerId.Player1,
                player2Card,
                PlayerId.Player2);
            gameState.AddDeucedPairToBothHands(pair);
            gameState.PlayDeucedPair(pairId);
        }

        private void ValidateInitialState(GameState gameState)
        {
            if (gameState.Player1.NormalCardCount != _rules.InitialNormalCards ||
                gameState.Player2.NormalCardCount != _rules.InitialNormalCards ||
                gameState.TableDeucedPairs.Count != _rules.DeucedPairs ||
                gameState.DrawPileCount != DeckManager.TotalDeckSize - 2 * _rules.HandSize ||
                gameState.DiscardPile.Count != 0 ||
                gameState.TableNormalCards.Count != 0)
            {
                throw new InvalidOperationException(
                    "Initial setup did not produce the required hands, pairs, and draw-pile count.");
            }

            if (gameState.GetPlayerCardCountIncludingTableDeucedParticipation(
                    PlayerId.Player1) != _rules.HandSize ||
                gameState.GetPlayerCardCountIncludingTableDeucedParticipation(
                    PlayerId.Player2) != _rules.HandSize)
            {
                throw new InvalidOperationException(
                    $"Each player must have {_rules.HandSize} cards including table DEUCED participation.");
            }

            if (gameState.InitialAttacker != PlayerId.Player1 ||
                gameState.InitialDefender != PlayerId.Player2)
            {
                throw new InvalidOperationException(
                    "Initial attacker and defender roles are incorrect.");
            }

            var cards = new HashSet<Card>();
            AddUnique(cards, gameState.DrawPile);
            AddUnique(cards, gameState.Player1.NormalCards);
            AddUnique(cards, gameState.Player2.NormalCards);
            AddUnique(cards, gameState.TableNormalCards);
            AddUnique(cards, gameState.DiscardPile);
            foreach (DeucedPair pair in gameState.TableDeucedPairs)
            {
                if (pair.FirstOwner != PlayerId.Player1 ||
                    pair.SecondOwner != PlayerId.Player2)
                {
                    throw new InvalidOperationException(
                        "Initial DEUCED pair ownership is incorrect.");
                }

                AddUnique(cards, pair.FirstHalf);
                AddUnique(cards, pair.SecondHalf);
            }

            if (cards.Count != DeckManager.TotalDeckSize)
                throw new InvalidOperationException(
                    "Initial setup did not account for all 36 unique cards.");
        }

        private static void AddUnique(HashSet<Card> cards, IEnumerable<Card> source)
        {
            foreach (Card card in source)
                AddUnique(cards, card);
        }

        private static void AddUnique(HashSet<Card> cards, Card card)
        {
            if (!cards.Add(card))
                throw new InvalidOperationException(
                    $"Card {card} appears in more than one setup location.");
        }
    }
}
