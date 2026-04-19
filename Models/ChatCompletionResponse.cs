using System;
using System.Collections.Generic;

namespace RedRouter.Models
{
    public class ChatCompletionResponse
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Object { get; set; } = "chat.completion";
        public long Created { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public string Model { get; set; }
        public List<Choice> Choices { get; set; } = new List<Choice>();
    }

    public class Choice
    {
        public int Index { get; set; }
        public Message Message { get; set; }
        public string FinishReason { get; set; }
    }
}
