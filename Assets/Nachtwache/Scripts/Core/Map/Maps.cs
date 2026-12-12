using System;
using System.Collections.Generic;

namespace Nachtwache.Core.Map
{
    /// <summary>Registry of available maps. Register new maps here.</summary>
    public static class Maps
    {
        public const string Default = "mansion";

        private static readonly Dictionary<string, Func<MapDef>> Factories = new Dictionary<string, Func<MapDef>>
        {
            ["mansion"] = MansionMap.Create,
        };

        private static readonly Dictionary<string, MapDef> Cache = new Dictionary<string, MapDef>();

        public static IEnumerable<string> Ids => Factories.Keys;

        public static bool Exists(string id) => id != null && Factories.ContainsKey(id);

        /// <summary>Map definitions are immutable after creation and can be shared.</summary>
        public static MapDef Get(string id)
        {
            lock (Cache)
            {
                if (Cache.TryGetValue(id, out var def)) return def;
                if (!Factories.TryGetValue(id, out var f)) throw new ArgumentException($"Unknown map: {id}");
                def = f();
                Cache[id] = def;
                return def;
            }
        }
    }
}
