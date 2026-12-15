// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using FluentAssertions;
using System.Diagnostics;
using Microsoft.Agents.A365.Observability.Hosting.Middleware;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Processors;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes;
using Microsoft.Agents.Builder;
using Microsoft.Agents.Core.Models;
using Moq;
using global::OpenTelemetry;
using global::OpenTelemetry.Trace;

namespace Microsoft.Agents.A365.Observability.Hosting.Tests.Middleware;

[TestClass]
public class BaggageTurnMiddlewareTests
{
    [TestMethod]
    public async Task OnTurnAsync_SetsOpenTelemetryBaggage()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var turnContext = CreateTurnContext();

        string? capturedTenantId = null;
        string? capturedCallerId = null;

        NextDelegate next = (ct) =>
        {
            capturedTenantId = Baggage.Current.GetBaggage(OpenTelemetryConstants.TenantIdKey);
            capturedCallerId = Baggage.Current.GetBaggage(OpenTelemetryConstants.UserIdKey);
            return Task.CompletedTask;
        };

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert
        capturedTenantId.Should().Be("tenant-123");
        capturedCallerId.Should().Be("caller-aad");
    }

    [TestMethod]
    public async Task OnTurnAsync_SkipsBaggageForContinueConversation()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var turnContext = CreateTurnContext(
            activityType: ActivityTypes.Event,
            activityName: ActivityEventNames.ContinueConversation);

        bool logicCalled = false;
        string? capturedCallerId = null;

        NextDelegate next = (ct) =>
        {
            logicCalled = true;
            capturedCallerId = Baggage.Current.GetBaggage(OpenTelemetryConstants.UserIdKey);
            return Task.CompletedTask;
        };

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert
        logicCalled.Should().BeTrue();
        // Baggage should NOT be set because the middleware skipped it
        capturedCallerId.Should().BeNull();
    }

    [TestMethod]
    public async Task OnTurnAsync_CallsNextDelegate()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var turnContext = CreateTurnContext();

        bool nextCalled = false;
        NextDelegate next = (ct) =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        };

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert
        nextCalled.Should().BeTrue();
    }

    [TestMethod]
    public async Task OnTurnAsync_RestoresBaggageAfterNext()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var turnContext = CreateTurnContext();

        string? baggageBeforeMiddleware = Baggage.Current.GetBaggage(OpenTelemetryConstants.TenantIdKey);

        NextDelegate next = (ct) => Task.CompletedTask;

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert – the baggage scope should be disposed after OnTurnAsync returns
        string? baggageAfterMiddleware = Baggage.Current.GetBaggage(OpenTelemetryConstants.TenantIdKey);
        baggageAfterMiddleware.Should().Be(baggageBeforeMiddleware);
    }

    [TestMethod]
    public async Task OnTurnAsync_ExtractsProductContextFromChannelData()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var channelData = new System.Text.Json.Nodes.JsonObject
        {
            ["productContext"] = "copilot-m365",
        };
        var turnContext = CreateTurnContext(channelData: channelData);

        string? capturedChannelLink = null;

        NextDelegate next = (ct) =>
        {
            capturedChannelLink = Baggage.Current.GetBaggage(OpenTelemetryConstants.ChannelLinkKey);
            return Task.CompletedTask;
        };

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert
        capturedChannelLink.Should().Be("copilot-m365");
    }

    [TestMethod]
    public async Task OnTurnAsync_SubChannelTakesPrecedenceOverProductContext()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var channelData = new System.Text.Json.Nodes.JsonObject
        {
            ["productContext"] = "copilot-m365",
        };
        var turnContext = CreateTurnContext(subChannel: "explicit-subchannel", channelData: channelData);

        string? capturedChannelLink = null;

        NextDelegate next = (ct) =>
        {
            capturedChannelLink = Baggage.Current.GetBaggage(OpenTelemetryConstants.ChannelLinkKey);
            return Task.CompletedTask;
        };

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert
        capturedChannelLink.Should().Be("explicit-subchannel");
    }

    [TestMethod]
    public async Task OnTurnAsync_ExtractsProductContextFromJsonStringChannelData()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var channelData = "{\"productContext\": \"copilot-teams\"}";
        var turnContext = CreateTurnContext(channelData: channelData);

        string? capturedChannelLink = null;

        NextDelegate next = (ct) =>
        {
            capturedChannelLink = Baggage.Current.GetBaggage(OpenTelemetryConstants.ChannelLinkKey);
            return Task.CompletedTask;
        };

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert
        capturedChannelLink.Should().Be("copilot-teams");
    }

    [TestMethod]
    public async Task OnTurnAsync_HandlesInvalidJsonChannelDataGracefully()
    {
        // Arrange
        var middleware = new BaggageTurnMiddleware();
        var channelData = "not-valid-json";
        var turnContext = CreateTurnContext(channelData: channelData);

        string? capturedChannelLink = null;

        NextDelegate next = (ct) =>
        {
            capturedChannelLink = Baggage.Current.GetBaggage(OpenTelemetryConstants.ChannelLinkKey);
            return Task.CompletedTask;
        };

        // Act
        await middleware.OnTurnAsync(turnContext, next);

        // Assert – should not throw and channel link should be null
        capturedChannelLink.Should().BeNull();
    }

    [TestMethod]
    [DataRow(null, null, "caller-aad")]
    [DataRow(RoleTypes.User, null, "caller-aad")]
    [DataRow(RoleTypes.AgenticUser, "agent-user-id", null)]
    [DataRow(null, "agent-user-id", null)]
    public async Task OnTurnAsync_DownstreamGenAiSpansOnlyReceiveHumanUserId(
        string? role, string? agenticUserId, string? expectedUserId)
    {
        const string sourceName = "Experimental.Microsoft.Agents.AI.IdentityTest";
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(sourceName)
            .AddProcessor(new ActivityProcessor())
            .Build();
        using var source = new ActivitySource(sourceName);
        var context = CreateTurnContext(from: new ChannelAccount
        {
            Id = "caller-id",
            Name = "Caller",
            AadObjectId = "caller-aad",
            Role = role,
            AgenticUserId = agenticUserId,
        });
        var previousUserId = Baggage.Current.GetBaggage(OpenTelemetryConstants.UserIdKey);

        await new BaggageTurnMiddleware().OnTurnAsync(context, _ =>
        {
            Baggage.Current.GetBaggage(OpenTelemetryConstants.UserIdKey).Should().Be(expectedUserId);
            using var span = source.StartActivity("chat", ActivityKind.Client, default(ActivityContext),
                tags: new[] { new KeyValuePair<string, object?>(OpenTelemetryConstants.GenAiOperationNameKey, "chat") });
            span.Should().NotBeNull();
            span!.GetTagItem(OpenTelemetryConstants.UserIdKey).Should().Be(expectedUserId);
            span.GetTagItem(OpenTelemetryConstants.GenAiAgentIdKey).Should().Be("agent-id");
            return Task.CompletedTask;
        });

        Baggage.Current.GetBaggage(OpenTelemetryConstants.UserIdKey).Should().Be(previousUserId);
    }

    private static ITurnContext CreateTurnContext(
        string activityType = "message",
        string? activityName = null,
        string? subChannel = null,
        object? channelData = null,
        ChannelAccount? from = null)
    {
        var mockActivity = new Mock<IActivity>();
        mockActivity.Setup(a => a.Type).Returns(activityType);
        if (activityName != null)
        {
            mockActivity.Setup(a => a.Name).Returns(activityName);
        }
        mockActivity.Setup(a => a.Text).Returns("Hello");
        mockActivity.Setup(a => a.From).Returns(from ?? new ChannelAccount
        {
            Id = "caller-id",
            Name = "Caller",
            AadObjectId = "caller-aad",
        });
        mockActivity.Setup(a => a.Recipient).Returns(new ChannelAccount
        {
            Id = "agent-id",
            Name = "Agent",
            TenantId = "tenant-123",
            Role = "user",
        });
        mockActivity.Setup(a => a.Conversation).Returns(new ConversationAccount { Id = "conv-id" });
        mockActivity.Setup(a => a.ServiceUrl).Returns("https://example.com");
        var channelId = new ChannelId("test-channel");
        if (subChannel != null)
        {
            channelId.SubChannel = subChannel;
        }
        mockActivity.Setup(a => a.ChannelId).Returns(channelId);
        if (channelData != null)
        {
            mockActivity.Setup(a => a.ChannelData).Returns(channelData);
        }

        var mockTurnContext = new Mock<ITurnContext>();
        mockTurnContext.Setup(tc => tc.Activity).Returns(mockActivity.Object);

        return mockTurnContext.Object;
    }
}
