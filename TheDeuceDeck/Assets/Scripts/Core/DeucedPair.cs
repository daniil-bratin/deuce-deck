namespace TheDeucesDeck.Core
{
    public sealed class DeucedPair
    {
        public int Id { get; }

        public Card FirstHalf { get; }
        public Card SecondHalf { get; }

        public PlayerId FirstOwner { get; }
        public PlayerId SecondOwner { get; }

        public DeucedPair(
            int id,
            Card firstHalf,
            PlayerId firstOwner,
            Card secondHalf,
            PlayerId secondOwner)
        {
            if (firstOwner == secondOwner)
            {
                throw new System.ArgumentException(
                    "A DEUCED pair must have two different owners.");
            }

            Id = id;
            FirstHalf = firstHalf;
            SecondHalf = secondHalf;
            FirstOwner = firstOwner;
            SecondOwner = secondOwner;
        }
    }
}