using System.Threading.Tasks;
using Microsoft.Owin;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Linq;

namespace RedRouter.Middleware
{
    public class ApiKeyMiddleware
    {
        private readonly IConfiguration _config;
        private readonly ILogger<ApiKeyMiddleware> _logger;

        public ApiKeyMiddleware(IConfiguration config, ILogger<ApiKeyMiddleware> logger)
        {
            _config = config;
            _logger = logger;
        }

        public async Task Invoke(IOwinContext context, System.Func<Task> next)
        {
            var auth = context.Request.Headers.Get("Authorization");
            if (string.IsNullOrEmpty(auth) || !auth.StartsWith("Bearer "))
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteAsync("Unauthorized");
                return;
            }

            var key = auth.Substring("Bearer ".Length).Trim();
            var valid = _config.GetSection("ApiKeys").Get<string[]>() ?? new string[0];
            if (!valid.Contains(key))
            {
                _logger.LogWarning("Invalid API key attempted");
                context.Response.StatusCode = 401;
                await context.Response.WriteAsync("Unauthorized");
                return;
            }

            await next();
        }
    }
}
