using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Web.Http;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RedRouter.Services;

namespace RedRouter.Controllers
{
    [RoutePrefix("/admin")]
    public class AdminController : ApiController
    {
        private readonly IAIService _aiService;
        private readonly ILogger<AdminController> _logger;

        public AdminController(IAIService aiService, ILogger<AdminController> logger)
        {
            _aiService = aiService;
            _logger = logger;
        }

        [HttpGet]
        [Route("disabled")]
        public HttpResponseMessage GetDisabled()
        {
            var dict = _aiService.GetDisabledProviders()
                .OrderBy(kv => kv.Value)
                .Select(kv => new { provider = kv.Key, disabledUntilUtc = kv.Value });
            var json = JsonConvert.SerializeObject(dict);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        [HttpPost]
        [Route("disabled/clear")]
        public HttpResponseMessage ClearDisabled([FromUri] string provider = null)
        {
            if (string.IsNullOrEmpty(provider))
            {
                _aiService.ClearAllDisabledProviders();
                _logger.LogInformation("Cleared all disabled providers via admin");
                var j = JsonConvert.SerializeObject(new { cleared = "all" });
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(j, Encoding.UTF8, "application/json") };
            }

            _aiService.ClearDisabledProvider(provider);
            _logger.LogInformation("Cleared disabled provider {p} via admin", provider);
            var json = JsonConvert.SerializeObject(new { cleared = provider });
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
