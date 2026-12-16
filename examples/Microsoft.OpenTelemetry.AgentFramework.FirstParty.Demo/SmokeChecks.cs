// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text.Json;

namespace Microsoft.OpenTelemetry.AgentFramework.FirstParty.Demo;

internal static class SmokeChecks
{
    public static void VerifyPayload(CaptureTransport transport, ConcurrentTenantCapture tenants)
    {
        var requests = transport.Requests.ToArray();
        Require(requests.Length > 0, "No 1P HTTP payloads captured. Check that the agent and chat client emit OpenTelemetry spans.");
        var spans = requests.SelectMany(request => request.Spans).ToArray();
        var operations = spans.Select(span => span.GetAttribute("gen_ai.operation.name")).ToHashSet();
        foreach (var operation in new[] { "invoke_agent", "chat", "execute_tool" })
        {
            Require(operations.Contains(operation), $"Missing automatic {operation} span. Captured: {string.Join(", ", operations)}.");
        }

        Require(spans.Length == 4 &&
            spans.Count(span => span.GetAttribute("gen_ai.operation.name") == "chat") == 2,
            "The deterministic fixture must produce one agent, two inference calls, and one tool span.");
        Require(tenants.Values.Count > 0 &&
            tenants.Values.All(tenant => tenant == SamplePipeline.LocalTenantId.ToString("N")),
            "The exporter must route using the normalized tenant GUID.");
        var normalizedTenant = SamplePipeline.LocalTenantId.ToString("N");
        var expectedHost = $"il-{normalizedTenant[..^1]}.{normalizedTenant[^1]}.tenant.api.preprod.powerplatform.com";
        Require(requests.All(request =>
            request.Uri.Scheme == "https" && request.Uri.Host == expectedHost &&
            request.Uri.AbsolutePath == $"/maven/agent365/observabilityService/source/{SamplePipeline.LocalSourceAppId}/traces" &&
            request.Uri.Query == "?api-version=1"),
            "The exporter must construct the 1P preproduction endpoint and source application path.");
        Require(spans.All(span => span.GetAttribute("microsoft.tenant.id") == SamplePipeline.LocalTenantId.ToString()),
            "Tenant baggage must be copied to every automatic GenAI span before export.");
        Require(spans.Select(span => span.SpanId).Distinct().Count() == spans.Length,
            "Each span must be exported once.");
        Require(spans.Select(span => span.TraceId).Distinct().Count() == 1,
            "Agent, chat, and tool spans must share a trace.");
        Require(spans.Any(span => span.ParentSpanId != null &&
            spans.Any(parent => parent.SpanId == span.ParentSpanId)),
            "Automatic parent-child links must survive 1P serialization.");
        Require(spans.All(span => span.Source != SamplePipeline.NoiseSource),
            "Non-GenAI activities must not reach the 1P payload.");
        Require(spans.All(span => span.GetAttribute("user.id") == null),
            "The synthetic agent has no human caller; agent identity must not become user.id.");
        Require(spans.Any(span => span.Source.StartsWith("Experimental.Microsoft.Agents.AI", StringComparison.Ordinal)),
            "The payload must contain real Agent Framework instrumentation.");

        var invoke = spans.Single(span => span.GetAttribute("gen_ai.operation.name") == "invoke_agent");
        using var messages = JsonDocument.Parse(invoke.GetAttribute("gen_ai.input.messages")
            ?? throw new InvalidOperationException("Missing mapped invocation messages."));
        Require(messages.RootElement.ValueKind == JsonValueKind.Array,
            "The distro must map framework messages into the Agent365 structured array format.");
        Require(messages.RootElement.EnumerateArray().Any(message =>
            message.GetProperty("role").GetString() == "user" &&
            message.GetProperty("parts").EnumerateArray().Any(part =>
                part.GetProperty("type").GetString() == "text" &&
                part.GetProperty("content").GetString() == "What is the weather in Seattle?")),
            "The real user fixture message must survive the structured message pipeline.");
        Require(invoke.GetAttribute("gen_ai.output.messages")?.Contains(
            DeterministicChatClient.Weather, StringComparison.Ordinal) == true,
            "The final tool-backed answer must survive 1P serialization.");
        Console.WriteLine($"PASS: {spans.Length} automatic spans serialized by the real 1P exporter in {requests.Length} intercepted HTTP request(s).");
        Console.WriteLine($"PASS: operations={string.Join(", ", operations.Order())}; trace={invoke.TraceId}");
        Console.WriteLine("PASS: tenant routing, 1P URL, message mapping, parent links, unique spans, and non-GenAI filtering.");
    }

    public static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
