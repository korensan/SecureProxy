using Microsoft.AspNetCore.Mvc;
using SecureProxy.Api.Models;
using SecureProxy.Api.Services;

namespace SecureProxy.Api.Controllers;

// This class gets the request and sends back an answer.
// It does not run the checks. It gives the work to ProxyService.
[ApiController]
[Route("api/proxy")]
public class ProxyController : ControllerBase
{
    private readonly ProxyService _proxyService;

    // .NET gives us ProxyService. We do not create it with new.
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

        // Error from our proxy (unknown action, bad json, timeout, ...).
        if (result.Error is not null)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        // Answer from the destination server. Keep its status and body.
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
