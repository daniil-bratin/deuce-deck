using System.Collections.Generic;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.Rules
{
    public sealed class CardComparisonEngine
    {
        /// <summary>
        /// Card strength exists only within one suit: a card beats a lower card
        /// of its own suit. Cards of different suits never beat each other
        /// without HEX.
        /// </summary>
        public static bool Beats(Card card, Card other) =>
            card.Suit == other.Suit && card.Rank > other.Rank;

        // NORMAL ATTACK vs NORMAL DEFENCE
        public ComparisonResult CompareNormalAgainstNormal(
            Card attackingCard,
            PlayerId attackingOwner,
            Card defendingCard,
            PlayerId defendingOwner)
        {
            if (!Beats(defendingCard, attackingCard))
            {
                return InvalidDefence(
                    "The defending card must be a higher card of the same suit.");
            }

            var resolutions = new List<CardResolution>
            {
                new CardResolution(
                    attackingCard, attackingOwner, CardDisposition.RemainOnTable),
                new CardResolution(
                    defendingCard, defendingOwner, CardDisposition.RemainOnTable)
            };

            return ValidDefence(resolutions);
        }

        // DEUCED ATTACK vs NORMAL DEFENCE
        // The normal card must beat at least one half. The beaten half stays on
        // the table as a normal card and the other returns to its owner. If both
        // are beaten, the higher one stays.
        public ComparisonResult CompareDeucedAgainstNormal(
            DeucedPair attackingPair,
            Card defendingCard,
            PlayerId defendingOwner)
        {
            bool beatsFirst = Beats(defendingCard, attackingPair.FirstHalf);
            bool beatsSecond = Beats(defendingCard, attackingPair.SecondHalf);

            if (!beatsFirst && !beatsSecond)
            {
                return InvalidDefence(
                    "The defending card does not beat either half of the DEUCED pair.");
            }

            bool firstStays = beatsFirst && (!beatsSecond ||
                attackingPair.FirstHalf.Rank > attackingPair.SecondHalf.Rank);

            var resolutions = new List<CardResolution>
            {
                new CardResolution(
                    attackingPair.FirstHalf,
                    attackingPair.FirstOwner,
                    firstStays
                        ? CardDisposition.RemainOnTable
                        : CardDisposition.ReturnToOwnerAsNormal),
                new CardResolution(
                    attackingPair.SecondHalf,
                    attackingPair.SecondOwner,
                    firstStays
                        ? CardDisposition.ReturnToOwnerAsNormal
                        : CardDisposition.RemainOnTable),
                new CardResolution(
                    defendingCard, defendingOwner, CardDisposition.RemainOnTable)
            };

            return ValidDefence(resolutions);
        }

        // NORMAL ATTACK vs DEUCED DEFENCE
        // The half that beats the attack stays on the table as a normal card and
        // the other returns to its owner. If both beat it, the lower one stays.
        public ComparisonResult CompareNormalAgainstDeuced(
            Card attackingCard,
            PlayerId attackingOwner,
            DeucedPair defendingPair)
        {
            bool firstBeatsAttack =
                Beats(defendingPair.FirstHalf, attackingCard);
            bool secondBeatsAttack =
                Beats(defendingPair.SecondHalf, attackingCard);

            if (!firstBeatsAttack && !secondBeatsAttack)
            {
                return InvalidDefence(
                    "Neither half of the defending DEUCED pair beats the attacking card.");
            }

            bool firstStays = firstBeatsAttack && (!secondBeatsAttack ||
                defendingPair.FirstHalf.Rank < defendingPair.SecondHalf.Rank);

            var resolutions = new List<CardResolution>
            {
                new CardResolution(
                    attackingCard, attackingOwner, CardDisposition.RemainOnTable),
                new CardResolution(
                    defendingPair.FirstHalf,
                    defendingPair.FirstOwner,
                    firstStays
                        ? CardDisposition.RemainOnTable
                        : CardDisposition.ReturnToOwnerAsNormal),
                new CardResolution(
                    defendingPair.SecondHalf,
                    defendingPair.SecondOwner,
                    firstStays
                        ? CardDisposition.ReturnToOwnerAsNormal
                        : CardDisposition.RemainOnTable)
            };

            return ValidDefence(resolutions);
        }

        // DEUCED ATTACK vs DEUCED DEFENCE
        public ComparisonResult CompareDeucedAgainstDeuced(
            DeucedPair attackingPair,
            DeucedPair defendingPair)
        {
            bool valid =
                Beats(defendingPair.FirstHalf, attackingPair.FirstHalf) ||
                Beats(defendingPair.FirstHalf, attackingPair.SecondHalf) ||
                Beats(defendingPair.SecondHalf, attackingPair.FirstHalf) ||
                Beats(defendingPair.SecondHalf, attackingPair.SecondHalf);

            if (!valid)
            {
                return InvalidDefence(
                    "Neither half of the defending DEUCED pair beats either half of the attacking pair.");
            }

            return new ComparisonResult(
                ComparisonStatus.FuzzyStateCreated,
                new List<CardResolution>(),
                "Valid DEUCED vs DEUCED defence. FUZZY STATE created.",
                new List<DeucedPair> { attackingPair, defendingPair });
        }

        private static ComparisonResult ValidDefence(
            List<CardResolution> resolutions)
        {
            return new ComparisonResult(
                ComparisonStatus.ValidDefence,
                resolutions,
                "The defending card successfully beats the attacking card.");
        }

        private static ComparisonResult InvalidDefence(string reason)
        {
            return new ComparisonResult(
                ComparisonStatus.InvalidDefence,
                new List<CardResolution>(),
                reason);
        }
    }
}
