using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RedRouter.Models;

namespace RedRouter.Providers
{
    public class GeminiProvider : IAIProvider
    {
        public string Name => "Gemini";
        private readonly IConfiguration _config;
        private readonly ILogger<GeminiProvider> _logger;
        private readonly HttpClient _http;
        private readonly string _apiKey;
        private readonly string _baseUrl;

        public GeminiProvider(IConfiguration config, ILogger<GeminiProvider> logger)
        {
            _config = config;
            _logger = logger;
            _http = new HttpClient();
            _apiKey = _config.GetSection("AIProviders:Gemini:ApiKey").Value;
            _baseUrl = _config.GetSection("AIProviders:Gemini:BaseUrl").Value?.TrimEnd('/') ?? "https://gemini.example.com";
        }

        public async Task<ChatCompletionResponse> CreateCompletionAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default)
        {
            // Gemini endpoints vary; prefer /v1/messages for message-style APIs
            var url = BuildEndpoint("/v1/messages");
            var providerBody = BuildProviderRequest(request);
            var payload = JsonConvert.SerializeObject(providerBody);
            var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrEmpty(_apiKey)) req.Headers.Add("Authorization", $"Bearer {_apiKey}");

            var resp = await _http.SendAsync(req, cancellationToken);
            if (resp.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                int? retry = null;
                if (resp.Headers.TryGetValues("Retry-After", out var vals))
                {
                    if (int.TryParse(vals.FirstOrDefault(), out var v)) retry = v;
                }
                var body = await resp.Content.ReadAsStringAsync();
                throw new QuotaExceededException($"Gemini quota exhausted: {body}", retry);
            }
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadAsStringAsync();
            return MapProviderResponseToCanonical(body, request.Model);
        }

        public async Task StreamCompletionAsync(ChatCompletionRequest request, Func<string, Task> onData, CancellationToken cancellationToken = default)
        {
            var url = BuildEndpoint("/v1/messages");
            var providerBody = BuildProviderRequest(request);
            request.Stream = true;
            var payload = JsonConvert.SerializeObject(providerBody);
            var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrEmpty(_apiKey)) req.Headers.Add("Authorization", $"Bearer {_apiKey}");

            var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (resp.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                int? retry = null;
                if (resp.Headers.TryGetValues("Retry-After", out var vals))
                {
                    if (int.TryParse(vals.FirstOrDefault(), out var v)) retry = v;
                }
                throw new QuotaExceededException("Gemini quota exhausted", retry);
            }
            resp.EnsureSuccessStatusCode();
            using var stream = await resp.Content.ReadAsStreamAsync();
            using var reader = new System.IO.StreamReader(stream);
            while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync();
                if (line == null) break;
                string payloadLine = line;
                if (line.StartsWith("data: ")) payloadLine = line.Substring("data: ".Length).Trim();
                if (string.IsNullOrEmpty(payloadLine)) continue;
                if (payloadLine == "[DONE]")
                {
                    await onData("[DONE]");
                    break;
                }

                try
                {
                    var mapped = MapStreamChunkToCanonical(payloadLine, request.Model);
                    await onData(mapped);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Failed to map stream chunk, forwarding raw");
                    await onData(payloadLine);
                }
            }

            await onData("[DONE]");
        }

        private object BuildProviderRequest(ChatCompletionRequest req)
        {
            return new
            {
                model = req.Model,
                messages = req.Messages?.Select(m => new { role = m.Role, content = m.Content }),
                temperature = req.Temperature,
                max_tokens = req.MaxTokens
            };
        }

        private ChatCompletionResponse MapProviderResponseToCanonical(string body, string model)
        {
            try
            {
                var tryOpen = JsonConvert.DeserializeObject<ChatCompletionResponse>(body);
                if (tryOpen != null && tryOpen.Choices?.Count > 0)
                {
                    tryOpen.Model = model;
                    return tryOpen;
                }
            }
            catch { }

            var j = Newtonsoft.Json.Linq.JObject.Parse(body);
            string text = null;
            if (j["candidates"] != null)
            {
                var first = j["candidates"].First;
                if (first["content"] != null) text = first["content"].ToString();
            }
            else if (j["output"] != null)
            {
                if (j["output"]["content"] != null) text = j["output"]["content"].ToString();
            }
            else if (j["response"] != null) text = j["response"].ToString();

            var resp = new ChatCompletionResponse { Model = model };
            resp.Choices.Add(new Choice { Index = 0, Message = new Models.Message { Role = "assistant", Content = text ?? string.Empty }, FinishReason = null });
            return resp;
        }

        private string MapStreamChunkToCanonical(string chunkJson, string model)
        {
            var j = Newtonsoft.Json.Linq.JToken.Parse(chunkJson);
            string fragment = null;
            if (j["delta"] != null && j["delta"]["content"] != null) fragment = j["delta"]["content"].ToString();
            else if (j["text"] != null) fragment = j["text"].ToString();
            else if (j["content"] != null) fragment = j["content"].ToString();

            var chunk = new
            {
                id = Guid.NewGuid().ToString(),
                @object = "chat.completion.chunk",
                model = model,
                choices = new[] { new { index = 0, delta = new { content = fragment ?? string.Empty }, finish_reason = (string)null } }
            };
            return JsonConvert.SerializeObject(chunk);
        }

        private string BuildEndpoint(string path)
        {
            var root = (_baseUrl ?? string.Empty).TrimEnd('/');
            if (root.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) && path.StartsWith("/v1", StringComparison.OrdinalIgnoreCase))
            {
                return root + path.Substring(3);
            }
            if (!root.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) && !path.StartsWith("/v1", StringComparison.OrdinalIgnoreCase))
            {
                return root + path;
            }
            return root + path;
        }
    }
}
