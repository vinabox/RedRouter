using System.Collections.Generic;
using Microsoft.Extensions.Configuration;

namespace RedRouter.Utils
{
    public class ModelMapper
    {
        private readonly IConfiguration _config;
        private readonly Dictionary<string, string> _map = new Dictionary<string, string>();
        private readonly List<string> _priority = new List<string>();
        private readonly Dictionary<string, int> _priorityMap = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);

        public ModelMapper(IConfiguration config)
        {
            _config = config;
            var section = _config.GetSection("ModelRouting:map");
            foreach (var child in section.GetChildren())
            {
                _map[child.Key] = child.Value;
            }

            var p = _config.GetSection("ModelRouting:priority").Get<string[]>();
            if (p != null) _priority.AddRange(p);

            // Also support object mapping: ModelRouting:priority:OpenAI = 1, Gemini = 2 etc.
            var prioritySection = _config.GetSection("ModelRouting:priority").GetChildren();
            foreach (var child in prioritySection)
            {
                if (int.TryParse(child.Value, out var v))
                {
                    _priorityMap[child.Key] = v;
                }
            }
        }

        public IEnumerable<string> GetProviderPriorityForModel(string model)
        {
            if (string.IsNullOrEmpty(model)) return _priority;
            if (_map.TryGetValue(model, out var target)) return new[] { target };
            // If numeric priorities are provided, return providers ordered by increasing priority (smaller = higher priority)
            if (_priorityMap.Count > 0)
            {
                return _priorityMap.OrderBy(kv => kv.Value).Select(kv => kv.Key);
            }
            return _priority;
        }
    }
}
