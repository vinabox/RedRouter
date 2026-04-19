using System.Linq;
using System.Web.Http;
using Microsoft.Extensions.Configuration;
using RedRouter.Models;

namespace RedRouter.Controllers
{
    [RoutePrefix("/v1")]
    public class ModelController : ApiController
    {
        private readonly IConfiguration _config;

        public ModelController(IConfiguration config)
        {
            _config = config;
        }

        [HttpGet]
        [Route("models")]
        public IHttpActionResult GetModels()
        {
            // return simple list based on mapping
            var map = _config.GetSection("ModelRouting:map").GetChildren().Select(c => c.Key).ToList();
            var models = map.Select(m => new { id = m, model = "model" });
            return Ok(new { data = models });
        }
    }
}
