using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.Rules
{
    public sealed class ComparisonResultApplier
    {
        private sealed class PairResolutionGroup
        {
            public DeucedPair Pair { get; }
            public List<CardResolution> Resolutions { get; } = new();

            public PairResolutionGroup(DeucedPair pair)
            {
                Pair = pair;
            }
        }

        public void Apply(GameState gameState, ComparisonResult result)
        {
            if (gameState == null)
                throw new ArgumentNullException(nameof(gameState));
            if (result == null)
                throw new ArgumentNullException(nameof(result));
            if (!result.IsValidDefence)
                throw new InvalidOperationException("Cannot apply an invalid defence.");

            if (result.CreatesFuzzyState)
            {
                ApplyFuzzyState(gameState, result);
                return;
            }

            var normalResolutions = new List<CardResolution>();
            var pairGroups = new List<PairResolutionGroup>();
            var seenCards = new HashSet<Card>();

            foreach (CardResolution resolution in result.Resolutions)
            {
                if (!seenCards.Add(resolution.Card))
                    throw new InvalidOperationException(
                        $"Card {resolution.Card} appears more than once in the comparison result.");

                bool isNormalOnTable = gameState.TableNormalCards.Contains(resolution.Card);
                DeucedPair pair = FindDeucedPairOnTable(
                    gameState, resolution.Card, resolution.Owner);

                if (isNormalOnTable && pair != null)
                    throw new InvalidOperationException(
                        $"Card {resolution.Card} exists both as a normal table card and as a DEUCED half.");

                if (isNormalOnTable)
                {
                    ValidateNormalSource(gameState, resolution);
                    normalResolutions.Add(resolution);
                    continue;
                }

                if (pair == null)
                    throw new InvalidOperationException(
                        $"Card {resolution.Card} was not found on the table.");

                ValidatePairSource(pair, resolution);
                FindOrCreateGroup(pairGroups, pair).Resolutions.Add(resolution);
            }

            ValidatePairGroups(pairGroups);
            ValidateDestinations(gameState, result.Resolutions, pairGroups);

            // Validate the whole result before the first move. These operations
            // are then deterministic and cannot fail on the checked state.
            foreach (PairResolutionGroup group in pairGroups)
                ApplyPairResolutions(gameState, group);

            foreach (CardResolution resolution in normalResolutions)
                ApplyNormalResolution(gameState, resolution);
        }

        private static void ApplyFuzzyState(GameState gameState, ComparisonResult result)
        {
            if (result.Resolutions.Count != 0 || result.FuzzyPairs.Count != 2)
                throw new InvalidOperationException(
                    "A DEUCED vs DEUCED comparison must contain exactly two pairs and no card resolutions.");

            var seenPairs = new HashSet<DeucedPair>();
            var seenPairIds = new HashSet<int>();
            foreach (DeucedPair pair in result.FuzzyPairs)
            {
                if (pair == null || !seenPairs.Add(pair) || !seenPairIds.Add(pair.Id) ||
                    !gameState.TableDeucedPairs.Contains(pair))
                    throw new InvalidOperationException(
                        "Each FUZZY STATE pair must be a distinct pair on the table.");
            }

            foreach (DeucedPair pair in result.FuzzyPairs)
            {
                if (!gameState.FuzzyPairs.Contains(pair))
                    gameState.MarkPairAsFuzzy(pair.Id);
            }
        }

        private static void ValidateNormalSource(GameState gameState, CardResolution resolution)
        {
            int matches = 0;
            foreach (TablePlayEntry entry in gameState.TablePlayOrder)
            {
                if (entry.Type != TablePlayType.NormalCard ||
                    !entry.Card.HasValue || !entry.Card.Value.Equals(resolution.Card))
                    continue;

                matches++;
                if (!entry.Owner.HasValue)
                    throw new InvalidOperationException("A normal table card has no recorded owner.");
                if (resolution.Disposition == CardDisposition.ReturnToOwnerAsNormal &&
                    entry.Owner.Value != resolution.Owner)
                    throw new InvalidOperationException("A returned normal card has the wrong owner.");
            }

            if (matches != 1)
                throw new InvalidOperationException(
                    "A normal table card must have exactly one matching table-order entry.");
        }

        private static void ValidatePairSource(DeucedPair pair, CardResolution resolution)
        {
            bool isFirst = resolution.Card.Equals(pair.FirstHalf) && resolution.Owner == pair.FirstOwner;
            bool isSecond = resolution.Card.Equals(pair.SecondHalf) && resolution.Owner == pair.SecondOwner;
            if (!isFirst && !isSecond)
                throw new InvalidOperationException("A DEUCED half resolution has the wrong owner.");
        }

        private static void ValidatePairGroups(List<PairResolutionGroup> groups)
        {
            foreach (PairResolutionGroup group in groups)
            {
                if (group.Pair.FirstHalf.Equals(group.Pair.SecondHalf) ||
                    group.Resolutions.Count != 2)
                    throw new InvalidOperationException(
                        "Both distinct halves of a DEUCED pair must be resolved exactly once.");

                bool firstHalfResolved = false;
                bool secondHalfResolved = false;
                foreach (CardResolution resolution in group.Resolutions)
                {
                    if (resolution.Card.Equals(group.Pair.FirstHalf) &&
                        resolution.Owner == group.Pair.FirstOwner)
                        firstHalfResolved = true;
                    if (resolution.Card.Equals(group.Pair.SecondHalf) &&
                        resolution.Owner == group.Pair.SecondOwner)
                        secondHalfResolved = true;
                }

                if (!firstHalfResolved || !secondHalfResolved)
                    throw new InvalidOperationException(
                        "A DEUCED pair resolution is missing one of its halves or owners.");
            }
        }

        private static void ValidateDestinations(
            GameState gameState,
            IReadOnlyList<CardResolution> resolutions,
            List<PairResolutionGroup> pairGroups)
        {
            foreach (CardResolution resolution in resolutions)
            {
                ValidateUniqueSourceLocation(gameState, resolution.Card);

                if (resolution.Disposition != CardDisposition.RemainOnTable &&
                    resolution.Disposition != CardDisposition.ReturnToOwnerAsNormal &&
                    resolution.Disposition != CardDisposition.Discard)
                    throw new ArgumentOutOfRangeException(nameof(resolutions));

                if (resolution.Disposition == CardDisposition.ReturnToOwnerAsNormal &&
                    gameState.GetPlayer(resolution.Owner).HasNormalCard(resolution.Card))
                    throw new InvalidOperationException(
                        "A returned card already exists in its owner's hand.");

                if (resolution.Disposition == CardDisposition.Discard &&
                    gameState.DiscardPile.Contains(resolution.Card))
                    throw new InvalidOperationException(
                        "A discarded card already exists in the discard pile.");
            }

            foreach (PairResolutionGroup group in pairGroups)
                ValidatePairDestination(gameState, group);
        }

        private static void ValidateUniqueSourceLocation(GameState gameState, Card card)
        {
            int locations = 0;
            if (gameState.Player1.HasNormalCard(card)) locations++;
            if (gameState.Player2.HasNormalCard(card)) locations++;
            if (gameState.TableNormalCards.Contains(card)) locations++;
            if (gameState.DiscardPile.Contains(card)) locations++;
            if (gameState.DrawPile.Contains(card)) locations++;

            foreach (DeucedPair pair in gameState.TableDeucedPairs)
            {
                if (pair.FirstHalf.Equals(card)) locations++;
                if (pair.SecondHalf.Equals(card)) locations++;
            }

            var handPairs = new HashSet<DeucedPair>(gameState.Player1.DeucedCards);
            handPairs.UnionWith(gameState.Player2.DeucedCards);
            foreach (DeucedPair pair in handPairs)
            {
                if (pair.FirstHalf.Equals(card)) locations++;
                if (pair.SecondHalf.Equals(card)) locations++;
            }

            if (locations != 1)
                throw new InvalidOperationException(
                    $"Card {card} must exist in exactly one game-state location before comparison application; found {locations}.");
        }

        private static void ValidatePairDestination(GameState gameState, PairResolutionGroup group)
        {
            DeucedHalfDisposition first = ToGameStateDisposition(
                FindResolution(group, group.Pair.FirstHalf, group.Pair.FirstOwner).Disposition);
            DeucedHalfDisposition second = ToGameStateDisposition(
                FindResolution(group, group.Pair.SecondHalf, group.Pair.SecondOwner).Disposition);
            gameState.ValidateDeucedPairOutcomes(group.Pair.Id, first, second);
        }

        private static CardResolution FindResolution(
            PairResolutionGroup group, Card card, PlayerId owner)
        {
            foreach (CardResolution resolution in group.Resolutions)
            {
                if (resolution.Card.Equals(card) && resolution.Owner == owner)
                    return resolution;
            }

            throw new InvalidOperationException("A DEUCED half resolution was not found.");
        }

        private static void ApplyPairResolutions(GameState gameState, PairResolutionGroup group)
        {
            DeucedHalfDisposition first = ToGameStateDisposition(
                FindResolution(group, group.Pair.FirstHalf, group.Pair.FirstOwner).Disposition);
            DeucedHalfDisposition second = ToGameStateDisposition(
                FindResolution(group, group.Pair.SecondHalf, group.Pair.SecondOwner).Disposition);
            gameState.ResolveDeucedPairToOutcomes(group.Pair.Id, first, second);
        }

        private static void ApplyNormalResolution(GameState gameState, CardResolution resolution)
        {
            switch (resolution.Disposition)
            {
                case CardDisposition.RemainOnTable:
                    return;
                case CardDisposition.ReturnToOwnerAsNormal:
                    if (!gameState.ReturnNormalCardToHand(resolution.Owner, resolution.Card))
                        throw new InvalidOperationException("The normal card could not be returned to its owner.");
                    return;
                case CardDisposition.Discard:
                    if (!gameState.DiscardNormalCardFromTable(resolution.Card))
                        throw new InvalidOperationException("The normal card could not be discarded from the table.");
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(resolution.Disposition));
            }
        }

        private static DeucedHalfDisposition ToGameStateDisposition(CardDisposition disposition)
        {
            return disposition switch
            {
                CardDisposition.RemainOnTable => DeucedHalfDisposition.RemainOnTable,
                CardDisposition.ReturnToOwnerAsNormal => DeucedHalfDisposition.ReturnToOwnerAsNormal,
                CardDisposition.Discard => DeucedHalfDisposition.Discard,
                _ => throw new ArgumentOutOfRangeException(nameof(disposition))
            };
        }

        private static DeucedPair FindDeucedPairOnTable(
            GameState gameState, Card card, PlayerId owner)
        {
            foreach (DeucedPair pair in gameState.TableDeucedPairs)
            {
                bool isFirstHalf = pair.FirstHalf.Equals(card) && pair.FirstOwner == owner;
                bool isSecondHalf = pair.SecondHalf.Equals(card) && pair.SecondOwner == owner;
                if (isFirstHalf || isSecondHalf)
                    return pair;
            }
            return null;
        }

        private static PairResolutionGroup FindOrCreateGroup(
            List<PairResolutionGroup> groups, DeucedPair pair)
        {
            foreach (PairResolutionGroup group in groups)
            {
                if (ReferenceEquals(group.Pair, pair))
                    return group;
            }

            var newGroup = new PairResolutionGroup(pair);
            groups.Add(newGroup);
            return newGroup;
        }
    }
}
