using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Vyapar.Api.Modules.SystemHealth;

[ApiController]
[Route("api/v1/health")]
public sealed class SystemHealthController(HealthCheckService healthCheckService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken)
    {
        var report = await healthCheckService.CheckHealthAsync(cancellationToken);
        var response = new
        {
            service = "Vyapar.Api",
            status = report.Status.ToString(),
            checkedAtUtc = DateTimeOffset.UtcNow,
            dependencies = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new
                {
                    status = entry.Value.Status.ToString(),
                    description = entry.Value.Description
                })
        };

        return Ok(response);
    }
}
