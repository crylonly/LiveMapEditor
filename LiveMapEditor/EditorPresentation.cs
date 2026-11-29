using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class EditorPresentation(EditorCamera camera)
{
    private Level? frameLevel;
    private EditorLayout layout;
    private float cameraBlend;
    private bool preserveWorldEffects;
    private Matrix? worldToBuffer;
    private Matrix? editorPresentationMatrix;
    private Matrix? presentationMatrix;
    private Matrix viewportTransform;
    private ViewCoordinates? frameView;
    private FieldInfo? frameLocalBuffers;
    private bool checkedFrameLocalBuffers;
    private Assembly? opacityAssembly;
    private ILHook? prepareOpacityHook;
    private ILHook? finishOpacityHook;

    public void Load()
    {
        IL.Celeste.Level.BeforeRender += PatchCameraHandoff;
        IL.Monocle.Camera.UpdateMatrices += PatchCameraTranslation;
        IL.Celeste.GameplayRenderer.Begin += PatchGameplayMatrix;
        IL.Celeste.Level.Render += PatchPresentation;
        IL.Celeste.Distort.Render += PatchDistortion;
        IL.Celeste.Glitch.Apply += PatchGlitch;
    }

    public void Unload()
    {
        ClearForegroundPreview();
        opacityAssembly = null;
        frameLocalBuffers = null;
        checkedFrameLocalBuffers = false;
        IL.Celeste.Glitch.Apply -= PatchGlitch;
        IL.Celeste.Distort.Render -= PatchDistortion;
        IL.Celeste.Level.Render -= PatchPresentation;
        IL.Celeste.GameplayRenderer.Begin -= PatchGameplayMatrix;
        IL.Monocle.Camera.UpdateMatrices -= PatchCameraTranslation;
        IL.Celeste.Level.BeforeRender -= PatchCameraHandoff;
    }

    public void PrepareForegroundPreview()
    {
        Assembly? assembly = Everest.Modules.FirstOrDefault(module =>
            module.Metadata.Name == "ExtendedVariantMode")?.GetType().Assembly;
        if (assembly == opacityAssembly) return;
        ClearForegroundPreview();
        opacityAssembly = assembly;
        if (assembly == null) return;

        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        Type? variant = assembly.GetType("ExtendedVariants.Variants.ForegroundEffectOpacity");
        MethodInfo? prepare = variant?.GetMethod("prepareForegroundOpacityEffect", flags, Type.EmptyTypes);
        MethodInfo? finish = variant?.GetMethod("finishForegroundOpacityEffect", flags, Type.EmptyTypes);
        if (prepare == null || finish == null)
        {
            Logger.Log(LogLevel.Warn, "LiveMapEditor", "ExtendedVariantMode's foreground opacity renderer was not found.");
            return;
        }
        try
        {
            prepareOpacityHook = new ILHook(prepare, PatchForegroundOpacity);
            finishOpacityHook = new ILHook(finish, PatchForegroundOpacity);
        }
        catch (Exception error)
        {
            ClearForegroundPreview();
            Logger.Log(LogLevel.Warn, "LiveMapEditor", $"Foreground opacity preview unavailable: {error.Message}");
        }
    }

    private void ClearForegroundPreview()
    {
        finishOpacityHook?.Dispose();
        prepareOpacityHook?.Dispose();
        finishOpacityHook = prepareOpacityHook = null;
    }

    private void PatchForegroundOpacity(ILContext il)
    {
        var cursor = new ILCursor(il);
        bool found = false;
        while (cursor.TryGotoNext(MoveType.After, instruction => instruction.Operand is GenericInstanceMethod call &&
            call.Name == "GetVariantValue" && call.DeclaringType.FullName == "ExtendedVariants.Variants.AbstractExtendedVariant" &&
            call.GenericArguments.Count == 1 && call.GenericArguments[0].MetadataType == MetadataType.Single))
        {
            // Preview globally hidden foregrounds while editing them without writing a variant override.
            cursor.EmitDelegate<Func<float, float>>(opacity => frameLevel != null && preserveWorldEffects && opacity == 0f ? 1f : opacity);
            found = true;
        }
        if (!found) throw new InvalidOperationException("Foreground opacity query was not found.");
    }

    public ViewCoordinates? Render(Level level, EditorLayout frameLayout, float freeCameraAmount,
        bool keepEffects, Action render)
    {
        var graphics = Engine.Instance.GraphicsDevice;
        Matrix originalScreen = Engine.ScreenMatrix;
        frameLevel = level;
        layout = frameLayout;
        cameraBlend = freeCameraAmount;
        preserveWorldEffects = keepEffects;
        worldToBuffer = editorPresentationMatrix = presentationMatrix = null;
        viewportTransform = Matrix.Identity;
        frameView = null;

        try
        {
            if (cameraBlend > 0)
                camera.Render(level, render);
            else
                render();
            return frameView;
        }
        finally
        {
            frameLevel = null;
            cameraBlend = 0;
            preserveWorldEffects = false;
            worldToBuffer = editorPresentationMatrix = presentationMatrix = null;
            frameView = null;
            Engine.ScreenMatrix = originalScreen;
            graphics.Viewport = Engine.Viewport;
        }
    }

    private void PatchCameraHandoff(ILContext il)
    {
        ILCursor cursor = new(il);
        cursor.GotoNext(MoveType.After, i => i.MatchCall(typeof(Calc).FullName!, "Floor"),
            i => i.MatchCallvirt<Camera>("set_Position"));
        cursor.Emit(OpCodes.Ldarg_0);
        cursor.EmitDelegate<Action<Level>>(level =>
        {
            if (cameraBlend > 0 && level == frameLevel)
                camera.ApplyForRender(level, cameraBlend);
        });
    }

    private void PatchCameraTranslation(ILContext il)
    {
        ILCursor cursor = new(il);
        cursor.GotoNext(MoveType.Before, i => i.MatchStfld<Camera>("matrix"));
        cursor.Emit(OpCodes.Ldarg_0);
        cursor.EmitDelegate<Func<Matrix, Camera, Matrix>>(camera.UseFractionalPosition);
    }

    private void PatchGameplayMatrix(ILContext il)
    {
        ILCursor cursor = new(il);
        cursor.GotoNext(MoveType.Before, IsSpriteBatchBegin);
        cursor.EmitDelegate<Func<Matrix, Matrix>>(matrix =>
        {
            if (frameLevel != null && Engine.Instance.GraphicsDevice.GetRenderTargets() is { Length: 1 } targets
                && ReferenceEquals(targets[0].RenderTarget, (RenderTarget2D)GameplayBuffers.Gameplay))
                worldToBuffer = matrix;
            return matrix;
        });
    }

    private void PatchPresentation(ILContext il)
    {
        ILCursor cursor = new(il);
        cursor.GotoNext(MoveType.After, i => i.MatchCall<Engine>("get_Viewport"),
            i => i.MatchCallvirt<GraphicsDevice>("set_Viewport"));
        cursor.EmitDelegate<Action>(ApplyViewport);

        cursor.GotoNext(MoveType.Before, i => i.MatchCall<Matrix>(nameof(Matrix.CreateScale)),
            i => i.MatchLdsfld<Engine>(nameof(Engine.ScreenMatrix)));
        cursor.Index++;
        cursor.EmitDelegate<Func<Matrix, Matrix>>(scale =>
        {
            if (cameraBlend > 0)
                editorPresentationMatrix = scale * Engine.ScreenMatrix * viewportTransform;
            return scale;
        });

        cursor.GotoNext(MoveType.After, i => i.MatchCall(typeof(ColorGrade).FullName!, "get_Effect"));
        // Other render hooks may insert calls between the matrix load and Begin.
        cursor.GotoNext(MoveType.Before, IsSpriteBatchBegin);
        cursor.EmitDelegate<Func<Matrix, Matrix>>(matrix =>
        {
            if (frameLevel != null)
            {
                // When the free camera is active it already handles motion.
                // Do not apply a second player-camera translation at the blit.
                matrix *= viewportTransform;
                if (editorPresentationMatrix is { } editorMatrix)
                    matrix = Matrix.Lerp(matrix, editorMatrix, cameraBlend);
                presentationMatrix = matrix;
                RestoreCompositeViewport();
            }
            return matrix;
        });

        cursor.GotoNext(MoveType.Before, i => i.Operand is MethodReference method
            && method.DeclaringType.FullName == typeof(SpriteBatch).FullName
            && method.Name == nameof(SpriteBatch.Draw) && method.Parameters.Count == 9
            && method.Parameters[1].ParameterType.FullName == typeof(Vector2).FullName
            && method.Parameters[6].ParameterType.MetadataType == MetadataType.Single);
        // Observe the evaluated arguments while leaving the actual Draw call
        // in Level.Render. Other IL hooks use that call as a landmark.
        MethodReference draw = (MethodReference)cursor.Next!.Operand;
        VariableDefinition[] arguments = draw.Parameters.Select(parameter =>
            new VariableDefinition(il.Method.Module.ImportReference(parameter.ParameterType))).ToArray();
        foreach (VariableDefinition argument in arguments)
            il.Body.Variables.Add(argument);
        for (int i = arguments.Length - 1; i >= 0; i--)
            cursor.Emit(OpCodes.Stloc, arguments[i]);
        foreach (int index in new[] { 0, 1, 2, 4, 5, 6, 7 })
            cursor.Emit(OpCodes.Ldloc, arguments[index]);
        cursor.EmitDelegate<LevelBlit>(CaptureLevelBuffer);
        foreach (VariableDefinition argument in arguments)
            cursor.Emit(OpCodes.Ldloc, argument);

        cursor.GotoNext(MoveType.Before, i => i.MatchLdfld<Level>("SubHudRenderer"));
        cursor.EmitDelegate<Action>(RestoreHudPresentation);
    }

    // These built-in effects move pixels nonlinearly after the camera pass.
    // Let the stock unwarped composite run while a world cursor is active.
    private void PatchDistortion(ILContext il)
    {
        ILCursor cursor = new(il);
        cursor.GotoNext(MoveType.After, i => i.MatchLdsfld(typeof(GFX).FullName!, nameof(GFX.FxDistort)));
        cursor.EmitDelegate<Func<Effect?, Effect?>>(effect => frameLevel != null && !preserveWorldEffects ? null : effect);
    }

    private void PatchGlitch(ILContext il)
    {
        ILCursor cursor = new(il);
        cursor.GotoNext(MoveType.After, i => i.MatchLdsfld(typeof(Glitch).FullName!, nameof(Glitch.Value)));
        cursor.EmitDelegate<Func<float, float>>(value => frameLevel != null && !preserveWorldEffects ? 0 : value);
    }

    private void ApplyViewport()
    {
        if (frameLevel == null || layout.World == layout.Frame)
            return;

        Rectangle world = layout.World;
        float scale = layout.WorldScale;
        // The integer raster viewport is a clip. Center the fractional blit
        // in it without feeding the rounded dimensions back into the scale.
        Vector2 inset = (new Vector2(world.Width, world.Height)
            - new Vector2(layout.Frame.Width, layout.Frame.Height) * scale) / 2;
        viewportTransform = Matrix.CreateScale(scale, scale, 1) * Matrix.CreateTranslation(new Vector3(inset, 0));
    }

    private void CaptureLevelBuffer(Texture2D texture, Vector2 position, Rectangle? source,
        float rotation, Vector2 origin, float scale, SpriteEffects effects)
    {
        if (worldToBuffer is { } cameraMatrix && presentationMatrix is { } batchMatrix
            && ReferenceEquals(texture, (RenderTarget2D)GameplayBuffers.Level))
        {
            // A layer compositor can restore the back buffer after the first
            // viewport assignment. Use the actual viewport of the level blit.
            RestoreCompositeViewport();
            Rectangle texels = source ?? texture.Bounds;
            Rectangle screenViewport = layout.World;
            bool flipX = (effects & SpriteEffects.FlipHorizontally) != 0;
            bool flipY = (effects & SpriteEffects.FlipVertically) != 0;
            Matrix bufferToScreen = Matrix.CreateTranslation(-texels.X, -texels.Y, 0)
                * Matrix.CreateScale(flipX ? -1 : 1, flipY ? -1 : 1, 1)
                * Matrix.CreateTranslation((flipX ? texels.Width : 0) - origin.X,
                    (flipY ? texels.Height : 0) - origin.Y, 0)
                * Matrix.CreateScale(scale, scale, 1) * Matrix.CreateRotationZ(rotation)
                * Matrix.CreateTranslation(new Vector3(position, 0)) * batchMatrix
                * Matrix.CreateTranslation(screenViewport.X, screenViewport.Y, 0);
            frameView = new ViewCoordinates(cameraMatrix, bufferToScreen, screenViewport, texels);
        }
    }

    private void RestoreCompositeViewport()
    {
        var graphics = Engine.Instance.GraphicsDevice;
        Rectangle viewport = TargetViewport(graphics, layout.World);
        if (graphics.Viewport.Bounds != viewport)
            graphics.Viewport = new Viewport(viewport);
    }

    private Rectangle TargetViewport(GraphicsDevice graphics, Rectangle screen)
    {
        Point frameOrigin = layout.Frame.Location;
        if (frameOrigin == Point.Zero || graphics.GetRenderTargets() is not { Length: 1 } targets)
            return screen;

        // DBBHelper copies this buffer at (0, 0) inside Engine.Viewport.
        // Its pixel origin is the game's frame, even when the frame is letterboxed.
        if (!checkedFrameLocalBuffers)
        {
            Assembly? dbb = Everest.Modules.FirstOrDefault(module => module.Metadata.Name == "DBBHelper")
                ?.GetType().Assembly;
            frameLocalBuffers = dbb?.GetType("Celeste.Mod.DBBHelper.Mechanism.DBBGamePlayBuffers")
                ?.GetField("DBBRenderTargets", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            checkedFrameLocalBuffers = true;
        }
        if (frameLocalBuffers?.GetValue(null) is IReadOnlyDictionary<string, VirtualRenderTarget> buffers
            && buffers.TryGetValue("TmpGameContent", out VirtualRenderTarget? content)
            && ReferenceEquals(targets[0].RenderTarget, content.Target))
            screen.Offset(-frameOrigin.X, -frameOrigin.Y);
        return screen;
    }

    // HUD and SubHUD use native screen coordinates, after the world and its debug pass.
    private void RestoreHudPresentation()
    {
        if (frameLevel != null)
        {
            var graphics = Engine.Instance.GraphicsDevice;
            graphics.Viewport = new Viewport(TargetViewport(graphics, layout.Frame));
        }
    }

    private static bool IsSpriteBatchBegin(Instruction instruction) =>
        instruction.Operand is MethodReference method && method.DeclaringType.FullName == typeof(SpriteBatch).FullName
        && method.Name == nameof(SpriteBatch.Begin) && method.Parameters.Count == 7;

    private delegate void LevelBlit(Texture2D texture, Vector2 position, Rectangle? source,
        float rotation, Vector2 origin, float scale, SpriteEffects effects);
}
