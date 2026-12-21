using System.Data.Common;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SecureProxy.Api.Data;
using SecureProxy.Api.Entities;
using SecureProxy.Api.Models;

namespace SecureProxy.Api.Services;

// Runs the checks, in order. Calls the other server only if all checks pass.
public class ProxyService
{
    private const string HttpClientName = "destinations";
    private const int MaxResponseBytes = 1_048_576;

    private readonly ProxyDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ConfigurationKeySource _keys;
    private readonly ILogger<ProxyService> _logger;

    public ProxyService(
        ProxyDbContext db,
        IHttpClientFactory httpClientFactory,
        ConfigurationKeySource keys,
        ILogger<ProxyService> logger)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _keys = keys;
        _logger = logger;
    }

    public async Task<ProxyExecuteResult> ExecuteAsync(
        ExecuteRequest request,
        IReadOnlyDictionary<string, string> incomingHeaders,
        string correlationId,
        CancellationToken cancellationToken)
    {
        // 1. The request must name an action.
        if (string.IsNullOrWhiteSpace(request.ClientId))
        {
            return await RejectAsync(
                correlationId,
                request.ClientId,
                destinationId: null,
                400,
                "clientId is required.",
                "Rejected",
                cancellationToken);
        }

        // 2. Load the action and its destination from SQL. No cache.
        Operation? operation;
        try
        {
            operation = await _db.Operations
                .Include(item => item.Destination)
                .Include(item => item.ParameterRules)
                .Include(item => item.HeaderRules)
                .Include(item => item.EncryptionProfile)
                .FirstOrDefaultAsync(item => item.Key == request.ClientId, cancellationToken);
        }
        catch (DbException exception)
        {
            _logger.LogError(exception, "Database is unavailable. CorrelationId {CorrelationId}", correlationId);
            return ProxyExecuteResult.Fail(503, "Service unavailable.");
        }

        // 3. Unknown, disabled, or destination disabled: stop here.
        if (operation is null)
        {
            return await RejectAsync(
                correlationId,
                request.ClientId,
                destinationId: null,
                404,
                "Unknown operation.",
                "Rejected",
                cancellationToken);
        }

        if (!operation.IsEnabled)
        {
            return await RejectAsync(
                correlationId,
                operation.Key,
                operation.DestinationId,
                403,
                "Operation is disabled.",
                "Rejected",
                cancellationToken);
        }

        if (operation.Destination is null || !operation.Destination.IsEnabled)
        {
            return await RejectAsync(
                correlationId,
                operation.Key,
                operation.DestinationId,
                403,
                "Destination is unavailable.",
                "Rejected",
                cancellationToken);
        }

        // 4. Size limit, optional decrypt, then parameter rules.
        var jsonBytes = Encoding.UTF8.GetByteCount(request.Json.GetRawText());
        if (jsonBytes > operation.MaxRequestBytes)
        {
            return await RejectAsync(
                correlationId,
                operation.Key,
                operation.DestinationId,
                413,
                "Request too large.",
                "Rejected",
                cancellationToken);
        }

        var json = request.Json;
        if (operation.RequiresEncryption)
        {
            var decrypted = DecryptJson(json, operation);
            if (decrypted.Error is not null)
            {
                return await RejectAsync(
                    correlationId,
                    operation.Key,
                    operation.DestinationId,
                    400,
                    decrypted.Error,
                    "Rejected",
                    cancellationToken);
            }

            json = decrypted.Json;
        }

        var jsonError = ValidateJson(json, operation);
        if (jsonError is not null)
        {
            return await RejectAsync(
                correlationId,
                operation.Key,
                operation.DestinationId,
                400,
                jsonError,
                "Rejected",
                cancellationToken);
        }

        // 5. URL comes from the database, never from the caller.
        var urlError = DestinationUrlBuilder.TryBuild(operation, json, out var target);
        if (urlError is not null || target is null)
        {
            return await RejectAsync(
                correlationId,
                operation.Key,
                operation.DestinationId,
                400,
                urlError ?? "Invalid path.",
                "Rejected",
                cancellationToken);
        }

        var method = ParseMethod(operation.HttpMethod);
        if (method is null)
        {
            return await RejectAsync(
                correlationId,
                operation.Key,
                operation.DestinationId,
                400,
                "Invalid HTTP method.",
                "Rejected",
                cancellationToken);
        }

        // 6. Audit insert is required before forward.
        RequestLog? log;
        try
        {
            log = await StartForwardLogAsync(correlationId, operation, cancellationToken);
        }
        catch (DbException exception)
        {
            _logger.LogError(exception, "Could not write audit log. CorrelationId {CorrelationId}", correlationId);
            return ProxyExecuteResult.Fail(503, "Service unavailable.");
        }

        // 7. Call the destination once. No retry.
        var result = await ForwardAsync(
            operation,
            method,
            target,
            json,
            incomingHeaders,
            cancellationToken);

        // 8. Best-effort log update. The caller still gets the destination answer.
        await CompleteLogAsync(log, result, cancellationToken);
        return result;
    }

    private async Task<ProxyExecuteResult> ForwardAsync(
        Operation operation,
        HttpMethod method,
        Uri target,
        JsonElement json,
        IReadOnlyDictionary<string, string> incomingHeaders,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(operation.Destination.TimeoutSeconds));

        using var message = new HttpRequestMessage(method, target);
        CopyAllowedHeaders(message, operation, incomingHeaders);
        var body = BuildBody(json, operation);
        if (body is not null)
        {
            message.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var response = await client.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            var bodyResult = await ReadLimitedBodyAsync(response.Content, timeout.Token);
            if (bodyResult.Error is not null)
            {
                return ProxyExecuteResult.Fail(502, bodyResult.Error);
            }

            return ProxyExecuteResult.Upstream(
                (int)response.StatusCode,
                bodyResult.Text,
                response.Content.Headers.ContentType?.ToString());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Caller stopped waiting. 499 means cancelled by the client.
            return ProxyExecuteResult.Fail(499, "Request was cancelled.");
        }
        catch (OperationCanceledException)
        {
            return ProxyExecuteResult.Fail(504, "Upstream timeout.");
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Upstream connection failed for {OperationKey}", operation.Key);
            return ProxyExecuteResult.Fail(502, "Upstream connection failed.");
        }
    }

    private async Task<RequestLog> StartForwardLogAsync(
        string correlationId,
        Operation operation,
        CancellationToken cancellationToken)
    {
        var log = new RequestLog
        {
            CorrelationId = correlationId,
            OperationKey = operation.Key,
            DestinationId = operation.DestinationId,
            StartedAt = DateTimeOffset.UtcNow,
            Forwarded = false,
            ProxyStatusCode = 0,
            Outcome = "Started"
        };

        _db.RequestLogs.Add(log);
        await _db.SaveChangesAsync(cancellationToken);
        return log;
    }

    private async Task CompleteLogAsync(
        RequestLog log,
        ProxyExecuteResult result,
        CancellationToken cancellationToken)
    {
        log.CompletedAt = DateTimeOffset.UtcNow;
        log.DurationMs = (int)(log.CompletedAt.Value - log.StartedAt).TotalMilliseconds;
        log.ProxyStatusCode = result.StatusCode;
        var weReachedTheDestination =
            result.FromUpstream ||
            result.StatusCode == 502 ||
            result.StatusCode == 504 ||
            result.StatusCode == 499;
        log.Forwarded = weReachedTheDestination;
        log.UpstreamStatusCode = result.FromUpstream ? result.StatusCode : null;

        if (result.FromUpstream)
        {
            log.Outcome = result.StatusCode < 400 ? "Success" : "UpstreamError";
        }
        else if (result.StatusCode == 504)
        {
            log.Outcome = "Timeout";
        }
        else if (result.StatusCode == 502)
        {
            log.Outcome = "ConnectionFailure";
        }
        else if (result.StatusCode == 499)
        {
            log.Outcome = "Cancelled";
        }
        else
        {
            log.Outcome = "Rejected";
        }

        log.Reason = result.Error;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbException exception)
        {
            _logger.LogError(exception, "Could not update audit log {LogId}", log.Id);
        }
    }

    private async Task<ProxyExecuteResult> RejectAsync(
        string correlationId,
        string? operationKey,
        int? destinationId,
        int statusCode,
        string reason,
        string outcome,
        CancellationToken cancellationToken)
    {
        var result = ProxyExecuteResult.Fail(statusCode, reason);

        try
        {
            var started = DateTimeOffset.UtcNow;
            _db.RequestLogs.Add(new RequestLog
            {
                CorrelationId = correlationId,
                OperationKey = string.IsNullOrWhiteSpace(operationKey) ? "unknown" : operationKey,
                DestinationId = destinationId,
                StartedAt = started,
                CompletedAt = started,
                DurationMs = 0,
                Forwarded = false,
                ProxyStatusCode = statusCode,
                Outcome = outcome,
                Reason = reason
            });
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbException exception)
        {
            _logger.LogError(exception, "Could not write rejection log. CorrelationId {CorrelationId}", correlationId);
        }

        return result;
    }

    private (JsonElement Json, string? Error) DecryptJson(JsonElement json, Operation operation)
    {
        if (json.ValueKind != JsonValueKind.Object ||
            !json.TryGetProperty("encrypted", out var encrypted) ||
            encrypted.ValueKind != JsonValueKind.String)
        {
            return (default, "Encrypted payload is required.");
        }

        if (operation.EncryptionProfile is null)
        {
            return (default, "Invalid encrypted payload.");
        }

        var key = _keys.GetKey(operation.EncryptionProfile.KeyName);
        if (key is null)
        {
            return (default, "Invalid encrypted payload.");
        }

        var plaintext = AesGcmDecryptor.Decrypt(key, encrypted.GetString() ?? "", out var error);
        if (plaintext is null)
        {
            return (default, error);
        }

        try
        {
            using var document = JsonDocument.Parse(plaintext);
            return (document.RootElement.Clone(), null);
        }
        catch (JsonException)
        {
            return (default, "Invalid encrypted payload.");
        }
    }

    private static void CopyAllowedHeaders(
        HttpRequestMessage message,
        Operation operation,
        IReadOnlyDictionary<string, string> incomingHeaders)
    {
        foreach (var rule in operation.HeaderRules)
        {
            if (!HeaderFilter.CanForward(rule.Name))
            {
                continue;
            }

            if (!incomingHeaders.TryGetValue(rule.Name, out var value) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            message.Headers.TryAddWithoutValidation(rule.Name, value);
        }
    }

    private static HttpMethod? ParseMethod(string method)
    {
        return method.ToUpperInvariant() switch
        {
            "GET" => HttpMethod.Get,
            "POST" => HttpMethod.Post,
            "PUT" => HttpMethod.Put,
            "PATCH" => HttpMethod.Patch,
            "DELETE" => HttpMethod.Delete,
            _ => null
        };
    }

    private static string? BuildBody(JsonElement json, Operation operation)
    {
        var bodyRules = operation.ParameterRules
            .Where(rule => rule.Location.Equals("Body", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (bodyRules.Count == 0)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartObject();

        foreach (var rule in bodyRules)
        {
            foreach (var property in json.EnumerateObject())
            {
                if (property.Name.Equals(rule.Name, StringComparison.OrdinalIgnoreCase))
                {
                    writer.WritePropertyName(rule.Name);
                    property.Value.WriteTo(writer);
                }
            }
        }

        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static async Task<(string? Text, string? Error)> ReadLimitedBodyAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > MaxResponseBytes)
            {
                return (null, "Upstream response is too large.");
            }

            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return (Encoding.UTF8.GetString(memory.ToArray()), null);
    }

    private static string? ValidateJson(JsonElement json, Operation operation)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            return "json must be an object.";
        }

        if (!json.TryGetProperty("urlId", out var urlId) ||
            urlId.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return "urlId is required.";
        }

        var rulesByName = operation.ParameterRules
            .ToDictionary(rule => rule.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var rule in operation.ParameterRules.Where(rule => rule.IsRequired))
        {
            if (!TryGetProperty(json, rule.Name, out _))
            {
                return $"Parameter '{rule.Name}' is required.";
            }
        }

        foreach (var property in json.EnumerateObject())
        {
            if (property.Name.Equals("urlId", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!rulesByName.TryGetValue(property.Name, out var rule))
            {
                if (!operation.AllowUnknownParameters)
                {
                    return $"Parameter '{property.Name}' is not allowed.";
                }

                continue;
            }

            var typeError = ValidateType(property, rule);
            if (typeError is not null)
            {
                return typeError;
            }
        }

        return null;
    }

    private static bool TryGetProperty(JsonElement json, string name, out JsonElement value)
    {
        foreach (var property in json.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? ValidateType(JsonProperty property, ParameterRule rule)
    {
        var type = rule.DataType.ToLowerInvariant();

        if (type == "string")
        {
            if (property.Value.ValueKind != JsonValueKind.String)
            {
                return $"Parameter '{property.Name}' must be a string.";
            }

            var text = property.Value.GetString() ?? "";
            if (rule.MaxLength is int maxLength && text.Length > maxLength)
            {
                return $"Parameter '{property.Name}' is too long.";
            }
        }
        else if (type == "number")
        {
            if (property.Value.ValueKind != JsonValueKind.Number)
            {
                return $"Parameter '{property.Name}' must be a number.";
            }
        }
        else if (type == "boolean")
        {
            if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return $"Parameter '{property.Name}' must be a boolean.";
            }
        }

        return null;
    }
}
