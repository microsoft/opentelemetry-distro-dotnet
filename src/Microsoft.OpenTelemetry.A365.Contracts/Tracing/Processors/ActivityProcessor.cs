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
    /// Processes activity telemetry data by adding contextual baggage information.
    /// </summary>
    public sealed class ActivityProcessor : BaseProcessor<Activity>
    {
        private const string StartBaggageKey = "Microsoft.Agents.A365.ActivityProcessor.StartBaggage";

        private static readonly string[] AttributeKeys = new[]
        {
            OpenTelemetryConstants.GenAiAgentIdKey,
            OpenTelemetryConstants.GenAiAgentNameKey,
            OpenTelemetryConstants.GenAiAgentDescriptionKey,
            OpenTelemetryConstants.GenAiAgentVersionKey,
            OpenTelemetryConstants.AgentEmailKey,
            OpenTelemetryConstants.AgentBlueprintIdKey,
            OpenTelemetryConstants.AgentAUIDKey,
            OpenTelemetryConstants.AgentPlatformIdKey,
            OpenTelemetryConstants.TenantIdKey,
            OpenTelemetryConstants.GenAiConversationIdKey,
            OpenTelemetryConstants.GenAiConversationItemLinkKey,
            OpenTelemetryConstants.GenAiInputMessagesKey,
            OpenTelemetryConstants.GenAiOutputMessagesKey,
            OpenTelemetryConstants.GenAiToolCallResultKey,
            OpenTelemetryConstants.GenAiToolNameKey,
            OpenTelemetryConstants.GenAiToolCallIdKey,
            OpenTelemetryConstants.GenAiToolDescriptionKey,
            OpenTelemetryConstants.GenAiToolArgumentsKey,
            OpenTelemetryConstants.GenAiToolTypeKey,
            OpenTelemetryConstants.GenAiProviderNameKey,
            OpenTelemetryConstants.SessionIdKey,
            OpenTelemetryConstants.SessionDescriptionKey,
            OpenTelemetryConstants.ChannelNameKey,
            OpenTelemetryConstants.ChannelLinkKey,
            OpenTelemetryConstants.UserIdKey,
            OpenTelemetryConstants.UserNameKey,
            OpenTelemetryConstants.UserEmailKey,
            OpenTelemetryConstants.CallerClientIpKey,
            OpenTelemetryConstants.ServiceNameKey,
        };

        private static readonly string[] InvokeAgentAttributeKeys = new[]
        {
            OpenTelemetryConstants.ServerAddressKey,
            OpenTelemetryConstants.ServerPortKey,
        };

        /// <summary>
        /// Called when an activity starts, adds tags for attributes listed in AttributeKeys,
        /// plus any custom baggage keys (set via <c>BaggageBuilder.CustomAttribute</c>) that are
        /// recorded in the <c>_internal.custom_keys</c> baggage entry. Any span with an
        /// allowlisted <c>gen_ai.operation.name</c> tag is processed; all other activities pass
        /// through unmodified. For instrumentation that sets the operation after starting the
        /// activity, baggage is captured here and applied at end. Tags already set directly
        /// on the span take precedence over baggage.
        /// </summary>
        /// <param name="activity">The activity that is starting.</param>
        public override void OnStart(Activity activity)
        {
            if (!HasGenAiOperation(activity))
            {
                // Frameworks can add operation tags after StartActivity returns. Preserve
                // the originating context rather than reading another tenant's baggage at end.
                activity.SetCustomProperty(StartBaggageKey, Baggage.Current);
                base.OnStart(activity);
                return;
            }

            ApplyBaggage(activity, Baggage.Current);
            base.OnStart(activity);
        }

        /// <summary>
        /// Applies the start-time baggage to spans identified as GenAI after activity start.
        /// Activities that never acquire an eligible operation remain unmodified.
        /// </summary>
        /// <param name="activity">The activity that is ending.</param>
        public override void OnEnd(Activity activity)
        {
            if (activity.GetCustomProperty(StartBaggageKey) is Baggage baggage)
            {
                activity.SetCustomProperty(StartBaggageKey, null);
                if (HasGenAiOperation(activity))
                {
                    ApplyBaggage(activity, baggage);
                }
            }

            base.OnEnd(activity);
        }

        private static bool HasGenAiOperation(Activity activity)
        {
            var operationName = activity.GetTagItem(OpenTelemetryConstants.GenAiOperationNameKey) as string;
            return !string.IsNullOrEmpty(operationName) &&
                OpenTelemetryConstants.GenAiOperationNames.Contains(operationName!);
        }

        private static void ApplyBaggage(Activity activity, Baggage baggage)
        {
            // Set telemetry SDK attributes
            activity.CoalesceTag(OpenTelemetryConstants.TelemetrySdkNameKey, OpenTelemetryConstants.TelemetrySdkNameValue);
            activity.CoalesceTag(OpenTelemetryConstants.TelemetrySdkLanguageKey, OpenTelemetryConstants.TelemetrySdkLanguageValue);
            activity.CoalesceTag(OpenTelemetryConstants.TelemetrySdkVersionKey, OpenTelemetryConstants.TelemetrySdkVersionValue);

            foreach (var key in AttributeKeys)
            {
                activity.CoalesceTag(key, baggage.GetBaggage(key));
            }

            if (activity.OperationName == OpenTelemetryConstants.InvokeAgentOperationName ||
                (activity.DisplayName != null && activity.DisplayName.StartsWith(OpenTelemetryConstants.InvokeAgentOperationName)))
            {
                foreach (var key in InvokeAgentAttributeKeys)
                {
                    activity.CoalesceTag(key, baggage.GetBaggage(key));
                }
            }

            // Coalesce any user-defined custom baggage keys onto every GenAI span.
            var customKeys = baggage.GetBaggage(OpenTelemetryConstants.CustomBaggageKeysKey);
            if (!string.IsNullOrEmpty(customKeys))
            {
                foreach (var key in customKeys!.Split(','))
                {
                    var trimmedKey = key.Trim();
                    if (trimmedKey.Length > 0 &&
                        !string.Equals(trimmedKey, OpenTelemetryConstants.CustomBaggageKeysKey, StringComparison.Ordinal))
                    {
                        activity.CoalesceTag(trimmedKey, baggage.GetBaggage(trimmedKey));
                    }
                }
            }
        }
    }
}
