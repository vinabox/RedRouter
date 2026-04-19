using System;
using System.Threading;
using System.Threading.Tasks;
using RedRouter.Models;

namespace RedRouter.Providers
{
    public interface IAIProvider
    {
        string Name { get; }
        Task<ChatCompletionResponse> CreateCompletionAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default);
        Task StreamCompletionAsync(ChatCompletionRequest request, Func<string, Task> onData, CancellationToken cancellationToken = default);
    }
}
