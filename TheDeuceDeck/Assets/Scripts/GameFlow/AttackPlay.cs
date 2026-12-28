using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.GameFlow
{
    public readonly struct PlayedCard
    {
        public Card Card { get; }
        public PlayerId Owner { get; }

        internal PlayedCard(Card card, PlayerId owner)
        {
            Card = card;
            Owner = owner;
        }
    }

    /// <summary>
    /// One attack or defence in the current attack, as it stood when read. It
    /// has one card, or both halves of a DEUCED pair that is still linked.
    /// </summary>
    public sealed class AttackPlay
    {
        public PlayerId PlayedBy { get; }

        /// <summary>True for an attack, false for the defence that follows it.</summary>
        public bool IsAttack { get; }

        /// <summary>
        /// What is on the table: one card, or both halves of a linked pair. A pair
        /// that split leaves one half; the other returned to its owner.
        /// </summary>
        public IReadOnlyList<PlayedCard> Cards { get; }

        /// <summary>Set when a DEUCED pair was played, even if it has since split.</summary>
        public int? PairId { get; }

        /// <summary>True while the played pair is on the table and still linked.</summary>
        public bool IsLinkedPair { get; }

        /// <summary>The attacking card this defence was played against, or null against a DEUCED pair.</summary>
        public Card? Target { get; }

        private AttackPlay(
            PlayerId playedBy,
            bool isAttack,
            IReadOnlyList<PlayedCard> cards,
            int? pairId,
            bool isLinkedPair,
            Card? target)
        {
            PlayedBy = playedBy;
            IsAttack = isAttack;
            Cards = cards;
            PairId = pairId;
            IsLinkedPair = isLinkedPair;
            Target = target;
        }

        internal static IReadOnlyList<AttackPlay> Capture(
            IReadOnlyList<AttackHistoryEntry> history,
            GameState state)
        {
            // A returned half can be played again in the same attack. A card on
            // the table therefore belongs to the last play that used it.
            var lastUse = new Dictionary<Card, int>();
            for (int i = 0; i < history.Count; i++)
                lastUse[history[i].Card] = i;

            var plays = new List<AttackPlay>();
            for (int i = 0; i < history.Count;)
            {
                AttackHistoryEntry entry = history[i];
                // History records the two halves of a pair one after the other.
                int count = entry.IsDeucedHalf ? 2 : 1;
                bool isLinked = entry.IsDeucedHalf &&
                    state.TableDeucedPairs.Any(pair => pair.Id == entry.DeucedPairId);

                var cards = new List<PlayedCard>(count);
                for (int j = i; j < i + count; j++)
                {
                    Card card = history[j].Card;
                    if (isLinked ||
                        (lastUse[card] == j && state.TableNormalCards.Contains(card)))
                        cards.Add(new PlayedCard(card, history[j].OriginalOwner));
                }

                plays.Add(new AttackPlay(
                    entry.PlayedBy, entry.WasAttackingPlay, cards.AsReadOnly(),
                    entry.DeucedPairId, isLinked, entry.Target));
                i += count;
            }

            return plays.AsReadOnly();
        }
    }
}
