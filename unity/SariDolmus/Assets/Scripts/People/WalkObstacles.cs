using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Keeps walking people out of cars (they used to walk straight through parked and traffic cars on their way to
    /// and from the dolmuş or across a junction). After each step the position is pushed out of any car footprint
    /// (grown by the person's radius) along the shallowest side, so the walking direction's sideways part carries the
    /// person along the car body. Only when walking (almost) straight into a side is a small sideways step added,
    /// towards the nearer end, so nobody stops dead against a car.
    /// Traffic cars are oriented boxes (Traffic.Cars x/z/h), parked cars axis-aligned (CityBuilder.ParkedCars).
    /// The player's dolmuş is not an obstacle: boarding passengers walk into its door (Mission routes them round it).
    /// </summary>
    public static class WalkObstacles
    {
        const float CarHalfWidth = .95f, CarHalfLength = 2.25f, Nudge = .04f, HeadOn = .25f;

        /// <param name="dirX">walking direction (unit) x</param>
        /// <param name="dirZ">walking direction (unit) z</param>
        public static void PushOut(ref float x, ref float z, float dirX, float dirZ, float r = .3f)
        {
            var cars = Traffic.Cars;
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                float dx = x - c.x, dz = z - c.z;
                if (dx * dx + dz * dz > 16f) continue;                    // cheap reject (> 4 m away)
                float sn = Mathf.Sin(c.h), cs = Mathf.Cos(c.h);           // forward = (sin h, cos h), right = (cos h, -sin h)
                float lx = dx * cs - dz * sn, lz = dx * sn + dz * cs;     // local right / forward
                float hw = CarHalfWidth + r, hl = CarHalfLength + (c.len - 4.4f) / 2 + r;   // vans/pickups are longer
                if (Mathf.Abs(lx) >= hw || Mathf.Abs(lz) >= hl) continue;
                float dlx = dirX * cs - dirZ * sn, dlz = dirX * sn + dirZ * cs;   // walking direction, car-local
                if (hw - Mathf.Abs(lx) < hl - Mathf.Abs(lz))
                {
                    lx = Sign(lx) * hw;                                   // out through a long side
                    if (Mathf.Abs(dlz) < HeadOn) lz += Sign(lz) * Nudge;
                }
                else
                {
                    lz = Sign(lz) * hl;                                   // out through the front / back
                    if (Mathf.Abs(dlx) < HeadOn) lx += Sign(lx) * Nudge;
                }
                x = c.x + lx * cs + lz * sn; z = c.z - lx * sn + lz * cs;
            }
            var parked = CityBuilder.ParkedCars;
            for (int i = 0; i < parked.Count; i++)
            {
                var p = parked[i];
                float x0 = p.x0 - r, x1 = p.x1 + r, z0 = p.z0 - r, z1 = p.z1 + r;
                if (x <= x0 || x >= x1 || z <= z0 || z >= z1) continue;
                float left = x - x0, right = x1 - x, down = z - z0, up = z1 - z;
                float m = Mathf.Min(Mathf.Min(left, right), Mathf.Min(down, up));
                float cx = (p.x0 + p.x1) / 2, cz = (p.z0 + p.z1) / 2;
                if (m == left || m == right)
                {
                    x = m == left ? x0 : x1;
                    if (Mathf.Abs(dirZ) < HeadOn) z += Sign(z - cz) * Nudge;
                }
                else
                {
                    z = m == down ? z0 : z1;
                    if (Mathf.Abs(dirX) < HeadOn) x += Sign(x - cx) * Nudge;
                }
            }
        }

        static float Sign(float v) => v < 0 ? -1f : 1f;
    }
}
