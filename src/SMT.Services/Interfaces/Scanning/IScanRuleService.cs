using SMT.ViewModel.Dto.ScanRuleDto;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SMT.Services.Interfaces.Scanning
{
    public interface IScanRuleService
    {
        Task<IEnumerable<ScanRuleResponse>> GetAllAsync();

        Task<ScanRuleResponse> GetAsync(int id);

        Task<ScanRuleResponse> CreateAsync(ScanRuleSave save, string username);

        Task<ScanRuleResponse> UpdateAsync(int id, ScanRuleSave save, string username);

        Task<ScanRuleResponse> DeleteAsync(int id);

        // Scanned label -> component. Unresolved scans are recorded for operators to make rules from.
        Task<ScanResolveResponse> ResolveAsync(ScanResolveRequest request);

        // Same as Resolve, but nothing is recorded and every step is reported.
        Task<ScanTestResponse> TestAsync(ScanTestRequest request);

        Task<IEnumerable<UnmatchedScanResponse>> GetUnmatchedAsync(bool includeClosed);

        Task<UnmatchedScanResponse> DismissUnmatchedAsync(int id);
    }
}
