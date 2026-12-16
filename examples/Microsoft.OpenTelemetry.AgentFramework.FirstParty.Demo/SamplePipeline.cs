// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Microsoft.Agent365.OpenTelemetry.CustomExporter;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Exporters;
using Microsoft.Agents.A365.Observability.Runtime.Tracing.Processors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace Microsoft.OpenTelemetry.AgentFramework.FirstParty.Demo;

internal static class SamplePipeline
{
    public const string LocalTestToken = "local-intercepted-test-not-a-credential";
    public const string NoiseSource = "FirstPartyDemo.NonGenAi";
    public const string LocalSourceAppId = "local-agentframework-smoke";
    public static readonly Guid LocalTenantId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    public static ServiceCollection CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddSimpleConsole(options => options.SingleLine = true));
        services.AddOpenTelemetry()
            .UseMicrosoftOpenTelemetry(options =>
            {
                options.Exporters = ExportTarget.Agent365;
                options.Instrumentation.EnableMetrics = false;
                options.Instrumentation.EnableLogging = false;
                options.Agent365.DisableOfflineStorage = true;
                options.Agent365.ScheduledDelayMilliseconds = 60_000;
                options.Agent365.MaxExportBatchSize = 64;
            })
            .WithTracing(tracing => tracing.AddSource(NoiseSource));
        return services;
    }

    public static void VerifyProductionRegistration()
    {
        var services = CreateServices();
        services.AddCustomAgent365Exporter(options =>
        {
            options.SourceAppId = LocalSourceAppId;
            options.TokenResolver = (_, _) =>
                throw new InvalidOperationException("Registration verification must not attempt live export.");
        });
        using var provider = services.BuildServiceProvider();
        _ = provider.GetRequiredService<TracerProvider>();
        var options = provider.GetRequiredService<CustomExporterOptions>();
        SmokeChecks.Require(
            provider.GetRequiredService<CustomAgent365ExporterMarker>() == CustomAgent365ExporterMarker.Instance,
            "The 1P marker must suppress the built-in exporter.");
        SmokeChecks.Require(options.DisableOfflineStorage && options.MaxExportBatchSize == 64,
            "Production registration must inherit the distro's shared settings.");
        Console.WriteLine("PASS: public AddCustomAgent365Exporter registration and shared options.");
    }

    public static ServiceProvider CreateCapture(
        HttpClient httpClient, ConcurrentTenantCapture tenants)
    {
        var services = CreateServices();
        services.AddSingleton(CustomAgent365ExporterMarker.Instance);
        services.AddOpenTelemetry().WithTracing(tracing => tracing.AddProcessor(sp =>
        {
            var exporter = new Agent365ShimExporter(
                new CustomExporterOptions
                {
                    SourceAppId = LocalSourceAppId,
                    Environment = Agent365Environment.PreProduction,
                    DisableOfflineStorage = true,
                    TokenResolver = (tenantId, ct) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        tenants.Values.Enqueue(tenantId);
                        return Task.FromResult<string?>(LocalTestToken);
                    },
                },
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<Agent365ShimExporter>(),
                httpClient);
            return new GenAiActivityFilterProcessor(
                new BatchActivityExportProcessor(exporter, scheduledDelayMilliseconds: 60_000));
        }));
        return services.BuildServiceProvider();
    }

    public static ServiceProvider CreateLive(Guid tenantId, string sourceAppId, Agent365Environment environment)
    {
        var services = CreateServices();
        services.AddLogging(logging => logging.AddFilter(
            "Microsoft.Agent365.OpenTelemetry.CustomExporter", LogLevel.Debug));
        services.AddCustomAgent365Exporter(options =>
        {
            options.SourceAppId = sourceAppId;
            options.Environment = environment;
            options.TokenResolver = (requestedTenant, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                if (requestedTenant != tenantId.ToString("N"))
                {
                    throw new InvalidOperationException("Refusing to use this single-tenant sample token for another tenant.");
                }

                return Task.FromResult<string?>(RequiredEnvironment("A365_1P_ACCESS_TOKEN"));
            };
        });
        return services.BuildServiceProvider();
    }

    public static string RequiredEnvironment(string name)
        => Environment.GetEnvironmentVariable(name) is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"Set {name} before using --live. No credentials are needed for the default local smoke test.");
}

internal sealed class ConcurrentTenantCapture
{
    public System.Collections.Concurrent.ConcurrentQueue<string> Values { get; } = new();
}
