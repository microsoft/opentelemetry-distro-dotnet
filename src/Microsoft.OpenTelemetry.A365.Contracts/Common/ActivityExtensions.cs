// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Diagnostics;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Scopes;

namespace Microsoft.Agents.A365.Observability.Runtime.Common
{
    /// <summary>
    /// Extension methods for Activity.
    /// </summary>
    public static class ActivityExtensions
    {
        /// <summary>
        /// Determines whether an activity is an explicitly marked Agent365 custom span.
        /// </summary>
        /// <param name="activity">The activity to inspect.</param>
        /// <returns>Whether the activity has the Agent365 source and a valid custom-operation attribute.</returns>
        public static bool IsAgent365CustomSpan(this Activity activity)
        {
            var operationName = activity.GetTagItem(OpenTelemetryConstants.CustomOperationNameKey) as string;
            return activity.Source.Name == OpenTelemetryConstants.SourceName
                && operationName != null
                && operationName.StartsWith(OpenTelemetryConstants.CustomOperationNamePrefix, StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(operationName.Substring(OpenTelemetryConstants.CustomOperationNamePrefix.Length));
        }

        /// <summary>
        /// Gets the value of a tag (takes precedence) or baggage item from the activity.
        /// </summary>
        public static string? GetAttributeOrBaggage(this Activity activity, string key)
        {
            var tagValue = activity.GetTagItem(key);
            if (tagValue != null)
            {
                return tagValue.ToString();
            }

            var baggageValue = activity.GetBaggageItem(key);
            return string.IsNullOrEmpty(baggageValue) ? null : baggageValue;
        }

        /// <summary>
        /// Sets a tag on the activity only if it does not already exist.
        /// </summary>
        public static void CoalesceTag(this Activity activity, string key, params string?[] values)
        {
            var tagValue = activity.GetTagItem(key);
            if (tagValue == null)
            {
                foreach (var value in values)
                {
                    if (!string.IsNullOrEmpty(value))
                    {
                        activity.SetTag(key, value);
                        break;
                    }
                }
            }
        }
    }
}
