using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using System;
using System.Collections.Generic;

namespace Core.Tests.Supports
{
    /// <summary>Flat key/value configuration; only the indexer is supported.</summary>
    public class StubConfiguration : IConfiguration
    {
        private readonly Dictionary<string, string> _values;

        public StubConfiguration(Dictionary<string, string> values)
        {
            _values = values;
        }

        public string this[string key]
        {
            get => _values.TryGetValue(key, out var value) ? value : null;
            set => _values[key] = value;
        }

        public IEnumerable<IConfigurationSection> GetChildren() => throw new NotSupportedException();

        public IChangeToken GetReloadToken() => throw new NotSupportedException();

        public IConfigurationSection GetSection(string key) => throw new NotSupportedException();
    }
}
