using System;
using System.Net.Http;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RedRouter.Models;

namespace RedRouter.Providers
{
    public class OpenAIProvider : IAIProvider
    {
        public string Name => "OpenAI";
        private readonly IConfiguration _config;
        private readonly ILogger<OpenAIProvider> _logger;
        private readonly HttpClient _http;
        private readonly string _apiKey;
        private readonly string _baseUrl;

        public OpenAIProvider(IConfiguration config, ILogger<OpenAIProvider> logger)
        {
            _config = config;
            _logger = logger;
            _http = new HttpClient();
            _apiKey = _config.GetSection("AIProviders:OpenAI:ApiKey").Value;
            _baseUrl = _config.GetSection("AIProviders:OpenAI:BaseUrl").Value?.TrimEnd('/') ?? "https://api.openai.com";
        }

        public async Task<ChatCompletionResponse> CreateCompletionAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default)
        {
            var url = BuildEndpoint("/v1/chat/completions");
            var payload = JsonConvert.SerializeObject(request);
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
                throw new QuotaExceededException($"OpenAI quota exhausted: {body}", retry);
            }
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadAsStringAsync();
            var mapped = JsonConvert.DeserializeObject<ChatCompletionResponse>(body);
            mapped.Model = request.Model;
            return mapped;
        }

        public async Task StreamCompletionAsync(ChatCompletionRequest request, Func<string, Task> onData, CancellationToken cancellationToken = default)
        {
            var url = BuildEndpoint("/v1/chat/completions");
            request.Stream = true;
            var payload = JsonConvert.SerializeObject(request);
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
                throw new QuotaExceededException("OpenAI quota exhausted", retry);
            }
            resp.EnsureSuccessStatusCode();
            using var stream = await resp.Content.ReadAsStreamAsync();
            using var reader = new System.IO.StreamReader(stream);
            while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync();
                if (line == null) break;
                // OpenAI streaming uses lines prefixed with "data: "
                if (line.StartsWith("data: "))
                {
                    var payloadLine = line.Substring("data: ".Length).Trim();
                    await onData(payloadLine);
                }
                else
                {
                    await onData(line);
                }
            }

            await onData("[DONE]");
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
