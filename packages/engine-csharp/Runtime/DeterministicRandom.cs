#nullable enable
using System;

namespace DungeonMaister.Engine
{
    /// <summary>Legacy simulation stream. Rendering and generation must not advance it.</summary>
    public static class DeterministicRandom
    {
        public static uint Next(uint state) => unchecked(state * 1664525u + 1013904223u);

        public static int Roll(ref uint state, int sides)
        {
            if (sides <= 0) throw new ArgumentOutOfRangeException(nameof(sides));
            state = Next(state);
            return 1 + (int)Math.Floor(state / 4294967296.0 * sides);
        }
    }
}
