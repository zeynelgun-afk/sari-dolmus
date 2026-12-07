using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SariDolmus
{
    /// <summary>
    /// Thin input wrapper. The project uses the new Input System (activeInputHandler=1),
    /// but this also compiles against the legacy Input Manager.
    /// </summary>
    public static class Inp
    {
        /// <summary>Scripted input for automated tests (AutoShot). OR-ed with the real keys.</summary>
        public struct AutoKeys { public bool up, down, left, right, brake; }
        public static AutoKeys Auto;

#if ENABLE_INPUT_SYSTEM
        static bool K(Key k) => Keyboard.current != null && Keyboard.current[k].isPressed;
        static bool D(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
        public static bool Up => Auto.up || K(Key.W) || K(Key.UpArrow);
        public static bool Down => Auto.down || K(Key.S) || K(Key.DownArrow);
        public static bool Left => Auto.left || K(Key.A) || K(Key.LeftArrow);
        public static bool Right => Auto.right || K(Key.D) || K(Key.RightArrow);
        public static bool Brake => Auto.brake || K(Key.Space);
        public static bool CamL => false;   // Q / E are the indicators now; free look is mouse drag
        public static bool CamR => false;
        public static bool CamModeDown => D(Key.C);
        public static bool HornDown => D(Key.H);
        public static bool ResetCamDown => D(Key.R);
        public static bool MapDown => D(Key.M);
        public static bool PauseDown => D(Key.Escape) || D(Key.P);
        public static bool AnyStartDown => D(Key.Enter) || D(Key.Space);
        public static bool AssistDown => D(Key.Y);
        public static bool TimeOfDayDown => D(Key.N);
        public static bool RainDown => D(Key.K);
        public static bool QualityDown => D(Key.G);
        public static bool ShopDown => D(Key.B);
        public static bool TalkHeld => K(Key.V);
        public static bool SignalLeftDown => D(Key.Q);
        public static bool SignalRightDown => D(Key.E);
        public static bool HazardDown => D(Key.F);
        public static bool NextTargetDown => D(Key.Tab);   // kurye: next order
        public static bool MouseHeld => Mouse.current != null && Mouse.current.leftButton.isPressed;
        public static bool ClickDown => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public static Vector2 MousePos => Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-1, -1);
        public static Vector2 MouseDelta => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        public static float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f;
#else
        public static bool Up => Auto.up || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
        public static bool Down => Auto.down || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
        public static bool Left => Auto.left || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
        public static bool Right => Auto.right || Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
        public static bool Brake => Auto.brake || Input.GetKey(KeyCode.Space);
        public static bool CamL => false;
        public static bool CamR => false;
        public static bool CamModeDown => Input.GetKeyDown(KeyCode.C);
        public static bool HornDown => Input.GetKeyDown(KeyCode.H);
        public static bool ResetCamDown => Input.GetKeyDown(KeyCode.R);
        public static bool MapDown => Input.GetKeyDown(KeyCode.M);
        public static bool PauseDown => Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
        public static bool AnyStartDown => Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space);
        public static bool AssistDown => Input.GetKeyDown(KeyCode.Y);
        public static bool TimeOfDayDown => Input.GetKeyDown(KeyCode.N);
        public static bool RainDown => Input.GetKeyDown(KeyCode.K);
        public static bool QualityDown => Input.GetKeyDown(KeyCode.G);
        public static bool ShopDown => Input.GetKeyDown(KeyCode.B);
        public static bool TalkHeld => Input.GetKey(KeyCode.V);
        public static bool SignalLeftDown => Input.GetKeyDown(KeyCode.Q);
        public static bool SignalRightDown => Input.GetKeyDown(KeyCode.E);
        public static bool HazardDown => Input.GetKeyDown(KeyCode.F);
        public static bool NextTargetDown => Input.GetKeyDown(KeyCode.Tab);
        public static bool MouseHeld => Input.GetMouseButton(0);
        public static bool ClickDown => Input.GetMouseButtonDown(0);
        public static Vector2 MousePos => Input.mousePosition;
        public static Vector2 MouseDelta => new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
        public static float Scroll => Input.mouseScrollDelta.y;
#endif
    }
}
