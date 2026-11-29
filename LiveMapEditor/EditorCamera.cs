using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class EditorCamera
{
    private Vector2 position;
    private Vector2 origin;
    private float angle;
    private float nativeZoom;
    private float targetZoom = 1;
    private bool hasCamera;
    private bool dragging;
    private Vector2 previousMouse;
    private Vector2 anchorBuffer;
    private Vector2 anchorWorld;
    private Composition composition;

    public float Zoom { get; private set; } = 1;
    public bool Dragging => dragging;
    public void CancelDrag() => dragging = false;
    public Camera? FractionalCamera { get; private set; }

    public void Reset()
    {
        hasCamera = false;
        Zoom = targetZoom = 1;
        dragging = false;
    }

    public void Update(EditorInput input, Vector2 mouse, ViewCoordinates? displayed, float delta, Vector2? panStart, float threshold)
    {
        if (!input.MiddleHeld || displayed == null)
            dragging = false;

        if (displayed is { } view && hasCamera)
        {
            bool overWorld = view.TryPick(mouse, out _);
            Vector2 worldDelta = Vector2.Zero;
            if (!dragging && input.MiddleHeld && panStart is { } start)
            {
                dragging = true;
                Vector2 movement = mouse - start;
                previousMouse = start + Vector2.Normalize(movement) * Math.Min(threshold, movement.Length());
            }

            if (dragging)
            {
                Vector2 bufferDelta = Vector2.TransformNormal(previousMouse - mouse, view.ScreenToBuffer);
                worldDelta = Vector2.TransformNormal(bufferDelta, view.BufferToWorld);
                position += worldDelta;
                anchorWorld += worldDelta;
            }
            previousMouse = mouse;

            if (overWorld && input.WheelSteps != 0)
            {
                float next = Math.Clamp(targetZoom * MathF.Pow(1.2f, input.WheelSteps), 0.5f, 4f);
                if (next != targetZoom)
                {
                    anchorBuffer = view.BufferAt(mouse + new Vector2(0.5f));
                    anchorWorld = view.WorldAtBuffer(anchorBuffer) + worldDelta;
                    targetZoom = next;
                }
            }
        }

        if (Zoom == targetZoom)
            return;

        float remaining = MathF.Exp(-16 * delta);
        Zoom = targetZoom + (Zoom - targetZoom) * remaining;
        if (MathF.Abs(Zoom - targetZoom) < 0.0001f)
            Zoom = targetZoom;
        position = anchorWorld - BufferOffsetToWorld(anchorBuffer);
    }

    private Vector2 BufferOffsetToWorld(Vector2 buffer) =>
        Vector2.Transform((buffer - Floor(origin)) / (nativeZoom * Zoom), Matrix.CreateRotationZ(-angle));

    // Invoked after Level.BeforeRender's stock shake and pixel snap, before
    // lighting, the gameplay batch and other camera-dependent render passes.
    public void ApplyForRender(Level level, float amount)
    {
        Camera camera = level.Camera;
        if (!hasCamera)
        {
            position = camera.Position;
            origin = camera.Origin;
            angle = camera.Angle;
            nativeZoom = camera.Zoom;
            composition = Composition.Read(level);
            hasCamera = true;
            return;
        }

        FractionalCamera = camera;
        camera.Position = Vector2.Lerp(camera.Position, position, amount);
        camera.Origin = Vector2.Lerp(camera.Origin, origin, amount);
        camera.Angle = MathHelper.Lerp(camera.Angle, angle, amount);
        camera.Zoom = MathHelper.Lerp(camera.Zoom, nativeZoom * Zoom, amount);
        Composition.Lerp(Composition.Read(level), composition, amount).Apply(level);
    }

    public void Render(Level level, Action render)
    {
        Camera camera = level.Camera;
        var oldTransform = (camera.Position, camera.Origin, camera.Zoom, camera.Angle);
        Composition oldComposition = Composition.Read(level);
        try
        {
            render();
        }
        finally
        {
            FractionalCamera = null;
            (camera.Position, camera.Origin, camera.Zoom, camera.Angle) = oldTransform;
            oldComposition.Apply(level);
        }
    }

    public Matrix UseFractionalPosition(Matrix matrix, Camera camera) =>
        ReferenceEquals(camera, FractionalCamera)
            ? Matrix.CreateTranslation(new Vector3(Floor(camera.Position) - camera.Position, 0)) * matrix
            : matrix;

    // Match the floors in Camera.UpdateMatrices even if another mod detours Calc.Floor.
    private static Vector2 Floor(Vector2 value) => new(MathF.Floor(value.X), MathF.Floor(value.Y));

    private readonly record struct Composition(float Zoom, float Target, Vector2 Focus, float Padding)
    {
        public static Composition Read(Level level) => new(level.Zoom, level.ZoomTarget, level.ZoomFocusPoint, level.ScreenPadding);
        public static Composition Lerp(Composition from, Composition to, float amount) => new(
            MathHelper.Lerp(from.Zoom, to.Zoom, amount), MathHelper.Lerp(from.Target, to.Target, amount),
            Vector2.Lerp(from.Focus, to.Focus, amount), MathHelper.Lerp(from.Padding, to.Padding, amount));
        public void Apply(Level level) =>
            (level.Zoom, level.ZoomTarget, level.ZoomFocusPoint, level.ScreenPadding) = (Zoom, Target, Focus, Padding);
    }
}
