
using System.Collections.Generic;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.Rules
{
    public enum ComparisonStatus
    {
        ValidDefence,
        InvalidDefence,
        FuzzyStateCreated
    }
    
    public sealed class ComparisonResult
    {
        public ComparisonStatus Status { get; }

        public IReadOnlyList<CardResolution> Resolutions { get; }

        public IReadOnlyList<DeucedPair> FuzzyPairs { get; }

        public bool IsValidDefence =>
            Status != ComparisonStatus.InvalidDefence;

        public bool CreatesFuzzyState =>
            Status == ComparisonStatus.FuzzyStateCreated;

        public string Reason { get; }

        public ComparisonResult(
            ComparisonStatus status,
            List<CardResolution> resolutions,
            string reason,
            List<DeucedPair> fuzzyPairs = null)
        {
            Status = status;
            Resolutions = resolutions.AsReadOnly();
            FuzzyPairs = (fuzzyPairs ?? new List<DeucedPair>())
                .AsReadOnly();
            Reason = reason;
        }
    }
}
