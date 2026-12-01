using SMT.Access.Repository.Base;
using SMT.Domain.Scanning;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SMT.Access.Repository.Scanning
{
    public interface IScanRuleRepository : IBaseRepository<ScanRule>
    {
        // All rules in the order they are tried (Priority, then Id).
        Task<List<ScanRule>> GetOrderedAsync(bool activeOnly);
    }
}
