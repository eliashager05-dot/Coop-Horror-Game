using System;
using System.Collections.Generic;

namespace Nachtwache.Core
{
    /// <summary>
    /// Shared gameplay constants. Used by the authoritative simulation AND the
    /// client-side prediction so both always agree.
    /// </summary>
    public static class GameConst
    {
        public const int ProtocolVersion = 3;

        public const int TickRate = 20;
        public const float TickDt = 1f / TickRate;
        public const int MaxPlayers = 4;
        public const ushort DefaultPort = 7777;

        // --- World geometry (metres)
        public const float Cell = 1f;
        public const float FloorHeight = 3.2f;
        public const float WallHeight = 3.2f;
        public const float DoorHeight = 2.3f;

        // --- Player
        public const float PlayerRadius = 0.3f;
        public const float EyeHeight = 1.62f;
        public const float CrouchEyeHeight = 0.95f;
        public const float WalkSpeed = 2.6f;
        public const float SprintSpeed = 4.6f;
        public const float CrouchSpeed = 1.25f;

        public const float StaminaMax = 100f;
        public const float StaminaDrain = 22f;
        public const float StaminaRegen = 14f;
        public const float StaminaRegenDelay = 1f;
        public const float StaminaMinToSprint = 12f;

        public const float BatteryMax = 100f;
        public const float BatteryDrain = 0.55f;
        public const float BatteryItemCharge = 55f;

        public const int InventorySize = 4;
        public const float InteractRange = 2.3f;

        // --- Capture / rescue
        public const float CaptureTimeLimit = 90f;
        public const float RescueTime = 3f;
        public const float SelfFreeTimeSolo = 12f;
        public const float SelfFreeTimeCoop = 25f;

        // --- Connection loss
        /// <summary>Seconds a disconnected player keeps their place and may rejoin the running match.</summary>
        public const float RejoinGrace = 120f;
        /// <summary>Seconds the entity leaves a rejoined player alone.</summary>
        public const float RejoinProtection = 5f;

        // --- Voice chat
        /// <summary>Metres within which teammates on the same storey receive your voice.</summary>
        public const float VoiceRange = 30f;
        public const int VoiceSampleRate = 16000;
        /// <summary>Samples per voice frame (40 ms).</summary>
        public const int VoiceFrameSamples = 640;
        public const int MaxVoiceFrameBytes = 1024;

        public static readonly string[] PlayerColors = { "#d9c27a", "#7aa7d9", "#c77ad9", "#7ad99a" };

        /// <summary>World y of a storey's floor. 0 = Keller, 1 = Erdgeschoss, 2 = Dachboden.</summary>
        public static float FloorY(int storey) => (storey - 1) * FloorHeight;

        /// <summary>Storey index from a world y coordinate (nearest storey).</summary>
        public static int StoreyFromY(float y) => (int)MathF.Round(y / FloorHeight) + 1;
    }

    /// <summary>Noise radii in metres of path distance through the house.</summary>
    public static class Noise
    {
        public const float Crouch = 1.5f;
        public const float Walk = 5.5f;
        public const float Sprint = 14f;
        public const float Door = 10f;
        public const float Drop = 7f;
        public const float Lever = 14f;
        public const float LockFail = 18f;
        public const float Machine = 12f;
        public const float Salt = 6f;
        public const float Voice = 8f;
        public const float Ritual = 30f;
    }

    public static class EnemyConst
    {
        public const float Radius = 0.35f;
        public const float Height = 2.35f;
        public const float PassiveSpeed = 1.25f;
        public const float SearchSpeed = 2.0f;
        public const float HuntSpeed = 3.35f;
        public const float HuntSpeedPerAggression = 0.22f;
        public const float AttackRange = 1.25f;
        public const float AttackWindup = 0.55f;
        public const float ViewDistanceDark = 7.5f;
        public const float ViewDistanceLit = 20f;
        public const float ViewFovDeg = 125f;
        public const float LoseTrackTime = 5.5f;
        public const float MaxHuntTime = 38f;
        public const float RetreatMinTime = 14f;
        public const float RetreatMaxTime = 24f;
        public const float GraceTime = 40f;
    }

    /// <summary>Tuning of "Die Puppe" (<see cref="Sim.Stalker"/>).</summary>
    public static class StalkerConst
    {
        /// <summary>Metres per second while nobody watches (×difficulty, faster during ritual/escape).</summary>
        public const float Speed = 3.0f;
        public const float GrabRange = 0.85f;
        /// <summary>cos of half the field of view in which a player "sees" it (45°).</summary>
        public const float ViewDot = 0.707f;
        /// <summary>cos of half the flashlight beam (≈25°).</summary>
        public const float BeamDot = 0.9f;
        public const float SeeInBeam = 16f;
        public const float SeeLitRoom = 13f;
        public const float SeeDark = 5.5f;
        /// <summary>Seconds of flashlight on its face until it withdraws.</summary>
        public const float StareToBanish = 4f;
        public const float BanishRange = 12f;
        public const float BanishMin = 30f, BanishMax = 50f;
        public const float AfterCaptureMin = 45f, AfterCaptureMax = 70f;
        public const float SaltBanish = 60f;
        public const float StuckRelocate = 12f;
        public const float MaxActiveTime = 100f;
        public const float SpawnMinDistance = 13f;
        public const float SpawnMaxDistance = 34f;
        public const float FirstDelay = 20f;
        public const float WakeAnywayAfter = 420f;
    }

    public enum Difficulty : byte { Leicht = 0, Normal = 1, Albtraum = 2 }

    public sealed class DifficultySettings
    {
        public float EnemySpeed;
        public float BatteryDrain;
        public int Lives;
        public float RitualTime;

        public static DifficultySettings For(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Leicht: return new DifficultySettings { EnemySpeed = 0.88f, BatteryDrain = 0.75f, Lives = 4, RitualTime = 50f };
                case Difficulty.Albtraum: return new DifficultySettings { EnemySpeed = 1.12f, BatteryDrain = 1.3f, Lives = 2, RitualTime = 75f };
                default: return new DifficultySettings { EnemySpeed = 1f, BatteryDrain = 1f, Lives = 3, RitualTime = 60f };
            }
        }

        public static string Label(Difficulty d) => d switch
        {
            Difficulty.Leicht => "Leicht",
            Difficulty.Albtraum => "Albtraum",
            _ => "Normal",
        };
    }
}
