using System.Threading;
using System.Threading.Tasks;
using RedRouter.Models;

namespace RedRouter.Services
{
    public interface IAIService
    {
        Task<ChatCompletionResponse> CreateChatCompletionAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default);
        Task StreamChatCompletionAsync(ChatCompletionRequest request, System.Func<string, Task> onData, CancellationToken cancellationToken = default);
        System.Collections.Generic.IDictionary<string, System.DateTime> GetDisabledProviders();
        void ClearDisabledProvider(string providerName);
        void ClearAllDisabledProviders();
    }
}
