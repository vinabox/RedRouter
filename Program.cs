using System;
using Microsoft.Owin.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace RedRouter
{
    class Program
    {
        static void Main(string[] args)
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppDomain.CurrentDomain.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .Build();

            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.AddLogging(builder => builder.AddConsole());

            // register application services
            Startup.ConfigureServices(services);

            var provider = services.BuildServiceProvider();

            var url = config.GetSection("Server").GetValue<string>("Url") ?? "http://localhost:5000";
            using (WebApp.Start(url, appBuilder => Startup.Configuration(appBuilder, provider)))
            {
                var logger = provider.GetRequiredService<ILogger<Program>>();
                logger.LogInformation("RedRouter AI Gateway listening on {url}", url);
                Console.WriteLine($"Listening on {url}. Press Enter to stop.");
                Console.ReadLine();
            }
        }
    }
}
