using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using SecureProxy.Api.Entities;

namespace SecureProxy.Api.Services;

// Builds the destination URL from trusted config plus allowed parameters.
// The caller never chooses the host.
public static class DestinationUrlBuilder
{
    public static string? TryBuild(Operation operation, JsonElement json, out Uri? target)
    {
        target = null;

        if (!Uri.TryCreate(operation.Destination.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            return "Invalid destination configuration.";
        }

        var path = operation.Path;
        foreach (var rule in operation.ParameterRules.Where(rule =>
                     rule.Location.Equals("Path", StringComparison.OrdinalIgnoreCase)))
        {
            var error = ReplacePlaceholder(ref path, rule.Name, json);
            if (error is not null)
            {
                return error;
            }
        }

        if (path.Contains("{urlId}", StringComparison.OrdinalIgnoreCase))
        {
            var error = ReplacePlaceholder(ref path, "urlId", json);
            if (error is not null)
            {
                return error;
            }
        }

        if (path.Contains('{') || path.Contains('}'))
        {
            return "Invalid path.";
        }

        if (path.Contains("..", StringComparison.Ordinal) ||
            path.Contains('\\') ||
            path.Contains("://", StringComparison.Ordinal))
        {
            return "Invalid path.";
        }

        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        if (!Uri.TryCreate(baseUri, path, out var combined))
        {
            return "Invalid path.";
        }

        if (!string.Equals(combined.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(combined.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
            combined.Port != baseUri.Port)
        {
            return "Invalid path.";
        }

        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in operation.ParameterRules.Where(rule =>
                     rule.Location.Equals("Query", StringComparison.OrdinalIgnoreCase)))
        {
            if (!TryGetJsonValue(json, rule.Name, out var value))
            {
                continue;
            }

            query[rule.Name] = value;
        }

        var url = combined.ToString();
        foreach (var pair in query)
        {
            url = QueryHelpers.AddQueryString(url, pair.Key, pair.Value);
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out target))
        {
            return "Invalid path.";
        }

        return null;
    }

    private static string? ReplacePlaceholder(ref string path, string name, JsonElement json)
    {
        var placeholder = "{" + name + "}";
        if (!path.Contains(placeholder, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!TryGetJsonValue(json, name, out var value))
        {
            return $"Parameter '{name}' is required.";
        }

        if (value.Contains('/') ||
            value.Contains('\\') ||
            value.Contains("..") ||
            value.Contains(':'))
        {
            return "Invalid path.";
        }

        path = ReplaceIgnoreCase(path, placeholder, Uri.EscapeDataString(value));
        return null;
    }

    private static bool TryGetJsonValue(JsonElement json, string name, out string value)
    {
        foreach (var property in json.EnumerateObject())
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString() ?? "",
                JsonValueKind.Number => property.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => ""
            };
            return value.Length > 0;
        }

        value = "";
        return false;
    }

    private static string ReplaceIgnoreCase(string text, string oldValue, string newValue)
    {
        var index = text.IndexOf(oldValue, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return text;
        }

        var result = new StringBuilder();
        result.Append(text, 0, index);
        result.Append(newValue);
        result.Append(text, index + oldValue.Length, text.Length - index - oldValue.Length);
        return result.ToString();
    }
}
