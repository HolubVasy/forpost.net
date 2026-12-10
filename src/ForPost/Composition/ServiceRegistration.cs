using System.Text.Json;
using ForPost.Application;
using ForPost.Commands;
using ForPost.Configuration;
using ForPost.Containers;
using ForPost.Files;
using ForPost.Health;
using ForPost.Jobs;
using ForPost.Logging;
using ForPost.Mcp;
using ForPost.Rest;
using ForPost.Security;

namespace ForPost.Composition;

/// <summary>
/// Wires the layers together. Everything is a singleton: one user, one box,
/// shared state.
/// </summary>
public static class ServiceRegistration
{
    private static readonly TimeSpan GoogleTimeout = TimeSpan.FromSeconds(5);

    public static IServiceCollection AddForPost(
        this IServiceCollection services
    )
    {
        services.AddSingleton(sp =>
            ForPostSettings.FromConfiguration(
                sp.GetRequiredService<IConfiguration>()
            )
        );
        services.AddSingleton(TimeProvider.System);
        AddDomain(services);
        AddSecurity(services);
        AddTransports(services);
        return services;
    }

    public static WebApplication UseForPost(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<ForPostSettings>();
        app.UseMiddleware<McpAuthGuard>();
        app.MapRestEndpoints();
        app.MapOAuthMetadata(settings);
        app.MapMcp(McpAuthGuard.McpPath);
        RegisterLifecycle(app, settings);
        return app;
    }

    private static void AddDomain(IServiceCollection services)
    {
        services.AddSingleton<AppLog>();
        services.AddSingleton<AuditLog>();
        services.AddSingleton<LogMaintenance>();
        services.AddSingleton<CommandPolicy>();
        services.AddSingleton<ProcessRunner>();
        services.AddSingleton<CommandRunner>();
        services.AddSingleton<JobManager>();
        services.AddSingleton<WorkspaceFiles>();
        services.AddSingleton<HealthProbe>();
        services.AddSingleton<ContainerInspector>();
        services.AddSingleton<ForPostService>();
    }

    private static void AddSecurity(IServiceCollection services)
    {
        services.AddSingleton<ApiKeyValidator>();
        services.AddSingleton<RateLimiter>();
        services.AddSingleton(sp => new GoogleTokenVerifier(
            sp.GetRequiredService<ForPostSettings>(),
            new HttpClient { Timeout = GoogleTimeout },
            sp.GetRequiredService<TimeProvider>()
        ));
    }

    private static void AddTransports(IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.PropertyNamingPolicy =
                JsonNamingPolicy.SnakeCaseLower
        );
        services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new()
                {
                    Name = "ForPost",
                    Version = "1.0.0",
                };
                options.ServerInstructions = ForPostManual.Instructions;
            })
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<ForPostTools>()
            .WithResources<ForPostResources>();
    }

    private static void RegisterLifecycle(
        WebApplication app,
        ForPostSettings settings
    )
    {
        var log = app.Services.GetRequiredService<AppLog>();
        var jobs = app.Services.GetRequiredService<JobManager>();
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            RuntimeHardening.Apply(settings);
            log.Info("ForPost started");
        });
        app.Lifetime.ApplicationStopping.Register(() =>
        {
            jobs.Shutdown();
            log.Info("ForPost stopped");
        });
    }
}
