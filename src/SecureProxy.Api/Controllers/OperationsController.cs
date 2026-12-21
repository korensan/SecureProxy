using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureProxy.Api.Data;
using SecureProxy.Api.Models;

namespace SecureProxy.Api.Controllers;

// Configuration updates with RowVersion concurrency (HTTP 409 on conflict).
[ApiController]
[Route("api/operations")]
public class OperationsController : ControllerBase
{
    private readonly ProxyDbContext _db;

    public OperationsController(ProxyDbContext db)
    {
        _db = db;
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] UpdateOperationRequest request,
        CancellationToken cancellationToken)
    {
        var operation = await _db.Operations.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (operation is null)
        {
            return NotFound(new { error = "Unknown operation." });
        }

        _db.Entry(operation).Property(item => item.RowVersion).OriginalValue = request.RowVersion;
        operation.IsEnabled = request.IsEnabled;
        operation.UpdatedAt = DateTimeOffset.UtcNow;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "Configuration was changed by someone else." });
        }

        return Ok(new { operation.Id, operation.Key, operation.IsEnabled, operation.RowVersion });
    }
}
