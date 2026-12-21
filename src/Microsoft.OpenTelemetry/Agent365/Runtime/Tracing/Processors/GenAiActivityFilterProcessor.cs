// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Microsoft.Agents.A365.Observability.Runtime.Tracing.Processors
{
    using Microsoft.Agents.A365.Observability.Runtime.Common;
    using Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes;
    using global::OpenTelemetry;
    using System;
    using System.Diagnostics;

    /// <summary>
    /// A composite processor that forwards recognized GenAI spans and explicitly marked
    /// Agent365 custom spans to the wrapped inner processor. Other activities are dropped.
    /// </summary>
    /// <remarks>
    /// This processor is designed to wrap a <see cref="BatchActivityExportProcessor"/> or
    /// <see cref="BatchActivityExportProcessorAsync"/> so that the exporter only receives
    /// supported Agent365 spans.
    /// </remarks>
    public sealed class GenAiActivityFilterProcessor : BaseProcessor<Activity>
    {
        private readonly BaseProcessor<Activity> _inner;

        /// <summary>
        /// Initializes a new instance of the <see cref="GenAiActivityFilterProcessor"/> class.
        /// </summary>
        /// <param name="inner">The inner processor that receives only supported Agent365 activities.</param>
        public GenAiActivityFilterProcessor(BaseProcessor<Activity> inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        /// <inheritdoc/>
        public override void OnEnd(Activity data)
        {
            if (IsSupportedActivity(data))
            {
                _inner.OnEnd(data);
            }
        }

        /// <inheritdoc/>
        protected override bool OnForceFlush(int timeoutMilliseconds)
        {
            return _inner.ForceFlush(timeoutMilliseconds);
        }

        /// <inheritdoc/>
        protected override bool OnShutdown(int timeoutMilliseconds)
        {
            return _inner.Shutdown(timeoutMilliseconds);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private static bool IsSupportedActivity(Activity activity)
        {
            if (activity.IsAgent365CustomSpan())
            {
                return true;
            }

            var operationName = activity.GetTagItem(OpenTelemetryConstants.GenAiOperationNameKey) as string;
            if (string.IsNullOrEmpty(operationName))
            {
                // Fall back to baggage
                operationName = activity.GetBaggageItem(OpenTelemetryConstants.GenAiOperationNameKey);
            }

            return !string.IsNullOrEmpty(operationName) && OpenTelemetryConstants.GenAiOperationNames.Contains(operationName!);
        }
    }
}
