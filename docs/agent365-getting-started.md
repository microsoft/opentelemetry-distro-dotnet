# Microsoft OpenTelemetry Distro

Microsoft OpenTelemetry Distro is a unified observability distribution that provides a single onboarding experience for collecting traces, metrics, and logs from agentic and nonagentic applications. It supports observability for Microsoft Agent 365, Microsoft Foundry, Azure Monitor, and any OpenTelemetry Protocol (OTLP)-compatible backend. The distro supports .NET, Node.js, and Python, and replaces fragmented setup across multiple observability stacks with one import and one configuration call.

## Key benefits

- **End-to-end visibility**: Capture comprehensive telemetry for every agent invocation, including sessions, tool calls, and exceptions, giving you full traceability across platforms.
- **Security and compliance enablement**: Feed unified audit logs into Defender and Purview, enabling advanced security scenarios and compliance reporting for your agent.
- **Cross-platform flexibility**: Build on OTel standards and support diverse runtimes and platforms like Copilot Studio, Foundry, and future agent frameworks.
- **Operational efficiency for admins**: Provide centralized observability in Microsoft 365 admin center, reducing troubleshooting time and improving governance with role-based access controls for IT teams managing your agent.

## Supported agents

| Agent type | Details |
|---|---|
| **Microsoft Agent 365-enabled agents** | Use the observability SDK to instrument your agent. |
| **Custom engine agents** | Use the observability SDK to instrument your agent. |
| **Declarative agents** | Observability is supported out of the box. No SDK implementation required. |

## Installation

Install the Microsoft OpenTelemetry Distro NuGet package. This single package includes the Agent365 observability runtime, hosting integration, auto-instrumentation for supported AI frameworks, and standard OpenTelemetry libraries.

```xml
<PackageReference Include="Microsoft.OpenTelemetry" Version="<latest>" />
```

> **Note:** Add a `nuget.config` in your project root if the package is not available on the public NuGet feed. Check the [README](../README.md) for feed configuration.

## Configuration

The Agent 365 exporter doesn't use a connection string. It discovers its endpoint automatically based on tenant. To enable export to Agent 365, set the exporter target and supply a token — either via the built-in agentic token cache (recommended for Agent Framework apps) or by providing an explicit token resolver.

In `Program.cs`, call `UseMicrosoftOpenTelemetry()` to enable observability. The `ExportTarget` flags enum controls where telemetry is sent — combine targets with `|` (for example, `ExportTarget.Console | ExportTarget.Agent365`).

**Auto (DI) token cache (recommended for Agent Framework apps):**

When you don't set `TokenResolver`, the distro automatically registers `IExporterTokenCache<AgenticTokenStruct>` via DI. Your agent calls `RegisterObservability()` at runtime to supply credentials, and the cache handles token acquisition and refresh.

```csharp
// Program.cs — no TokenResolver needed
builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365;
    // TokenResolver is auto-registered via the agentic token cache in DI, with required imports in the next code snippet.
});
```

```csharp
using Microsoft.Agents.A365.Observability.Hosting.Caching;
using Microsoft.Agents.A365.Observability.Runtime.Common;

// In your agent class
public class MyAgent : AgentApplication
{
    private readonly IExporterTokenCache<AgenticTokenStruct> _agentTokenCache;

    public MyAgent(AgentApplicationOptions options,
        IExporterTokenCache<AgenticTokenStruct> agentTokenCache) : base(options)
    {
        _agentTokenCache = agentTokenCache;
    }

    protected async Task MessageActivityAsync(
        ITurnContext turnContext, ITurnState turnState, CancellationToken cancellationToken)
    {
        _agentTokenCache.RegisterObservability(
            turnContext.Activity.Recipient.AgenticAppId,
            turnContext.Activity.Recipient.TenantId,
            new AgenticTokenStruct(
                userAuthorization: UserAuthorization,
                turnContext: turnContext,
                authHandlerName: "AGENTIC"),
            EnvironmentUtils.GetObservabilityAuthenticationScope());
    }
}
```

