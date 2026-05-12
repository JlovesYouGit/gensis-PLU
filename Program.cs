using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GenesisPuller;

namespace GenesisPuller
{
    class Program
    {
        public static async Task Main(string[] args)
        {
            Console.WriteLine("Starting Genesis Puller Automated Service with Nexus Framer...");
            
            // Create host builder
            var builder = Host.CreateDefaultBuilder(args)
                .ConfigureServices((context, services) =>
                {
                    services.AddHostedService<GenesisPullerService>();
                })
                .ConfigureLogging(logging =>
                {
                    logging.ClearProviders();
                    logging.AddConsole();
                    logging.SetMinimumLevel(LogLevel.Information);
                });

            // Build and run the service
            var host = builder.Build();
            
            try
            {
                await host.RunAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Service failed: {ex.Message}");
            }
            finally
            {
                Console.WriteLine("Genesis Puller Service with Nexus Framer stopped.");
            }
        }
    }
}
