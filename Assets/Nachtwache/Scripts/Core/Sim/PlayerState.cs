using Nachtwache.Core.Map;
using Nachtwache.Core.Net;

namespace Nachtwache.Core.Sim
{
    public enum GamePhase : byte { Explore, Ritual, Escape, Ended }

    public sealed class InvSlot
    {
        public string Id, Type;
    }

    /// <summary>Authoritative per-player state inside a GameSession.</summary>
    public sealed class PlayerState
    {
        public int Id;
        public string Name, Color;
        public float X, Y, Z, Yaw, Pitch;
        public int Storey;
        public readonly MoveState Move = new MoveState();
        public bool Crouch, Light;
        public float Battery = GameConst.BatteryMax;
        public readonly InvSlot[] Inv = new InvSlot[GameConst.InventorySize];
        public int Sel;
        public LifeState State = LifeState.Alive;
        public string Hidden; // prop id of wardrobe
        public float PreHideX, PreHideZ;
        public int Lives;
        public float CaptureTimer, FreeProgress, RescueProgress;
        public bool RescuedThisTick;
        public string Hold;
        public float Noise, VoiceNoise;
        public float LastInputAt;
        public bool Moving, Sprinting;
        public float SafeUntil;
        public bool Connected = true;
        /// <summary>Simulation time the connection dropped while the player may still rejoin; -1 otherwise.</summary>
        public float AwaySince = -1;
        public int StatCaptures, StatRescues, StatItems;

        public bool LightOn => Light && Battery > 0 && Hidden == null && State == LifeState.Alive;

        public int FreeSlot()
        {
            for (int i = 0; i < Inv.Length; i++) if (Inv[i] == null) return i;
            return -1;
        }

        public int FindItem(string type)
        {
            for (int i = 0; i < Inv.Length; i++) if (Inv[i] != null && Inv[i].Type == type) return i;
            return -1;
        }

        public void SetPosition(MapData map, int storey, float x, float z)
        {
            X = x;
            Z = z;
            Storey = storey;
            Y = map.HeightAt(x, z, storey);
            Move.X = X;
            Move.Y = Y;
            Move.Z = Z;
        }
    }
}
