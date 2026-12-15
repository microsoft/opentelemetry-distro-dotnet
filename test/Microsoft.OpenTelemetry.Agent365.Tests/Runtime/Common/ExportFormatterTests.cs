// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Agents.A365.Observability.Runtime.Common;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Contracts;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes;
using Microsoft.Agents.A365.Observability.Tests.Tracing;
using Microsoft.Agents.A365.Observability.Tests.Tracing.Scopes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using global::OpenTelemetry.Resources;

namespace Microsoft.Agents.A365.Observability.Runtime.Tests.Common;

public sealed class TestScope : OpenTelemetryScope
{
    public TestScope(
        string operationName,
        string activityName,
        AgentDetails agentDetails,
        Request? request = null,
        SpanDetails? spanDetails = null)
        : base(operationName, activityName, agentDetails, request, spanDetails)
    {
    }
}

[TestClass]
public partial class ExportFormatterTests : ActivityTest
{
    private static readonly NullLogger<ExportFormatter> NullLogger = NullLogger<ExportFormatter>.Instance;
    private static ExportFormatter CreateFormatter() => new ExportFormatter(NullLogger);
    private static Resource CreateResource(Dictionary<string, object>? attributes = null)
    {
        var builder = ResourceBuilder.CreateEmpty();
        if (attributes != null)
        {
            builder.AddAttributes(attributes.AsEnumerable());
        }
        return builder.Build();
    }

    [TestMethod]
    public void Format_EmptyActivities_ReturnsValidJson()
    {
        // Arrange
        var activities = new List<Activity>();
        var resource = CreateResource(new Dictionary<string, object> { { "env", "test" } });
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatMany(activities, resource);

        // Assert
        json.Should().NotBeNullOrWhiteSpace();
        var doc = JsonDocument.Parse(json);
        doc.RootElement.TryGetProperty("resourceSpans", out var resourceSpans).Should().BeTrue();
        resourceSpans.GetArrayLength().Should().Be(1);
        var spans = resourceSpans[0].GetProperty("scopeSpans");
        spans.GetArrayLength().Should().Be(0);
    }

    [TestMethod]
    public void Format_SingleActivity_AllFieldsMapped()
    {
        // Arrange
        var startTime = DateTime.UtcNow;
        var duration = TimeSpan.FromMilliseconds(123);
        var tags = new Dictionary<string, object>
        {
            { "tag1", "value1" },
            { "tag2", 42 }
        };
        var events = new List<ActivityEvent>
        {
            new ActivityEvent("ev1", startTime, new ActivityTagsCollection { { "evtag", "evval" } })
        };
        var links = new List<ActivityLink>
        {
            new ActivityLink(new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded), new ActivityTagsCollection { { "linktag", "linkval" } })
        };

        var activity = CreateActivity(
            sourceName: "TestSource",
            displayName: "span1",
            kind: ActivityKind.Client,
            startTimeUtc: startTime,
            duration: duration,
            tags: tags,
            events: events,
            links: links,
            status: ActivityStatusCode.Error,
            statusDescription: "fail"
        );

        var activities = new List<Activity> { activity };
        var resource = CreateResource(new Dictionary<string, object> { { "env", "test" } });
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatMany(activities, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
        var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
        scopeSpans.GetArrayLength().Should().Be(1);

        var scope = scopeSpans[0].GetProperty("scope");
        scope.GetProperty("name").GetString().Should().Be("TestSource");

        var spans = scopeSpans[0].GetProperty("spans");
        spans.GetArrayLength().Should().Be(1);

        var span = spans[0];
        span.GetProperty("name").GetString().Should().Be("span1");
        span.GetProperty("kind").GetInt32().Should().Be((int)ActivityKind.Client);
        span.GetProperty("startTimeUnixNano").GetUInt64().Should().BeGreaterThan(0);
        span.GetProperty("endTimeUnixNano").GetUInt64().Should().BeGreaterThan(span.GetProperty("startTimeUnixNano").GetUInt64());

        var attributes = span.GetProperty("attributes");
        attributes.GetProperty("tag1").GetString().Should().Be("value1");
        attributes.GetProperty("tag2").GetInt32().Should().Be(42);

        var eventsJson = span.GetProperty("events");
        eventsJson.GetArrayLength().Should().Be(1);
        var eventJson = eventsJson[0];
        eventJson.GetProperty("name").GetString().Should().Be("ev1");
        eventJson.GetProperty("attributes").GetProperty("evtag").GetString().Should().Be("evval");

        var linksJson = span.GetProperty("links");
        linksJson.GetArrayLength().Should().Be(1);
        var linkJson = linksJson[0];
        linkJson.GetProperty("attributes").GetProperty("linktag").GetString().Should().Be("linkval");

        var status = span.GetProperty("status");
        status.GetProperty("code").GetInt32().Should().Be((int)ActivityStatusCode.Error);
        status.GetProperty("message").GetString().Should().Be("fail");
    }

