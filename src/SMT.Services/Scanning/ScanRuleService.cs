using AutoMapper;
using SMT.Access.Repository.Interfaces;
using SMT.Access.Repository.Scanning;
using SMT.Access.Unit;
using SMT.Domain;
using SMT.Domain.Scanning;
using SMT.Services.Exceptions;
using SMT.Services.Feeder;
using SMT.Services.Interfaces.Scanning;
using SMT.ViewModel.Dto.ComponentDto;
using SMT.ViewModel.Dto.ScanRuleDto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SMT.Services.Scanning
{
    // Resolves supplier reel labels to components. The whole scanned text is tried first (a bare part
    // number / RCode), then each active rule in priority order; the first extracted code that is an
    // RCode or a part number (alternates included, see ComponentIndex) wins.
    public class ScanRuleService : IScanRuleService
    {
        private const string WholeTextStep = "Whole text";
        private const int UnmatchedListSize = 200;

        private readonly IScanRuleRepository _ruleRepository;
        private readonly IUnmatchedScanRepository _unmatchedRepository;
        private readonly IComponentRepository _componentRepository;
        private readonly IMapper _mapper;
        private readonly IUnitOfWork _unitOfWork;

        public ScanRuleService(IScanRuleRepository ruleRepository, IUnmatchedScanRepository unmatchedRepository,
            IComponentRepository componentRepository, IMapper mapper, IUnitOfWork unitOfWork)
        {
            _ruleRepository = ruleRepository;
            _unmatchedRepository = unmatchedRepository;
            _componentRepository = componentRepository;
            _mapper = mapper;
            _unitOfWork = unitOfWork;
        }

        /********************  Rules  ********************/

        public async Task<IEnumerable<ScanRuleResponse>> GetAllAsync()
        {
            var rules = await _ruleRepository.GetOrderedAsync(activeOnly: false);

            return _mapper.Map<IEnumerable<ScanRuleResponse>>(rules);
        }

        public async Task<ScanRuleResponse> GetAsync(int id)
        {
            return _mapper.Map<ScanRuleResponse>(await FindRuleAsync(id));
        }

        public async Task<ScanRuleResponse> CreateAsync(ScanRuleSave save, string username)
        {
            var rule = _mapper.Map<ScanRule>(save);
            Normalize(rule);
            EnsureValid(rule);

            rule.CreatedBy = username;
            rule.CreatedAt = DateTime.Now;

            await _ruleRepository.AddAsync(rule);
            await _unitOfWork.SaveAsync();

            await CloseResolvedUnmatchedAsync();

            return _mapper.Map<ScanRuleResponse>(rule);
        }

        public async Task<ScanRuleResponse> UpdateAsync(int id, ScanRuleSave save, string username)
        {
            var rule = await FindRuleAsync(id);

            _mapper.Map(save, rule);
            Normalize(rule);
            EnsureValid(rule);

            rule.UpdatedBy = username;
            rule.UpdatedAt = DateTime.Now;

            _ruleRepository.Update(rule);
            await _unitOfWork.SaveAsync();

            await CloseResolvedUnmatchedAsync();

            return _mapper.Map<ScanRuleResponse>(rule);
        }

        public async Task<ScanRuleResponse> DeleteAsync(int id)
        {
            var rule = await FindRuleAsync(id);

            _ruleRepository.Delete(rule);
            await _unitOfWork.SaveAsync();

            return _mapper.Map<ScanRuleResponse>(rule);
        }

        /********************  Scanning  ********************/

        public async Task<ScanResolveResponse> ResolveAsync(ScanResolveRequest request)
        {
            var raw = CleanRaw(request?.Raw);
            if (raw.Length == 0)
                return new ScanResolveResponse { Message = "Empty scan." };

            var rules = await _ruleRepository.GetOrderedAsync(activeOnly: true);
            var index = await BuildIndexAsync();

            var (result, _) = Run(raw, rules, index, includeWholeText: true);

            if (!result.Found)
                await RecordUnmatchedAsync(raw, request.Source);

            return result;
        }

        public async Task<ScanTestResponse> TestAsync(ScanTestRequest request)
        {
            var raw = CleanRaw(request?.Raw);
            var response = new ScanTestResponse();

            List<ScanRule> rules;
            if (request?.Rule != null)
            {
                var draft = _mapper.Map<ScanRule>(request.Rule);
                Normalize(draft);
                if (string.IsNullOrWhiteSpace(draft.Name))
                    draft.Name = "New rule";

                response.Error = ScanRuleEngine.Validate(draft);
                rules = new List<ScanRule> { draft };
            }
            else
            {
                rules = await _ruleRepository.GetOrderedAsync(activeOnly: true);
            }

            if (raw.Length == 0)
            {
                response.Result = new ScanResolveResponse { Message = "Empty scan." };
                return response;
            }

            var index = await BuildIndexAsync();
            var (result, steps) = Run(raw, rules, index, includeWholeText: request?.Rule == null);

            response.Result = result;
            response.Steps = steps;

            return response;
        }

        public async Task<IEnumerable<UnmatchedScanResponse>> GetUnmatchedAsync(bool includeClosed)
        {
            var scans = await _unmatchedRepository.GetRecentAsync(includeClosed, UnmatchedListSize);

            return _mapper.Map<IEnumerable<UnmatchedScanResponse>>(scans);
        }

        public async Task<UnmatchedScanResponse> DismissUnmatchedAsync(int id)
        {
            var scan = await _unmatchedRepository.FindAsync(u => u.Id == id)
                ?? throw new NotFoundException($"Unmatched scan {id} not found");

            scan.IsDismissed = true;
            _unmatchedRepository.Update(scan);
            await _unitOfWork.SaveAsync();

            return _mapper.Map<UnmatchedScanResponse>(scan);
        }

        /********************  Internals  ********************/

        private (ScanResolveResponse Result, List<ScanTestStep> Steps) Run(
            string raw, IEnumerable<ScanRule> rules, ComponentIndex index, bool includeWholeText)
        {
            var attempts = new List<(ScanRule Rule, string Code)>();
            if (includeWholeText)
                attempts.Add((null, raw));
            attempts.AddRange(rules.Select(r => (r, ScanRuleEngine.Extract(r, raw))));

            var steps = new List<ScanTestStep>();
            ScanResolveResponse found = null;
            string ambiguousCode = null;

            // Every step is evaluated (it's all in memory) so the test view can show the full picture;
            // the first match still wins.
            foreach (var (rule, code) in attempts)
            {
                var step = new ScanTestStep
                {
                    RuleId = rule?.Id,
                    RuleName = rule?.Name ?? WholeTextStep,
                    Extracted = code,
                    Match = ComponentMatch.None.ToString(),
                };
                steps.Add(step);

                if (code == null)
                    continue;

                var lookup = index.Resolve(code);
                step.Match = lookup.Match.ToString();
                step.ComponentId = lookup.Component?.Id;

                if (lookup.Match == ComponentMatch.Ambiguous)
                    ambiguousCode ??= lookup.MatchedCode;

                if (found == null && lookup.Component != null)
                {
                    found = new ScanResolveResponse
                    {
                        Found = true,
                        Component = _mapper.Map<ComponentResponse>(lookup.Component),
                        MatchedCode = lookup.MatchedCode,
                        MatchedBy = lookup.Match.ToString(),
                        PrintPartNumber = PickPrintPartNumber(lookup, raw),
                        RuleId = rule?.Id,
                        RuleName = rule?.Name ?? WholeTextStep,
                    };
                }
            }

            found ??= new ScanResolveResponse
            {
                Message = ambiguousCode != null
                    ? $"Code {ambiguousCode} is a part number of several components."
                    : "No rule found a known part number or RCode in this scan.",
            };

            return (found, steps);
        }

        // PrinterApp used to print "the part number that appears in the scan" - keep that, so a reel
        // found by RCode still gets the supplier's part number on its label.
        private static string PickPrintPartNumber(ComponentLookup lookup, string raw)
        {
            var partNumbers = lookup.Component.PartNumber ?? new List<string>();

            if (lookup.Match == ComponentMatch.PrimaryPartNumber || lookup.Match == ComponentMatch.AlternatePartNumber)
            {
                return partNumbers.FirstOrDefault(p => FeederCodes.NormalizeCode(p) == lookup.MatchedCode)
                    ?? lookup.MatchedCode;
            }

            var normalizedRaw = FeederCodes.NormalizeCode(raw);

            return partNumbers.FirstOrDefault(p =>
                {
                    var normalized = FeederCodes.NormalizeCode(p);
                    return normalized.Length > 0 && normalizedRaw.Contains(normalized);
                })
                ?? partNumbers.FirstOrDefault();
        }

        private async Task RecordUnmatchedAsync(string raw, string source)
        {
            var stored = raw.Length > UnmatchedScan.RawMaxLength ? raw.Substring(0, UnmatchedScan.RawMaxLength) : raw;
            var now = DateTime.Now;

            var existing = await _unmatchedRepository.FindOpenByRawAsync(stored);
            if (existing != null)
            {
                existing.Count++;
                existing.LastSeenAt = now;
                existing.Source = Truncate(source, 50) ?? existing.Source;
                _unmatchedRepository.Update(existing);
            }
            else
            {
                await _unmatchedRepository.AddAsync(new UnmatchedScan
                {
                    Raw = stored,
                    Source = Truncate(source, 50),
                    FirstSeenAt = now,
                    LastSeenAt = now,
                });
            }

            await _unitOfWork.SaveAsync();
        }

        // After a rule change, open unmatched scans that now resolve drop off the operators' list.
        private async Task CloseResolvedUnmatchedAsync()
        {
            var open = await _unmatchedRepository.GetOpenAsync();
            if (open.Count == 0)
                return;

            var rules = await _ruleRepository.GetOrderedAsync(activeOnly: true);
            var index = await BuildIndexAsync();
            var now = DateTime.Now;
            var changed = false;

            foreach (var scan in open)
            {
                var (result, _) = Run(scan.Raw, rules, index, includeWholeText: true);
                if (!result.Found)
                    continue;

                scan.ResolvedAt = now;
                scan.ResolvedByRuleId = result.RuleId;
                _unmatchedRepository.Update(scan);
                changed = true;
            }

            if (changed)
                await _unitOfWork.SaveAsync();
        }

        private async Task<ComponentIndex> BuildIndexAsync()
        {
            return new ComponentIndex(await _componentRepository.GetActiveAsync());
        }

        private async Task<ScanRule> FindRuleAsync(int id)
        {
            return await _ruleRepository.FindAsync(r => r.Id == id)
                ?? throw new NotFoundException($"Scan rule {id} not found");
        }

        private static void EnsureValid(ScanRule rule)
        {
            var error = ScanRuleEngine.Validate(rule);
            if (error != null)
                throw new InvalidOperationException(error);
        }

        // Empty strings from the form mean "not set"; separators and remove-chars keep spaces on purpose.
        private static void Normalize(ScanRule rule)
        {
            rule.Name = rule.Name?.Trim();
            rule.Pattern = string.IsNullOrEmpty(rule.Pattern) ? null : rule.Pattern;
            rule.Separators = string.IsNullOrEmpty(rule.Separators) ? null : rule.Separators;
            rule.MustContain = string.IsNullOrEmpty(rule.MustContain) ? null : rule.MustContain;
            rule.RemoveChars = string.IsNullOrEmpty(rule.RemoveChars) ? null : rule.RemoveChars;
            rule.Example = string.IsNullOrEmpty(rule.Example) ? null : Truncate(rule.Example, UnmatchedScan.RawMaxLength);
        }

        // Scanners end with CR/LF (and sometimes Tab) - none of that is part of the label.
        private static string CleanRaw(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;

            return raw.Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
        }

        private static string Truncate(string value, int max)
        {
            if (string.IsNullOrEmpty(value))
                return null;

            return value.Length > max ? value.Substring(0, max) : value;
        }
    }
}
