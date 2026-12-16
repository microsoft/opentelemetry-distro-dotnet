# Agent Framework with the Agent365 1P exporter

This standalone console sample evaluates the internal
`Microsoft.Agent365.OpenTelemetry.CustomExporter` against real Microsoft Agent
Framework instrumentation. It uses a deterministic, in-process `IChatClient`:
the framework requests a weather tool, invokes it, and returns its result.
Neither mode needs a model API key or model endpoint.

**Result:** the exporter can serialize and send automatic `invoke_agent`,
`chat`, and `execute_tool` spans. This requires the late-operation baggage fix
in this worktree's Contracts project. Without it, the same sample captures only
`execute_tool`: framework agent/chat instrumentation sets operation tags after
activity start, too late for the original baggage-enrichment processor.

The change preserves the baggage from activity start and enriches eligible
late-tagged spans before export. It does not read a potentially different
tenant's ambient baggage at activity end, overwrite explicit tags, or enrich
non-GenAI spans.

## Run locally

Prerequisites:

- The .NET 11 SDK, required to build the current distro from source, and the
  .NET 8 runtime for this sample.
- An approved local checkout of `agent365-telemetry-1p-dotnet`. The exporter
  is an internal Microsoft first-party component, not a public dependency.
- Access to restore the repositories' dependencies.

From this distro worktree's root, substitute your local exporter checkout path:

```powershell
$exporterProject = 'C:\src\agent365-telemetry-1p-dotnet\src\Microsoft.Agent365.OpenTelemetry.CustomExporter\Microsoft.Agent365.OpenTelemetry.CustomExporter.csproj'

dotnet run --project examples\Microsoft.OpenTelemetry.AgentFramework.FirstParty.Demo `
    "-p:FirstPartyExporterProject=$exporterProject"
```

The sample is deliberately **not included in the public solution**: ordinary
builds and CI do not require the private exporter checkout. It project-references
both source trees. NuGet resolves the exporter's distro dependency to the local
distro project; no changes to the exporter repository or package-warning
suppression are needed.

Evaluated with distro main `d49fa8e` plus this change, exporter source `7ff4e1a`,
`Microsoft.Agents.AI` 1.0.0, `Microsoft.Extensions.AI` 10.4.0, and OpenTelemetry
1.20.1. The exporter's documented minimums are distro 1.2.0 and OpenTelemetry /
hosting 1.19.1, but those minimums alone do not include the baggage fix above.

### What the default run verifies

The default run is an executable smoke test; failed checks throw and exit
nonzero. It runs two isolated stages sequentially, never two active providers:

1. Build the production DI registration using `UseMicrosoftOpenTelemetry` and
   `AddCustomAgent365Exporter`; check the replacement-exporter marker and
   inherited shared options. This stage generates no spans or HTTP requests.
2. Run a real instrumented framework agent through the distro processors,
   GenAI filter, batch processor, and **real 1P exporter**. An injected
   `HttpMessageHandler` captures its actual HTTP request and supplies a local
   200 response; no socket is opened.

Checks cover all three operation types (four spans: one agent, two chat calls,
one tool), a shared trace and parent links, unique spans, structured message
arrays, tenant enrichment, normalized tenant routing, the 1P endpoint/source
path, non-GenAI exclusion, and missing-tenant exclusion.

The local transport accepts only an explicit synthetic test token. This token
is never used in live mode. Offline storage is disabled in both modes.

`AddCustomAgent365Exporter` does not expose an injectable HTTP client. Therefore
the transport stage constructs `Agent365ShimExporter` directly and registers
the marker/filter/batch pipeline explicitly. It does **not** claim to test the
public DI registration's HTTP delivery, service authentication, authorization,
server validation, or backend ingestion.

## Required application setup

Use the application's existing service collection and one tracer provider:

```csharp
services.AddOpenTelemetry().UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365; // Preserve other existing targets with |.
    o.Instrumentation.EnableTracing = true;
    o.Agent365.DisableOfflineStorage = true;
});

