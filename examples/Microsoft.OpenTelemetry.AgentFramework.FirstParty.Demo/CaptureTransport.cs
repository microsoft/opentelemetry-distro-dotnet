// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

namespace Microsoft.OpenTelemetry.AgentFramework.FirstParty.Demo;

internal sealed class CaptureTransport : HttpMessageHandler
{
    public ConcurrentQueue<CapturedRequest> Requests { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Method != HttpMethod.Post ||
            request.Headers.Authorization?.Scheme != "Bearer" ||
            request.Headers.Authorization.Parameter != SamplePipeline.LocalTestToken ||
            request.Content?.Headers.ContentType?.MediaType != "application/json")
        {
            throw new InvalidOperationException("Unexpected smoke-test HTTP request or authentication.");
        }

        var body = await request.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(body);
        var spans = document.RootElement.GetProperty("resourceSpans").EnumerateArray()
            .SelectMany(resource => resource.GetProperty("scopeSpans").EnumerateArray())
            .SelectMany(scope => scope.GetProperty("spans").EnumerateArray()
                .Select(span => new CapturedSpan(
                    scope.GetProperty("scope").GetProperty("name").GetString()!,
                    span.GetProperty("traceId").GetString()!,
                    span.GetProperty("spanId").GetString()!,
                    span.TryGetProperty("parentSpanId", out var parent) ? parent.GetString() : null,
                    span.GetProperty("attributes").Clone())))
            .ToArray();
        Requests.Enqueue(new CapturedRequest(request.RequestUri!, spans));

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{}"),
        };
    }
}

internal sealed record CapturedRequest(Uri Uri, CapturedSpan[] Spans);

internal sealed record CapturedSpan(
    string Source, string TraceId, string SpanId, string? ParentSpanId, JsonElement Attributes)
{
    public string? GetAttribute(string key)
        => Attributes.TryGetProperty(key, out var value) ? value.ToString() : null;
}
