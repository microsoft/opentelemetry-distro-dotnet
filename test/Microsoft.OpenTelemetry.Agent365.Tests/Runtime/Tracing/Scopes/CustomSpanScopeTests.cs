// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Microsoft.Agents.A365.Observability.Tests.Tracing.Scopes;

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Agents.A365.Observability.Runtime.Common;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Contracts;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Exporters;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Processors;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes;
using Microsoft.Extensions.Logging.Abstractions;
using global::OpenTelemetry;
using global::OpenTelemetry.Trace;
using static Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes.OpenTelemetryConstants;

[TestClass]
public sealed class CustomSpanScopeTests
{
    private const string CustomOperationKey = "microsoft.a365.custom.operation.name";

    [TestMethod]
    public void Start_PreservesNameAndParentage_AndExportsCustomSpan()
    {
        using var handler = new CapturingHandler();
        using var client = new HttpClient(handler);
        var core = new Agent365ExporterCore(
            new ExportFormatter(NullLogger<ExportFormatter>.Instance),
            NullLogger<Agent365ExporterCore>.Instance);
        var exporter = new Agent365Exporter(
            core,
            NullLogger<Agent365Exporter>.Instance,
            new Agent365ExporterOptions { TokenResolver = (_, _) => Task.FromResult<string?>("token") },
            httpClient: client);
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(SourceName)
            .SetSampler(new AlwaysOnSampler())
            .AddProcessor(new ActivityProcessor())
            .AddProcessor(new GenAiActivityFilterProcessor(new SimpleActivityExportProcessor(exporter)))
            .Build();
        using var parent = new Activity("parent").SetIdFormat(ActivityIdFormat.W3C).Start();
        using var baggage = new BaggageBuilder()
            .TenantId("tenant")
            .AgentId("agent")
            .SessionId("session")
            .CustomAttribute("order.id", "order-1")
            .Build();

        using (var scope = CustomSpanScope.Start(new CustomSpanDetails("ValidateOrder")))
        {
            var activity = Activity.Current!;
            activity.OperationName.Should().Be("ValidateOrder");
            activity.DisplayName.Should().Be("ValidateOrder");
            activity.Kind.Should().Be(ActivityKind.Internal);
            activity.TraceId.Should().Be(parent.TraceId);
            activity.ParentSpanId.Should().Be(parent.SpanId);
            scope.GetActivityContext().Should().Be(activity.Context);
            activity.GetTagItem(GenAiOperationNameKey).Should().BeNull();
            scope.RecordAttributes(new Dictionary<string, object?>
            {
                ["validation.result"] = "passed",
                [GenAiOperationNameKey] = "user-defined-operation"
            });
        }

        Activity.Current.Should().BeSameAs(parent);
        handler.Payloads.Should().ContainSingle();
        using var payload = JsonDocument.Parse(handler.Payloads[0]);
        var span = payload.RootElement.GetProperty("resourceSpans")[0]
            .GetProperty("scopeSpans")[0].GetProperty("spans")[0];
        span.GetProperty("name").GetString().Should().Be("ValidateOrder");
        span.GetProperty("traceId").GetString().Should().Be(parent.TraceId.ToHexString());
        span.GetProperty("parentSpanId").GetString().Should().Be(parent.SpanId.ToHexString());
        var attributes = span.GetProperty("attributes");
        attributes.GetProperty(CustomOperationKey).GetString().Should().Be("A365CustomSpan-ValidateOrder");
        attributes.GetProperty(TenantIdKey).GetString().Should().Be("tenant");
        attributes.GetProperty(GenAiAgentIdKey).GetString().Should().Be("agent");
        attributes.GetProperty(SessionIdKey).GetString().Should().Be("session");
        attributes.GetProperty("order.id").GetString().Should().Be("order-1");
        attributes.GetProperty("validation.result").GetString().Should().Be("passed");
        attributes.GetProperty(GenAiOperationNameKey).GetString().Should().Be("user-defined-operation");
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Start_EnrichmentOption_PreservesExplicitAttributesAndDoesNotAffectOtherSpans(bool enrichWithBaggage)
    {
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(SourceName)
            .AddProcessor(new ActivityProcessor())
            .Build();
        using var baggage = new BaggageBuilder()
            .TenantId("baggage-tenant")
            .AgentId("baggage-agent")
            .SessionId("baggage-session")
            .CustomAttribute("order.id", "order-1")
            .Build();
        using var scope = CustomSpanScope.Start(
            new CustomSpanDetails("ValidateOrder", enrichWithBaggage),
            new AgentDetails("explicit-agent", tenantId: "explicit-tenant"),
            new Request(sessionId: "explicit-session"));
        var custom = Activity.Current!;

        custom.GetTagItem(TenantIdKey).Should().Be("explicit-tenant");
        custom.GetTagItem(GenAiAgentIdKey).Should().Be("explicit-agent");
        custom.GetTagItem(SessionIdKey).Should().Be("explicit-session");
        custom.GetTagItem("order.id").Should().Be(enrichWithBaggage ? "order-1" : null);
        custom.GetTagItem(CustomOperationKey).Should().Be("A365CustomSpan-ValidateOrder");
        var groups = new Agent365ExporterCore(
            new ExportFormatter(NullLogger<ExportFormatter>.Instance),
            NullLogger<Agent365ExporterCore>.Instance).PartitionByIdentity(new[] { custom });
        groups.Should().ContainSingle();
        groups[0].TenantId.Should().Be("explicit-tenant");
        groups[0].AgentId.Should().Be("explicit-agent");

        using (var child = CustomSpanScope.Start(new CustomSpanDetails("Child")))
        {
            Activity.Current!.GetTagItem(TenantIdKey).Should().Be("baggage-tenant");
            Activity.Current.GetTagItem("order.id").Should().Be("order-1");
            Activity.Current.ParentSpanId.Should().Be(custom.SpanId);
        }

        using var invoke = InvokeAgentScope.Start(new Request(), new InvokeAgentScopeDetails(), new AgentDetails());
        Activity.Current!.GetTagItem(TenantIdKey).Should().Be("baggage-tenant");
        Activity.Current.GetTagItem("order.id").Should().Be("order-1");
    }

    [TestMethod]
    public void Start_WithEnrichmentDisabled_DoesNotCopyBaggageOrBypassIdentityRequirement()
    {
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(SourceName)
            .AddProcessor(new ActivityProcessor())
            .Build();
        using var baggage = new BaggageBuilder().TenantId("tenant").AgentId("agent").SessionId("session").Build();
        using var scope = CustomSpanScope.Start(new CustomSpanDetails("ValidateOrder", enrichWithBaggage: false));
        var activity = Activity.Current!;

        activity.GetTagItem(TenantIdKey).Should().BeNull();
        activity.GetTagItem(GenAiAgentIdKey).Should().BeNull();
        activity.GetTagItem(SessionIdKey).Should().BeNull();
        var core = new Agent365ExporterCore(
            new ExportFormatter(NullLogger<ExportFormatter>.Instance),
            NullLogger<Agent365ExporterCore>.Instance);
        core.PartitionByIdentity(new[] { activity }).Should().BeEmpty();
    }

    [TestMethod]
    public void Start_ForwardsSpanDetailsAndRecordsErrors_WithoutGenAiDurationMetrics()
    {
        var measurements = 0;
        using var meterListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == SourceName && instrument.Name == GenAiClientOperationDurationMetricName)
                    listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<double>((_, _, _, _) => measurements++);
        meterListener.Start();
        using var provider = Sdk.CreateTracerProviderBuilder().AddSource(SourceName).Build();
        var parent = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);
        var link = new ActivityLink(new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded));
        var start = DateTimeOffset.UtcNow.AddSeconds(-10);
        var end = start.AddSeconds(2);
        Activity activity;
        var scope = CustomSpanScope.Start(
            new CustomSpanDetails("ValidateOrder"),
            spanDetails: new SpanDetails(ActivityKind.Server, parent, start, end, new[] { link }));
        using (scope)
        {
            activity = Activity.Current!;
            activity.ParentSpanId.Should().Be(parent.SpanId);
            activity.TraceId.Should().Be(parent.TraceId);
            activity.Kind.Should().Be(ActivityKind.Server);
            activity.Links.Should().ContainSingle().Which.Context.Should().Be(link.Context);
            scope.RecordError(new InvalidOperationException("validation failed"));
        }
        scope.Dispose();

        activity.StartTimeUtc.Should().Be(start.UtcDateTime);
        activity.Duration.Should().Be(TimeSpan.FromSeconds(2));
        activity.Status.Should().Be(ActivityStatusCode.Error);
        activity.StatusDescription.Should().Be("validation failed");
        measurements.Should().Be(0);
        using (InvokeAgentScope.Start(new Request(), new InvokeAgentScopeDetails(), new AgentDetails()))
        {
        }
        measurements.Should().Be(1);
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" \t")]
    public void CustomSpanDetails_RejectsMissingOperationName(string? operationName)
    {
        Action create = () => new CustomSpanDetails(operationName!);
        create.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void Start_RejectsNullDetails()
    {
        Action start = () => CustomSpanScope.Start(null!);
        start.Should().Throw<ArgumentNullException>();
    }

    [TestMethod]
    public void OnStart_CustomSpan_EnrichesFromBaggage()
    {
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(SourceName)
            .AddProcessor(new ActivityProcessor())
            .Build();
        using var baggage = new BaggageBuilder()
            .TenantId("tenant")
            .AgentId("agent")
            .CustomAttribute("order.id", "order-1")
            .Build();
        using var source = new ActivitySource(SourceName);
        using var activity = source.StartActivity("ValidateOrder", ActivityKind.Internal, default(ActivityContext), tags: new ActivityTagsCollection
        {
            [CustomOperationKey] = "A365CustomSpan-ValidateOrder"
        });

        activity.Should().NotBeNull();
        activity!.GetTagItem(TenantIdKey).Should().Be("tenant");
        activity.GetTagItem(GenAiAgentIdKey).Should().Be("agent");
        activity.GetTagItem("order.id").Should().Be("order-1");
        activity.GetTagItem(GenAiOperationNameKey).Should().BeNull();
    }

    [DataTestMethod]
    [DataRow(SourceName, "A365CustomSpan-ValidateOrder", true)]
    [DataRow("OtherSource", "A365CustomSpan-ValidateOrder", false)]
    [DataRow(SourceName, "ValidateOrder", false)]
    [DataRow(SourceName, "A365CustomSpan-", false)]
    [DataRow(SourceName, "A365CustomSpan-   ", false)]
    [DataRow(SourceName, null, false)]
    public void CustomSpanEligibility_IsConsistentAcrossFilters(string sourceName, string? marker, bool expected)
    {
        using var source = new ActivitySource(sourceName);
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == sourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        using var activity = source.StartActivity("A365CustomSpan-NameAloneIsNotEnough");
        activity.Should().NotBeNull();
        activity!.SetTag(CustomOperationKey, marker);
        activity.SetTag(TenantIdKey, "tenant");
        activity.SetTag(GenAiAgentIdKey, "agent");
        activity.Stop();

        var collector = new CollectingProcessor();
        using var filter = new GenAiActivityFilterProcessor(collector);
        filter.OnEnd(activity);
        collector.Activities.Any().Should().Be(expected);

        var core = new Agent365ExporterCore(
            new ExportFormatter(NullLogger<ExportFormatter>.Instance),
            NullLogger<Agent365ExporterCore>.Instance);
        core.PartitionByIdentity(new[] { activity }).Any().Should().Be(expected);
    }

    private sealed class CollectingProcessor : BaseProcessor<Activity>
    {
        public List<Activity> Activities { get; } = new();

        public override void OnEnd(Activity activity) => Activities.Add(activity);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<string> Payloads { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Payloads.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