services.AddCustomAgent365Exporter(o =>
{
    o.SourceAppId = approvedSourceAppId;
    o.Environment = approvedEnvironment;
    o.TokenResolver = GetTokenForTenantAsync;
});
```

Register the distro first, then the custom exporter, before provider creation.
This keeps end-of-activity enrichment and message mapping ahead of the
exporter's batch queue; otherwise the worker can consume a span before its
tenant metadata has been added. Deferred marker detection does not make
processor ordering interchangeable. The custom registration's marker suppresses
the built-in Agent365 exporter; do not add another built-in exporter manually.
`AddCustomAgent365Exporter` alone does not configure the distro or publish its
required shared options.

Use `Microsoft.OpenTelemetry` and
`Microsoft.Agent365.OpenTelemetry.CustomExporter` for the setup above.
`GetTokenForTenantAsync` is the application's real, cancellation-aware
`Func<string, CancellationToken, Task<string?>>` token acquisition method.
It receives a lowercase, 32-digit tenant GUID (`N` format).

Instrument **both layers** of an existing framework agent:

```csharp
var chatClient = underlyingChatClient.AsBuilder()
    .UseOpenTelemetry()
    .Build();

var agent = chatClient.AsAIAgent(instructions: instructions, tools: tools)
    .AsBuilder()
    .UseOpenTelemetry()
    .Build();
```

These are the standard `Microsoft.Extensions.AI` and `Microsoft.Agents.AI`
wrappers. The distro subscribes to their default activity sources and maps
messages automatically; it does not wrap arbitrary existing agent objects or
enable a CLR auto-instrumentation profiler. No manual Agent365 GenAI scopes
are needed. The chat-client wrapper is needed for inference spans.

Establish trusted request identity **before** running the agent:

```csharp
using var baggage = new BaggageBuilder()
    .TenantId(tenantId.ToString())
    .AgentId(agentId)
    .ConversationId(conversationId)
    .Build();

await agent.RunAsync(message);
```

`BaggageBuilder` is in
`Microsoft.Agents.A365.Observability.Runtime.Common`. Supply a valid tenant
GUID from trusted request/authentication context, not arbitrary model input.
A resource-only tenant attribute is insufficient. Missing tenants are skipped;
invalid tenant IDs cannot produce a valid 1P endpoint. Agent identity belongs
in agent fields, not `user.id`; this synthetic sample has no human user.

Configure queue, schedule, batch size, timeout, payload limit, storage enablement
and storage root through **`o.Agent365`**. Those seven distro values override
the corresponding custom options during DI registration. Set `SourceAppId`,
`Environment`, `TokenResolver`, and any replay tuning in the custom callback.
The distro's S2S, domain resolver and authentication settings do not configure
1P routing or authentication.

For applications that permit local buffering, explicitly configure the shared
storage policy and a deployment-managed, access-controlled directory.
The DI default enables storage; it can contain raw telemetry. This sample
explicitly opts out. Sensitive message capture is enabled on its wrappers only
to validate synthetic fixture messages; review privacy requirements before
enabling `EnableSensitiveData` for real prompts, tool arguments or results.

## Opt-in real 1P export

Live mode uses **the public DI extension**, not the capture pipeline. It still
uses the local model fixture but sends its synthetic telemetry to the real 1P
service. Obtain these values through the owning service's approved setup:

| Environment variable | Required value |
|---|---|
| `A365_TENANT_ID` | Tenant GUID authorized for this test |
| `A365_1P_SOURCE_APP_ID` | Approved, onboarded first-party source application ID |
| `A365_1P_ENVIRONMENT` | `PreProduction` or `Production`, selected explicitly |
| `A365_1P_ACCESS_TOKEN` | Valid token authorized for the target tenant and 1P ingest endpoint |

Load the token from your approved credential tooling into the process
environment; do not paste it into source, committed settings or shell history.
Use a suitable audience/scope and identity agreed with the 1P service owner.
The exporter accepts the token callback; it does not specify or provision
client credentials, permissions, consent, onboarding, or token issuance.
This sample intentionally does not invent an OAuth scope or acquire credentials.

After setting those variables, append `-- --live` to the same run command:

```powershell
dotnet run --project examples\Microsoft.OpenTelemetry.AgentFramework.FirstParty.Demo `
    "-p:FirstPartyExporterProject=$exporterProject" -- --live
```

Live mode sends only to the selected environment, rejects a request to resolve
a token for another tenant, and enables exporter debug diagnostics for HTTP
status and correlation IDs. It never prints tokens. The environment token is
a short-lived smoke-test input, not a production refresh strategy; production
applications should use their existing tenant-aware token provider.

The exporter builds the tenant-specific Power Platform URL itself. No OTLP
collector, OTLP endpoint setting, distro S2S endpoint or model-service
deployment is required.

Keep the provider alive for the agent run, flush, and dispose it on shutdown.
A successful `ForceFlush` only confirms pipeline processing completed. Check
the actual HTTP status/correlation ID and locate the printed trace in the
backend to confirm authenticated service acceptance and ingestion. Those live
service checks were not performed by the credential-free local evaluation.
