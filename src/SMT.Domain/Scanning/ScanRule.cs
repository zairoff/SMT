using System;

namespace SMT.Domain.Scanning
{
    public enum ScanRuleType
    {
        // Split the scanned text by one or more separator characters and take field N.
        Split = 0,

        // Take Length characters starting at position Start.
        Position = 1,

        // Regular expression; the code is the "code" named group, else group 1, else the whole match.
        Regex = 2,
    }

    // How to pull a part number / RCode out of a supplier's reel label. Operators maintain these from
    // smt-ui, so a new label format no longer needs a new PrinterApp build. Rules are tried in Priority
    // order (lowest first) after the whole scanned text; the first code that matches a component wins.
    public class ScanRule
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public int Priority { get; set; }

        public bool IsActive { get; set; } = true;

        public ScanRuleType Type { get; set; }

        // Split: every character is a separator, e.g. "；;»" for labels whose '；' the scanner mangles.
        public string Separators { get; set; }

        // Split: 1-based field number.
        public int? FieldIndex { get; set; }

        // Split: drop empty fields before counting (several spaces in a row count as one separator).
        public bool RemoveEmptyFields { get; set; }

        // Position: 1-based start and length.
        public int? Start { get; set; }

        public int? Length { get; set; }

        // Regex pattern.
        public string Pattern { get; set; }

        // Optional: the rule only applies when the scanned text contains this.
        public string MustContain { get; set; }

        // Optional: characters removed from the extracted code, e.g. "_".
        public string RemoveChars { get; set; }

        // A sample scan the rule was made from, shown in the editor.
        public string Example { get; set; }

        public string CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public string UpdatedBy { get; set; }

        public DateTime? UpdatedAt { get; set; }
    }
}
