using System.Web.Http;
using Microsoft.Owin;
using Owin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using System;

namespace RedRouter
{
    public static class Startup
    {
        public static void ConfigureServices(ServiceCollection services)
        {
            // bind services
            services.AddSingleton<Services.IAIService, Services.AIService>();
            services.AddSingleton<Providers.IAIProvider>(sp => new Providers.OpenAIProvider(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILogger<Providers.OpenAIProvider>>()));
            services.AddSingleton<Providers.IAIProvider>(sp => new Providers.ClaudeProvider(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILogger<Providers.ClaudeProvider>>()));
            services.AddSingleton<Providers.IAIProvider>(sp => new Providers.GeminiProvider(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILogger<Providers.GeminiProvider>>()));
            services.AddSingleton<Utils.ModelMapper>();
            services.AddSingleton<Middleware.ApiKeyMiddleware>();
        }

        public static void Configuration(IAppBuilder app, IServiceProvider serviceProvider)
        {
            var config = serviceProvider.GetService<IConfiguration>();

            var loggerFactory = serviceProvider.GetService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger("Startup");

            var httpConfig = new HttpConfiguration();

            // Web API routes
            httpConfig.MapHttpAttributeRoutes();

            // dependency resolver
            httpConfig.DependencyResolver = new SimpleResolver(serviceProvider);

            // middleware: API key validation
            app.Use(async (ctx, next) =>
            {
                var apiKeyMiddleware = serviceProvider.GetService<Middleware.ApiKeyMiddleware>();
                await apiKeyMiddleware.Invoke(ctx, () => next());
            });

            app.UseWebApi(httpConfig);
        }
    }

    // simple dependency resolver bridging Microsoft DI with Web API
    public class SimpleResolver : System.Web.Http.Dependencies.IDependencyResolver
    {
        private readonly IServiceProvider _provider;
        public SimpleResolver(IServiceProvider provider) => _provider = provider;
        public object GetService(Type serviceType) => _provider.GetService(serviceType);
        public System.Collections.Generic.IEnumerable<object> GetServices(Type serviceType)
        {
            var generic = typeof(System.Collections.Generic.IEnumerable<>).MakeGenericType(serviceType);
            var svc = _provider.GetService(generic);
            if (svc is System.Collections.IEnumerable enumerable)
            {
                foreach (var item in enumerable) yield return item;
            }
        }
        public System.Web.Http.Dependencies.IDependencyScope BeginScope() => this;
        public void Dispose() { }
    }
}
