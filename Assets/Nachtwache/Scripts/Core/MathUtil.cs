using System;

namespace Nachtwache.Core
{
    /// <summary>Minimal 2D/3D helpers. Yaw convention matches Unity: 0 looks along +Z, positive yaw turns right (towards +X).</summary>
    public static class MathUtil
    {
        public const float Deg2Rad = MathF.PI / 180f;

        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Dist2D(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        public static float WrapAngle(float a)
        {
            while (a > MathF.PI) a -= MathF.PI * 2f;
            while (a <= -MathF.PI) a += MathF.PI * 2f;
            return a;
        }

        /// <summary>Yaw (radians) facing from a to b on the XZ plane.</summary>
        public static float YawTowards(float ax, float az, float bx, float bz) => MathF.Atan2(bx - ax, bz - az);

        public static void ForwardFromYaw(float yaw, out float fx, out float fz)
        {
            fx = MathF.Sin(yaw);
            fz = MathF.Cos(yaw);
        }

        public static float Round2(float v) => MathF.Round(v * 100f) / 100f;
    }
}
