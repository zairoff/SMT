using SMT.Domain.Scanning;
using SMT.ViewModel.Dto.ComponentDto;
using System;
using System.Collections.Generic;

namespace SMT.ViewModel.Dto.ScanRuleDto
{
    // Create / update body. Only the fields of the chosen Type are used.
    public class ScanRuleSave
    {
        public string Name { get; set; }

        public int Priority { get; set; }

        public bool IsActive { get; set; } = true;

        public ScanRuleType Type { get; set; }

        public string Separators { get; set; }

        public int? FieldIndex { get; set; }

        public bool RemoveEmptyFields { get; set; }

        public int? Start { get; set; }

        public int? Length { get; set; }

        public string Pattern { get; set; }

        public string MustContain { get; set; }

        public string RemoveChars { get; set; }

        public string Example { get; set; }
    }

    public class ScanRuleResponse : ScanRuleSave
    {
        public int Id { get; set; }

        public string CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; }

        public string UpdatedBy { get; set; }

        public DateTime? UpdatedAt { get; set; }
    }

    public class ScanResolveRequest
    {
        public string Raw { get; set; }

        // Who scanned it, kept on unmatched scans: "PrinterApp", "smt-ui", ...
        public string Source { get; set; }
    }

    public class ScanResolveResponse
    {
        public bool Found { get; set; }

        public ComponentResponse Component { get; set; }

        // The code that matched (normalized: no spaces, upper case).
        public string MatchedCode { get; set; }

        // "RCode", "PrimaryPartNumber", "AlternatePartNumber".
        public string MatchedBy { get; set; }

        // The part number to print: the one that was scanned, else one found in the text, else the primary.
        public string PrintPartNumber { get; set; }

        // Null when the whole scanned text matched without a rule.
        public int? RuleId { get; set; }

        public string RuleName { get; set; }

        // Why nothing was found ("No rule matched", "Code X belongs to several components").
        public string Message { get; set; }
    }

    // Try a scan without logging it. With Rule set, only that (unsaved) rule is tried - the editor's
    // live preview. Without it, every active rule is tried and each step is reported.
    public class ScanTestRequest
    {
        public string Raw { get; set; }

        public ScanRuleSave Rule { get; set; }
    }

    public class ScanTestStep
    {
        public int? RuleId { get; set; }

        public string RuleName { get; set; }

        // What the rule pulled out of the text; null when it doesn't apply.
        public string Extracted { get; set; }

        // "RCode", "PrimaryPartNumber", "AlternatePartNumber", "Ambiguous" or "None".
        public string Match { get; set; }

        public int? ComponentId { get; set; }
    }

    public class ScanTestResponse
    {
        public ScanResolveResponse Result { get; set; }

        public List<ScanTestStep> Steps { get; set; } = new List<ScanTestStep>();

        // Set when the draft rule itself is invalid (e.g. a broken regex).
        public string Error { get; set; }
    }

    public class UnmatchedScanResponse
    {
        public int Id { get; set; }

        public string Raw { get; set; }

        public string Source { get; set; }

        public int Count { get; set; }

        public DateTime FirstSeenAt { get; set; }

        public DateTime LastSeenAt { get; set; }

        public DateTime? ResolvedAt { get; set; }

        public int? ResolvedByRuleId { get; set; }

        public bool IsDismissed { get; set; }
    }
}
