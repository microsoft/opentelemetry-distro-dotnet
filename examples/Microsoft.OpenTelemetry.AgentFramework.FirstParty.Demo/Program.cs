// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Agent365.OpenTelemetry.CustomExporter;
using Microsoft.Agents.A365.Observability.Runtime.Common;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenTelemetry.AgentFramework.FirstParty.Demo;
using OpenTelemetry.Trace;

if (args.Length > 1 || (args.Length == 1 && args[0] != "--live"))
{
    throw new ArgumentException("Usage: dotnet run [build options] [-- --live]. Default: local smoke test with no network requests.");
}

if (args.Contains("--live"))
{
    var tenantText = SamplePipeline.RequiredEnvironment("A365_TENANT_ID");
    if (!Guid.TryParse(tenantText, out var tenantId))
    {
        throw new InvalidOperationException("A365_TENANT_ID must be a GUID.");
    }

    var sourceAppId = SamplePipeline.RequiredEnvironment("A365_1P_SOURCE_APP_ID");
    _ = SamplePipeline.RequiredEnvironment("A365_1P_ACCESS_TOKEN");
    var environmentText = SamplePipeline.RequiredEnvironment("A365_1P_ENVIRONMENT");
    if (!Enum.TryParse<Agent365Environment>(environmentText, ignoreCase: true, out var environment) ||
        !Enum.IsDefined(environment))
    {
        throw new InvalidOperationException("A365_1P_ENVIRONMENT must be Production or PreProduction.");
    }

    using var services = SamplePipeline.CreateLive(tenantId, sourceAppId, environment);
    var provider = services.GetRequiredService<TracerProvider>();
    var traceId = await RunAgentAsync(tenantId);
    SmokeChecks.Require(provider.ForceFlush(30_000), "The live pipeline did not flush within 30 seconds.");
    Console.WriteLine($"Live run completed. Trace: {traceId}. Check exporter diagnostics and backend ingestion; a completed flush alone does not prove delivery.");
}
else
{
    SamplePipeline.VerifyProductionRegistration();
    using var transport = new CaptureTransport();
    using var httpClient = new HttpClient(transport);
    var tenants = new ConcurrentTenantCapture();
    using var services = SamplePipeline.CreateCapture(httpClient, tenants);
    var provider = services.GetRequiredService<TracerProvider>();

    await RunAgentAsync(SamplePipeline.LocalTenantId);
    using (var noiseSource = new ActivitySource(SamplePipeline.NoiseSource))
    using (noiseSource.StartActivity("ordinary-non-genai-operation"))
    {
    }

    SmokeChecks.Require(provider.ForceFlush(30_000), "The smoke pipeline did not flush.");
    SmokeChecks.VerifyPayload(transport, tenants);

    var requestsBefore = transport.Requests.Count;
    await RunAgentAsync(tenantId: null);
    SmokeChecks.Require(provider.ForceFlush(30_000), "The missing-tenant check did not flush.");
    SmokeChecks.Require(transport.Requests.Count == requestsBefore,
        "GenAI spans without a tenant must not be sent.");
    Console.WriteLine("PASS: GenAI spans without tenant identity are not exported.");
    Console.WriteLine("LOCAL ONLY: no model endpoint or ingest service was contacted; no credentials or offline storage were used.");
}

static async Task<string?> RunAgentAsync(Guid? tenantId)
{
    using var baggage = new BaggageBuilder()
        .TenantId(tenantId?.ToString())
        .AgentId("local-weather-agent")
        .AgentName("FirstPartyWeatherAgent")
        .ConversationId("synthetic-local-conversation")
        .Build();
    var toolCalls = 0;
    [Description("Get the weather for a location.")]
    string GetWeather([Description("The location.")] string location)
    {
        SmokeChecks.Require(location == "Seattle", "Unexpected synthetic tool argument.");
        toolCalls++;
        return DeterministicChatClient.Weather;
    }

    using IChatClient client = new DeterministicChatClient()
        .AsBuilder()
        .UseOpenTelemetry(configure: options => options.EnableSensitiveData = true)
        .Build();
    var agent = client.AsAIAgent(
            name: "FirstPartyWeatherAgent",
            instructions: "Use GetWeather to answer the weather question.",
            tools: [AIFunctionFactory.Create(GetWeather, name: "GetWeather")])
        .AsBuilder()
        .UseOpenTelemetry(configure: options => options.EnableSensitiveData = true)
        .Build();

    string? traceId = null;
    using var listener = new ActivityListener
    {
        ShouldListenTo = source => source.Name.StartsWith("Experimental.Microsoft.Agents.AI", StringComparison.Ordinal),
        ActivityStopped = activity => traceId ??= activity.TraceId.ToString(),
    };
    ActivitySource.AddActivityListener(listener);
    var response = await agent.RunAsync("What is the weather in Seattle?");
    SmokeChecks.Require(toolCalls == 1 && response.Text.Contains(DeterministicChatClient.Weather, StringComparison.Ordinal),
        $"The real Agent Framework tool invocation did not complete as expected (tool calls: {toolCalls}; synthetic reply: {response.Text}).");
    return traceId;
}
