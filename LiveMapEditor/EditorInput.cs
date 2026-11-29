using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class EditorInput
{
    private KeyboardState previousKeys;
    private MouseState mouseNow;
    private MouseState previousMouse;
    private readonly Dictionary<ButtonBinding, GamePadState> previousPads = new();
    private bool wasFocused;
    private readonly (GamePadState Current, GamePadState Previous)[] gamePads = new (GamePadState, GamePadState)[4];
    private readonly HashSet<Keys> reserved = [];
    private (KeyboardState Current, KeyboardState Previous, MouseState Mouse, MouseState PreviousMouse)? unfiltered;
    private bool captureMouse;
    private static readonly Keys[] EditorKeys = [Keys.P, Keys.G, Keys.Escape, Keys.Delete];
    private static readonly Keys[] EditorChords = [Keys.A, Keys.C, Keys.V, Keys.Z, Keys.Y, Keys.R, Keys.X];

    public KeyboardState KeysNow { get; private set; }
    public bool Focused { get; private set; }
    public bool LeftPressed { get; private set; }
    public bool LeftHeld { get; private set; }
    public bool RightPressed { get; private set; }
    public bool RightHeld => Focused && mouseNow.RightButton == ButtonState.Pressed;
    public bool MiddlePressed { get; private set; }
    public bool MiddleHeld { get; private set; }
    public float WheelSteps { get; private set; }
    public bool PointerPressed => LeftPressed || RightPressed || MiddlePressed;
    public bool PointerHeld => LeftHeld || RightHeld || MiddleHeld;
    public bool LostFocus { get; private set; }

    public bool Pressed(Keys key) => Focused && KeysNow.IsKeyDown(key) && previousKeys.IsKeyUp(key);
    public bool Held(Keys key) => Focused && KeysNow.IsKeyDown(key);
    public bool Control => Held(Keys.LeftControl) || Held(Keys.RightControl);
    public bool Shift => Held(Keys.LeftShift) || Held(Keys.RightShift);

    // Read the configured inputs directly so the toggle remains available
    // when the editor is suspending the game's virtual input bindings.
    public bool TogglePressed(ButtonBinding binding, bool ignoreMiddle = false)
    {
        GamePadState pad = binding.Buttons.Count > 0 ? GamePad.GetState(PlayerIndex.One) : default;
        GamePadState previousPad = previousPads.GetValueOrDefault(binding);
        bool controller = binding.Buttons.Any(button =>
            button != 0 && pad.IsButtonDown(button) && previousPad.IsButtonUp(button));
        previousPads[binding] = pad;

        return Focused && (controller || binding.Keys.Any(Pressed) || binding.MouseButtons.Any(button => button switch
        {
            MInput.MouseData.MouseButtons.Left => LeftPressed,
            MInput.MouseData.MouseButtons.Right => RightPressed,
            MInput.MouseData.MouseButtons.Middle => !ignoreMiddle && MiddlePressed,
            MInput.MouseData.MouseButtons.XButton1 => Edge(mouseNow.XButton1, previousMouse.XButton1),
            MInput.MouseData.MouseButtons.XButton2 => Edge(mouseNow.XButton2, previousMouse.XButton2),
            _ => false
        }));
    }

    public void Sample(bool focused)
    {
        KeysNow = Keyboard.GetState();
        MouseState mouse = mouseNow = Mouse.GetState();
        LostFocus = wasFocused && !focused;
        Focused = focused && wasFocused;
        wasFocused = focused;
        LeftPressed = Focused && Edge(mouse.LeftButton, previousMouse.LeftButton);
        LeftHeld = Focused && mouse.LeftButton == ButtonState.Pressed;
        RightPressed = Focused && Edge(mouse.RightButton, previousMouse.RightButton);
        MiddlePressed = Focused && Edge(mouse.MiddleButton, previousMouse.MiddleButton);
        MiddleHeld = Focused && mouse.MiddleButton == ButtonState.Pressed;
        WheelSteps = Focused ? unchecked(mouse.ScrollWheelValue - previousMouse.ScrollWheelValue) / 120f : 0;
    }

    public void FinishFrame()
    {
        previousKeys = KeysNow;
        previousMouse = mouseNow;
    }

    private static bool Edge(ButtonState current, ButtonState previous) =>
        current == ButtonState.Pressed && previous == ButtonState.Released;

    public void SuppressGameplayKey(Keys key) => reserved.Add(key);

    public void RouteGameplay(bool editing, bool windowInput, ButtonBinding save)
    {
        reserved.RemoveWhere(KeysNow.IsKeyUp);
        captureMouse = editing || windowInput;
        if (!editing) return;
        foreach (Keys key in EditorKeys)
            if (Held(key)) reserved.Add(key);
        if (!Control) return;
        foreach (Keys key in EditorChords)
            if (Held(key)) reserved.Add(key);
        foreach (Keys key in save.Keys)
            if (Held(key)) reserved.Add(key);
        if (EditorChords.Any(Held) || save.Keys.Any(Held))
        {
            if (Held(Keys.LeftControl)) reserved.Add(Keys.LeftControl);
            if (Held(Keys.RightControl)) reserved.Add(Keys.RightControl);
        }
    }

    public void FilterGameplayBindings()
    {
        if (reserved.Count == 0 && !captureMouse) return;
        var keyboard = MInput.Keyboard;
        var mouse = MInput.Mouse;
        unfiltered = (keyboard.CurrentState, keyboard.PreviousState, mouse.CurrentState, mouse.PreviousState);
        if (reserved.Count != 0)
        {
            keyboard.CurrentState = Filter(keyboard.CurrentState);
            keyboard.PreviousState = Filter(keyboard.PreviousState);
        }
        if (captureMouse)
        {
            mouse.CurrentState = FilterButtons(mouse.CurrentState);
            mouse.PreviousState = FilterButtons(mouse.PreviousState);
        }

        KeyboardState Filter(KeyboardState state) => new(state.GetPressedKeys().Where(key => !reserved.Contains(key)).ToArray());
        static MouseState FilterButtons(MouseState state) => new(state.X, state.Y, state.ScrollWheelValue,
            ButtonState.Released, ButtonState.Released, ButtonState.Released, state.XButton1, state.XButton2);
    }

    public void RestoreGameplayBindings()
    {
        if (unfiltered is not { } state) return;
        MInput.Keyboard.CurrentState = state.Current;
        MInput.Keyboard.PreviousState = state.Previous;
        MInput.Mouse.CurrentState = state.Mouse;
        MInput.Mouse.PreviousState = state.PreviousMouse;
        unfiltered = null;
    }

    // FNA GetState already converts SDL window coordinates to back-buffer pixels.
    public static Vector2 ScreenMouse()
    {
        MouseState mouse = Mouse.GetState();
        return new Vector2(mouse.X, mouse.Y);
    }

    // Virtual axes cache their values during this call, so MInput.Disabled alone
    // is insufficient. Give the virtual bindings one neutral input sample.
    public void UpdateNeutralBindings(Action update)
    {
        var keyboard = MInput.Keyboard;
        var mouse = MInput.Mouse;
        var keyboardState = (keyboard.CurrentState, keyboard.PreviousState);
        var mouseState = (mouse.CurrentState, mouse.PreviousState);
        keyboard.CurrentState = keyboard.PreviousState = default;
        mouse.CurrentState = mouse.PreviousState = default;
        for (int i = 0; i < gamePads.Length; i++)
        {
            var pad = MInput.GamePads[i];
            gamePads[i] = (pad.CurrentState, pad.PreviousState);
            pad.CurrentState = pad.PreviousState = default;
        }

        try
        {
            update();
        }
        finally
        {
            (keyboard.CurrentState, keyboard.PreviousState) = keyboardState;
            (mouse.CurrentState, mouse.PreviousState) = mouseState;
            for (int i = 0; i < gamePads.Length; i++)
            {
                var pad = MInput.GamePads[i];
                (pad.CurrentState, pad.PreviousState) = gamePads[i];
            }
        }
    }
}

