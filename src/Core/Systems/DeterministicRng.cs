using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public static class DeterministicRng
{
    public static int NextInt(GameState state, int maxExclusive)
    {
        if (maxExclusive <= 1)
        {
            return 0;
        }
        unchecked
        {
            state.RngStep++;
            uint x = (uint)(state.RngSeed * 73856093 ^ state.RngStep * 19349663 ^ state.Day * 83492791);
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            return (int)(x % (uint)maxExclusive);
        }
    }

    public static double NextDouble(GameState state)
    {
        return NextInt(state, 10000) / 10000.0;
    }
}
