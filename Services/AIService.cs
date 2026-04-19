using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RedRouter.Models;
using System.Collections.Generic;

namespace RedRouter.Services
{
    public class AIService : IAIService
    {
        private readonly IEnumerable<Providers.IAIProvider> _providers;
        private readonly Utils.ModelMapper _mapper;
        private readonly ILogger<AIService> _logger;
        private readonly IConfiguration _config;
        private readonly ConcurrentDictionary<string, DateTime> _disabledUntil = new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly int _defaultCooldownSeconds = 60;

        public AIService(IEnumerable<Providers.IAIProvider> providers, Utils.ModelMapper mapper, ILogger<AIService> logger, IConfiguration config)
        {
            _providers = providers;
            _mapper = mapper;
            _logger = logger;
            _config = config;
            var cfg = _config.GetSection("ProviderCooldownSeconds").Value;
            if (int.TryParse(cfg, out var secs)) _defaultCooldownSeconds = secs;
        }

        public System.Collections.Generic.IDictionary<string, System.DateTime> GetDisabledProviders()
        {
            // return a snapshot
            return _disabledUntil.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        }

        public void ClearDisabledProvider(string providerName)
        {
            _disabledUntil.TryRemove(providerName, out _);
        }

        public void ClearAllDisabledProviders()
        {
            foreach (var k in _disabledUntil.Keys)
            {
                _disabledUntil.TryRemove(k, out _);
            }
        }

        public async Task<ChatCompletionResponse> CreateChatCompletionAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("CreateChatCompletion request for model {model}", request.Model);

            var providers = ResolveProvidersForModel(request.Model);

            Exception lastEx = null;
            foreach (var provider in providers)
            {
                try
                {
                    var resp = await provider.CreateCompletionAsync(request, cancellationToken);
                    _logger.LogInformation("Provider {p} succeeded", provider.Name);
                    return resp;
                }
                catch (Providers.QuotaExceededException qex)
                {
                    _logger.LogWarning(qex, "Provider {p} quota exhausted, auto-fallback to next provider. RetryAfter={retry}", provider.Name, qex.RetryAfterSeconds);
                    lastEx = qex;
                    var cooldown = qex.RetryAfterSeconds ?? _defaultCooldownSeconds;
                    var until = DateTime.UtcNow.AddSeconds(cooldown);
                    _disabledUntil[provider.Name] = until;
                    _logger.LogInformation("Provider {p} disabled until {until} (UTC)", provider.Name, until);
                    // continue to next provider
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Provider {p} failed, trying next", provider.Name);
                    lastEx = ex;
                }
            }

            _logger.LogError(lastEx, "All providers failed for model {m}", request.Model);
            throw lastEx ?? new InvalidOperationException("No provider available");
        }

        public async Task StreamChatCompletionAsync(ChatCompletionRequest request, Func<string, Task> onData, CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("Streaming request for model {model}", request.Model);
            var providers = ResolveProvidersForModel(request.Model);
            Exception lastEx = null;
            foreach (var provider in providers)
            {
                try
                {
                    await provider.StreamCompletionAsync(request, onData, cancellationToken);
                    _logger.LogInformation("Provider {p} finished streaming", provider.Name);
                    return;
                }
                catch (Providers.QuotaExceededException qex)
                {
                    _logger.LogWarning(qex, "Provider {p} quota exhausted during streaming, auto-fallback to next provider. RetryAfter={retry}", provider.Name, qex.RetryAfterSeconds);
                    lastEx = qex;
                    var cooldown = qex.RetryAfterSeconds ?? _defaultCooldownSeconds;
                    var until = DateTime.UtcNow.AddSeconds(cooldown);
                    _disabledUntil[provider.Name] = until;
                    _logger.LogInformation("Provider {p} disabled until {until} (UTC)", provider.Name, until);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Provider {p} streaming failed, trying next", provider.Name);
                    lastEx = ex;
                }
            }

            _logger.LogError(lastEx, "All providers failed streaming for model {m}", request.Model);
            throw lastEx ?? new InvalidOperationException("No provider available for streaming");
        }

        private IEnumerable<Providers.IAIProvider> ResolveProvidersForModel(string model)
        {
            var map = _mapper.GetProviderPriorityForModel(model);
            // return providers in order
            var list = _providers.ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);
            foreach (var p in map)
            {
                if (list.TryGetValue(p, out var prov)) yield return prov;
            }
        }
    }
}
