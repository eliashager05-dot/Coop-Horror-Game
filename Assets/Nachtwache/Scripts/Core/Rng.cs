using System;
using System.Collections.Generic;

namespace Nachtwache.Core
{
    /// <summary>
    /// Small deterministic PRNG (mulberry32). The simulation is seeded so a run
    /// can be reproduced from its seed (debugging, tests).
    /// </summary>
    public sealed class Rng
    {
        private uint _state;

        public Rng(uint seed)
        {
            _state = seed != 0 ? seed : 0x9e3779b9u;
        }

        /// <summary>Float in [0, 1).</summary>
        public float Next()
        {
            unchecked
            {
                _state += 0x6d2b79f5u;
                uint t = _state;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return ((t ^ (t >> 14)) >> 8) / 16777216f;
            }
        }

        public float Range(float min, float max) => min + (max - min) * Next();

        public int Int(int min, int maxInclusive) => min + (int)(Next() * (maxInclusive - min + 1));

        public bool Chance(float p) => Next() < p;

        public T Pick<T>(IReadOnlyList<T> list) => list[Math.Min(list.Count - 1, (int)(Next() * list.Count))];

        public List<T> Shuffle<T>(IEnumerable<T> items)
        {
            var a = new List<T>(items);
            for (int i = a.Count - 1; i > 0; i--)
            {
                int j = Math.Min(i, (int)(Next() * (i + 1)));
                (a[i], a[j]) = (a[j], a[i]);
            }
            return a;
        }

        public static uint RandomSeed() => (uint)Guid.NewGuid().GetHashCode();
    }
}
