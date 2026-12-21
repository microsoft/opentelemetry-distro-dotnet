// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;

namespace Microsoft.Agents.A365.Observability.Runtime.Tracing.Contracts
{
    /// <summary>
    /// Configures an Agent365 custom span.
    /// </summary>
    public sealed class CustomSpanDetails
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CustomSpanDetails"/> class.
        /// </summary>
        /// <param name="operationName">The user-provided span name, without the SDK's custom-operation prefix.</param>
        /// <param name="enrichWithBaggage">Whether to copy contextual baggage attributes onto this custom span.</param>
        /// <exception cref="ArgumentException">The operation name is null, empty, or whitespace.</exception>
        public CustomSpanDetails(string operationName, bool enrichWithBaggage = true)
        {
            if (string.IsNullOrWhiteSpace(operationName))
            {
                throw new ArgumentException("A custom span operation name is required.", nameof(operationName));
            }

            OperationName = operationName;
            EnrichWithBaggage = enrichWithBaggage;
        }

        /// <summary>
        /// Gets the user-provided operation name, preserved as the span name.
        /// </summary>
        public string OperationName { get; }

        /// <summary>
        /// Gets whether to enrich this custom span with baggage. Defaults to <c>true</c>.
        /// Disabling enrichment does not affect other spans or remove the identity requirements for export.
        /// </summary>
        public bool EnrichWithBaggage { get; }
    }
}
