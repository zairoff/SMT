using Microsoft.EntityFrameworkCore;
using SMT.Access.Data;
using SMT.Access.Repository.Base;
using SMT.Domain.Scanning;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SMT.Access.Repository.Scanning
{
    public class UnmatchedScanRepository : BaseRepository<UnmatchedScan>, IUnmatchedScanRepository
    {
        public UnmatchedScanRepository(AppDbContext context) : base(context)
        {
        }

        public async Task<UnmatchedScan> FindOpenByRawAsync(string raw)
        {
            return await DbSet
                .Where(u => u.Raw == raw && u.ResolvedAt == null && !u.IsDismissed)
                .OrderBy(u => u.Id)
                .FirstOrDefaultAsync();
        }

        public async Task<List<UnmatchedScan>> GetOpenAsync()
        {
            return await DbSet
                .Where(u => u.ResolvedAt == null && !u.IsDismissed)
                .ToListAsync();
        }

        public async Task<List<UnmatchedScan>> GetRecentAsync(bool includeClosed, int take)
        {
            var query = DbSet.AsNoTracking();

            if (!includeClosed)
                query = query.Where(u => u.ResolvedAt == null && !u.IsDismissed);

            return await query
                .OrderByDescending(u => u.LastSeenAt)
                .ThenByDescending(u => u.Id)
                .Take(take)
                .ToListAsync();
        }
    }
}
