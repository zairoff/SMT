using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SMT.Services.Interfaces.Scanning;
using SMT.ViewModel.Dto.ScanRuleDto;
using System.Threading.Tasks;

namespace SMT.Api.Controllers
{
    // Reel label scan rules. Open like the feeder endpoints: the store's operators maintain the rules
    // and PrinterApp resolves scans without a login. Whoever is logged in (if anyone) is recorded.
    public class ScanRuleController : BaseController
    {
        private readonly IScanRuleService _service;

        public ScanRuleController(IScanRuleService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            return Ok(await _service.GetAllAsync());
        }

        [HttpGet("{id:int}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Get(int id)
        {
            return Ok(await _service.GetAsync(id));
        }

        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Create([FromBody] ScanRuleSave save)
        {
            return Ok(await _service.CreateAsync(save, FeederUser.Username(User)));
        }

        [HttpPut("{id:int}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Update(int id, [FromBody] ScanRuleSave save)
        {
            return Ok(await _service.UpdateAsync(id, save, FeederUser.Username(User)));
        }

        [HttpDelete("{id:int}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Delete(int id)
        {
            return Ok(await _service.DeleteAsync(id));
        }

        // Scanned label -> component (PrinterApp, smt-ui Scan & Print). Unresolved scans are recorded.
        [HttpPost("resolve")]
        public async Task<IActionResult> Resolve([FromBody] ScanResolveRequest request)
        {
            return Ok(await _service.ResolveAsync(request));
        }

        // Dry run for the rule editor: nothing is recorded, every step is reported.
        [HttpPost("test")]
        public async Task<IActionResult> Test([FromBody] ScanTestRequest request)
        {
            return Ok(await _service.TestAsync(request));
        }

        [HttpGet("unmatched")]
        public async Task<IActionResult> GetUnmatched(bool includeClosed = false)
        {
            return Ok(await _service.GetUnmatchedAsync(includeClosed));
        }

        [HttpPost("unmatched/{id:int}/dismiss")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DismissUnmatched(int id)
        {
            return Ok(await _service.DismissUnmatchedAsync(id));
        }
    }
}
