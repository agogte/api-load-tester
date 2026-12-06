using LoadTester.Api.Models;

namespace LoadTester.Api.Services;

/// <summary>Copies a request spec with secrets replaced, for API responses and reports.</summary>
public static class SecretMasker
{
    private const string MaskText = "••••••";

    private static readonly HashSet<string> SensitiveHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "Proxy-Authorization", "Cookie", "X-Api-Key", "Api-Key", "X-Auth-Token"
    };

    public static RequestSpec Mask(RequestSpec spec)
    {
        var auth = spec.Auth;
        var apiKeyName = auth.ApiKeyName?.Trim();

        bool IsSensitive(string key) =>
            SensitiveHeaders.Contains(key.Trim()) ||
            (apiKeyName is not null && key.Trim().Equals(apiKeyName, StringComparison.OrdinalIgnoreCase));

        List<KeyValueItem> MaskItems(IEnumerable<KeyValueItem> items) => items
            .Select(i => new KeyValueItem { Key = i.Key, Value = IsSensitive(i.Key) ? MaskText : i.Value, Enabled = i.Enabled })
            .ToList();

        static string? M(string? value) => string.IsNullOrEmpty(value) ? value : MaskText;

        return new RequestSpec
        {
            Method = spec.Method,
            Url = spec.Url,
            PathParams = spec.PathParams.Select(Copy).ToList(),
            QueryParams = MaskItems(spec.QueryParams),
            Headers = MaskItems(spec.Headers),
            Body = new BodySpec
            {
                Type = spec.Body.Type,
                Content = spec.Body.Content,
                ContentType = spec.Body.ContentType,
                FormFields = spec.Body.FormFields.Select(Copy).ToList()
            },
            Auth = new AuthSpec
            {
                Type = auth.Type,
                ApiKeyName = auth.ApiKeyName,
                ApiKeyValue = M(auth.ApiKeyValue),
                ApiKeyLocation = auth.ApiKeyLocation,
                Token = M(auth.Token),
                Username = auth.Username,
                Password = M(auth.Password),
                TokenUrl = auth.TokenUrl,
                ClientId = auth.ClientId,
                ClientSecret = M(auth.ClientSecret),
                Scope = auth.Scope
            }
        };
    }

    private static KeyValueItem Copy(KeyValueItem i) => new() { Key = i.Key, Value = i.Value, Enabled = i.Enabled };
}
