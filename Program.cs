using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;

namespace TabibConnect.Api
{
    public class Program
    {
        public static void Main(string[] args)
        {
            CreateHostBuilder(args).Build().Run();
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
