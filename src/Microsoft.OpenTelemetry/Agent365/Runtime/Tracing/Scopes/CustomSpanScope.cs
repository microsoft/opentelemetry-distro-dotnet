// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Microsoft.Agents.A365.Observability.Runtime.Tracing.Contracts;

namespace Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes
{
    /// <summary>
    /// Provides a tracing scope for application-defined operations exported to Agent365.
    /// </summary>
    public sealed class CustomSpanScope : OpenTelemetryScope
    {
        /// <summary>
        /// Creates and starts a custom span without changing the user-provided operation name.
        /// </summary>
        /// <param name="details">The custom operation name and per-span baggage enrichment setting.</param>
        /// <param name="agentDetails">Optional explicit agent and tenant identity; overrides corresponding baggage attributes.</param>
        /// <param name="request">Optional explicit request context; overrides corresponding baggage attributes.</param>
        /// <param name="spanDetails">Optional parent context, timing, kind, and links. The default kind is Internal.</param>
        /// <returns>A scope that ends the span when disposed.</returns>
        /// <remarks>
        /// Export requires a tenant ID and an agent ID or agent platform ID.
        /// When baggage enrichment is disabled, supply the required identity explicitly.
        /// Custom spans do not emit GenAI operation-duration metrics.
        /// </remarks>
        public static CustomSpanScope Start(
            CustomSpanDetails details,
            AgentDetails? agentDetails = null,
            Request? request = null,
            SpanDetails? spanDetails = null) => new CustomSpanScope(details, agentDetails, request, spanDetails);

        private CustomSpanScope(CustomSpanDetails details, AgentDetails? agentDetails, Request? request, SpanDetails? spanDetails)
            : base(details, agentDetails, request, spanDetails)
        {
        }
    }
}