    [TestMethod]
    public void Format_MultipleActivities_GroupedBySource()
    {
        // Arrange
        var act1 = CreateActivity(sourceName: "SourceA", displayName: "spanA");
        var act2 = CreateActivity(sourceName: "SourceA", displayName: "spanB");
        var act3 = CreateActivity(sourceName: "SourceB", displayName: "spanC");

        var activities = new List<Activity> { act1, act2, act3 };
        var resource = CreateResource(new Dictionary<string, object> { { "env", "test" } });
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatMany(activities, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
        var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
        scopeSpans.GetArrayLength().Should().Be(2);

        var scopeA = scopeSpans[0].GetProperty("scope");
        var scopeB = scopeSpans[1].GetProperty("scope");

        var names = new[] { scopeA.GetProperty("name").GetString(), scopeB.GetProperty("name").GetString() };
        names.Should().Contain("SourceA");
        names.Should().Contain("SourceB");

        var spansA = scopeSpans[0].GetProperty("spans");
        var spansB = scopeSpans[1].GetProperty("spans");
        (spansA.GetArrayLength() + spansB.GetArrayLength()).Should().Be(3);
    }

    [TestMethod]
    public void Format_ResourceAttributes_AreMapped()
    {
        // Arrange
        var act = CreateActivity();
        var resource = CreateResource(new Dictionary<string, object>
        {
            { "custom1", "val1" },
            { "custom2", 123 }
        });
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatMany(new[] { act }, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
        var resourceObj = resourceSpans[0].GetProperty("resource");
        var attrs = resourceObj.GetProperty("attributes");
        attrs.GetProperty("custom1").GetString().Should().Be("val1");
        attrs.GetProperty("custom2").GetInt32().Should().Be(123);
    }

    [TestMethod]
    public void Format_ManuallySetParentContext_IsReflectedInExport()
    {
        // Arrange
        var manualParentActivity = CreateActivity();
        var parentContext = manualParentActivity.Context;
        var parentSpanId = manualParentActivity.SpanId.ToString();
        var activity = ListenForActivity(() =>
        {
            using var toolScope = ExecuteToolScope.Start(new Request(), new ToolCallDetails("TestTool", "Input: 42"), Util.GetAgentDetails(), spanDetails: new SpanDetails(parentContext: parentContext));
        });

        var resource = ResourceBuilder.CreateDefault().Build();
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatMany(new[] { activity! }, resource);

        // Assert
        using var doc = JsonDocument.Parse(json);
        var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
        var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
        var spans = scopeSpans[0].GetProperty("spans");
        var span = spans[0];
        var parentSpanIdJson = span.GetProperty("parentSpanId").GetString()?.ToLowerInvariant();
        parentSpanIdJson.Should().Be(parentSpanId.ToLowerInvariant());
    }

    [TestMethod]
    public void Format_NullOrEmptyEventsAndLinks_AreOmitted()
    {
        // Arrange
        var act = CreateActivity();
        var resource = CreateResource();
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatMany(new[] { act }, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
        var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
        var span = scopeSpans[0].GetProperty("spans")[0];

        span.TryGetProperty("events", out var eventsProp).Should().BeFalse();
        span.TryGetProperty("links", out var linksProp).Should().BeFalse();
    }

    [TestMethod]
    public void Format_EmptyAttributes_ReportsUntruncatedSpan()
    {
        // Arrange - use a unique source name to avoid tags injected by globally registered ActivityProcessor
        Activity.Current = null;
        var act = CreateActivity(sourceName: "ExportFormatterTests", tags: new Dictionary<string, object>());
        var resource = CreateResource();
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatMany(new[] { act }, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
        var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
        var span = scopeSpans[0].GetProperty("spans")[0];

        span.TryGetProperty("attributes", out var attrsProp).Should().BeTrue();
        attrsProp.EnumerateObject().Should().ContainSingle();
        attrsProp.GetProperty("a365.span.truncated").GetBoolean().Should().BeFalse();
    }

    [TestMethod]
    public void FormatSingle_Activity_AllFieldsMapped()
    {
        // Arrange
        var startTime = DateTime.UtcNow;
        var duration = TimeSpan.FromMilliseconds(123);
        var tags = new Dictionary<string, object>
        {
            { "tag1", "value1" },
            { "tag2", 42 }
        };
        var events = new List<ActivityEvent>
        {
            new ActivityEvent("ev1", startTime, new ActivityTagsCollection { { "evtag", "evval" } })
        };
        var links = new List<ActivityLink>
        {
            new ActivityLink(new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded), new ActivityTagsCollection { { "linktag", "linkval" } })
        };

        var activity = CreateActivity(
            sourceName: "TestSource",
            displayName: "span1",
            kind: ActivityKind.Client,
            startTimeUtc: startTime,
            duration: duration,
            tags: tags,
            events: events,
            links: links,
            status: ActivityStatusCode.Error,
            statusDescription: "fail"
        );
        var resource = CreateResource(new Dictionary<string, object> { { "env", "test" } });
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatSingle(activity, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var resourceSpan = root.GetProperty("resourceSpan");
        var scopeSpan = resourceSpan.GetProperty("scopeSpan");
        var scope = scopeSpan.GetProperty("scope");
        scope.GetProperty("name").GetString().Should().Be("TestSource");
        var span = scopeSpan.GetProperty("span");
        span.GetProperty("name").GetString().Should().Be("span1");
        span.GetProperty("kind").GetInt32().Should().Be((int)ActivityKind.Client);
        span.GetProperty("startTimeUnixNano").GetUInt64().Should().BeGreaterThan(0);
        span.GetProperty("endTimeUnixNano").GetUInt64().Should().BeGreaterThan(span.GetProperty("startTimeUnixNano").GetUInt64());
        var attributes = span.GetProperty("attributes");
        attributes.GetProperty("tag1").GetString().Should().Be("value1");
        attributes.GetProperty("tag2").GetInt32().Should().Be(42);
        var eventsJson = span.GetProperty("events");
        var eventJson = eventsJson[0];
        eventJson.GetProperty("name").GetString().Should().Be("ev1");
        eventJson.GetProperty("attributes").GetProperty("evtag").GetString().Should().Be("evval");
        var linksJson = span.GetProperty("links");
        var linkJson = linksJson[0];
        linkJson.GetProperty("attributes").GetProperty("linktag").GetString().Should().Be("linkval");
        var status = span.GetProperty("status");
        status.GetProperty("code").GetInt32().Should().Be((int)ActivityStatusCode.Error);
        status.GetProperty("message").GetString().Should().Be("fail");
    }

    [TestMethod]
    public void FormatSingle_Activity_ResourceAttributesMapped()
    {
        // Arrange
        var act = CreateActivity();
        var resource = CreateResource(new Dictionary<string, object>
        {
            { "custom1", "val1" },
            { "custom2", 123 }
        });
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatSingle(act, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var resourceSpan = root.GetProperty("resourceSpan");
        var resourceObj = resourceSpan.GetProperty("resource");
        var attrs = resourceObj.GetProperty("attributes");
        attrs.GetProperty("custom1").GetString().Should().Be("val1");
        attrs.GetProperty("custom2").GetInt32().Should().Be(123);
    }

    [TestMethod]
    public void FormatSingle_Activity_ParentSpanIdIsMapped()
    {
        // Arrange
        var parentSpanId = ActivitySpanId.CreateRandom();
        var act = CreateActivity(parentSpanId: parentSpanId);
        var resource = CreateResource();
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatSingle(act, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var resourceSpan = root.GetProperty("resourceSpan");
        var scopeSpan = resourceSpan.GetProperty("scopeSpan");
        var span = scopeSpan.GetProperty("span");
        var parentSpanIdJson = span.GetProperty("parentSpanId").GetString();
        parentSpanIdJson.Should().Be(parentSpanId.ToHexString().ToLowerInvariant());
    }

    [TestMethod]
    public void FormatSingle_Activity_NullOrEmptyEventsAndLinksAreOmitted()
    {
        // Arrange
        var act = CreateActivity();
        var resource = CreateResource();
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatSingle(act, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var resourceSpan = root.GetProperty("resourceSpan");
        var scopeSpan = resourceSpan.GetProperty("scopeSpan");
        var span = scopeSpan.GetProperty("span");
        span.TryGetProperty("events", out var eventsProp).Should().BeFalse();
        span.TryGetProperty("links", out var linksProp).Should().BeFalse();
    }

    [TestMethod]
    public void FormatSingle_Activity_NullOrEmptyAttributesAreOmitted()
    {
        // Arrange - use a unique source name to avoid tags injected by globally registered ActivityProcessor
        Activity.Current = null;
        var act = CreateActivity(sourceName: "ExportFormatterTests", tags: new Dictionary<string, object>());
        var resource = CreateResource();
        var formatter = CreateFormatter();

        // Act
        var json = formatter.FormatSingle(act, resource);

        // Assert
        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var resourceSpan = root.GetProperty("resourceSpan");
        var scopeSpan = resourceSpan.GetProperty("scopeSpan");
        var span = scopeSpan.GetProperty("span");
        span.TryGetProperty("attributes", out var attrsProp).Should().BeTrue();
        attrsProp.EnumerateObject().Should().BeEmpty();
    }

#region ExportFormatter FormatMany Truncation Tests

private class ListLogger<T> : ILogger<T>
{
    private readonly List<string> _logs;
    private readonly List<(LogLevel Level, Dictionary<string, object?> Fields)>? _entries;
    public ListLogger(List<string> logs, List<(LogLevel Level, Dictionary<string, object?> Fields)>? entries = null)
    {
        _logs = logs;
        _entries = entries;
    }
    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null!;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _logs.Add(formatter(state, exception));
        if (state is IEnumerable<KeyValuePair<string, object?>> fields)
            _entries?.Add((logLevel, fields.ToDictionary(field => field.Key, field => field.Value)));
    }
}

[DataTestMethod]
[DataRow("span", false)]
[DataRow("span", true)]
[DataRow("event", false)]
[DataRow("event", true)]
[DataRow("link", false)]
[DataRow("link", true)]
public void FormatMany_TruncatesCustomAttributeValues(string location, bool array)
{
    var payload = new string('x', 1280 * 1024);
    object value = array ? new[] { payload } : payload;
    var tags = new Dictionary<string, object> { ["small"] = 42 };
    var events = new List<ActivityEvent>();
    var links = new List<ActivityLink>();
    if (location == "span")
        tags["custom.payload"] = value;
    else if (location == "event")
        events.Add(new ActivityEvent("event", tags: new ActivityTagsCollection { ["custom.payload"] = value }));
    else
        links.Add(new ActivityLink(
            new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded),
            new ActivityTagsCollection { ["custom.payload"] = value }));
    using var activity = CreateActivity(tags: tags, events: events, links: links);
    var entries = new List<(LogLevel Level, Dictionary<string, object?> Fields)>();
    var formatter = new ExportFormatter(new ListLogger<ExportFormatter>(new List<string>(), entries));

    using var doc = JsonDocument.Parse(formatter.FormatMany(new[] { activity }, CreateResource()));
    var span = doc.RootElement.GetProperty("resourceSpans")[0].GetProperty("scopeSpans")[0].GetProperty("spans")[0];
    var attributes = location == "span"
        ? span.GetProperty("attributes")
        : span.GetProperty(location == "event" ? "events" : "links")[0].GetProperty("attributes");

    attributes.GetProperty("custom.payload").GetString().Should().Be("TRUNCATED");
    span.GetProperty("attributes").GetProperty("small").GetInt32().Should().Be(42);
    span.GetProperty("attributes").GetProperty("a365.span.truncated").GetBoolean().Should().BeTrue();
    Encoding.UTF8.GetByteCount(span.GetRawText()).Should().BeLessOrEqualTo(1280 * 1024);
    var report = entries.Should().ContainSingle(entry => entry.Level == LogLevel.Information).Which.Fields;
    report["Truncated"].Should().Be(true);
    report["TraceId"].Should().Be(activity.TraceId.ToHexString());
    report["SpanId"].Should().Be(activity.SpanId.ToHexString());
    report["TruncatedAttributes"].Should().Be(location == "span" ? "custom.payload" : $"{location}s[0].custom.payload");
    report["FinalSpanBytes"].Should().Be(Encoding.UTF8.GetByteCount(span.GetRawText()));
    ((int)report["OriginalSpanBytes"]!).Should().BeGreaterThan((int)report["FinalSpanBytes"]!);
    activity.GetTagItem("a365.span.truncated").Should().BeNull();
    if (location == "span")
        activity.GetTagItem("custom.payload").Should().BeSameAs(value);
}

[DataTestMethod]
[DataRow(false)]
[DataRow(true)]
public void FormatMany_ReportsUntruncatedSpanWithoutChangingValues(bool suppliedMarker)
{
    using var activity = CreateActivity(tags: new Dictionary<string, object>
    {
        ["custom.payload"] = new[] { "first", "second" },
        ["small"] = 42,
        ["a365.span.truncated"] = suppliedMarker
    });
    var entries = new List<(LogLevel Level, Dictionary<string, object?> Fields)>();
    var formatter = new ExportFormatter(new ListLogger<ExportFormatter>(new List<string>(), entries));

    using var doc = JsonDocument.Parse(formatter.FormatMany(new[] { activity }, CreateResource()));
    var span = doc.RootElement.GetProperty("resourceSpans")[0].GetProperty("scopeSpans")[0].GetProperty("spans")[0];
    var attributes = span.GetProperty("attributes");

    attributes.GetProperty("a365.span.truncated").GetBoolean().Should().BeFalse();
    attributes.GetProperty("custom.payload").EnumerateArray().Select(item => item.GetString()).Should().Equal("first", "second");
    attributes.GetProperty("small").GetInt32().Should().Be(42);
    var report = entries.Should().ContainSingle(entry => entry.Level == LogLevel.Information).Which.Fields;
    report["Truncated"].Should().Be(false);
    report["TruncatedAttributes"].Should().Be(string.Empty);
    report["OriginalSpanBytes"].Should().Be(report["FinalSpanBytes"]);
    activity.GetTagItem("a365.span.truncated").Should().Be(suppliedMarker);
}

[TestMethod]
public void FormatMany_TruncatesNumericArray()
{
    using var activity = CreateActivity(tags: new Dictionary<string, object>
    {
        ["custom.numbers"] = Enumerable.Repeat(int.MaxValue, 128 * 1024).ToArray()
    });

    using var doc = JsonDocument.Parse(CreateFormatter().FormatMany(new[] { activity }, CreateResource()));
    var span = doc.RootElement.GetProperty("resourceSpans")[0].GetProperty("scopeSpans")[0].GetProperty("spans")[0];

    span.GetProperty("attributes").GetProperty("custom.numbers").GetString().Should().Be("TRUNCATED");
    span.GetProperty("attributes").GetProperty("a365.span.truncated").GetBoolean().Should().BeTrue();
    Encoding.UTF8.GetByteCount(span.GetRawText()).Should().BeLessOrEqualTo(1280 * 1024);
}

[TestMethod]
public void FormatMany_TruncatesBySerializedSize()
{
    using var activity = CreateActivity(tags: new Dictionary<string, object>
    {
        ["escaped"] = new string('\n', 650 * 1024),
        ["plain"] = new string('x', 700 * 1024)
    });

    using var doc = JsonDocument.Parse(CreateFormatter().FormatMany(new[] { activity }, CreateResource()));
    var span = doc.RootElement.GetProperty("resourceSpans")[0].GetProperty("scopeSpans")[0].GetProperty("spans")[0];

    span.GetProperty("attributes").GetProperty("escaped").GetString().Should().Be("TRUNCATED");
    span.GetProperty("attributes").GetProperty("plain").GetString().Should().HaveLength(700 * 1024);
    Encoding.UTF8.GetByteCount(span.GetRawText()).Should().BeLessOrEqualTo(1280 * 1024);
}

[TestMethod]
public void FormatMany_ReportsWhenNonAttributeDataStillExceedsLimit()
{
    using var activity = CreateActivity(
        displayName: new string('x', 1280 * 1024),
        tags: new Dictionary<string, object> { ["small"] = "keep" });
    var entries = new List<(LogLevel Level, Dictionary<string, object?> Fields)>();
    var formatter = new ExportFormatter(new ListLogger<ExportFormatter>(new List<string>(), entries));

    using var doc = JsonDocument.Parse(formatter.FormatMany(new[] { activity }, CreateResource()));
    var span = doc.RootElement.GetProperty("resourceSpans")[0].GetProperty("scopeSpans")[0].GetProperty("spans")[0];

    span.GetProperty("attributes").GetProperty("small").GetString().Should().Be("keep");
    span.GetProperty("attributes").GetProperty("a365.span.truncated").GetBoolean().Should().BeFalse();
    var warning = entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning).Which.Fields;
    ((int)warning["FinalSpanBytes"]!).Should().BeGreaterThan(1280 * 1024);
    entries.Should().ContainSingle(entry => entry.Level == LogLevel.Information)
        .Which.Fields["Truncated"].Should().Be(false);
}

[DataTestMethod]
[DataRow(1024)]
[DataRow(300 * 1024)]
[DataRow(1280 * 1024 - 1024)]
public void FormatMany_DoesNothing_WhenUnderLimit(int payloadSize)
{
    // Arrange
    using var activity = CreateActivity("tenant-1", "agent-1");
    var arguments = new string('a', payloadSize);
    activity.SetTag("gen_ai.tool.call.arguments", arguments);
    var resource = ResourceBuilder.CreateEmpty().Build();
    var logs = new List<string>();
    var formatter = new ExportFormatter(new ListLogger<ExportFormatter>(logs));

    // Act
    var json = formatter.FormatMany(new[] { activity }, resource);

    // Assert
    var doc = JsonDocument.Parse(json);
    var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
    var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
    var span = scopeSpans[0].GetProperty("spans")[0];
    span.GetProperty("attributes").GetProperty("gen_ai.tool.call.arguments").GetString().Should().Be(arguments);
    logs.Should().NotContain(l => l.Contains("Truncated"));
}

[TestMethod]
public void FormatMany_TruncatesSingleLargeKey()
{
    // Arrange
    using var activity = CreateActivity("tenant-1", "agent-2");
    activity.SetTag("gen_ai.tool.call.arguments", new string('b', 1280 * 1024));
    var resource = ResourceBuilder.CreateEmpty().Build();
    var logs = new List<string>();
    var formatter = new ExportFormatter(new ListLogger<ExportFormatter>(logs));

    // Act
    var json = formatter.FormatMany(new[] { activity }, resource);

    // Assert
    var doc = JsonDocument.Parse(json);
    var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
    var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
    var span = scopeSpans[0].GetProperty("spans")[0];
    span.GetProperty("attributes").GetProperty("gen_ai.tool.call.arguments").GetString().Should().Be("TRUNCATED");
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.tool.call.arguments' size = "));
    logs.Should().Contain(l => l.Contains("Truncated 'gen_ai.tool.call.arguments'"));
}

[TestMethod]
public void FormatMany_TruncatesMultipleKeys_LargestFirst()
{
    // Arrange
    using var activity = CreateActivity("tenant-1", "agent-1");
    activity.SetTag("gen_ai.tool.call.arguments", new string('c', 900 * 1024));
    var result = new string('d', 450 * 1024);
    activity.SetTag("gen_ai.tool.call.result", result);
    var resource = ResourceBuilder.CreateEmpty().Build();
    var logs = new List<string>();
    var formatter = new ExportFormatter(new ListLogger<ExportFormatter>(logs));

    // Act
    var json = formatter.FormatMany(new[] { activity }, resource);

    // Assert
    var doc = JsonDocument.Parse(json);
    var resourceSpans = doc.RootElement.GetProperty("resourceSpans");
    var scopeSpans = resourceSpans[0].GetProperty("scopeSpans");
    var span = scopeSpans[0].GetProperty("spans")[0];
    var attr = span.GetProperty("attributes");
    attr.GetProperty("gen_ai.tool.call.arguments").GetString().Should().Be("TRUNCATED");
    attr.GetProperty("gen_ai.tool.call.result").GetString().Should().Be(result);
    logs.Should().Contain(l => l.Contains("Truncated 'gen_ai.tool.call.arguments'"));
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.tool.call.arguments' size = "));
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.tool.call.result' size = "));
}

[TestMethod]
public void FormatMany_LogsAllKeySizes()
{
    // Arrange
    using var activity = CreateActivity("tenant-1", "agent-1");
    activity.SetTag("gen_ai.tool.call.arguments", new string('x', 600 * 1024));
    activity.SetTag("gen_ai.tool.call.result", new string('y', 500 * 1024));
    activity.SetTag("gen_ai.input.messages", new string('z', 300 * 1024));
    activity.SetTag("gen_ai.agent.invocation_input", new string('z', 0));
    activity.SetTag("gen_ai.agent.invocation_output", new string('z', 0));
    activity.SetTag("gen_ai.output.messages", new string('z', 0));
    var resource = ResourceBuilder.CreateEmpty().Build();
    var logs = new List<string>();
    var formatter = new ExportFormatter(new ListLogger<ExportFormatter>(logs));

    // Act
    formatter.FormatMany(new[] { activity }, resource);

    // Assert
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.tool.call.arguments' size = 600"));
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.tool.call.result' size = 500"));
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.input.messages' size = 300"));
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.agent.invocation_input' size = 0"));
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.agent.invocation_output' size = 0"));
    logs.Should().Contain(l => l.Contains("Key 'gen_ai.output.messages' size = 0"));
}

#endregion
}
