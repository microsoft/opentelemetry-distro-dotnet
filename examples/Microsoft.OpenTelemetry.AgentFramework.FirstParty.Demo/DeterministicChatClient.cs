// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Microsoft.Extensions.AI;

namespace Microsoft.OpenTelemetry.AgentFramework.FirstParty.Demo;

internal sealed class DeterministicChatClient : IChatClient
{
    public const string Weather = "Seattle: 15 C, cloudy.";

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var toolResult = messages.SelectMany(message => message.Contents)
            .OfType<FunctionResultContent>().LastOrDefault();
        var reply = toolResult == null
            ? new ChatMessage(ChatRole.Assistant,
                [new FunctionCallContent("weather-call", "GetWeather",
                    new Dictionary<string, object?> { ["location"] = "Seattle" })])
            : new ChatMessage(ChatRole.Assistant, toolResult.Result?.ToString());

        return Task.FromResult(new ChatResponse(reply)
        {
            ModelId = "deterministic-local-model",
            ResponseId = Guid.NewGuid().ToString("N"),
            FinishReason = toolResult == null ? ChatFinishReason.ToolCalls : ChatFinishReason.Stop,
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This sample exercises non-streaming Agent Framework runs.");

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceKey != null ? null
            : serviceType == typeof(ChatClientMetadata)
                ? new ChatClientMetadata("local-smoke", defaultModelId: "deterministic-local-model")
                : serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }
}
