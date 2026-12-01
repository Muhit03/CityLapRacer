using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RacingGame
{
    /// <summary>
    /// Keyboard (and gamepad) wrapper. Works whether the project uses the old Input Manager
    /// or the new Input System package, so the game runs in Unity 2022 LTS and Unity 6 without setup.
    /// </summary>
    public static class GameInput
    {
#if ENABLE_INPUT_SYSTEM
        static bool Held(Key k) { var kb = Keyboard.current; return kb != null && kb[k].isPressed; }
        static bool Down(Key k) { var kb = Keyboard.current; return kb != null && kb[k].wasPressedThisFrame; }

        public static float Throttle
        {
            get
            {
                float v = (Held(Key.W) || Held(Key.UpArrow) ? 1f : 0f) - (Held(Key.S) || Held(Key.DownArrow) ? 1f : 0f);
                var gp = Gamepad.current;
                if (gp != null) v += gp.rightTrigger.ReadValue() - gp.leftTrigger.ReadValue();
                return Mathf.Clamp(v, -1f, 1f);
            }
        }

        public static float Steer
        {
            get
            {
                float v = (Held(Key.D) || Held(Key.RightArrow) ? 1f : 0f) - (Held(Key.A) || Held(Key.LeftArrow) ? 1f : 0f);
                var gp = Gamepad.current;
                if (gp != null) v += gp.leftStick.ReadValue().x;
                return Mathf.Clamp(v, -1f, 1f);
            }
        }

        public static bool Handbrake { get { var gp = Gamepad.current; return Held(Key.Space) || (gp != null && gp.buttonSouth.isPressed); } }
        public static bool Nitro { get { var gp = Gamepad.current; return Held(Key.LeftShift) || Held(Key.RightShift) || (gp != null && gp.buttonWest.isPressed); } }
        public static bool CameraPressed => Down(Key.C);
        public static bool PausePressed => Down(Key.Escape) || Down(Key.P);
        public static bool RestartPressed => Down(Key.R);
        public static bool RespawnPressed => Down(Key.T);
        public static bool HelpPressed => Down(Key.F1) || Down(Key.H);
        public static bool SkipPressed => Down(Key.Space) || Down(Key.Enter);
        public static bool LeaderboardPressed => Down(Key.L);
        public static int WeatherKey =>
            Down(Key.Digit1) || Down(Key.Numpad1) ? 1 :
            Down(Key.Digit2) || Down(Key.Numpad2) ? 2 :
            Down(Key.Digit3) || Down(Key.Numpad3) ? 3 :
            Down(Key.Digit4) || Down(Key.Numpad4) ? 4 : 0;
#else
        static bool Held(KeyCode k) => Input.GetKey(k);
        static bool Down(KeyCode k) => Input.GetKeyDown(k);

        public static float Throttle => (Held(KeyCode.W) || Held(KeyCode.UpArrow) ? 1f : 0f) - (Held(KeyCode.S) || Held(KeyCode.DownArrow) ? 1f : 0f);
        public static float Steer => (Held(KeyCode.D) || Held(KeyCode.RightArrow) ? 1f : 0f) - (Held(KeyCode.A) || Held(KeyCode.LeftArrow) ? 1f : 0f);
        public static bool Handbrake => Held(KeyCode.Space);
        public static bool Nitro => Held(KeyCode.LeftShift) || Held(KeyCode.RightShift);
        public static bool CameraPressed => Down(KeyCode.C);
        public static bool PausePressed => Down(KeyCode.Escape) || Down(KeyCode.P);
        public static bool RestartPressed => Down(KeyCode.R);
        public static bool RespawnPressed => Down(KeyCode.T);
        public static bool HelpPressed => Down(KeyCode.F1) || Down(KeyCode.H);
        public static bool SkipPressed => Down(KeyCode.Space) || Down(KeyCode.Return);
        public static bool LeaderboardPressed => Down(KeyCode.L);
        public static int WeatherKey =>
            Down(KeyCode.Alpha1) || Down(KeyCode.Keypad1) ? 1 :
            Down(KeyCode.Alpha2) || Down(KeyCode.Keypad2) ? 2 :
            Down(KeyCode.Alpha3) || Down(KeyCode.Keypad3) ? 3 :
            Down(KeyCode.Alpha4) || Down(KeyCode.Keypad4) ? 4 : 0;
#endif
    }

    /// <summary>Small helpers that hide API renames between Unity 2022 and Unity 6.</summary>
    public static class Compat
    {
        public static Vector3 GetVelocity(Rigidbody rb)
        {
#if UNITY_6000_0_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif
        }

        public static void SetVelocity(Rigidbody rb, Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = v;
#else
            rb.velocity = v;
#endif
        }
    }
}
