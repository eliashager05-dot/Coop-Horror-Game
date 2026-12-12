using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Nachtwache.Game.Player
{
    /// <summary>
    /// Thin input abstraction. Works with the Input System package (Unity 6 default) and
    /// with the legacy Input Manager, depending on the project's "Active Input Handling".
    /// Bindings: WASD, Shift sprint, Ctrl/C crouch, E interact, F flashlight, G drop,
    /// R/LMB use item, 1-4/wheel slots, Tab player list, V push-to-talk, Esc menu.
    /// </summary>
    public static class InputAdapter
    {
#if ENABLE_INPUT_SYSTEM
        private static Keyboard K => Keyboard.current;
        private static Mouse M => Mouse.current;

        private static bool Held(Key k) => K != null && K[k].isPressed;
        private static bool Down(Key k) => K != null && K[k].wasPressedThisFrame;

        public static Vector2 Move()
        {
            if (K == null) return Vector2.zero;
            float x = (Held(Key.D) ? 1 : 0) - (Held(Key.A) ? 1 : 0);
            float y = (Held(Key.W) ? 1 : 0) - (Held(Key.S) ? 1 : 0);
            return new Vector2(x, y);
        }

        /// <summary>Mouse delta in pixels this frame.</summary>
        public static Vector2 Look() => M != null ? M.delta.ReadValue() : Vector2.zero;
        public static float Scroll() => M != null ? Mathf.Sign(M.scroll.ReadValue().y) * (Mathf.Abs(M.scroll.ReadValue().y) > 0.01f ? 1 : 0) : 0f;
        public static bool Sprint => Held(Key.LeftShift) || Held(Key.RightShift);
        public static bool Crouch => Held(Key.LeftCtrl) || Held(Key.C);
        public static bool InteractDown => Down(Key.E);
        public static bool InteractHeld => Held(Key.E);
        public static bool FlashlightDown => Down(Key.F);
        public static bool DropDown => Down(Key.G);
        public static bool UseDown => Down(Key.R) || (M != null && M.leftButton.wasPressedThisFrame);
        public static bool TabHeld => Held(Key.Tab);
        public static bool EscapeDown => Down(Key.Escape);
        public static bool VoiceHeld => Held(Key.V);
        public static bool SpectateNextDown => M != null && M.leftButton.wasPressedThisFrame;

        public static int SlotDown()
        {
            if (Down(Key.Digit1)) return 0;
            if (Down(Key.Digit2)) return 1;
            if (Down(Key.Digit3)) return 2;
            if (Down(Key.Digit4)) return 3;
            return -1;
        }

        public const float LookScale = 0.0022f; // radians per pixel at sensitivity 1
#else
        public static Vector2 Move() => new Vector2(
            (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
            (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));

        public static Vector2 Look() => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
        public static float Scroll()
        {
            float s = Input.mouseScrollDelta.y;
            return Mathf.Abs(s) > 0.01f ? Mathf.Sign(s) : 0f;
        }
        public static bool Sprint => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        public static bool Crouch => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        public static bool InteractDown => Input.GetKeyDown(KeyCode.E);
        public static bool InteractHeld => Input.GetKey(KeyCode.E);
        public static bool FlashlightDown => Input.GetKeyDown(KeyCode.F);
        public static bool DropDown => Input.GetKeyDown(KeyCode.G);
        public static bool UseDown => Input.GetKeyDown(KeyCode.R) || Input.GetMouseButtonDown(0);
        public static bool TabHeld => Input.GetKey(KeyCode.Tab);
        public static bool EscapeDown => Input.GetKeyDown(KeyCode.Escape);
        public static bool VoiceHeld => Input.GetKey(KeyCode.V);
        public static bool SpectateNextDown => Input.GetMouseButtonDown(0);

        public static int SlotDown()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) return 0;
            if (Input.GetKeyDown(KeyCode.Alpha2)) return 1;
            if (Input.GetKeyDown(KeyCode.Alpha3)) return 2;
            if (Input.GetKeyDown(KeyCode.Alpha4)) return 3;
            return -1;
        }

        public const float LookScale = 0.045f; // radians per axis unit at sensitivity 1
#endif
    }
}
