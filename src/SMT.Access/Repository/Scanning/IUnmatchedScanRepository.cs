using SMT.Access.Repository.Base;
using SMT.Domain.Scanning;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SMT.Access.Repository.Scanning
{
    public interface IUnmatchedScanRepository : IBaseRepository<UnmatchedScan>
    {
        // The open (not resolved, not dismissed) row for this exact text, if any - tracked.
        Task<UnmatchedScan> FindOpenByRawAsync(string raw);

        // All open rows - tracked, so callers can mark them resolved.
        Task<List<UnmatchedScan>> GetOpenAsync();

        // Newest first; resolved/dismissed rows only when asked for.
        Task<List<UnmatchedScan>> GetRecentAsync(bool includeClosed, int take);
    }
}
