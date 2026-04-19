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
    public class ClaudeProvider : IAIProvider
    {
        public string Name => "Claude";
        private readonly IConfiguration _config;
        private readonly ILogger<ClaudeProvider> _logger;
        private readonly HttpClient _http;
        private readonly string _apiKey;
        private readonly string _baseUrl;

        public ClaudeProvider(IConfiguration config, ILogger<ClaudeProvider> logger)
        {
            _config = config;
            _logger = logger;
            _http = new HttpClient();
            _apiKey = _config.GetSection("AIProviders:Claude:ApiKey").Value;
            _baseUrl = _config.GetSection("AIProviders:Claude:BaseUrl").Value?.TrimEnd('/') ?? "https://api.anthropic.com";
        }

        public async Task<ChatCompletionResponse> CreateCompletionAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default)
        {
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
                throw new QuotaExceededException($"Claude quota exhausted: {body}", retry);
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
                throw new QuotaExceededException("Claude quota exhausted", retry);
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
                // Try OpenAI shape first
                var tryOpen = JsonConvert.DeserializeObject<ChatCompletionResponse>(body);
                if (tryOpen != null && tryOpen.Choices?.Count > 0)
                {
                    tryOpen.Model = model;
                    return tryOpen;
                }
            }
            catch { }

            // fallback: parse generic text fields
            var j = Newtonsoft.Json.Linq.JObject.Parse(body);
            string text = null;
            if (j["completion"] != null) text = j["completion"].ToString();
            else if (j["output"] != null)
            {
                var outNode = j["output"];
                if (outNode["text"] != null) text = outNode["text"].ToString();
                else if (outNode["content"] != null) text = outNode["content"].ToString();
            }
            else if (j["message"] != null && j["message"]["content"] != null) text = j["message"]["content"].ToString();

            var resp = new ChatCompletionResponse { Model = model };
            resp.Choices.Add(new Choice { Index = 0, Message = new Models.Message { Role = "assistant", Content = text ?? string.Empty }, FinishReason = null });
            return resp;
        }

        private string MapStreamChunkToCanonical(string chunkJson, string model)
        {
            // chunkJson is provider stream payload - try to extract text fragment
            var j = Newtonsoft.Json.Linq.JToken.Parse(chunkJson);
            string fragment = null;
            if (j["completion"] != null) fragment = j["completion"].ToString();
            else if (j["delta"] != null && j["delta"]["content"] != null) fragment = j["delta"]["content"].ToString();
            else if (j["text"] != null) fragment = j["text"].ToString();
            else if (j["output"] != null)
            {
                var outNode = j["output"];
                if (outNode["text"] != null) fragment = outNode["text"].ToString();
            }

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
