using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SariDolmus
{
    /// <summary>
    /// Thin input wrapper. The project uses the new Input System (activeInputHandler=1),
    /// but this also compiles against the legacy Input Manager. On phones the on-screen controls (UI/TouchControls.cs)
    /// are OR-ed in, and "mouse" means the finger: MousePos / ClickDown the one on a menu, MouseHeld / MouseDelta the
    /// one dragging on the free part of the screen (look around), Scroll a two-finger pinch.
    /// </summary>
    public static class Inp
    {
        /// <summary>Scripted input for automated tests (AutoShot). OR-ed with the real keys.</summary>
        public struct AutoKeys { public bool up, down, left, right, brake; }
        public static AutoKeys Auto;

        /// <summary>-1 (left) .. +1 (right): keys and scripted input all the way, a thumb on the on-screen wheel proportionally.</summary>
        public static float Steer => KeyLeft || KeyRight ? (KeyRight ? 1 : 0) - (KeyLeft ? 1 : 0) : TouchControls.SteerAxis;
        /// <summary>A thumb has the on-screen wheel (also in the middle, where Steer is 0) and no key overrides it.</summary>
        public static bool SteerAnalog => !KeyLeft && !KeyRight && TouchControls.SteerHeld;

#if ENABLE_INPUT_SYSTEM
        static bool K(Key k) => Keyboard.current != null && Keyboard.current[k].isPressed;
        static bool D(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
        public static bool Up => Auto.up || K(Key.W) || K(Key.UpArrow) || TouchControls.Held(Pad.Gas);
        public static bool Down => Auto.down || K(Key.S) || K(Key.DownArrow) || TouchControls.Held(Pad.Brake);
        static bool KeyLeft => Auto.left || K(Key.A) || K(Key.LeftArrow);
        static bool KeyRight => Auto.right || K(Key.D) || K(Key.RightArrow);
        public static bool Left => KeyLeft || TouchControls.Held(Pad.Left);
        public static bool Right => KeyRight || TouchControls.Held(Pad.Right);
        public static bool Brake => Auto.brake || K(Key.Space) || TouchControls.Held(Pad.Hand);
        public static bool CamL => false;   // Q / E are the indicators now; free look is mouse drag
        public static bool CamR => false;
        public static bool CamModeDown => D(Key.C) || TouchControls.Down(Pad.Camera);
        public static bool HornDown => D(Key.H) || TouchControls.Down(Pad.Horn);
        public static bool ResetCamDown => D(Key.R);
        public static bool MapDown => D(Key.M) || TouchControls.Down(Pad.Map);
        public static bool PauseDown => D(Key.Escape) || D(Key.P) || TouchControls.Down(Pad.Pause);
        /// <summary>Escape alone (Android's back key / gesture arrives as Escape).</summary>
        public static bool BackDown => D(Key.Escape);
        public static bool AnyStartDown => D(Key.Enter) || D(Key.Space);
        public static bool AssistDown => D(Key.Y);
        public static bool TimeOfDayDown => D(Key.N);
        public static bool RainDown => D(Key.K);
        public static bool QualityDown => D(Key.G);
        public static bool ShopDown => D(Key.B) || TouchControls.Down(Pad.Shop);
        public static bool TalkHeld => K(Key.V);
        public static bool SignalLeftDown => D(Key.Q) || TouchControls.Down(Pad.SignalLeft);
        public static bool SignalRightDown => D(Key.E) || TouchControls.Down(Pad.SignalRight);
        public static bool HazardDown => D(Key.F) || TouchControls.Down(Pad.Hazard);
        public static bool NextTargetDown => D(Key.Tab) || TouchControls.Down(Pad.Next);   // kurye: next order
        public static bool MouseHeld => Game.Mobile ? TouchControls.LookHeld : Mouse.current != null && Mouse.current.leftButton.isPressed;
        public static bool ClickDown => Game.Mobile ? TouchControls.UiBegan : Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public static Vector2 MousePos => Game.Mobile ? TouchControls.UiPosPx : Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-1, -1);
        public static Vector2 MouseDelta => Game.Mobile ? TouchControls.LookDelta : Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        public static float Scroll => Game.Mobile ? TouchControls.PinchScroll : Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f;
#else
        public static bool Up => Auto.up || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) || TouchControls.Held(Pad.Gas);
        public static bool Down => Auto.down || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) || TouchControls.Held(Pad.Brake);
        static bool KeyLeft => Auto.left || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
        static bool KeyRight => Auto.right || Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
        public static bool Left => KeyLeft || TouchControls.Held(Pad.Left);
        public static bool Right => KeyRight || TouchControls.Held(Pad.Right);
        public static bool Brake => Auto.brake || Input.GetKey(KeyCode.Space) || TouchControls.Held(Pad.Hand);
        public static bool CamL => false;
        public static bool CamR => false;
        public static bool CamModeDown => Input.GetKeyDown(KeyCode.C) || TouchControls.Down(Pad.Camera);
        public static bool HornDown => Input.GetKeyDown(KeyCode.H) || TouchControls.Down(Pad.Horn);
        public static bool ResetCamDown => Input.GetKeyDown(KeyCode.R);
        public static bool MapDown => Input.GetKeyDown(KeyCode.M) || TouchControls.Down(Pad.Map);
        public static bool PauseDown => Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P) || TouchControls.Down(Pad.Pause);
        public static bool BackDown => Input.GetKeyDown(KeyCode.Escape);
        public static bool AnyStartDown => Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space);
        public static bool AssistDown => Input.GetKeyDown(KeyCode.Y);
        public static bool TimeOfDayDown => Input.GetKeyDown(KeyCode.N);
        public static bool RainDown => Input.GetKeyDown(KeyCode.K);
        public static bool QualityDown => Input.GetKeyDown(KeyCode.G);
        public static bool ShopDown => Input.GetKeyDown(KeyCode.B) || TouchControls.Down(Pad.Shop);
        public static bool TalkHeld => Input.GetKey(KeyCode.V);
        public static bool SignalLeftDown => Input.GetKeyDown(KeyCode.Q) || TouchControls.Down(Pad.SignalLeft);
        public static bool SignalRightDown => Input.GetKeyDown(KeyCode.E) || TouchControls.Down(Pad.SignalRight);
        public static bool HazardDown => Input.GetKeyDown(KeyCode.F) || TouchControls.Down(Pad.Hazard);
        public static bool NextTargetDown => Input.GetKeyDown(KeyCode.Tab) || TouchControls.Down(Pad.Next);
        public static bool MouseHeld => Game.Mobile ? TouchControls.LookHeld : Input.GetMouseButton(0);
        public static bool ClickDown => Game.Mobile ? TouchControls.UiBegan : Input.GetMouseButtonDown(0);
        public static Vector2 MousePos => Game.Mobile ? TouchControls.UiPosPx : Input.mousePosition;
        public static Vector2 MouseDelta => Game.Mobile ? TouchControls.LookDelta : new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
        public static float Scroll => Game.Mobile ? TouchControls.PinchScroll : Input.mouseScrollDelta.y;
#endif
    }
}
