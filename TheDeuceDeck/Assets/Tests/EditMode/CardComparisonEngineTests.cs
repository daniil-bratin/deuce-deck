using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests
{
    public class CardComparisonEngineTests
    {
        private CardComparisonEngine _engine;

        [SetUp]
        public void SetUp() => _engine = new CardComparisonEngine();

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        private static DeucedPair Pair(
            int id, CardRank first, PlayerId firstOwner, CardRank second, PlayerId secondOwner,
            CardSuit firstSuit = CardSuit.Hearts, CardSuit secondSuit = CardSuit.Spades)
        {
            return new DeucedPair(id, C(first, firstSuit), firstOwner,
                C(second, secondSuit), secondOwner);
        }

        [Test]
        public void NormalAgainstNormal_HigherDefenceIsValidAndBothRemain()
        {
            ComparisonResult result = _engine.CompareNormalAgainstNormal(
                C(CardRank.Ten), PlayerId.Player1,
                C(CardRank.Jack), PlayerId.Player2);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            Assert.That(result.Resolutions, Has.Count.EqualTo(2));
            AssertAll(result, CardDisposition.RemainOnTable);
        }

        [TestCase(CardRank.Nine, CardSuit.Hearts)]
        [TestCase(CardRank.Ten, CardSuit.Spades)]
        [TestCase(CardRank.Jack, CardSuit.Diamonds)]
        [TestCase(CardRank.Ace, CardSuit.Clubs)]
        public void NormalAgainstNormal_LowerOrOtherSuitDefenceIsInvalid(
            CardRank defence, CardSuit suit)
        {
            ComparisonResult result = _engine.CompareNormalAgainstNormal(
                C(CardRank.Ten), PlayerId.Player1, C(defence, suit), PlayerId.Player2);
            AssertInvalid(result);
        }

        [Test]
        public void DeucedAttackAgainstNormal_BeatsExactlyOneHalf_KeepsThatHalfAndReturnsOther()
        {
            DeucedPair pair = Pair(1, CardRank.Seven, PlayerId.Player1,
                CardRank.Nine, PlayerId.Player2);
            Card defence = C(CardRank.Eight);
            ComparisonResult result = _engine.CompareDeucedAgainstNormal(
                pair, defence, PlayerId.Player2);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            AssertResolution(result, pair.FirstHalf, pair.FirstOwner, CardDisposition.RemainOnTable);
            AssertResolution(result, pair.SecondHalf, pair.SecondOwner, CardDisposition.ReturnToOwnerAsNormal);
            AssertResolution(result, defence, PlayerId.Player2, CardDisposition.RemainOnTable);
        }

        [Test]
        public void DeucedAttackAgainstNormal_BeatsBothHalves_KeepsHigherAndReturnsLower()
        {
            DeucedPair pair = Pair(2, CardRank.Seven, PlayerId.Player1,
                CardRank.Nine, PlayerId.Player2, secondSuit: CardSuit.Hearts);
            Card defence = C(CardRank.Ten);
            ComparisonResult result = _engine.CompareDeucedAgainstNormal(
                pair, defence, PlayerId.Player2);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            AssertResolution(result, pair.FirstHalf, pair.FirstOwner, CardDisposition.ReturnToOwnerAsNormal);
            AssertResolution(result, pair.SecondHalf, pair.SecondOwner, CardDisposition.RemainOnTable);
            AssertResolution(result, defence, PlayerId.Player2, CardDisposition.RemainOnTable);
        }

        [Test]
        public void DeucedAttackAgainstNormal_BeatsNeitherHalf_IsInvalid()
        {
            DeucedPair pair = Pair(3, CardRank.Ten, PlayerId.Player1,
                CardRank.Ace, PlayerId.Player2);
            AssertInvalid(_engine.CompareDeucedAgainstNormal(
                pair, C(CardRank.Nine), PlayerId.Player2));
        }

        [Test]
        public void NormalAttackAgainstDeuced_ExactlyOneHalfStronger_KeepsAttackAndStrongerHalf()
        {
            Card attack = C(CardRank.Eight, CardSuit.Spades);
            DeucedPair pair = Pair(4, CardRank.Seven, PlayerId.Player2,
                CardRank.Jack, PlayerId.Player1);
            ComparisonResult result = _engine.CompareNormalAgainstDeuced(
                attack, PlayerId.Player1, pair);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            AssertResolution(result, attack, PlayerId.Player1, CardDisposition.RemainOnTable);
            AssertResolution(result, pair.FirstHalf, pair.FirstOwner, CardDisposition.ReturnToOwnerAsNormal);
            AssertResolution(result, pair.SecondHalf, pair.SecondOwner, CardDisposition.RemainOnTable);
        }

        [Test]
        public void NormalAttackAgainstDeuced_BothHalvesStronger_ReturnsHigherAndKeepsLowerAndAttack()
        {
            Card attack = C(CardRank.Ten);
            DeucedPair pair = Pair(5, CardRank.Jack, PlayerId.Player2,
                CardRank.Ace, PlayerId.Player1, secondSuit: CardSuit.Hearts);
            ComparisonResult result = _engine.CompareNormalAgainstDeuced(
                attack, PlayerId.Player1, pair);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            AssertResolution(result, attack, PlayerId.Player1, CardDisposition.RemainOnTable);
            AssertResolution(result, pair.FirstHalf, pair.FirstOwner, CardDisposition.RemainOnTable);
            AssertResolution(result, pair.SecondHalf, pair.SecondOwner, CardDisposition.ReturnToOwnerAsNormal);
        }

        [Test]
        public void NormalAttackAgainstDeuced_HigherHalfOfAnotherSuit_ReturnsToOwner()
        {
            Card attack = C(CardRank.Ten);
            DeucedPair pair = Pair(6, CardRank.Jack, PlayerId.Player2,
                CardRank.Ace, PlayerId.Player1);
            ComparisonResult result = _engine.CompareNormalAgainstDeuced(
                attack, PlayerId.Player1, pair);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            AssertResolution(result, attack, PlayerId.Player1, CardDisposition.RemainOnTable);
            AssertResolution(result, pair.FirstHalf, pair.FirstOwner, CardDisposition.RemainOnTable);
            AssertResolution(result, pair.SecondHalf, pair.SecondOwner,
                CardDisposition.ReturnToOwnerAsNormal);
        }

        [Test]
        public void NormalAttackAgainstDeuced_NeitherHalfStronger_IsInvalid()
        {
            DeucedPair pair = Pair(7, CardRank.Seven, PlayerId.Player2,
                CardRank.Nine, PlayerId.Player1);
            AssertInvalid(_engine.CompareNormalAgainstDeuced(
                C(CardRank.Ten), PlayerId.Player1, pair));
        }

        [Test]
        public void DeucedAgainstDeuced_ValidDefenceCreatesFuzzyStateWithoutResolutions()
        {
            DeucedPair attacking = Pair(8, CardRank.Seven, PlayerId.Player1,
                CardRank.Nine, PlayerId.Player2);
            DeucedPair defending = Pair(9, CardRank.Eight, PlayerId.Player2,
                CardRank.Ten, PlayerId.Player1);

            ComparisonResult result = _engine.CompareDeucedAgainstDeuced(attacking, defending);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.FuzzyStateCreated));
            Assert.That(result.CreatesFuzzyState, Is.True);
            Assert.That(result.Resolutions, Is.Empty);
            CollectionAssert.AreEqual(new[] { attacking, defending }, result.FuzzyPairs);
        }

        [Test]
        public void DeucedAgainstDeuced_InvalidDefenceDoesNotCreateFuzzyState()
        {
            DeucedPair attacking = Pair(10, CardRank.Ten, PlayerId.Player1,
                CardRank.Ace, PlayerId.Player2);
            DeucedPair defending = Pair(11, CardRank.Seven, PlayerId.Player2,
                CardRank.Nine, PlayerId.Player1);

            AssertInvalid(_engine.CompareDeucedAgainstDeuced(attacking, defending));
        }

        [Test]
        public void HigherCardsOfOtherSuits_NeverBeatOrDefend()
        {
            DeucedPair attacking = Pair(12, CardRank.Six, PlayerId.Player1,
                CardRank.Seven, PlayerId.Player2);
            DeucedPair defending = Pair(13, CardRank.King, PlayerId.Player2,
                CardRank.Ace, PlayerId.Player1, CardSuit.Diamonds, CardSuit.Clubs);

            AssertInvalid(_engine.CompareDeucedAgainstNormal(
                attacking, C(CardRank.Ace, CardSuit.Clubs), PlayerId.Player2));
            AssertInvalid(_engine.CompareNormalAgainstDeuced(
                C(CardRank.Six), PlayerId.Player1, defending));
            AssertInvalid(_engine.CompareDeucedAgainstDeuced(attacking, defending));
        }

        private static void AssertInvalid(ComparisonResult result)
        {
            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.InvalidDefence));
            Assert.That(result.Resolutions, Is.Empty);
            Assert.That(result.CreatesFuzzyState, Is.False);
        }

        private static void AssertAll(ComparisonResult result, CardDisposition disposition)
        {
            foreach (CardResolution resolution in result.Resolutions)
                Assert.That(resolution.Disposition, Is.EqualTo(disposition));
        }

        private static void AssertResolution(
            ComparisonResult result, Card card, PlayerId owner, CardDisposition disposition)
        {
            int matches = 0;
            foreach (CardResolution resolution in result.Resolutions)
            {
                if (resolution.Card.Equals(card) && resolution.Owner == owner &&
                    resolution.Disposition == disposition)
                    matches++;
            }
            Assert.That(matches, Is.EqualTo(1),
                $"Expected exactly one resolution for {card} owned by {owner}.");
        }
    }
}
