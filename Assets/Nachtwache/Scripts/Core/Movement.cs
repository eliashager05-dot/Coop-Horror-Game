using System;
using Nachtwache.Core.Map;

namespace Nachtwache.Core
{
    /// <summary>Stamina + position state of a player body (shared by prediction and authority).</summary>
    public sealed class MoveState
    {
        public float X, Y, Z;
        public float Stamina = GameConst.StaminaMax;
        public bool Exhausted;
        public float StaminaDelay;
    }

    public struct MoveInput
    {
        /// <summary>-1..1 forward/backward and right/left.</summary>
        public float Forward, Right;
        public float Yaw;
        public bool Sprint, Crouch;
    }

    /// <summary>Player movement model shared by client prediction and host validation.</summary>
    public static class Movement
    {
        /// <summary>Advance stamina; returns whether sprinting was actually possible.</summary>
        public static bool UpdateStamina(MoveState ms, bool wantsSprint, float dt)
        {
            bool canSprint = wantsSprint && !ms.Exhausted && ms.Stamina > 0f;
            if (canSprint)
            {
                ms.Stamina = MathF.Max(0f, ms.Stamina - GameConst.StaminaDrain * dt);
                ms.StaminaDelay = GameConst.StaminaRegenDelay;
                if (ms.Stamina <= 0f) ms.Exhausted = true;
            }
            else
            {
                if (ms.StaminaDelay > 0f) ms.StaminaDelay -= dt;
                else ms.Stamina = MathF.Min(GameConst.StaminaMax, ms.Stamina + GameConst.StaminaRegen * dt);
                if (ms.Exhausted && ms.Stamina >= GameConst.StaminaMinToSprint) ms.Exhausted = false;
            }
            return canSprint;
        }

        public static float MaxSpeed(bool sprinting, bool crouching) =>
            crouching ? GameConst.CrouchSpeed : sprinting ? GameConst.SprintSpeed : GameConst.WalkSpeed;

        /// <summary>Client-side movement step with collision. Returns (moving, sprinting).</summary>
        public static (bool moving, bool sprinting) Step(MapData map, MoveState ms, MoveInput input, float dt)
        {
            float fx = input.Forward, rx = input.Right;
            float len = MathF.Sqrt(fx * fx + rx * rx);
            bool moving = len > 0.01f;
            if (len > 1f) { fx /= len; rx /= len; }
            bool sprinting = UpdateStamina(ms, input.Sprint && moving && !input.Crouch && fx > 0.1f, dt);
            if (!moving) return (false, sprinting);
            float speed = MaxSpeed(sprinting, input.Crouch);
            float s = MathF.Sin(input.Yaw), c = MathF.Cos(input.Yaw);
            // Unity convention: forward = (sin, cos), right = (cos, -sin)
            float dx = (s * fx + c * rx) * speed * dt;
            float dz = (c * fx - s * rx) * speed * dt;
            map.MoveBody(ref ms.X, ref ms.Y, ref ms.Z, dx, dz);
            return (true, sprinting);
        }
    }
}
