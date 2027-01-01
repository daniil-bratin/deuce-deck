using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.Tests.EditMode
{
    internal static class TestDecks
    {
        /// <summary>
        /// Player1 holds 6, 7 and 9 of hearts, Player2 10, J and K of hearts.
        /// Pair 1 is A hearts / 7 diamonds, pair 2 is 6 / 8 of diamonds, pair 3 is
        /// 6 / 7 of clubs and pair 4 is 6 / 7 of spades. The draw pile continues
        /// with 9 to A of diamonds.
        /// </summary>
        public static DeckManager Stacked()
        {
            // Places in a new deck, which has nine cards of each suit: hearts,
            // diamonds, clubs, then spades.
            int[] dealt =
            {
                0, 1, 3, 4, 5, 7, // Both hands.
                8, 9, 18, 27, // Player1's halves.
                10, 11, 19, 28 // Player2's halves.
            };
            int[] last = { 2, 6 }; // 8 and Q of hearts.
            int[] all = Enumerable.Range(0, DeckManager.TotalDeckSize).ToArray();
            int[] wanted = dealt.Concat(all.Except(dealt).Except(last)).Concat(last).ToArray();

            // The swaps that make the shuffle produce exactly this order.
            var swaps = new Queue<int>();
            for (int i = all.Length - 1; i > 0; i--)
            {
                int j = System.Array.IndexOf(all, wanted[i]);
                swaps.Enqueue(j);
                (all[i], all[j]) = (all[j], all[i]);
            }
            return new DeckManager(_ => swaps.Dequeue());
        }
    }
}
