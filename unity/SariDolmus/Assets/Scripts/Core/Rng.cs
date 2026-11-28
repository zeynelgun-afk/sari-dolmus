namespace SariDolmus
{
    /// <summary>
    /// Fixed-seed Park–Miller generator, identical to the JS version (seed=11),
    /// so the city layout is the same on every run. Changing the call order
    /// shifts the whole city — append new random content at the end.
    /// </summary>
    public static class Rng
    {
        static long seed = 11;

        public static void Reset(long s = 11) => seed = s;

        public static float Next()
        {
            seed = (seed * 16807) % 2147483647;
            return seed / 2147483647f;
        }

        public static float Range(float a, float b) => a + (b - a) * Next();
        public static int Int(int maxExclusive) => (int)(Next() * maxExclusive);
        public static T Pick<T>(T[] a) => a[(int)(Next() * a.Length)];
    }
}
