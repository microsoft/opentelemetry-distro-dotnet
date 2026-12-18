# Changelog

## Unreleased
- **Breaking change:** Remove `MaxPayloadBytes` from `Agent365Options` and `Agent365ExporterOptions`. Agent365 now uses an internal 2 MiB estimated batch payload target instead of a configurable 900,000-byte default; remove any assignments to these properties when upgrading. Increase the span truncation threshold from 250 KiB to 1.25 MiB. The 512-span batch count default is unchanged.
- Agent365 HTTP export now considers all span, event, and link attribute values for size-based truncation, including arrays. Each exported span includes the SDK-owned boolean `a365.span.truncated` and a structured Information log reporting its truncation status, trace/span IDs, changed attributes, and original/final serialized sizes. Shared resource attributes are unchanged; spans still above the threshold after attribute truncation generate a Warning.
- Update `System.Text.Json` to 10.0.16 to address GHSA-jhxf-6qff-p2jg and GHSA-mr7c-36pq-2g89 and unblock dependency auditing during builds.
- Fix Agent365 turn-context enrichment and output middleware treating agent callers as human users. Automatically derived `user.id` now uses only a human sender's `AadObjectId`, never channel IDs or agentic identities; role-less human payloads remain supported.
- Update test-only dependency `coverlet.collector` to 6.0.4, which bundles a patched System.Text.Json ([GHSA-8g4q-xg66-9fp4](https://github.com/advisories/GHSA-8g4q-xg66-9fp4)). Published packages are not affected.
- Add the `net11.0` target framework to `Microsoft.OpenTelemetry`, `Microsoft.OpenTelemetry.A365.Contracts`, and `Microsoft.OpenTelemetry.A365.Etw`, and run tests on .NET 11. Building from source now requires the .NET 11 SDK.
- Fix Azure Monitor sampling (`SamplingRatio` and `TracesPerSecond`) having no effect. The Agent365 AlwaysOn sampler is now installed only when Agent365 export is enabled; previously it replaced the Azure Monitor sampler in every configuration. **Behavior change:** apps that export only to Azure Monitor now sample traces as configured, at 5 traces per second by default, instead of sending every trace. When both Agent365 and Azure Monitor export are enabled, Agent365 still receives every span and Azure Monitor sampling settings are not applied ([#187](https://github.com/microsoft/opentelemetry-distro-dotnet/issues/187)).

## 1.3.0-beta.1 - 2026-11-10
- Update Microsoft.SourceLink.GitHub to 10.0.404 to address CVE-2026-62900 in the transitive Microsoft.Build.Tasks.Git dependency.
- Update `Azure.Monitor.OpenTelemetry.Exporter` to 1.11.0-beta.1.
- Update OpenTelemetry ASP.NET Core, HTTP, and SQL Client instrumentation packages to 1.20.1.
- Update `OpenTelemetry.PersistentStorage.FileSystem` to 1.1.3, required by the Azure Monitor exporter.
- Add optional security findings to `IA365EtwLogger.LogApplyGuardrail` and `A365EtwLogger.LogApplyGuardrail`, emitted as `microsoft.security.finding` events with risk and policy attributes in the existing ETW JSON log. Calls without findings retain their payload shape. Consumers must rebuild against the updated method signature; custom interface implementations must add the optional `findings` parameter.
- Update OpenTelemetry SDK and exporters to 1.20.1.
- Add explicit skill-loading, skill-resource-reading, and command refinements to execute-tool telemetry through `ToolCallDetails.RefinementDetails`, using separate `SkillRefinementDetails` and `ExecuteCommandRefinementDetails` types. Share skill/process attributes between Activity and direct ETW paths, use semantic-convention Activity span names, and support recording process exit codes after execution. Ordinary tool calls remain unchanged.
- Fix Agent365 tracing filters and export to accept `text_completion` and `generate_content` inference operations, preserving case-insensitive operation matching. Expose both operation names as public constants alongside `ChatOperationName`.
- Add privacy-safe Model Observation attributes to inference telemetry, including the canonical served response model, cache read/write input-token counts, lowercase operation names, and endpoint host with an optional numeric non-default port. Attributes can be supplied when the inference scope starts or recorded after the response is available. ([#174](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/174))
- Share canonical inference operation names across span names, span attributes, metrics, and DTOs. Undefined operation enum values fall back to `chat`; relative or hostless endpoints are omitted without throwing. Both cases emit diagnostic trace warnings.

- Fix Agent365-only and no-exporter configurations suppressing independently registered OpenTelemetry log exporters. The provider-wide logging filter now applies only when `Instrumentation.EnableLogging` is explicitly disabled ([#182](https://github.com/microsoft/opentelemetry-distro-dotnet/issues/182)).
- **Breaking change on Unix:** Agent365 offline buffering now requires `StorageDirectory` to name an existing, absolute, application-owned private root. Automatic `TMPDIR`, `/var/tmp`, `/tmp`, and current-directory fallbacks are removed on Unix to avoid SDK-selected shared temporary storage. Customers provision and maintain filesystem ownership, permissions, and ACLs; the SDK does not validate or modify access controls. Missing or invalid configuration is logged and disables only offline buffering; online export continues. Windows defaults and cache subdirectory identities are unchanged. See [offline buffering and filesystem permissions](docs/agent365-getting-started.md#offline-buffering-and-filesystem-permissions) for configuration and migration guidance.
- **Breaking change:** Synced the vendored `OpenTelemetry.Resources.Azure` resource detectors to `1.20.1-beta.1`; resource attributes now follow semantic conventions v1.44.0 (`cloud.platform` values `azure_app_service`/`azure_container_apps`/`azure_vm` are now `azure.app_service`/`azure.container_apps`/`azure.vm`, and the App Service slot is reported as `deployment.environment.name` instead of `deployment.environment`).

## 1.2.0 - 2026-10-15
- Microsoft OpenTelemetry is now split into three different assemblies: Microsoft.OpenTelemetry.A365.Contracts, Microsoft.OpenTelemetry.A365.Etw, and Microsoft.OpenTelemetry. Namespaces within the source code remain unchanged, the assembly names and folder structures are renamed.
- Add the `UseA365ContractsPackageReference` build property to build against a published `Microsoft.OpenTelemetry.A365.Contracts` package instead of the in-repo project.
- Update `Azure.Monitor.OpenTelemetry.Exporter` to 1.10.0.
- Update OpenTelemetry SDK and exporters to 1.19.1 and instrumentation packages to 1.19.0.
- Report Live Metrics usage in Feature SDK Stats from the first outgoing active-collection request, without polling or adding network requests. Skip tracking when Live Metrics is disabled and stop inspecting requests after first use. Correlate the Agent Framework feature with instrumentation detected by the existing bounded activity processor.
- **Breaking change:** Reduce default HTTP client metric volume while retaining request latency, count, and failure dimensions through `http.client.request.duration`. Other `System.Net.Http` metrics are now opt-in through OpenTelemetry `AddView`; dashboards and alerts using them must [explicitly enable collection](docs/customization.md#http-client-metrics). HTTP dependency tracing and server metrics are unchanged. No new public API is introduced.
- Added standalone Agent365 Contracts and ETW packages. ETW-specific APIs and processors are owned by `Microsoft.Agents.A365.Observability.Etw`, while runtime code shared with `Microsoft.OpenTelemetry` is owned by Contracts. The Contracts implementation surface is public, and applications must rebuild when upgrading because moved Agent365 types are no longer forwarded from `Microsoft.OpenTelemetry`.
- **Breaking change:** Remove the `AgentType` contract and the `AgentDetails.AgentType`, `AgentDetails.AgentClientIP`, and `InferenceCallDetails.ResponseId` members, with their constructor and deconstruction parameters ([#165](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/165)).
- Nest execute-tool `AdditionalProperties` under `metadata` in typed JSON payloads ([#166](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/166)).
- Add a `url.full` attribute to execute-tool spans and ETW payloads while retaining the host-only `server.address` attribute ([#170](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/170)).

## 1.2.0-beta.1 - 2026-09-18
- Update `Azure.Monitor.OpenTelemetry.Exporter` to 1.10.0-beta.1, which makes multi-endpoint routing available: one exporter can send telemetry to several Application Insights components. It is off by default and enabled with the `Azure.Monitor.OpenTelemetry.EnableMultiEndpointRouting` switch, after which each item is sent to the component named by its `microsoft.instrumentation_key` and `microsoft.ingestion_endpoint` attributes, and an item carrying neither is dropped rather than sent to the application's own component.
- Add an ASP.NET Core sample that routes each customer's traces, logs, and metrics to that customer's Application Insights component, including the ASP.NET Core and HttpClient request-duration metrics.
- Add a console sample that routes traces, logs, and metrics to multiple Application Insights endpoints.
- Isolate Agent365 exporter failures by tenant ([#158](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/158))
- Support tracing A2A via execute tool span.
- Add a self-contained Agent365 service-to-service sample that uses app-only MSAL authentication and emits manual Invoke Agent, Inference, and Execute Tool spans without the Agents Framework ([#155](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/155))
- Log successful Agent365 export responses with the HTTP status code and correlation ID ([#155](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/155))
- Report enabled distro trace instrumentations in SDK Stats when they produce a completed activity during a bounded 10-minute startup window, including legacy HTTP and ASP.NET Core activity sources ([#146](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/146))

## 1.1.0 - 2026-09-08

- InvokeAgentScope now defaults omitted span kind to ActivityKind.Internal while preserving explicit overrides.
- Add extensible, dictionary-backed JSON schema models for `gen_ai.tool.call.arguments` and `gen_ai.tool.call.result`, including `schema_version` on both payloads and typed Execute Tool span and ETW APIs.
- Add a thread-safe SDK Stats usage foundation that independently emits feature (`type=0`) and instrumentation (`type=1`) masks at the next scheduled long-interval export.
- Shift Microsoft distro Feature SDK Stats flags to bits 8–21, reserving bits 0–7 for existing .NET `Track*` feature mappings and preventing backend bitmap conflicts.
- Update `Azure.Monitor.OpenTelemetry.Exporter` to 1.9.0.
- Update `OpenTelemetry`, `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http`, `OpenTelemetry.Instrumentation.SqlClient`, `OpenTelemetry.Exporter.Console`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, and `OpenTelemetry.Exporter.InMemory` to 1.18.0, and `OpenTelemetry.PersistentStorage.FileSystem` to 1.1.1. Updates `Agent365PersistentStorage.TryStore` to bind to the non-obsolete `TryCreateBlob(ReadOnlySpan<byte>, ...)` overload required by the `PersistentStorage.FileSystem` 1.1.1 API.
- Add durable Agent365 store-and-forward delivery with bounded local storage, restart replay, adaptive shared backoff, and draining shutdown for the asynchronous processor.
- Customer SDK Stats are now on by default; the distro reports the `CustomerSdkStats` feature bit unless `APPLICATIONINSIGHTS_SDKSTATS_DISABLED=true`.
- Prefix the distro-owned SDK Stats `version` dimension with the `mot` component label (e.g. `mot1.0.6`) so Feature and Network SDK Stats report the highest-level emitting component per the SDK Version spec, matching the Azure Monitor exporter's format.
- Fix the SDKStats `os` dimension to fall back to the running process OS (instead of emitting `"unknown"`) when IMDS `azInst_osType` is null, empty, or the literal `"Unknown"`, and honor `APPLICATIONINSIGHTS_SDKSTATS_DISABLED_ALL` and `APPLICATIONINSIGHTS_STATS_LONG_EXPORT_INTERVAL` at the distro's internal SDKStats gating points ([#136](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/136))
- Patch the transitive `Microsoft.Bcl.Memory` dependency (pulled in at 10.0.2 via `Microsoft.Agents.Builder`) to 10.0.7 ([#150](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/150))

## 1.0.7 - 2026-07-13

- Subscribe to the `Experimental.Microsoft.Extensions.AI` source (and meter) in `UseAgentFramework()` so the inference (`chat`) span emitted by the underlying `IChatClient` is captured alongside `invoke_agent` and `execute_tool`, giving full Agent 365 span coverage ([#115](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/115))
- Flow the GenAI session id into GenAI scopes and add custom baggage propagation: `BaggageBuilder.CustomAttribute`/`CustomAttributes` register user-defined attributes that are propagated via W3C baggage and coalesced onto every GenAI span by `ActivityProcessor`. Custom keys are normalized (trimmed) so they resolve against the processor's lookup, keys containing the `,` delimiter are rejected, and the reserved internal key (`_internal.custom_keys`) is never registered as a custom attribute nor emitted as a span tag (even if present in ambient baggage) ([#116](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/116))
- Filter extra attributes dynamically instead of against a static reserved-key list: `BaseDataBuilder.AddExtraAttributes` now skips any key already set by the builder on the span (`!attributes.ContainsKey(key)`), removing the hard-coded `ReservedAttributeKeys` set so newly added builder attributes are protected automatically ([#107](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/107))

## 1.0.6 - 2026-07-01

- Make the `invoke_agent` span compliant with OpenTelemetry GenAI semantic conventions v1.42: add request/response GenAI attributes (`gen_ai.request.*`, `gen_ai.data_source.id`, `gen_ai.output.type`, `gen_ai.system_instructions`, `gen_ai.response.finish_reasons`, `gen_ai.usage.*`) via reusable `GenAiRequestParameters`/`GenAiResponseParameters`, and emit `gen_ai.provider.name` on spans that carry agent details (e.g. `invoke_agent`, inference). Token usage is now emitted as integers and `gen_ai.response.finish_reasons` as a string array across all spans ([#120](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/120))
- Throttle distro Feature SDK Stats to a 24-hour emission cadence. The exporter now collects Feature SDK Stats on the shared 15-minute Network SDK Stats reader, so the observable gauge applies an emission-ticks throttle (mirroring the Attach gauge) to avoid emitting every 15 minutes.
- Emit Network SDK Stats for the Agent365 (`a365`) exporter. When the Agent365 exporter is active, the distro records `Request_Success_Count`, `Request_Failure_Count`, `Request_Duration`, `Retry_Count`, `Throttle_Count`, and `Exception_Count` (with `endpoint=a365`) for its export requests via a distro-owned meter that the Azure Monitor exporter's Statsbeat `MeterProvider` subscribes to — mirroring the long-interval Feature SDK Stats path so Network stats ship even when the Azure Monitor exporter is not selected. Honors `APPLICATIONINSIGHTS_STATSBEAT_DISABLED=true`.
- Update `Azure.Monitor.OpenTelemetry.Exporter` to 1.8.2
- Add an actionable error message when the Agent365 exporter receives an HTTP 403 `insufficient_scope` response: the exporter now logs the identity (appid/oid) extracted from the JWT and links to troubleshooting (https://aka.ms/a365-403) and permission-granting (https://aka.ms/foundry-grant-agent-365-permissions) docs ([#126](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/126))
- Record an OpenTelemetry-compliant span `Status` (and `error.type`) on the ETW DTO logging path (Path B), bringing it to parity with the Activity-based path. Adds `SpanStatusCode`/`SpanStatus`/`SpanStatusBuilder`, threads an optional `Exception` through the `*DataBuilder` chain, and emits a `Status { code, message }` object (defaulting to `Unset`) from `ExportFormatter.FormatLogData` ([#127](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/127))

## 1.0.5 - 2026-06-12

- Bootstrap SDK Stats eagerly in `UseMicrosoftOpenTelemetry` so Attach + Feature SDK Stats are reported when the Azure Monitor exporter is not selected (OTLP-only, Console-only, Agent365-only).
- Added SDK statistics reporting and routed it to a dedicated Microsoft ingestion path. Honors `APPLICATIONINSIGHTS_STATSBEAT_DISABLED=true`.
- Fix `service.name` propagation: add `ServiceNameKey` to `ActivityProcessor`'s attribute allow-list so `BaggageBuilder.OperationSource(...)` is copied onto eligible GenAI spans ([#118](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/118))

## 1.0.4 - 2026-06-01

- Add `ApplyGuardrailScope` for security guardrail evaluation tracing ([#109](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/109))
- Support custom A365 exporter via DI marker detection and add `GenAiActivityFilterProcessor` to pre-filter non-GenAI spans ([#110](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/110))
- Fix duplicate key exception in ExportFormatter ([#112](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/112))

## 1.0.3 - 2026-05-22

- Fix `gen_ai.tool.arguments` attribute name to `gen_ai.tool.call.arguments` ([#88](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/88))
- Add product context fallback for subchannels ([#90](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/90))
- Flatten Agent365 exporter configuration to remove one layer of nesting (remove `.Exporter`) ([#94](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/94))
- Update telemetry SDK name to `microsoft-opentelemetry` ([#95](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/95))
- Revert user.id fallback chain — ingest service only accepts GUIDs ([#96](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/96))
- Scope `ActivityProcessor.OnStart` to GenAI spans only ([#99](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/99))
- Add `ContextualTokenResolver` with agentic user ID support ([#101](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/101))
- Update `Azure.Monitor.OpenTelemetry.Exporter` to 1.8.1 ([#102](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/102))
- Decouple A365 exporter from `Microsoft.Agents.Builder` dependency ([#104](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/104))
- Align message format to OTel spec: remove version envelope ([#105](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/105))

## 1.0.2 - 2026-05-06

- Update to hosting telemetry extraction logic so that user.id baggage is resolved across more channel types ([#86](https://github.com/microsoft/opentelemetry-distro-dotnet/pull/86))

## 1.0.1 - 2026-05-01

- Add explicit `Microsoft.Extensions.Logging` and `Microsoft.Extensions.Configuration.Binder` dependencies for net8.0 runtime compatibility

## 1.0.0 - 2026-05-01

First stable release of the Microsoft OpenTelemetry distro for .NET.

- Updated `Azure.Monitor.OpenTelemetry.Exporter` to 1.8.0 (#72)
- Removed URL query redaction override — OTel defaults now flow through (#71)
- Agent365 exporter: payload chunking and improved export reliability (#63)
- Distro SDK version reporting (#62)
- Source Link, deterministic builds, and `.snupkg` symbol packages (#55)
- Exclude example and test projects from NuGet packaging (#49)
- Resource attribute tests for `ConfigureResource` + `UseMicrosoftOpenTelemetry` (#51)
- Public API surface locked in `PublicAPI.Shipped.txt`

## 1.0.0-beta.2

### Bug Fixes

- Fix explicit `EnableMetrics`/`EnableLogging` flags being ignored in A365-only Console mode (#58)
- Fix `InternalsVisibleTo` assembly signing for conditional build configurations (#48)

### Documentation

- Added custom `ActivitySource` migration guidance for Agent Framework (#52, PR #54)

## 1.0.0-beta.1

### Features

- Unified Microsoft OpenTelemetry distro combining Azure Monitor, Agent365, and Microsoft Agent Framework observability
- Single-line onboarding via `builder.UseMicrosoftOpenTelemetry()`
- `ExportTarget` flags enum for explicit exporter selection (Azure Monitor, Agent365, OTLP, Console)
- Auto-detection of exporters from connection string (code, env var, IConfiguration) and token resolver
- Azure Monitor distro: ASP.NET Core, HTTP Client, SQL Client instrumentation, resource detection, Azure SDK log forwarding
- Agent365 observability: InvokeAgent, Inference, ExecuteTool, Output scopes, baggage context propagation, Agent365 exporter
- Microsoft Agent Framework: captures `Experimental.Microsoft.Agents.AI` activity sources and metrics
- Agent365 framework extensions: Semantic Kernel, Agent Framework, Azure OpenAI (opt-in via fluent API)
- `IHostApplicationBuilder` and `IOpenTelemetryBuilder` entry points
- Agent365-only mode: infrastructure instrumentation auto-disabled when A365 is the sole exporter (#29)
- `InstrumentationOptions` for fine-grained control over instrumentation (enable/disable SK, Agent Framework, metrics, logging independently)
- Non-hosted entry point via `OpenTelemetrySdk.Create()` with `UseMicrosoftOpenTelemetry()` for console apps and background services
- Strong-name signing with Microsoft shared library key
- Targets `net8.0` and `netstandard2.0`

### Bug Fixes

- Fix SK auto-instrumentation message format to use structured JSON envelope matching A365 SDK output (#35, PR #40)
- Always register `IExporterTokenCache` in DI regardless of custom `TokenResolver` configuration (#42, PR #46)
- Fix Azure Monitor exporter in non-hosted scenarios — `ExporterRegistrationHostedService` now starts correctly without `IHostedService` (PR #43)

### Documentation

- Added Agent365-only mode instrumentation suppression documentation (PR #44)
- Added API differences section to migration guide with `ChatToolCallExtensions.Trace()` workaround (#37, PR #41)
- Clarified custom `ActivitySource` name usage for Agent Framework (PR #39)
- Added Console demo example using `OpenTelemetrySdk.Create()` with Console + OTLP + Azure Monitor exporters (PR #43)
