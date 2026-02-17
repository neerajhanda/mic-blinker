using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;

namespace MicBlinker;

public static class Program
{
    [STAThread]
    public static async Task Main(string[] args)
    {
        var runAsService = IsServiceMode(args);

        using IHost host = CreateHost(args, runAsService);

        if (runAsService)
        {
            await host.RunAsync();
            return;
        }

        await host.StartAsync();

        ApplicationConfiguration.Initialize();
        using var trayContext = host.Services.GetRequiredService<TrayApplicationContext>();
        Application.Run(trayContext);

        await host.StopAsync();
    }

    private static bool IsServiceMode(string[] args)
    {
        return args.Any(arg => string.Equals(arg, "--service", StringComparison.OrdinalIgnoreCase))
            || WindowsServiceHelpers.IsWindowsService();
    }

    private static IHost CreateHost(string[] args, bool runAsService)
    {
        var builder = Host
            .CreateDefaultBuilder(args)
            .ConfigureAppConfiguration((_, config) =>
            {
                config.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
            })
            .ConfigureServices((context, services) =>
            {
                services
                    .AddOptions<AppOptions>()
                    .Bind(context.Configuration.GetSection(AppOptions.SectionName))
                    .ValidateDataAnnotations()
                    .ValidateOnStart();

                services.AddSingleton<RuntimeControlState>();
                services.AddSingleton<MicRuntimeStatus>();
                services.AddSingleton<MicrophoneDeviceCatalog>();
                services.AddSingleton<MicrophoneActivityReader>();
                services.AddSingleton<Blink1DeviceController>();
                services.AddHostedService<MicBlinkWorker>();

                if (!runAsService)
                {
                    services.AddSingleton<TrayApplicationContext>();
                }
            })
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddSimpleConsole(options =>
                {
                    options.SingleLine = true;
                    options.TimestampFormat = "HH:mm:ss ";
                });

                if (runAsService)
                {
                    logging.AddEventLog(settings =>
                    {
                        settings.SourceName = "MicBlinker";
                    });
                }
            });

        if (runAsService)
        {
            builder.UseWindowsService(options =>
            {
                options.ServiceName = "MicBlinker";
            });
        }

        return builder.Build();
    }
}
