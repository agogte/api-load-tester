using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;

namespace LoadTester.Api.Services;

public interface IRequestBuilderService
{
    /// <summary>
    /// Validates the spec and turns it into a reusable template. Static auth
    /// (API key, bearer, basic) is baked in; OAuth2 tokens are added per request.
    /// Throws <see cref="RequestValidationException"/> for bad input.
    /// </summary>
    RequestTemplate Build(RequestSpec spec);
}

public sealed partial class RequestBuilderService : IRequestBuilderService
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"
    };

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_\-\.]+)\s*\}\}")]
    private static partial Regex PlaceholderRegex();

    public RequestTemplate Build(RequestSpec spec)
    {
        var errors = new Dictionary<string, string[]>();

        var method = (spec.Method ?? "").Trim().ToUpperInvariant();
        if (!AllowedMethods.Contains(method))
            errors["request.method"] = [$"Method must be one of {string.Join(", ", AllowedMethods)}."];

        var uri = BuildUri(spec, errors);
        var headers = BuildHeaders(spec, errors);
        var (body, contentType) = BuildBody(spec, errors);

        if (errors.Count > 0)
            throw new RequestValidationException(errors);

        return new RequestTemplate
        {
            Method = new HttpMethod(method),
            Uri = uri!,
            Headers = headers,
            Body = body,
            ContentType = contentType
        };
    }

    private static Uri? BuildUri(RequestSpec spec, Dictionary<string, string[]> errors)
    {
        var pathParams = spec.PathParams
            .Where(p => p.Enabled && !string.IsNullOrWhiteSpace(p.Key))
            .ToDictionary(p => p.Key.Trim(), p => p.Value, StringComparer.OrdinalIgnoreCase);

        var missing = new List<string>();
        var url = PlaceholderRegex().Replace(spec.Url?.Trim() ?? "", m =>
        {
            var name = m.Groups[1].Value;
            if (pathParams.TryGetValue(name, out var value))
                return Uri.EscapeDataString(value);
            missing.Add(name);
            return m.Value;
        });

        if (missing.Count > 0)
        {
            errors["request.pathParams"] = [$"No value for path param(s): {string.Join(", ", missing.Distinct())}."];
            return null;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            errors["request.url"] = ["URL must be an absolute http:// or https:// URL."];
            return null;
        }

        var query = spec.QueryParams
            .Where(q => q.Enabled && !string.IsNullOrWhiteSpace(q.Key))
            .Select(q => KeyValuePair.Create(q.Key.Trim(), q.Value))
            .ToList();

        if (spec.Auth.Type == AuthType.ApiKey && spec.Auth.ApiKeyLocation == ApiKeyLocation.Query &&
            !string.IsNullOrWhiteSpace(spec.Auth.ApiKeyName))
        {
            query.Add(KeyValuePair.Create(spec.Auth.ApiKeyName.Trim(), spec.Auth.ApiKeyValue ?? ""));
        }

        if (query.Count == 0)
            return baseUri;

        var builder = new UriBuilder(baseUri);
        var extra = string.Join("&", query.Select(q => $"{Uri.EscapeDataString(q.Key)}={Uri.EscapeDataString(q.Value)}"));
        var existing = builder.Query.TrimStart('?');
        builder.Query = string.IsNullOrEmpty(existing) ? extra : $"{existing}&{extra}";
        return builder.Uri;
    }

    private static List<KeyValuePair<string, string>> BuildHeaders(RequestSpec spec, Dictionary<string, string[]> errors)
    {
        var headers = spec.Headers
            .Where(h => h.Enabled && !string.IsNullOrWhiteSpace(h.Key))
            // Content-Type comes from the body settings.
            .Where(h => !h.Key.Trim().Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
            .Select(h => KeyValuePair.Create(h.Key.Trim(), h.Value))
            .ToList();

        var auth = spec.Auth;
        switch (auth.Type)
        {
            case AuthType.ApiKey:
                if (string.IsNullOrWhiteSpace(auth.ApiKeyName))
                    errors["request.auth.apiKeyName"] = ["API key name is required."];
                else if (auth.ApiKeyLocation == ApiKeyLocation.Header)
                    headers.Add(KeyValuePair.Create(auth.ApiKeyName.Trim(), auth.ApiKeyValue ?? ""));
                break;

            case AuthType.Bearer:
                if (string.IsNullOrWhiteSpace(auth.Token))
                    errors["request.auth.token"] = ["Bearer token is required."];
                else
                    headers.Add(KeyValuePair.Create("Authorization", $"Bearer {auth.Token.Trim()}"));
                break;

            case AuthType.Basic:
                if (string.IsNullOrEmpty(auth.Username))
                    errors["request.auth.username"] = ["Username is required."];
                else
                {
                    var raw = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{auth.Username}:{auth.Password}"));
                    headers.Add(KeyValuePair.Create("Authorization", $"Basic {raw}"));
                }
                break;

            case AuthType.OAuth2ClientCredentials:
                if (!Uri.TryCreate(auth.TokenUrl, UriKind.Absolute, out _))
                    errors["request.auth.tokenUrl"] = ["Token URL must be an absolute URL."];
                if (string.IsNullOrWhiteSpace(auth.ClientId))
                    errors["request.auth.clientId"] = ["Client id is required."];
                break;
        }

        return headers;
    }

    private static (byte[]? body, MediaTypeHeaderValue? contentType) BuildBody(RequestSpec spec, Dictionary<string, string[]> errors)
    {
        var body = spec.Body;
        switch (body.Type)
        {
            case BodyType.None:
                return (null, null);

            case BodyType.Json:
                var json = body.Content ?? "";
                if (json.Length > 0)
                {
                    try { using var _ = JsonDocument.Parse(json); }
                    catch (JsonException ex)
                    {
                        errors["request.body.content"] = [$"Body is not valid JSON: {ex.Message}"];
                    }
                }
                return (Encoding.UTF8.GetBytes(json), new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" });

            case BodyType.FormUrlEncoded:
                var form = string.Join("&", body.FormFields
                    .Where(f => f.Enabled && !string.IsNullOrWhiteSpace(f.Key))
                    .Select(f => $"{Uri.EscapeDataString(f.Key.Trim())}={Uri.EscapeDataString(f.Value)}"));
                return (Encoding.UTF8.GetBytes(form), new MediaTypeHeaderValue("application/x-www-form-urlencoded"));

            case BodyType.Raw:
                MediaTypeHeaderValue? type = null;
                if (!MediaTypeHeaderValue.TryParse(string.IsNullOrWhiteSpace(body.ContentType) ? "text/plain" : body.ContentType, out type))
                    errors["request.body.contentType"] = ["Content type is not valid."];
                return (Encoding.UTF8.GetBytes(body.Content ?? ""), type);

            default:
                errors["request.body.type"] = ["Unknown body type."];
                return (null, null);
        }
    }
}
