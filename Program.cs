using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TabibConnect.Api.Data;

namespace TabibConnect.Api
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var host = CreateHostBuilder(args).Build();
            await InitializeDatabaseAsync(host);
            await host.RunAsync();
        }

        private static async Task InitializeDatabaseAsync(IHost host)
        {
            using var scope = host.Services.CreateScope();
            var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
            var cs = config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(cs)) return;

            var seedEnabled = !string.Equals(
                config["SEED_DEMO_DATA"] ?? Environment.GetEnvironmentVariable("SEED_DEMO_DATA"),
                "false",
                StringComparison.OrdinalIgnoreCase);

            const int maxAttempts = 10;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    await Db.EnsureTablesAsync(cs);
                    if (seedEnabled)
                    {
                        await Db.SeedDemoDataAsync(cs);
                    }
                    Console.WriteLine("[Startup] Database schema verified and ready.");
                    return;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[Startup] DB init attempt {attempt}/{maxAttempts} failed: {ex.Message}");
                    if (attempt < maxAttempts)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(2));
                    }
                }
            }
        }

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>();
                    // Écoute sur toutes les interfaces : le téléphone peut joindre le PC
                    webBuilder.UseUrls("http://0.0.0.0:5190");
                });
    }
}
