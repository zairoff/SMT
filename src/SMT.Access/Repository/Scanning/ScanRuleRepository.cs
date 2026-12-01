using Microsoft.EntityFrameworkCore;
using SMT.Access.Data;
using SMT.Access.Repository.Base;
using SMT.Domain.Scanning;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SMT.Access.Repository.Scanning
{
    public class ScanRuleRepository : BaseRepository<ScanRule>, IScanRuleRepository
    {
        public ScanRuleRepository(AppDbContext context) : base(context)
        {
        }

        public async Task<List<ScanRule>> GetOrderedAsync(bool activeOnly)
        {
            var query = DbSet.AsNoTracking();

            if (activeOnly)
                query = query.Where(r => r.IsActive);

            return await query
                .OrderBy(r => r.Priority)
                .ThenBy(r => r.Id)
                .ToListAsync();
        }
    }
}
