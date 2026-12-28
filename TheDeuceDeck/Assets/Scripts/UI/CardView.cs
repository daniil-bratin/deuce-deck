using TheDeucesDeck.Core;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>One card, face up or face down, or one half of a DEUCED card.</summary>
    public sealed class CardView : VisualElement
    {
        /// <summary>Null when face down, so a hidden card cannot be read from the UI.</summary>
        public Card? Card { get; }

        /// <summary>True for one half of a DEUCED card.</summary>
        public bool IsHalf { get; private set; }

        private CardView(Card? card)
        {
            Card = card;
            AddToClassList("card");
        }

        public static CardView FaceDown()
        {
            var view = new CardView(null);
            view.AddToClassList("card--back");
            var pattern = new VisualElement();
            pattern.AddToClassList("card__back-pattern");
            view.Add(pattern);
            return view;
        }

        public static CardView FaceUp(Card card)
        {
            var view = new CardView(card);
            view.AddToClassList(IsRed(card.Suit) ? "card--red" : "card--black");

            view.Add(CreateCorner(card, "card__corner--top"));
            var centre = new VisualElement();
            centre.AddToClassList("card__centre");
            if (card.Rank is CardRank.Jack or CardRank.Queen or CardRank.King)
            {
                var letter = new Label(GameText.Rank(card.Rank));
                letter.AddToClassList("card__court");
                centre.Add(letter);
                centre.AddToClassList("card__centre--court");
            }
            centre.Add(new SuitIcon(card.Suit));
            view.Add(centre);
            view.Add(CreateCorner(card, "card__corner--bottom"));
            return view;
        }

        /// <summary>
        /// Shows this card as the top or bottom half of a DEUCED card, with its
        /// owner. The two halves together are as large as one normal card.
        /// </summary>
        public CardView AsPairHalf(int ownerNumber, bool isTop)
        {
            IsHalf = true;
            AddToClassList("card--half");
            AddToClassList(isTop ? "card--top" : "card--bottom");
            var tag = new Label($"P{ownerNumber}");
            tag.AddToClassList("card__owner");
            tag.AddToClassList($"card__owner--p{ownerNumber}");
            Add(tag);
            return this;
        }

        public static bool IsRed(CardSuit suit) =>
            suit == CardSuit.Hearts || suit == CardSuit.Diamonds;

        private static VisualElement CreateCorner(Card card, string positionClass)
        {
            var corner = new VisualElement();
            corner.AddToClassList("card__corner");
            corner.AddToClassList(positionClass);
            var rank = new Label(GameText.Rank(card.Rank));
            rank.AddToClassList("card__rank");
            corner.Add(rank);
            corner.Add(new SuitIcon(card.Suit));
            return corner;
        }
    }
}
