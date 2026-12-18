// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Diagnostics;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Agents.A365.Observability.Hosting.Extensions;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Contracts;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes;
using Microsoft.Agents.Builder;
using Microsoft.Agents.Core.Models;
using Microsoft.Agents.Core.Serialization;
using Moq;

namespace Microsoft.Agents.A365.Observability.Hosting.Tests.Extensions;

[TestClass]
public class TurnContextExtensionsTests
{
    [TestMethod]
    [DataRow(null, null, null, true)]
    [DataRow("", null, null, true)]
    [DataRow(RoleTypes.User, null, null, true)]
    [DataRow("USER", null, null, true)]
    [DataRow(RoleTypes.Agent, null, null, false)]
    [DataRow(RoleTypes.Skill, null, null, false)]
    [DataRow(RoleTypes.AgenticIdentity, null, null, false)]
    [DataRow(RoleTypes.AgenticUser, null, null, false)]
    [DataRow("bot", null, null, false)]
    [DataRow("unknown", null, null, false)]
    [DataRow(null, "agent-user-id", null, false)]
    [DataRow(null, null, "agent-app-id", false)]
    [DataRow(RoleTypes.User, "agent-user-id", null, false)]
    [DataRow(RoleTypes.User, null, "agent-app-id", false)]
    public void GetCallerBaggagePairs_OnlyIncludesHumanSender(
        string? role, string? agenticUserId, string? agenticAppId, bool isHuman)
    {
        var turnContext = CreateTurnContext(role, agenticUserId, agenticAppId);

        var pairs = turnContext.GetCallerBaggagePairs().ToDictionary(p => p.Key, p => p.Value);

        if (isHuman)
        {
            pairs[OpenTelemetryConstants.UserIdKey].Should().Be("11111111-1111-1111-1111-111111111111");
            pairs[OpenTelemetryConstants.UserNameKey].Should().Be("Sender");
        }
        else
        {
            pairs.Should().NotContainKey(OpenTelemetryConstants.UserIdKey);
            pairs.Should().NotContainKey(OpenTelemetryConstants.UserNameKey);
        }
    }

    [TestMethod]
    [DataRow(null, true)]
    [DataRow(RoleTypes.User, true)]
    [DataRow(RoleTypes.AgenticUser, false)]
    public void SetCallerTags_OnlyIncludesHumanSender(string? role, bool isHuman)
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OpenTelemetryConstants.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        using var scope = InvokeAgentScope.Start(
            new Request(),
            new InvokeAgentScopeDetails(endpoint: null),
            new AgentDetails("target-agent"));

        scope.SetCallerTags(CreateTurnContext(role));

        var activity = System.Diagnostics.Activity.Current;
        activity.Should().NotBeNull();
        activity!.GetTagItem(OpenTelemetryConstants.UserIdKey).Should()
            .Be(isHuman ? "11111111-1111-1111-1111-111111111111" : null);
        activity.GetTagItem(OpenTelemetryConstants.UserNameKey).Should().Be(isHuman ? "Sender" : null);
    }

    private static ITurnContext CreateTurnContext(
        string? role, string? agenticUserId = null, string? agenticAppId = null)
    {
        var json = JsonSerializer.Serialize(new
        {
            type = "message",
            channelId = "msteams",
            from = new
            {
                id = "29:channel-specific-id",
                name = "Sender",
                aadObjectId = "11111111-1111-1111-1111-111111111111",
                role,
                agenticUserId,
                agenticAppId,
            },
            recipient = new { id = "target-agent", role = RoleTypes.AgenticUser },
        }, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        });
        var activity = ProtocolJsonSerializer.ToObject<IActivity>(json);
        var context = new Mock<ITurnContext>();
        context.Setup(c => c.Activity).Returns(activity!);
        return context.Object;
    }
}
