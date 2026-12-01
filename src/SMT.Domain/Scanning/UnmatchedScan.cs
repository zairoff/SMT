using System;

namespace SMT.Domain.Scanning
{
    // A scan no rule could resolve to a component. Repeats of the same text bump Count instead of
    // adding rows, so the list operators work through stays one row per label format.
    public class UnmatchedScan
    {
        public const int RawMaxLength = 800;

        public int Id { get; set; }

        public string Raw { get; set; }

        // Where it was scanned: "PrinterApp", "smt-ui", ...
        public string Source { get; set; }

        public int Count { get; set; } = 1;

        public DateTime FirstSeenAt { get; set; } = DateTime.Now;

        public DateTime LastSeenAt { get; set; } = DateTime.Now;

        // Set when a later rule resolves it, or when an operator dismisses it.
        public DateTime? ResolvedAt { get; set; }

        public int? ResolvedByRuleId { get; set; }

        public bool IsDismissed { get; set; }
    }
}
