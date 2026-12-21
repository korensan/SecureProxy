using Microsoft.AspNetCore.Mvc;
using SecureProxy.Api.Models;
using SecureProxy.Api.Services;

namespace SecureProxy.Api.Controllers;

// HTTP entry point. Policy and forwarding live in ProxyService.
[ApiController]
[Route("api/proxy")]
public class ProxyController : ControllerBase
{
    private readonly ProxyService _proxyService;

    public ProxyController(ProxyService proxyService)
    {
        _proxyService = proxyService;
    }

    // POST /api/proxy/execute
    [HttpPost("execute")]
    public async Task<IActionResult> Execute(
        [FromBody] ExecuteRequest request,
        CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in Request.Headers)
        {
            headers[header.Key] = header.Value.ToString();
        }

        var result = await _proxyService.ExecuteAsync(
            request,
            headers,
            HttpContext.TraceIdentifier,
            cancellationToken);

        if (result.Error is not null)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        // Preserve destination status and body.
        if (result.FromUpstream)
        {
            return new ContentResult
            {
                StatusCode = result.StatusCode,
                Content = result.RawBody,
                ContentType = result.ContentType ?? "application/json"
            };
        }

        return StatusCode(result.StatusCode);
    }
}
