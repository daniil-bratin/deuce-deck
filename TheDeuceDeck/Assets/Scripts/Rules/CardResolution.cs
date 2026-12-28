
using TheDeucesDeck.Core;

namespace TheDeucesDeck.Rules
{
    public sealed class CardResolution
    {
        public Card Card { get; }
        public PlayerId Owner { get; }
        public CardDisposition Disposition { get; }

        public CardResolution(
            Card card,
            PlayerId owner,
            CardDisposition disposition)
        {
            Card = card;
            Owner = owner;
            Disposition = disposition;
        }
    }
}