For custom token resolution (instead of the default token resolver), see [Manual token resolver](#manual-token-resolver).

If you need to add your own application-specific activity sources, use the longer form:

```csharp
using Microsoft.OpenTelemetry;

builder.Services.AddOpenTelemetry()
    .UseMicrosoftOpenTelemetry(o =>
    {
        o.Exporters = ExportTarget.Agent365;
    })
    .WithTracing(tracing => tracing
        .AddSource("MyCompany.MyAgent.CustomSource"));
```

> Activity sources for Agent Framework, Semantic Kernel, OpenAI, and Azure SDK are auto-registered by the distro — you only need `.AddSource()` for your own custom sources.

> ⚠️ **Production warning:** `ExportTarget.Console` is intended for local development only. Do not include it in production deployments — it adds overhead and may log sensitive telemetry to stdout. Use `ExportTarget.Agent365` and/or `ExportTarget.AzureMonitor` in production.

### Configure service identity

Set `service.name` and `service.version` so your spans are identifiable. Without this, spans show `unknown_service:...` as the service name.

```csharp
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r
        .AddService(serviceName: "MyAgent", serviceVersion: "1.0.0")
        .AddAttributes(new Dictionary<string, object>
        {
            ["deployment.environment"] = builder.Environment.EnvironmentName,
        }))
    .UseMicrosoftOpenTelemetry(o =>
    {
        o.Exporters = ExportTarget.Agent365;
    });
```

> `ConfigureResource()` is additive — your attributes are merged with the distro's auto-detected resource attributes (Azure VM, App Service, etc.). See [Customization: Configuring the Resource](customization.md#configuring-the-resource) for the full guide.

### Export targets

The `ExportTarget` flags enum controls where telemetry is sent:

| Value | Description |
|---|---|
| `ExportTarget.None` | No exporters enabled. Distro-managed telemetry pipelines are disabled unless you configure your own providers separately. |
| `ExportTarget.Console` | Console output (development only). |
| `ExportTarget.Agent365` | Agent365 observability platform. |
| `ExportTarget.AzureMonitor` | Application Insights (auto-detected via `APPLICATIONINSIGHTS_CONNECTION_STRING`). |
| `ExportTarget.Otlp` | OpenTelemetry Protocol export. |

Combine targets with `|`: `ExportTarget.Console | ExportTarget.Agent365 | ExportTarget.AzureMonitor`.

### Agent365 exporter options

Customize the Agent365 exporter behavior via `o.Agent365`:

| Property | Description | Default |
|---|---|---|
| `TokenResolver` | `AsyncAuthTokenResolver` delegate: `Task<string?>(string agentId, string tenantId)` | `null` |
| `DomainResolver` | `TenantDomainResolver` delegate: `string(string tenantId)` | `tenantId => "agent365.svc.cloud.microsoft"` |
| `UseS2SEndpoint` | When `true`, uses the service-to-service endpoint path. | `false` |
| `MaxQueueSize`| Maximum queue size for the batch processor. | `2048` |
| `MaxExportBatchSize` | Maximum batch size for export operations. | `512` |
| `ScheduledDelayMilliseconds` | Delay in milliseconds between export batches. | `5000` |
| `ExporterTimeoutMilliseconds` | Timeout in milliseconds for the export operation. | `30000` |
| `DisableOfflineStorage` | Disables on-disk buffering and replay. On Unix, leaving this `false` also requires a provisioned `StorageDirectory`. | `false` |
| `StorageDirectory` | Storage root. Unix requires an existing, absolute, private directory provisioned by the deployment. Windows can resolve a default location. | `null` |

### Offline buffering and filesystem permissions

Agent365 can buffer undeliverable telemetry on disk for later replay. **On Unix, including Linux and macOS, this requires an explicitly configured, pre-existing private storage root.** The SDK does not select a shared temporary directory automatically. If the root is missing, relative, or not configured, initialization logs an error and disables offline buffering and its replay loop; online export continues. To intentionally run without disk buffering, set `o.Agent365.DisableOfflineStorage = true`.

The deployment owns filesystem security, as with Azure Monitor's customer-configured storage. Provision a dedicated root owned by the application's service account, with access restricted to that account (normally Unix mode `0700`). Review extended ACLs, including inherited allow grants, and ensure untrusted users cannot replace the root or its ancestors. The SDK does not inspect or change ownership, permission bits, ACLs, or symbolic links. A configured path is trusted; pointing it at `/tmp` or another shared directory is not a secure configuration.

For example, run the following **as the application's service account during deployment**, using a new application-specific location:

```sh
install -d -m 700 "$HOME/.local/state/my-agent/telemetry"
```

If the path already exists, review its ownership, permissions, and ACLs before reuse. Do not change permissions on shared system directories.

Configure that same root when initializing the distro:

```csharp
using System;
using System.IO;
using Microsoft.OpenTelemetry;

builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365;
    o.Agent365.StorageDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".local", "state", "my-agent", "telemetry");
});
```

The SDK creates its cache subdirectories beneath this root using normal filesystem inheritance. It does not change the customer's access controls. Windows retains the existing `LOCALAPPDATA`, `TEMP`, and current-directory fallback behavior and inherited ACLs.

**Migration:** Unix applications that previously relied on automatic temporary storage must provision and configure a private root to retain offline buffering. Keeping the same explicitly configured root preserves the existing hashed cache location and replay. Records in a previous default temporary location are not automatically moved or replayed after switching roots; review and migrate any backlog during a controlled, stopped-application maintenance window.

### Azure Monitor options

When `ExportTarget.AzureMonitor` is set, configure via `o.AzureMonitor`:

```csharp
builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365 | ExportTarget.AzureMonitor;
    // Connection string is auto-detected from APPLICATIONINSIGHTS_CONNECTION_STRING
    // or set explicitly:
    o.AzureMonitor.ConnectionString = "InstrumentationKey=...";
    o.AzureMonitor.SamplingRatio = 1.0f;
    o.AzureMonitor.EnableLiveMetrics = true;
});
```

### Instrumentation options

Control which auto-instrumentation libraries are enabled via `o.Instrumentation`. All default to `true`:

| Property | Description |
|---|---|
| `EnableTracing` | Enable trace signal pipeline. |
| `EnableMetrics` | Enable metrics signal pipeline. |
| `EnableLogging` | Enable logging signal pipeline. |
| `EnableAspNetCoreInstrumentation` | ASP.NET Core request/response traces. |
| `EnableHttpClientInstrumentation` | HttpClient outgoing request traces. |
| `EnableSqlClientInstrumentation` | SQL client query traces. |
| `EnableAzureSdkInstrumentation` | Azure SDK client traces. |
| `EnableOpenAIInstrumentation` | OpenAI / Azure OpenAI call traces. |
| `EnableSemanticKernelInstrumentation` | Semantic Kernel operation traces. |
| `EnableAgentFrameworkInstrumentation` | Agent Framework operation traces. |
| `EnableAgent365Instrumentation` | Agent365 manual scopes (InvokeAgent, ExecuteTool, etc.). |

Example — disable SQL instrumentation:

```csharp
builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365;
    o.Instrumentation.EnableSqlClientInstrumentation = false;
});
```

### Agent365-only mode — infrastructure instrumentation suppressed by default

When Agent365 is the **only real exporter** (with or without Console), the distro automatically suppresses infrastructure instrumentation (ASP.NET Core, HttpClient, SQL Client, Azure SDK) because Agent365 only exports gen_ai/agent spans — infrastructure spans have nowhere to go and waste CPU.

This applies when:
- `o.Exporters = ExportTarget.Agent365` (with or without `| ExportTarget.Console`)
- Azure Monitor and OTLP are **not** enabled

The following instrumentations are disabled automatically:

| Instrumentation | Default (normal) | Agent365-only mode |
|---|---|---|
| ASP.NET Core | `true` | **`false`** |
| HttpClient | `true` | **`false`** |
| SQL Client | `true` | **`false`** |
| Azure SDK | `true` | **`false`** |
| OpenAI / Azure OpenAI | `true` | `true` (kept) |
| Semantic Kernel | `true` | `true` (kept) |
| Agent Framework | `true` | `true` (kept) |
| Agent365 scopes | `true` | `true` (kept) |

GenAI and agent instrumentation is **always kept** — only noisy infrastructure instrumentation is suppressed.

To re-enable specific instrumentations in Agent365-only mode, set them explicitly in the callback **before** they are suppressed:

```csharp
builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365 | ExportTarget.Console;

    // Re-enable HttpClient instrumentation despite A365-only mode
    o.Instrumentation.EnableHttpClientInstrumentation = true;
});
```

> **Note:** When you add `ExportTarget.AzureMonitor` or `ExportTarget.Otlp`, all infrastructure instrumentation is enabled by default — no suppression occurs.

## Token resolver

When using the Agent 365 exporter, you must provide a mechanism to supply an authentication token. The token resolver works per export batch using the agent ID and tenant ID from the active baggage context. The distro supports two approaches.

### Manual token resolver

Use a manual resolver when you acquire tokens outside the Agent Framework pipeline, when you're building non-Agent Framework apps, or when you use service-to-service (S2S) authentication (client credentials flow). Agents can generate a token themselves, for example by using Microsoft Authentication Library (MSAL) or any other token acquisition method, but they need to ensure the token has the correct observability scope (`api://9b975845-388f-4429-889e-eab1ef63949c/Agent365.Observability.OtelWrite`).

> **Note:** For service-to-service (S2S) authentication, you must use this manual token resolver approach. The [agentic token cache](#agentic-token-cache-with-agent-framework-apps) only supports on-behalf-of (OBO) auth flows.

```csharp
using Microsoft.OpenTelemetry;

builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365;
    o.Agent365.TokenResolver = async (agentId, tenantId) =>
    {
        return await MyTokenService.GetTokenAsync(agentId, tenantId);
    };
});
```

When you set `TokenResolver` explicitly, your resolver is used instead of the cache-based one.

> **Note:** For S2S authentication, also set `o.Agent365.UseS2SEndpoint = true` so the exporter sends to the service-to-service endpoint path.

### Agentic token cache with Agent Framework apps

For Agent Framework apps that use on-behalf-of (OBO) authentication, the distro automatically registers `IExporterTokenCache<AgenticTokenStruct>` via DI when you don't set a custom `TokenResolver`. Your agent calls `RegisterObservability()` at runtime to supply credentials, and the cache handles token acquisition and refresh.

> **Note:** This approach only supports on-behalf-of (OBO) auth flows. For service-to-service (S2S) authentication, use the [manual token resolver](#manual-token-resolver) instead.

**Setup in `Program.cs`:**

```csharp
builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Agent365;
    // No TokenResolver needed — the distro registers the agentic token cache automatically.
});
```

**In your agent class:**

```csharp
using Microsoft.Agents.A365.Observability.Hosting.Caching;
using Microsoft.Agents.A365.Observability.Runtime.Common;

public class MyAgent : AgentApplication
{
    private readonly IExporterTokenCache<AgenticTokenStruct> _agentTokenCache;
    private readonly ILogger<MyAgent> _logger;

    public MyAgent(
        AgentApplicationOptions options,
        IExporterTokenCache<AgenticTokenStruct> agentTokenCache,
        ILogger<MyAgent> logger) : base(options)
    {
        _agentTokenCache = agentTokenCache
            ?? throw new ArgumentNullException(nameof(agentTokenCache));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    protected async Task MessageActivityAsync(
        ITurnContext turnContext, ITurnState turnState, CancellationToken cancellationToken)
    {
        using var baggageScope = new BaggageBuilder()
            .TenantId(turnContext.Activity.Recipient.TenantId)
            .AgentId(turnContext.Activity.Recipient.AgenticAppId)
            .Build();

        try
        {
            _agentTokenCache.RegisterObservability(
                turnContext.Activity.Recipient.AgenticAppId,
                turnContext.Activity.Recipient.TenantId,
                new AgenticTokenStruct(
                    userAuthorization: UserAuthorization,
                    turnContext: turnContext,
                    authHandlerName: "AGENTIC"),
                EnvironmentUtils.GetObservabilityAuthenticationScope());
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Error registering for observability: {Message}", ex.Message);
        }

        // ... your agent logic
    }
}
```


## Baggage attributes

Automatically derived `user.*` attributes describe the **human sender**, not the target agent or a calling agent. Turn-context enrichment (including `BaggageTurnMiddleware` and invoke-agent tags) and `OutputLoggingMiddleware` use `From.AadObjectId` for `user.id`, with no fallback to channel `From.Id` or `AgenticUserId`. A sender with `AgenticUserId`, `AgenticAppId`, or a non-human role is not mapped to `user.*`. An absent role is supported for human payloads such as Teams messages; an explicit role must be `user` (case-insensitive). The recipient's agentic role does not determine the sender's identity. Output middleware does not infer a human email address from agentic identity fields.

Use `BaggageBuilder` to set contextual information that flows through all spans in a request. The SDK implements a `SpanProcessor` that copies all nonempty baggage entries to newly started spans without overwriting existing attributes.

```csharp
using Microsoft.Agents.A365.Observability.Runtime.Common;

using var baggageScope = new BaggageBuilder()
    .TenantId("tenant-123")
    .AgentId("agent-456")
    .ConversationId("conv-789")
    .Build();
// Any spans started in this context will receive these as attributes.
```

### BaggageBuilder methods

| Method | Description |
|---|---|
| `.TenantId(string?)` | Set the tenant ID (required for export). |
| `.AgentId(string?)` | Set the agent ID (required for export). |
| `.AgentName(string?)` | Set the agent display name. |
| `.AgentDescription(string?)` | Set the agent description. |
| `.AgentVersion(string?)` | Set the agent version. |
| `.AgentBlueprintId(string?)` | Set the agent blueprint ID. |
| `.AgentPlatformId(string?)` | Set the agent platform ID. |
| `.AgenticUserId(string?)` | Set the agentic user ID. |
| `.AgenticUserEmail(string?)` | Set the agentic user email. |
| `.UserId(string?)` | Set the human user ID. |
| `.UserEmail(string?)` | Set the human user email. |
| `.UserName(string?)` | Set the human user name. |
| `.UserClientIp(IPAddress)` | Set the user's client IP address. |
| `.ConversationId(string?)` | Set the conversation ID. |
| `.ChannelName(string?)` | Set the channel name (e.g., `msteams`). |
| `.ChannelLink(string?)` | Set the channel link. |
| `.SessionId(string?)` | Set the session ID. |
| `.SessionDescription(string?)` | Set the session description. |
| `.ConversationItemLink(string?)` | Set the conversation item link. |
| `.InvokeAgentServer(string?, int?)` | Set the agent server address and port. |
| `.OperationSource(string)` | Set the operation source (SDK, Gateway, MCPServer). |
| `.Build()` | Build and return a disposable baggage scope. |

### Auto-populate from TurnContext

If your agent uses the hosting integration, use the `FromTurnContext` extension method to auto-extract caller, agent, tenant, channel, and conversation details:

```csharp
using Microsoft.Agents.A365.Observability.Runtime.Common;
using Microsoft.Agents.A365.Observability.Hosting.Extensions;

using var baggageScope = new BaggageBuilder()
    .FromTurnContext(turnContext)
    .Build();
```

### Baggage middleware

Register baggage middleware to automatically populate baggage for every incoming request without calling `BaggageBuilder` manually.

**Turn-level middleware** — registers on the bot adapter:

```csharp
using Microsoft.Agents.A365.Observability.Hosting.Middleware;

adapter.Use(new BaggageTurnMiddleware());
adapter.Use(new OutputLoggingMiddleware());
```

- `BaggageTurnMiddleware` automatically populates baggage (tenant ID, agent ID, conversation ID, etc.) from the `TurnContext` for every incoming request.
- `OutputLoggingMiddleware` automatically captures outgoing messages as span attributes, replacing the need for manual `OutputScope.Start()` calls.

The baggage middleware skips setup for async replies (`ContinueConversation` events) to avoid overwriting baggage that the originating request already set.

**HTTP-level middleware** — for setting tenant and agent IDs before the Bot Framework pipeline runs:

```csharp
using Microsoft.Agents.A365.Observability.Hosting.Middleware;

app.UseObservabilityRequestContext((httpContext) =>
{
    var tenantId = GetTenantIdFromContext(httpContext);
    var agentId = GetAgentIdFromContext(httpContext);
    return (tenantId, agentId);
});
```

## Auto-instrumentation

Auto-instrumentation automatically listens to agentic frameworks' existing telemetry signals and forwards them to Agent 365 observability service. This eliminates the need for manual monitoring code and ensures consistent telemetry capture.

### Supported frameworks (.NET)

| SDK / Framework | Support |
|---|---|
| Semantic Kernel | ✅ |
| OpenAI / Azure OpenAI | ✅ |
| Agent Framework | ✅ |

The distro's `UseMicrosoftOpenTelemetry()` call auto-registers all supported `ActivitySource` listeners:

| ActivitySource | Origin |
|---|---|
| `Agent365Sdk` | Agent365 manual scopes (InvokeAgent, ExecuteTool, Inference, Output) |
| `Microsoft.SemanticKernel*` | Semantic Kernel operations (wildcard) |
| `Azure.AI.OpenAI*` | Azure OpenAI calls (wildcard) |
| `OpenAI.*` | OpenAI calls (wildcard) |
| `Experimental.Microsoft.Extensions.AI` | LLM calls via Microsoft.Extensions.AI |
| `Experimental.Microsoft.Agents.AI` | Agent operations (invoke_agent, chat, execute_tool) |
| `Experimental.Microsoft.Agents.AI.Agent` | Agent-level telemetry |
| `Experimental.Microsoft.Agents.AI.ChatClient` | Chat client telemetry |
| `Azure.*` | Azure SDK (via Azure Monitor integration) |

All auto-instrumentation is enabled by default. To disable a specific framework, use `InstrumentationOptions`:

```csharp
builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Instrumentation.EnableSemanticKernelInstrumentation = false;
});
```

> ⚠️ **Custom ActivitySource names:** If you use a custom `sourceName` in Agent Framework's `.UseOpenTelemetry(sourceName: "MyApp")`, the distro does **not** auto-detect it. You must register it explicitly via `.WithTracing(t => t.AddSource("MyApp"))` or spans will be silently dropped. See [Agent Framework: custom ActivitySource name](agent-framework-getting-started.md#using-a-custom-activitysource-name) for details.

### Semantic Kernel

Auto-instrumentation requires `BaggageBuilder` to set agent ID and tenant ID. Ensure that the ID used when creating a `ChatCompletionAgent` matches the agent ID passed to `BaggageBuilder`:

```csharp
using Microsoft.Agents.A365.Observability.Runtime.Common;

public async Task ProcessUserRequest(string userInput)
{
    using var baggageScope = new BaggageBuilder()
        .AgentId("agent-456")
        .TenantId("tenant-123")
        .Build();

    var chatCompletionAgent = new ChatCompletionAgent
    {
        Id = "agent-456",  // Must match BaggageBuilder.AgentId
        // ... other configuration
    };

    // Semantic Kernel calls are automatically traced
    await foreach (var response in chatCompletionAgent.InvokeAsync(userInput))
    {
        // Process response.Content
    }
}
```

### OpenAI

Auto-instrumentation requires `BaggageBuilder`. OpenAI calls are automatically traced when `EnableOpenAIInstrumentation` is `true` (default):

```csharp
using Microsoft.Agents.A365.Observability.Runtime.Common;

public async Task<string> ProcessUserRequest(string userInput)
{
    using var baggageScope = new BaggageBuilder()
        .AgentId("agent-456")
        .TenantId("tenant-123")
        .Build();

    // OpenAI calls are automatically traced
    var response = await openAIClient.GetChatCompletionsAsync(...);

    // For tool calls, use ExecuteToolScope for manual tracing:
    var toolDetails = new ToolCallDetails(
        toolName: "search",
        arguments: "{\"query\": \"...\"}",
        toolCallId: "tc-001",
        toolType: "function");

    using var toolScope = ExecuteToolScope.Start(request, toolDetails, agentDetails);
    var result = await RunToolAsync();
    toolScope.RecordResponse(result);
}
```

### Agent Framework

Auto-instrumentation requires `BaggageBuilder`:

```csharp
using Microsoft.Agents.A365.Observability.Runtime.Common;

public class MyAgent : AgentApplication
{
    protected async Task MessageActivityAsync(
        ITurnContext turnContext, ITurnState turnState, CancellationToken cancellationToken)
    {
        using var baggageScope = new BaggageBuilder()
            .AgentId("agent-456")
            .TenantId("tenant-123")
            .Build();

        // Agent Framework calls are automatically traced
    }
}
```

## Manual instrumentation

Use Agent 365 observability scopes to capture detailed telemetry about your agent's internal operations. The SDK provides four scopes: `InvokeAgentScope`, `ExecuteToolScope`, `InferenceScope`, and `OutputScope`.

> **Important:** For successful store validation, your agent **must** implement `InvokeAgentScope`, `InferenceScope`, and `ExecuteToolScope`. These three scopes are required for publishing.

### Common contracts

All scopes share these contract types:

```csharp
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Contracts;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes;

// Agent identity — reuse across all scopes in a request
var agentDetails = new AgentDetails(
    agentId: "agent-456",
    agentName: "My Agent",
    agentDescription: "An AI agent powered by Azure OpenAI",
    agenticUserId: "auid-123",
    agenticUserEmail: "agent@contoso.com",
    agentBlueprintId: "blueprint-789",
    tenantId: "tenant-123");

// Request context — reuse across all scopes in a request
var request = new Request(
    content: "User asks a question",
    sessionId: "session-42",
    conversationId: "conv-xyz",
    channel: new Channel(name: "msteams"));

// Caller identity (human user or calling agent)
var callerDetails = new CallerDetails(
    userDetails: new UserDetails(
        userId: "user-123",
        userEmail: "jane.doe@contoso.com",
        userName: "Jane Doe"));
```

### Agent invocation (`InvokeAgentScope`)

Use this scope at the start of your agent process to capture properties like the agent being invoked, user data, and input/output messages.

```csharp
var scopeDetails = new InvokeAgentScopeDetails(
    endpoint: new Uri("https://myagent.contoso.com"));

using var scope = InvokeAgentScope.Start(
    request: request,
    scopeDetails: scopeDetails,
    agentDetails: agentDetails,
    callerDetails: callerDetails);

// Record input messages
scope.RecordInputMessages(new[] { "User asks a question" });

// ... your agent logic here ...

// Record output messages
scope.RecordOutputMessages(new[] { "Here is the response." });
```

**Available methods:**

| Method | Description |
|---|---|
| `RecordInputMessages(string[])` | Record input messages. |
| `RecordInputMessages(InputMessages)` | Record structured input messages. |
| `RecordOutputMessages(string[])` | Record output messages. |
| `RecordOutputMessages(OutputMessages)` | Record structured output messages. |
| `RecordResponse(string)` | Record a single string response. |
| `RecordThreatDiagnosticsSummary(ThreatDiagnosticsSummary)` | Record threat diagnostics. |
| `GetActivityContext()` | Get the `ActivityContext` for parent-child linking. |

### Tool execution (`ExecuteToolScope`)

Track tool execution with telemetry for monitoring and auditing.

```csharp
var targetAgentDetails = new AgentDetails(
    agentId: "weather-agent-id",
    agentName: "Weather Agent",
    agentBlueprintId: "weather-blueprint",
    agentPlatformId: "weather-platform",
    agentVersion: "2026.09.10");

var toolCallDetails = new ToolCallDetails(
    toolName: "handoff",
    arguments: "{\"city\":\"Seattle\",\"units\":\"metric\"}",
    toolCallId: "tc-001",
    description: "Delegate weather lookup to the weather specialist agent",
    toolType: "function",
    endpoint: new Uri("https://weather-agent.contoso.com"))
{
    TransferDetails = new TransferDetails(
        mode: TransferMode.ReturnToCaller,
        targetAgentDetails: targetAgentDetails),
};

using var scope = ExecuteToolScope.Start(
    request: request,
    details: toolCallDetails,
    agentDetails: agentDetails);

// ... your tool logic here ...

scope.RecordResponse("{\"status\": \"returned_to_caller\", \"target\": \"weather-agent\"}");
```

Typed execute-tool arguments and results support provider-specific metadata
through `AdditionalProperties`. The SDK serializes the dictionary under a nested
`metadata` object:

```csharp
var arguments = new ExecuteToolCallArguments
{
    Action = ToolCallAction.Read,
    AdditionalProperties =
    {
        ["provider_option"] = true,
        ["action"] = "provider-specific-action",
    },
};
```

```json
{
  "schema_version": "1.0",
  "action": "read",
  "metadata": {
    "provider_option": true,
    "action": "provider-specific-action"
  }
}
```

Metadata keys remain isolated from declared schema fields, including on nested
resources, identifiers, containers, outcomes, sensitivity, policy, security,
and pagination models.

`agentDetails` identifies the source agent executing the tool. `TransferDetails`
describes the explicit transfer exposed by this tool call. The ergonomic
constructor (`new TransferDetails(mode, targetAgentDetails)`) defaults
`TransferDetails.TargetType` to `TransferTargetType.Agent`, so both mode-only
and target-agent transfers emit `microsoft.a365.transfer.target.type=agent`.
Use `TransferDetails.TargetAgentDetails` only when your application already
knows the target agent identity. The SDK emits
`microsoft.a365.transfer.mode`, `microsoft.a365.transfer.target.type`, and only
the five supported target-agent fields from `TargetAgentDetails` (`AgentId`,
`AgentName`, `AgentBlueprintId`, `AgentPlatformId`, and `AgentVersion`); other
`AgentDetails` properties are not emitted for this transfer model. For future
non-agent handoffs, use the explicit overload such as
`new TransferDetails(TransferMode.PassControl, TransferTargetType.Human)` or
`new TransferDetails(TransferMode.PassControl, TransferTargetType.Workflow)`.
Those transfers emit the transfer mode and target type, but no target-agent
identity attributes, and reject `TargetAgentDetails` to avoid contradictory
telemetry. The SDK never infers target attributes for ordinary tool calls. Keep
the required tool metadata
(`arguments`, `toolCallId`, `description`, `toolType`, and `endpoint`) on
`ToolCallDetails`, then attach `TransferDetails` with an object initializer for
the explicit handoff metadata.

#### Skill and command tool refinements

When the tool API or runtime state explicitly identifies a skill operation,
attach `SkillRefinementDetails` or `ExecuteCommandRefinementDetails` to the
existing `ToolCallDetails.RefinementDetails` property. This follows
the [OpenTelemetry execute-tool refinements](https://github.com/open-telemetry/semantic-conventions-genai/blob/main/docs/gen-ai/gen-ai-agent-spans.md#agent-skills);
it does not create another span or infer behavior from tool names or arguments.

```csharp
var loadDetails = new ToolCallDetails("load_skill", arguments: "{}")
{
    RefinementDetails = new SkillRefinementDetails(
        SkillRefinementKind.LoadSkill,
        skillName: "code-review",
        sourceUri: "file:///opt/skills/code-review"),
};
```

Commands can optionally carry skill metadata when executing a bundled script:

```csharp
var toolDetails = new ToolCallDetails("run_skill_script", arguments: "{}")
{
    RefinementDetails = new ExecuteCommandRefinementDetails(
        skillName: "code-review",
        sourceUri: "file:///opt/skills/code-review",
        resourceName: "scripts/check.py",
        executableName: "python",
        executablePath: "/usr/bin/python"),
};

using var scope = ExecuteToolScope.Start(request, toolDetails, agentDetails);
// Execute the command, then record its reported exit code (including zero).
scope.RecordProcessExitCode(exitCode);
// Report failures separately through scope.RecordError(exception), as appropriate.
```

Use `SkillRefinementKind.LoadSkill` for a dedicated skill loader or
`SkillRefinementKind.ReadSkillResource` for a dedicated resource reader.
`SkillRefinementDetails` accepts only skill metadata.
Use `ExecuteCommandRefinementDetails` for commands, including scripts bundled
with a skill. Commands need not belong to a skill. The two sealed types implement
`IExecuteToolRefinementDetails` without a shared base class.
Supply executable name/path only
when the tool directly executes a single process, and an exit code only when the
tool reports a single command or process status.

The optional attributes are `gen_ai.skill.name`, `gen_ai.skill.description`,
`gen_ai.skill.source.uri`, `gen_ai.skill.resource.name`, `process.executable.name`,
`process.executable.path`, and numeric `process.exit.code`. Empty strings are
omitted. Supply names known at the start of execution even when the operation
later fails. Descriptions and source URIs may contain sensitive information:
remove credentials and access tokens before supplying a source URI, and use the
skill's original source rather than its temporary materialization path. These
explicitly supplied values are not automatically scrubbed.

Activity names use `execute_tool {toolName} {skillName}` for loading a named
skill. Resource readers and commands append `{skillName} {resourceName}` when
both names are available, or just `{resourceName}` when only that name is known.
Without a resource name, commands append the executable name if available;
resource readers append nothing. Neither appends a skill name by itself.
Missing metadata falls back to `execute_tool {toolName}`.

Direct ETW logging accepts the same `ToolCallDetails` and emits the same
attributes; pass a known exit code to the refinement constructor when logging a
completed command. Its existing `ExecuteTool` event envelope name is unchanged.
Exit codes do not automatically set an error status on either path.

**Available methods:**

| Method | Description |
|---|---|
| `RecordResponse(string)` | Record a string result. |
| `RecordResponse(IDictionary<string, object>)` | Record a structured result. |
| `RecordProcessExitCode(int)` | Record the exit code reported by a single command or process. |
| `RecordThreatDiagnosticsSummary(ThreatDiagnosticsSummary)` | Record threat diagnostics. |

### Inference (`InferenceScope`)

Instrument AI model inference calls to capture token usage, model details, and response metadata.

```csharp
var inferenceDetails = new InferenceCallDetails(
    operationName: InferenceOperationType.Chat,
    model: "gpt-4o-mini",
    providerName: "Azure OpenAI");

using var scope = InferenceScope.Start(
    request: request,
    details: inferenceDetails,
    agentDetails: agentDetails);

// ... your inference logic here ...

scope.RecordOutputMessages(new[] { "AI response message" });
scope.RecordInputTokens(123);
scope.RecordOutputTokens(456);
```

**Available methods:**

| Method | Description |
|---|---|
| `RecordInputMessages(string[])` | Record input messages sent to the model. |
| `RecordOutputMessages(string[])` | Record output messages from the model. |
| `RecordInputTokens(int)` | Record input token count. |
| `RecordOutputTokens(int)` | Record output token count. |
| `RecordFinishReasons(string[])` | Record finish reasons (e.g., `"stop"`). |
| `RecordThoughtProcess(string)` | Record chain-of-thought / reasoning. |

**`InferenceOperationType` values:** `Chat`, `TextCompletion`, `GenerateContent`

### Output (`OutputScope`)

Use this scope for asynchronous scenarios where `InvokeAgentScope`, `ExecuteToolScope`, or `InferenceScope` can't capture output data synchronously. Start `OutputScope` as a child span to record the final output messages after the parent scope finishes.

```csharp
// OutputScope is a child span — capture the parent context while InvokeAgentScope is still active.
// Example: save parentContext before disposing the InvokeAgentScope.
//   var parentContext = invokeScope.GetActivityContext();

var parentContext = savedParentContext; // ActivityContext from InvokeAgentScope.GetActivityContext()

var response = new Response(new[] { "Here is your organized inbox with 15 urgent emails." });

using var scope = OutputScope.Start(
    request: request,
    response: response,
    agentDetails: agentDetails,
    spanDetails: new SpanDetails(parentContext: parentContext));
// Output messages are recorded automatically from the response
```

## Environment variables

The distro recognizes these environment variables:

| Variable | Description |
|---|---|
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | Azure Monitor connection string. Auto-detected for `ExportTarget.AzureMonitor`. |
| `A365_OBSERVABILITY_SCOPE_OVERRIDE` | Override the auth scope for A365 token acquisition. |
| `A365_OBSERVABILITY_DOMAIN_OVERRIDE` | Override the A365 endpoint domain (for testing). |
| `OTEL_TRACES_SAMPLER` | OpenTelemetry trace sampler configuration. |
| `OTEL_TRACES_SAMPLER_ARG` | OpenTelemetry trace sampler argument. |
| `ASPNETCORE_ENVIRONMENT` | ASP.NET Core environment detection. |
| `DOTNET_ENVIRONMENT` | .NET environment detection (fallback for `ASPNETCORE_ENVIRONMENT`). |

> **Note:** `ENABLE_A365_OBSERVABILITY_EXPORTER` is a Python/Node.js concept. In the .NET distro, the A365 exporter is controlled entirely through code via `ExportTarget.Agent365`.

## Validate A365 instrumentation in an integration test

Use `A365InstrumentationValidator.EvaluateAsync(...)` to wrap the exact
request path your integration test exercises. The validator is
framework-neutral: it attaches a temporary `ActivityListener`, captures
recognized A365 spans in the current process, and returns an
`A365ValidationReport`. You do not need an exporter, a collector, or a
test-framework-specific adapter.

```csharp
using Microsoft.Agents.A365.Observability.Runtime.Validation;

A365ValidationReport report =
    await A365InstrumentationValidator.EvaluateAsync(
        async () =>
        {
            await testClient.SendMessageAsync(
                "What is the weather in Seattle?");
        },
        options =>
        {
            options.Suppress(
                A365ValidationRuleIds.UserIdRequired,
                operationName: "invoke_agent",
                reason: "This entry point intentionally supports anonymous users.");
        });

report.EnsureValid();
```

`EnsureValid()` throws `A365ValidationException` when the report still contains
active errors. The exception message contains the formatted report, so normal
test failure output includes the remediation text (trace and span identifiers
are abbreviated below; the real output prints them in full):

```text
A365 instrumentation validation failed: 1 error, 0 warnings, 1 suppressed finding

invoke_agent WeatherAgent [trace=4bf92f35..., span=00f067aa...]
  [A365-COMMON-011] Missing user.id
  Fix: Set CallerDetails.UserDetails.UserId when starting InvokeAgentScope.
  SUPPRESSED: This entry point intentionally supports anonymous users.


execute_tool weather [trace=4bf92f35..., span=9a1b2c3d...]
  [A365-TOOL-001] Missing gen_ai.tool.name
  Fix: Set ToolCallDetails.ToolName for execute_tool spans.
```

> [!WARNING]
> While `EvaluateAsync` runs, its temporary listener samples **every**
> `ActivitySource` in the process as `AllDataAndRecorded`. This forces full
> recording process-wide for the duration of the call, so activities that
> would normally have been sampled out are created, recorded, and handed to
> whichever processors and exporters are already registered. Run validation
> only against test pipelines — never in a process configured with production
> exporters or production endpoints.

- The test and the application code under test must run in the same process.
  Separate-process validation is not supported in the first release.
- `EnsureValid()` fails on active errors only. Warnings and suppressed findings
  remain visible in the report, but they do not fail validation.
- Every suppression requires a nonblank reason and remains visible in
  `A365ValidationReport.ToString()` and `A365ValidationException.Message`.
- An exception thrown by the validated action propagates unchanged. A failure
  inside a `SpanFilter` or suppression predicate you supplied is reported as
  `A365ValidationExecutionException` with the original exception attached as
  `InnerException`; no report is produced in that case.

Choose the narrowest suppression that matches your scenario:

```csharp
options.Suppress(
    A365ValidationRuleIds.ToolNameRequired,
    reason: "Synthetic tool spans are excluded from this suite.");

options.Suppress(
    A365ValidationRuleIds.UserIdRequired,
    operationName: "invoke_agent",
    reason: "This entry point intentionally supports anonymous users.");

options.Suppress(
    A365ValidationRuleIds.ToolNameRequired,
    operationName: "execute_tool",
    predicate: span => span.DisplayName == "execute_tool optional",
    reason: "This synthetic optional tool span is allowed in this test.");
```

The `Certification` profile uses the required fields in the Agent 365
[store-publishing validation tables](https://learn.microsoft.com/microsoft-agent-365/developer/observability#validate-for-store-publishing).
The canonical
[attribute reference](https://learn.microsoft.com/microsoft-agent-365/developer/observability-attribute-reference#attribute-table)
defines attribute names, value formats, and remediation guidance. When the two
pages assign different requirement levels, the store-publishing tables govern
this profile because its purpose is publishing readiness.

| Applies to | Required attributes validated |
|---|---|
| All publishing operations | `gen_ai.operation.name`, `microsoft.tenant.id`, `gen_ai.agent.id`, `gen_ai.agent.name`, `microsoft.a365.agent.blueprint.id`, `microsoft.agent.user.id`, `microsoft.agent.user.email`, `microsoft.channel.name`, `gen_ai.conversation.id`, `client.address`, `user.id`, `user.email` |
| `invoke_agent` | `server.address`, `gen_ai.input.messages`, `gen_ai.output.messages` |
| `chat`, `text_completion`, `generate_content` | `gen_ai.input.messages`, `gen_ai.output.messages`, `gen_ai.request.model`, `gen_ai.provider.name` |
| `execute_tool` | `gen_ai.tool.name`, `gen_ai.tool.type`, `gen_ai.tool.call.id`, `gen_ai.tool.call.arguments`, `gen_ai.tool.call.result` |
| `output_messages` | `gen_ai.output.messages` |

The required attributes listed above must be nonempty strings.
`gen_ai.agent.description` and `user.name` are optional and do not
produce certification findings. `server.port` is emitted only for nonstandard
ports; the default HTTPS port 443 is omitted and inferred according to
OpenTelemetry network semantic conventions. `gen_ai.operation.name` is the capture
discriminator: an unrecognized value is not an A365 publishing operation, and
a validation run that captures no recognized operations reports
`A365ValidationRuleIds.NoSpansCaptured`.

Tenant identity and agent export identity are non-suppressible. If
`A365ValidationRuleIds.TenantIdRequired` or
`A365ValidationRuleIds.AgentIdentityRequired` fails, fix the instrumentation by
setting `AgentDetails.TenantId` and either `AgentDetails.AgentId` or
`AgentDetails.AgentPlatformId` (or supplying the equivalent A365 baggage
with baggage-to-tag enrichment enabled).
Store publishing additionally requires `gen_ai.agent.id`; a platform identity
can satisfy exporter routing but does not replace the calling application's
Entra appId in the span payload.

Validation models what the A365 exporter actually does with a span, which
treats routing metadata and payload attributes differently:

- **Operation name and export routing identity may come from baggage.** The
  exporter resolves `gen_ai.operation.name` (to classify the span as GenAI
  telemetry) and the tenant/agent identity it routes the export request with
  from the span tag first and then the activity's baggage. A span whose
  operation name, `microsoft.tenant.id`, `gen_ai.agent.id`, or
  `microsoft.a365.agent.platform.id` is carried only in baggage is still
  recognized and routable. This can satisfy
  `A365ValidationRuleIds.AgentIdentityRequired`, but does not establish that
  required payload tags were exported. A tag always wins over a same-key
  baggage entry.
- **Every required payload attribute must be an activity tag.** Baggage is not
  serialized into OTLP span attributes, so a value that exists only in baggage
  never reaches the Agent 365 service. Rules such as
  `A365ValidationRuleIds.TenantIdRequired`,
  `A365ValidationRuleIds.OperationNameRequired`,
  `A365ValidationRuleIds.InferenceModelRequired`, and
  `A365ValidationRuleIds.ToolNameRequired` are therefore satisfied only by a
  span tag. `A365SpanSnapshot.Attributes` reflects this: it exposes the
  activity's tags only — exactly the attributes the exporter serializes — so a
  suppression predicate or `SpanFilter` cannot match a baggage-only attribute
  either. The separate `OperationName` snapshot property models exporter
  classification, so it can resolve from either a tag or baggage.

In practice this distinction rarely requires extra work: the distro's
`ActivityProcessor` copies nonempty baggage entries onto spans as tags when
they start, so `BaggageBuilder` values become real tags as long as the
processor is registered in your `TracerProvider`. A span produced by a source
that bypasses that processor keeps its baggage as baggage, and payload rules
will correctly report the attribute as missing.

Validation sessions are process-wide and serialized, so do not overlap
unrelated telemetry work in the same process while a validation is running.
Capture is deliberately **not** limited to the sources your `TracerProvider`
registers — that is external pipeline configuration the validator cannot
reliably introspect — so every recognized A365 GenAI span in the process is
validated, including spans from custom `ActivitySource` instances. That is also
why a recognized custom span with missing tenant or agent identity reports an
identity failure: the A365 exporter would drop that same span. Use
`A365ValidationOptions.SpanFilter` as the opt-out for recognized telemetry that
belongs to another component. The predicate may run while a
span is still active and on background threads. The first filter decision may
happen while the span is in flight, is cached, and is not re-evaluated, so base
it only on `TraceId`, `SpanId`, `DisplayName`, `SourceName`, `OperationName`,
or attributes guaranteed to be set and stable at span start.

`A365ValidationOptions.SpanCompletionTimeout` defaults to 10 seconds. The
validator waits up to that deadline for recognized spans to complete before it
reports `A365ValidationRuleIds.SpanCompletionTimeout`. A session settles only
after a 250 ms quiet period in which no recognized span starts or stops, so the
timeout must be at least 250 ms; a shorter value throws
`ArgumentOutOfRangeException` before the validated action runs, rather than
producing a timeout report that no instrumentation could avoid.

## Validate locally

### Console + Agent365 (validate locally and remotely)

To validate telemetry locally while also sending to Agent365:

```csharp
builder.UseMicrosoftOpenTelemetry(o =>
{
    o.Exporters = ExportTarget.Console | ExportTarget.Agent365;
});
```

```powershell
$env:ASPNETCORE_ENVIRONMENT='Development'
dotnet run
```

Send a message via Teams. In the console output, look for agent-related spans:

```
Activity.DisplayName:        chat gpt-*
Activity.DisplayName:        invoke_agent *
Activity.DisplayName:        MessageProcessor
```

> **Note:** The console exporter shows **all** spans — including HTTP, ASP.NET Core, and Azure SDK activity. The `gen_ai` spans listed above are the key ones to verify. You can filter console output by `Activity.Source` to focus on specific sources.

### Debugging export failures

Enable verbose logging in `appsettings.json`:

```json
{
  "Logging": {
    "LogLevel": {
      "Microsoft.Agents.A365.Observability": "Debug"
    }
  }
}
```

Override environment variables for testing against custom endpoints:

```powershell
$env:A365_OBSERVABILITY_DOMAIN_OVERRIDE = "https://your-test-endpoint.example.com"
$env:A365_OBSERVABILITY_SCOPE_OVERRIDE = "https://api.powerplatform.com/.default"
```

Key log messages to look for:

```
dbug: Agent365ExporterCore: Obtained token for agent {agentId} tenant {tenantId}.
dbug: Agent365ExporterCore: Sending {spanCount} spans to {requestUri}.
dbug: Agent365ExporterCore: HTTP {statusCode} exporting spans. 'x-ms-correlation-id': '{correlationId}'.
warn: Agent365ExporterCore: No token obtained. Skipping export for this identity.
fail: Agent365ExporterCore: TokenResolver threw for agent {agentId} tenant {tenantId}.
fail: Agent365ExporterCore: Exception exporting spans.
```

### Verify successful export

When using `ExportTarget.Console | ExportTarget.Agent365`, look for successful HTTP responses:

```
Received HTTP response headers after *ms - 200
```

## Validate for store publishing

> **Important:** For successful store validation, your agent **must** implement the `InvokeAgentScope`, `InferenceScope`, and `ExecuteToolScope` scopes. These three scopes are required for publishing.

### `InvokeAgentScope` attributes

```json
{
    "error.type": "Optional",
    "microsoft.a365.agent.blueprint.id": "Required",
    "gen_ai.agent.description": "Optional",
    "gen_ai.agent.id": "Required",
    "gen_ai.agent.name": "Required",
    "microsoft.a365.agent.platform.id": "Optional",
    "microsoft.agent.user.email": "Required",
    "microsoft.agent.user.id": "Required",
    "gen_ai.agent.version": "Optional",
    "microsoft.a365.caller.agent.blueprint.id": "Optional",
    "microsoft.a365.caller.agent.id": "Optional",
    "microsoft.a365.caller.agent.name": "Optional",
    "microsoft.a365.caller.agent.platform.id": "Optional",
    "microsoft.a365.caller.agent.user.email": "Optional",
    "microsoft.a365.caller.agent.user.id": "Optional",
    "microsoft.a365.caller.agent.version": "Optional",
    "client.address": "Required",
    "user.id": "Required",
    "user.name": "Optional",
    "user.email": "Required",
    "microsoft.channel.link": "Optional",
    "microsoft.channel.name": "Required",
    "gen_ai.conversation.id": "Required",
    "microsoft.conversation.item.link": "Optional",
    "gen_ai.input.messages": "Required",
    "gen_ai.operation.name": "Required",
    "gen_ai.output.messages": "Required",
    "server.address": "Required",
    "server.port": "Required only for nonstandard ports; omit HTTPS 443",
    "microsoft.session.id": "Optional",
    "microsoft.session.description": "Optional",
    "microsoft.tenant.id": "Required"
}
```

### `ExecuteToolScope` attributes

```json
{
    "error.type": "Optional",
    "microsoft.a365.agent.blueprint.id": "Required",
    "gen_ai.agent.description": "Optional",
    "gen_ai.agent.id": "Required",
    "gen_ai.agent.name": "Required",
    "microsoft.a365.agent.platform.id": "Optional",
    "microsoft.agent.user.email": "Required",
    "microsoft.agent.user.id": "Required",
    "gen_ai.agent.version": "Optional",
    "client.address": "Required",
    "user.id": "Required",
    "user.name": "Optional",
    "user.email": "Required",
    "microsoft.channel.link": "Optional",
    "microsoft.channel.name": "Required",
    "gen_ai.conversation.id": "Required",
    "microsoft.conversation.item.link": "Optional",
    "gen_ai.operation.name": "Required",
    "gen_ai.tool.call.arguments": "Required",
    "gen_ai.tool.call.id": "Required",
    "gen_ai.tool.call.result": "Required",
    "gen_ai.tool.description": "Optional",
    "gen_ai.tool.name": "Required",
    "gen_ai.tool.type": "Required",
    "microsoft.a365.transfer.mode": "Optional",
    "microsoft.a365.transfer.target.type": "Optional",
    "microsoft.a365.transfer.target.agent.id": "Optional",
    "microsoft.a365.transfer.target.agent.name": "Optional",
    "microsoft.a365.transfer.target.agent.blueprint.id": "Optional",
    "microsoft.a365.transfer.target.agent.platform.id": "Optional",
    "microsoft.a365.transfer.target.agent.version": "Optional",
    "server.address": "Optional",
    "server.port": "Optional",
    "url.full": "Optional",
    "microsoft.session.id": "Optional",
    "microsoft.session.description": "Optional",
    "microsoft.tenant.id": "Required"
}
```

### `InferenceScope` attributes

```json
{
    "error.type": "Optional",
    "microsoft.a365.agent.blueprint.id": "Required",
    "gen_ai.agent.description": "Optional",
    "gen_ai.agent.id": "Required",
    "gen_ai.agent.name": "Required",
    "microsoft.a365.agent.platform.id": "Optional",
    "microsoft.a365.agent.thought.process": "Optional",
    "microsoft.agent.user.email": "Required",
    "microsoft.agent.user.id": "Required",
    "gen_ai.agent.version": "Optional",
    "client.address": "Required",
    "user.id": "Required",
    "user.name": "Optional",
    "user.email": "Required",
    "microsoft.channel.link": "Optional",
    "microsoft.channel.name": "Required",
    "gen_ai.conversation.id": "Required",
    "microsoft.conversation.item.link": "Optional",
    "gen_ai.input.messages": "Required",
    "gen_ai.operation.name": "Required",
    "gen_ai.output.messages": "Required",
    "gen_ai.provider.name": "Required",
    "gen_ai.request.model": "Required",
    "gen_ai.response.finish_reasons": "Optional",
    "gen_ai.usage.input_tokens": "Optional",
    "gen_ai.usage.output_tokens": "Optional",
    "server.address": "Optional",
    "server.port": "Optional",
    "microsoft.session.description": "Optional",
    "microsoft.session.id": "Optional",
    "microsoft.tenant.id": "Required"
}
```

### `OutputScope` attributes

```json
{
    "microsoft.a365.agent.blueprint.id": "Required",
    "gen_ai.agent.description": "Optional",
    "gen_ai.agent.id": "Required",
    "gen_ai.agent.name": "Required",
    "microsoft.a365.agent.platform.id": "Optional",
    "microsoft.agent.user.email": "Required",
    "microsoft.agent.user.id": "Required",
    "gen_ai.agent.version": "Optional",
    "client.address": "Required",
    "user.id": "Required",
    "user.name": "Optional",
    "user.email": "Required",
    "microsoft.channel.link": "Optional",
    "microsoft.channel.name": "Required",
    "gen_ai.conversation.id": "Required",
    "microsoft.conversation.item.link": "Optional",
    "gen_ai.operation.name": "Required",
    "gen_ai.output.messages": "Required",
    "microsoft.session.id": "Optional",
    "microsoft.session.description": "Optional",
    "microsoft.tenant.id": "Required"
}
```

## Viewing exported logs

To view agent telemetry in Microsoft Purview or Microsoft Defender:

- **Microsoft Purview**: Auditing must be turned on for your organization. See [Turn auditing on or off](https://learn.microsoft.com/en-us/purview/audit-log-enable-disable#turn-on-auditing).
- **Microsoft Defender**: Advanced hunting must be configured to access the `CloudAppEvents` table. See [CloudAppEvents table](https://learn.microsoft.com/en-us/defender-xdr/advanced-hunting-cloudappevents-table).

## Test your agent with observability

After implementing observability, verify telemetry capture:

1. Go to: `https://admin.cloud.microsoft/#/agents/all`
2. Select your agent > Activity
3. You should see sessions and tool calls

## Troubleshooting

### Observability data doesn't appear

**Symptoms:** Agent is running, no telemetry in admin center, can't see agent activity.

**Solutions:**

- Verify `ExportTarget.Agent365` is set in `UseMicrosoftOpenTelemetry()`.
- Check token resolver configuration — the exporter requires a valid token.
- Enable verbose logging and check for observability-related errors.
- Add `ExportTarget.Console` and verify telemetry appears locally.

### Missing tenant ID or agent ID — spans skipped

**Symptoms:** Spans are silently dropped and never exported.

**Resolution:** Ensure `BaggageBuilder` is set up with tenant ID and agent ID before creating spans. These values propagate through the OpenTelemetry context and attach to all spans created within the baggage scope.

### Token resolution failure — export skipped or unauthorized

**Symptoms:** Token resolver returns `null` or throws an error.

**Resolution:**

- Verify that a token resolver is provided and returns a valid Bearer token.
- Ensure correct tenant ID and agent ID are used in `BaggageBuilder`.
- For Azure-hosted agents, verify the Managed Identity has the required API permission for the observability scope.

### HTTP 401 Unauthorized

**Symptoms:** Export fails with HTTP 401. The exporter doesn't retry this error.

**Resolution:**

- Verify the token audience matches the observability endpoint scope.
- Check that the token resolver isn't returning a delegated user token, a token for an incorrect audience, or an expired token.

### HTTP 403 Forbidden

**Symptoms:** Export fails with HTTP 403. The exporter doesn't retry this error. An HTTP 403 error can have different causes. Check the following resolutions in order.

**Resolution:**

- **Missing license** — Verify that your tenant has one of the following licenses assigned in [Microsoft 365 admin center](https://admin.cloud.microsoft/?source=applauncher#/homepage):
  - **Test - Microsoft 365 E7**
  - **Microsoft 365 E7**
  - **Microsoft Agent 365 Frontier**
- **Missing `Agent365.Observability.OtelWrite` permission** — If you recently upgraded your observability packages, you need to grant this permission. Grant it using one of the following options:

  **Option A — Agent 365 CLI** (requires `a365.config.json` and `a365.generated.config.json` in your config directory, a Global Administrator account, and [Agent 365 CLI v1.1.139-preview](https://www.nuget.org/packages/Microsoft.Agents.A365.DevTools.Cli/1.1.139-preview) or later)

  ```
  a365 setup admin --config-dir "<path-to-config-dir>"
  ```

  This command grants all missing permissions, including the new Observability scopes.

  **Option B — Entra Portal** (no config files required; requires Global Administrator access to the blueprint app registration)

  1. Go to **Entra portal** > **App registrations** > select your Blueprint app.
  2. Go to **API permissions** > **Add a permission** > **APIs my organization uses** > search for `9b975845-388f-4429-889e-eab1ef63949c`.
  3. Select **Delegated permissions** > check `Agent365.Observability.OtelWrite` > **Add permissions**.
  4. Repeat step 2–3, this time select **Application permissions** > check `Agent365.Observability.OtelWrite` > **Add permissions**.
  5. Click **Grant admin consent** and confirm.

  Both `Agent365.Observability.OtelWrite` (Delegated) and `Agent365.Observability.OtelWrite` (Application) should show `Granted` status.

### HTTP 429 / 5xx — Transient errors

**Resolution:** These are usually transient. The SDK doesn't retry automatically. Consider reducing export frequency by adjusting `MaxExportBatchSize` or `ScheduledDelayMilliseconds` in exporter options.

### Export timeout

**Resolution:**

- Check network connectivity to the observability endpoint.
- Default HTTP request timeout is 30 seconds.
- Increase `ExporterTimeoutMilliseconds` if timeouts occur frequently.

### Export succeeds but telemetry doesn't appear in Defender or Purview

**Resolution:**

- Verify prerequisites for viewing exported logs (Purview auditing, Defender advanced hunting).
- Telemetry can take several minutes to populate after a successful export.

## Reference implementation

See: `examples/Microsoft.OpenTelemetry.Agent365.Demo/` in the distro repo.
