using System.Collections.Generic;

namespace RedRouter.Models
{
    public class ChatCompletionRequest
    {
        public string Model { get; set; }
        public List<Message> Messages { get; set; } = new List<Message>();
        public double? Temperature { get; set; }
        public int? MaxTokens { get; set; }
        public bool Stream { get; set; }
    }
}
