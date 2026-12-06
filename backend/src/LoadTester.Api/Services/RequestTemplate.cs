using System.Net.Http.Headers;

namespace LoadTester.Api.Services;

/// <summary>
/// A request prepared once and stamped out many times. <see cref="HttpRequestMessage"/>
/// can't be re-sent, so <see cref="CreateMessage"/> builds a fresh one each call from
/// pre-computed parts.
/// </summary>
public sealed class RequestTemplate
{
    public required HttpMethod Method { get; init; }
    public required Uri Uri { get; init; }
    public IReadOnlyList<KeyValuePair<string, string>> Headers { get; init; } = [];
    public byte[]? Body { get; init; }
    public MediaTypeHeaderValue? ContentType { get; init; }

    /// <summary>Header names that belong on the content (Content-Type is handled separately).</summary>
    private static readonly HashSet<string> ContentHeaderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Content-Encoding", "Content-Language", "Content-Location", "Content-MD5",
        "Content-Range", "Content-Disposition", "Expires", "Last-Modified"
    };

    public HttpRequestMessage CreateMessage()
    {
        var message = new HttpRequestMessage(Method, Uri);

        if (Body is not null)
        {
            var content = new ByteArrayContent(Body);
            if (ContentType is not null)
                content.Headers.ContentType = ContentType;
            message.Content = content;
        }

        foreach (var (key, value) in Headers)
        {
            if (ContentHeaderNames.Contains(key))
                message.Content?.Headers.TryAddWithoutValidation(key, value);
            else
                message.Headers.TryAddWithoutValidation(key, value);
        }

        return message;
    }
}
