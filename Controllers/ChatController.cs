using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using Microsoft.Owin;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RedRouter.Models;

namespace RedRouter.Controllers
{
    [RoutePrefix("/v1")]
    public class ChatController : ApiController
    {
        private readonly Services.IAIService _ai;
        private readonly ILogger<ChatController> _logger;

        public ChatController(Services.IAIService ai, ILogger<ChatController> logger)
        {
            _ai = ai;
            _logger = logger;
        }

        [HttpPost]
        [Route("chat/completions")]
        public async Task<HttpResponseMessage> Create([FromBody] ChatCompletionRequest request)
        {
            if (request == null) return Request.CreateResponse(System.Net.HttpStatusCode.BadRequest);

            if (request.Stream)
            {
                var resp = Request.CreateResponse();
                var owinContext = Request.GetOwinContext();
                var response = owinContext.Response;
                response.ContentType = "text/event-stream";
                response.StatusCode = 200;

                var ct = CancellationToken.None;

                // write SSE events
                try
                {
                    await _ai.StreamChatCompletionAsync(request, async (data) =>
                    {
                        if (data == "[DONE]")
                        {
                            await response.WriteAsync("data: [DONE]\n\n");
                        }
                        else
                        {
                            var json = data;
                            await response.WriteAsync($"data: {json}\n\n");
                        }
                        await response.Body.FlushAsync();
                    }, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Streaming error");
                    await response.WriteAsync($"data: {{ \"error\": \"{ex.Message}\" }}\n\n");
                }

                return resp;
            }
            else
            {
                var result = await _ai.CreateChatCompletionAsync(request);
                var json = JsonConvert.SerializeObject(result);
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }
        }
    }
}
