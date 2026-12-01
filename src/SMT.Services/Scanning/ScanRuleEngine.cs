using SMT.Domain.Scanning;
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace SMT.Services.Scanning
{
    // Applies one ScanRule to a scanned text. No database - the service decides what the extracted
    // code means (RCode / part number) via ComponentIndex.
    public static class ScanRuleEngine
    {
        // Operator-entered patterns run on every scan, so a pathological one must not hang the API.
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

        // The code the rule pulls out of the text, or null when the rule doesn't apply.
        public static string Extract(ScanRule rule, string raw)
        {
            if (rule == null || string.IsNullOrEmpty(raw))
                return null;

            if (!string.IsNullOrEmpty(rule.MustContain) && !raw.Contains(rule.MustContain))
                return null;

            string code;
            try
            {
                code = rule.Type switch
                {
                    ScanRuleType.Split => ExtractSplit(rule, raw),
                    ScanRuleType.Position => ExtractPosition(rule, raw),
                    ScanRuleType.Regex => ExtractRegex(rule, raw),
                    _ => null,
                };
            }
            catch (RegexMatchTimeoutException)
            {
                return null;
            }

            if (code == null)
                return null;

            if (!string.IsNullOrEmpty(rule.RemoveChars))
                code = new string(code.Where(c => rule.RemoveChars.IndexOf(c) < 0).ToArray());

            code = code.Trim();

            return code.Length == 0 ? null : code;
        }

        // Null when the rule is usable, otherwise what is wrong with it (shown to the operator).
        public static string Validate(ScanRule rule)
        {
            if (string.IsNullOrWhiteSpace(rule.Name))
                return "Name is required.";

            switch (rule.Type)
            {
                case ScanRuleType.Split:
                    if (string.IsNullOrEmpty(rule.Separators))
                        return "Choose at least one separator character.";
                    if (rule.FieldIndex == null || rule.FieldIndex < 1)
                        return "Field number must be 1 or more.";
                    return null;

                case ScanRuleType.Position:
                    if (rule.Start == null || rule.Start < 1)
                        return "Start position must be 1 or more.";
                    if (rule.Length == null || rule.Length < 1)
                        return "Length must be 1 or more.";
                    return null;

                case ScanRuleType.Regex:
                    if (string.IsNullOrEmpty(rule.Pattern))
                        return "Pattern is required.";
                    try
                    {
                        _ = new Regex(rule.Pattern, RegexOptions.None, RegexTimeout);
                    }
                    catch (ArgumentException ex)
                    {
                        return "Invalid pattern: " + ex.Message;
                    }
                    return null;

                default:
                    return "Unknown rule type.";
            }
        }

        private static string ExtractSplit(ScanRule rule, string raw)
        {
            var separators = rule.Separators?.ToCharArray() ?? Array.Empty<char>();
            if (separators.Length == 0 || rule.FieldIndex == null || rule.FieldIndex < 1)
                return null;

            var fields = raw.Split(separators,
                rule.RemoveEmptyFields ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None);

            // No separator in the text means this isn't the label format the rule is for.
            if (fields.Length < 2)
                return null;

            var index = rule.FieldIndex.Value - 1;

            return index < fields.Length ? fields[index] : null;
        }

        private static string ExtractPosition(ScanRule rule, string raw)
        {
            if (rule.Start == null || rule.Start < 1 || rule.Length == null || rule.Length < 1)
                return null;

            var start = rule.Start.Value - 1;
            var length = rule.Length.Value;

            if (raw.Length < start + length)
                return null;

            return raw.Substring(start, length);
        }

        private static string ExtractRegex(ScanRule rule, string raw)
        {
            if (string.IsNullOrEmpty(rule.Pattern))
                return null;

            Regex regex;
            try
            {
                regex = new Regex(rule.Pattern, RegexOptions.None, RegexTimeout);
            }
            catch (ArgumentException)
            {
                return null;
            }

            var match = regex.Match(raw);
            if (!match.Success)
                return null;

            var named = match.Groups["code"];
            if (named.Success)
                return named.Value;

            return match.Groups.Count > 1 && match.Groups[1].Success ? match.Groups[1].Value : match.Value;
        }
    }
}
