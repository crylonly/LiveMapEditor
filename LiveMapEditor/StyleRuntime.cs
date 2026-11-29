using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using Monocle;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class StyleRuntime
{
    private sealed class LoadCapture(MapData map)
    {
        public MapData Map { get; } = map;
        public Backdrop[]? Foreground;
        public Backdrop[]? Background;
        public StyleState? State;
    }

    private readonly ConditionalWeakTable<Level, LoadCapture> loads = new();
    [ThreadStatic] private static LoadCapture? loading;
    private readonly Dictionary<Guid, Backdrop> live = new();
    private readonly HashSet<Guid> hidden = new();
    private Guid? solo;
    private readonly HashSet<Backdrop> hiddenInstances = new();
    private Level? level;
    private StyleState? applied;
    private Assembly? hiResAssembly;
    private ILHook? hiResVisibility;
    public bool HideAll { get; set; }
    private static readonly HashSet<string> Direct = new(StringComparer.Ordinal)
    {
        "x", "y", "speedx", "speedy", "scrollx", "scrolly", "flipx", "flipy", "loopx", "loopy", "alpha", "color"
    };

    public void Load()
    {
        On.Celeste.MapData.CreateBackdrops += Capture;
        IL.Celeste.BackdropRenderer.BeforeRender += FilterVisibility;
        IL.Celeste.BackdropRenderer.Render += FilterVisibility;
    }

    public void Unload()
    {
        hiResVisibility?.Dispose();
        hiResVisibility = null;
        hiResAssembly = null;
        On.Celeste.MapData.CreateBackdrops -= Capture;
        IL.Celeste.BackdropRenderer.BeforeRender -= FilterVisibility;
        IL.Celeste.BackdropRenderer.Render -= FilterVisibility;
        if (level != null) End(level);
    }

    public void PrepareHiResVisibility()
    {
        Assembly? assembly = Everest.Modules.FirstOrDefault(module =>
            module.Metadata.Name == "SorbetHelper")?.GetType().Assembly;
        if (assembly == hiResAssembly) return;
        hiResVisibility?.Dispose();
        hiResVisibility = null;
        hiResAssembly = assembly;
        if (assembly == null) return;

        // Sorbet renders these Backdrops through a SubHUD entity. Filter the
        // entity's backdrop loop so the entity and its native state stay intact.
        const string renderer = "Celeste.Mod.SorbetHelper.Backdrops.HiResBackdrop+HiResBackdropRenderer";
        MethodInfo? method = assembly.GetType(renderer)?.GetMethod(nameof(Entity.Render),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, Type.EmptyTypes);
        if (method == null) return;
        try
        {
            hiResVisibility = new ILHook(method, il => FilterVisibility(il, entityRenderer: true));
        }
        catch (Exception error)
        {
            Logger.Log(LogLevel.Warn, "LiveMapEditor", $"SorbetHelper backdrop visibility unavailable: {error.Message}");
        }
    }

    public void LoadChapter(MapData map, MapDocument? document, Action load, Func<Level> loadedLevel)
    {
        StyleState? edits = document?.ModifiedStyles;
        var capture = new LoadCapture(map) { State = edits };
        LoadCapture? prior = loading;
        Element? bg = map.Background, fg = map.Foreground;
        Element? runtimeBg = bg, runtimeFg = fg;
        loading = capture;
        try
        {
            bool nestedBg = StyleState.HasNestedApply(bg), nestedFg = StyleState.HasNestedApply(fg);
            if (edits != null)
            {
                StyleState original = document!.OriginalStyles;
                if (nestedBg || !ReferenceEquals(edits.Background, original.Background))
                    runtimeBg = edits.PackRuntime(StyleLayer.Background, bg);
                if (nestedFg || !ReferenceEquals(edits.Foreground, original.Foreground))
                    runtimeFg = edits.PackRuntime(StyleLayer.Foreground, fg);
            }
            else if (nestedBg || nestedFg)
            {
                // MapData already owns the two native layer elements at this point.
                var runtimeTree = new Element { Children = [new Element { Name = "Style",
                    Children = new[] { bg, fg }.OfType<Element>().ToList() }] };
                var state = StyleState.Read(runtimeTree);
                if (nestedBg) runtimeBg = state.PackRuntime(StyleLayer.Background, bg);
                if (nestedFg) runtimeFg = state.PackRuntime(StyleLayer.Foreground, fg);
            }
            if (!ReferenceEquals(runtimeBg, bg)) map.Background = runtimeBg;
            if (!ReferenceEquals(runtimeFg, fg)) map.Foreground = runtimeFg;
            load();
            if (loadedLevel() is { } current)
                loads.AddOrUpdate(current, capture);
        }
        finally
        {
            if (!ReferenceEquals(runtimeBg, bg)) map.Background = bg;
            if (!ReferenceEquals(runtimeFg, fg)) map.Foreground = fg;
            loading = prior;
        }
    }

    private static List<Backdrop> Capture(On.Celeste.MapData.orig_CreateBackdrops orig, MapData map, Element element)
    {
        List<Backdrop> result = orig(map, element);
        if (loading is { } capture && ReferenceEquals(map, capture.Map))
        {
            if (ReferenceEquals(element, map.Background) && capture.Background == null)
                capture.Background = result.ToArray();
            else if (ReferenceEquals(element, map.Foreground) && capture.Foreground == null)
                capture.Foreground = result.ToArray();
        }
        return result;
    }

    public void Bind(Level target, MapDocument document)
    {
        if (level == target) return;
        live.Clear();
        hidden.Clear();
        solo = null;
        hiddenInstances.Clear();
        level = target;
        loads.TryGetValue(target, out LoadCapture? capture);
        StyleState state = capture?.State ?? document.OriginalStyles;
        BindLayer(StyleLayer.Background, capture?.Background ?? target.Background.Backdrops.ToArray());
        BindLayer(StyleLayer.Foreground, capture?.Foreground ?? target.Foreground.Backdrops.ToArray());
        applied = state;
        if (!ReferenceEquals(state, document.Styles)) Sync(document.Styles);

        void BindLayer(StyleLayer layer, Backdrop[] instances)
        {
            StyleRow[] rows = state.Rows(layer).ToArray();
            if (rows.Length != instances.Length)
            {
                Logger.Log(LogLevel.Warn, "LiveMapEditor", $"Native {layer} style list differs from map source ({instances.Length}/{rows.Length}).");
                return;
            }
            for (int i = 0; i < rows.Length; i++) live[rows[i].Id] = instances[i];
        }
    }

    public Backdrop? Instance(Guid id) => live.GetValueOrDefault(id);
    public bool CanPreview(Guid id, string field) =>
        Direct.Contains(field) && applied?.Find(id) is { Group: null, Element.Name: "parallax" } && Instance(id)?.GetType() == typeof(Parallax);
    public bool IsHidden(Guid id)
    {
        if (applied?.Find(id) is not { } row) return hidden.Contains(id);
        if (solo is { } selected && applied.Find(selected) is { } selection)
            return applied.Node(selection.Layer, selected)?.Contains(id) != true &&
                applied.Node(row.Layer, id)?.Contains(selected) != true;
        if (hidden.Contains(id)) return true;
        for (Guid? parent = row.GroupId; parent is { } key; parent = applied.Find(key)?.GroupId)
            if (hidden.Contains(key)) return true;
        return false;
    }

    public void ToggleSolo(Guid id)
    {
        solo = solo == id ? null : id;
        RebuildHidden();
    }

    public void ToggleHidden(Guid id)
    {
        if (!hidden.Add(id)) hidden.Remove(id);
        RebuildHidden();
    }

    public void ClearHidden()
    {
        hidden.Clear();
        solo = null;
        hiddenInstances.Clear();
    }

    public void End(Level target)
    {
        if (level != target) return;
        level = null;
        applied = null;
        live.Clear();
        ClearHidden();
    }

    public void Sync(StyleState state)
    {
        if (level == null || applied == null || ReferenceEquals(applied, state))
            return;
        Dictionary<Guid, Backdrop> stage = new();
        var directs = new List<(Parallax Instance, StyleRow Before, StyleRow After)>();
        try
        {
            foreach (StyleLayer layer in Enum.GetValues<StyleLayer>())
                foreach (StyleRow row in state.Rows(layer))
                {
                    StyleRow? previous = applied.Find(row.Id);
                    if (previous != null && Same(previous, row))
                        continue;
                    if (previous != null && live.GetValueOrDefault(row.Id) is Parallax parallax &&
                        parallax.GetType() == typeof(Parallax) && row.Element.Name == "parallax" && CanUpdate(previous, row))
                        directs.Add((parallax, previous, row));
                    else
                        stage[row.Id] = Create(row);
                }
        }
        catch
        {
            foreach (Backdrop instance in stage.Values) Release(instance);
            throw;
        }

        foreach (var (instance, before, after) in directs)
            UpdateParallax(instance, before, after);
        foreach (StyleLayer layer in Enum.GetValues<StyleLayer>())
        {
            var renderer = Renderer(layer);
            var managed = live.Values.ToHashSet();
            var others = renderer.Backdrops.Where(backdrop => !managed.Contains(backdrop)).ToArray();
            // Keep helper-injected items at their relative boundary around the native list.
            int prefix = renderer.Backdrops.TakeWhile(backdrop => !managed.Contains(backdrop)).Count();
            var next = others.Take(prefix).ToList();
            foreach (StyleRow row in state.Rows(layer))
            {
                Backdrop? instance = stage.GetValueOrDefault(row.Id) ?? live.GetValueOrDefault(row.Id);
                if (instance == null) continue;
                instance.Renderer = renderer;
                next.Add(instance);
            }
            next.AddRange(others.Skip(prefix));
            renderer.Backdrops.Clear();
            renderer.Backdrops.AddRange(next);
        }

        foreach (var (id, backdrop) in live.ToArray())
            if (stage.ContainsKey(id) || state.Find(id) == null)
            {
                Release(backdrop);
                live.Remove(id);
            }
        foreach (var (id, backdrop) in stage) live[id] = backdrop;
        applied = state;
        RebuildHidden();
    }

    private Backdrop Create(StyleRow row)
    {
        var container = new Element { Name = row.Layer == StyleLayer.Foreground ? "Foregrounds" : "Backgrounds",
            Children = [StyleState.RuntimeNode(row)] };
        List<Backdrop> created = level!.Session.MapData.CreateBackdrops(container);
        if (created.Count != 1)
        {
            foreach (Backdrop unexpected in created) Release(unexpected);
            throw new InvalidDataException(F($"Everest could not create one backdrop for {row.Element.Name} (created {created.Count})."));
        }
        Backdrop instance = created[0];
        instance.Renderer = Renderer(row.Layer);
        if (instance.IsVisible(level))
        {
            instance.Visible = true;
            if (instance is Parallax) SetParallaxFade((Parallax)instance) = 1;
        }
        return instance;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "fadeIn")]
    private static extern ref float SetParallaxFade(Parallax parallax);

    private BackdropRenderer Renderer(StyleLayer layer) => layer == StyleLayer.Foreground ? level!.Foreground : level!.Background;

    private void Release(Backdrop instance)
    {
        try { instance.Ended(level!); }
        catch (Exception error) { Logger.Log(LogLevel.Warn, "LiveMapEditor", $"Backdrop cleanup ({instance.GetType().Name}): {error.Message}"); }
        instance.Renderer = null;
    }

    private static bool Same(StyleRow a, StyleRow b) => a.Layer == b.Layer &&
        (ReferenceEquals(a.Group, b.Group) ||
         a.Group != null && b.Group != null && !Different(a.Group.Attributes, b.Group.Attributes).Any(key => key != "_name"))
        && SameElement(a.Element, b.Element);
    private static bool SameElement(Element a, Element b) => a.Name == b.Name &&
        !Different(a.Attributes, b.Attributes).Any() &&
        MapBinary.Children(a).Count() == MapBinary.Children(b).Count() &&
        MapBinary.Children(a).Zip(MapBinary.Children(b), SameElement).All(same => same);
    private static IEnumerable<string> Different(Dictionary<string, object>? a, Dictionary<string, object>? b)
    {
        IEnumerable<string> keys = a == null ? [] : a.Keys;
        return keys.Union(b == null ? [] : b.Keys).Where(key => !Equals(a?.GetValueOrDefault(key), b?.GetValueOrDefault(key)));
    }
    private static bool CanUpdate(StyleRow a, StyleRow b) => a.Group == null && b.Group == null &&
        !MapBinary.Children(a.Element).Any() && !MapBinary.Children(b.Element).Any() &&
        Different(a.Element.Attributes, b.Element.Attributes).All(Direct.Contains);

    private static void UpdateParallax(Parallax current, StyleRow before, StyleRow after)
    {
        Element a = before.Element, b = after.Element;
        current.Position += new Vector2(b.AttrFloat("x") - a.AttrFloat("x"), b.AttrFloat("y") - a.AttrFloat("y"));
        current.Speed = new Vector2(b.AttrFloat("speedx"), b.AttrFloat("speedy"));
        current.Scroll = new Vector2(b.AttrFloat("scrollx", 1), b.AttrFloat("scrolly", 1));
        current.Color = Calc.HexToColor(b.Attr("color", "FFFFFF")) * b.AttrFloat("alpha", 1);
        current.LoopX = b.AttrBool("loopx", true); current.LoopY = b.AttrBool("loopy", true);
        current.FlipX = b.AttrBool("flipx"); current.FlipY = b.AttrBool("flipy");
    }

    private void RebuildHidden()
    {
        hiddenInstances.Clear();
        foreach (var (id, backdrop) in live)
            if (IsHidden(id)) hiddenInstances.Add(backdrop);
    }

    private void FilterVisibility(ILContext il) => FilterVisibility(il, entityRenderer: false);

    private void FilterVisibility(ILContext il, bool entityRenderer)
    {
        var cursor = new ILCursor(il);
        bool found = false;
        while (cursor.TryGotoNext(MoveType.Before, i => i.MatchLdfld<Backdrop>(nameof(Backdrop.Visible))))
        {
            // The backdrop being visited belongs to this pass even if its Renderer
            // back-reference has not been set by the native update loop.
            cursor.Emit(OpCodes.Dup);
            cursor.Index++;
            if (entityRenderer)
            {
                cursor.Emit(OpCodes.Ldarg_0);
                cursor.EmitDelegate<Func<Entity, Scene>>(renderer => renderer.Scene);
            }
            else
                cursor.Emit(OpCodes.Ldarg_1);
            cursor.EmitDelegate<Func<Backdrop, bool, Scene, bool>>(ShouldRender);
            found = true;
        }
        if (entityRenderer && !found)
            throw new InvalidOperationException("The high-resolution backdrop visibility check was not found.");
    }

    // Captured stylegrounds can be replayed by a helper-owned renderer for this same scene.
    private bool ShouldRender(Backdrop backdrop, bool visible, Scene scene) =>
        visible && (scene != level || !HideAll && !hiddenInstances.Contains(backdrop));
}
