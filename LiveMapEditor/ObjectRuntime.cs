using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal enum ObjectApplyState { NeedsReload, WaitingForPlayer, Failed }

internal sealed class ObjectRuntime
{
    private sealed class Owned
    {
        public List<Entity> Roots { get; } = [];
        public HashSet<Entity> Members { get; } = [];
        public EntityData? Data;
        public Rectangle? ColliderAtLoad;
        public bool CustomLoader;
        public bool Unsafe(Level level) => Roots.Any(UnsafeEntity) || Members.Any(UnsafeEntity)
            || (!CustomLoader && Roots.Count > 1) || Roots.Any(entity => entity.Scene != null && entity.Scene != level);
    }

    private sealed record PendingObject(MapObject Item, Owned Group);

    private sealed class RoomLoad(Level level)
    {
        public Level Level { get; } = level;
        public Dictionary<ObjectKey, Owned> Groups { get; } = new();
        public Dictionary<Entity, Owned> Owners { get; } = new();
        public string Name { get; } = level.Session.Level;
        public void Register(Owned group, Entity entity, bool root)
        {
            if (Owners.TryAdd(entity, group)) group.Members.Add(entity);
            if (root && !group.Roots.Contains(entity)) group.Roots.Add(entity);
        }
    }

    [ThreadStatic] private static RoomLoad? loading;
    [ThreadStatic] private static Owned? adding;
    [ThreadStatic] private static Entity? lifecycleEntity;
    [ThreadStatic] private static (RoomLoad Room, Owned Group)? staging;
    [ThreadStatic] private static EntityData? customData;
    private readonly ConditionalWeakTable<Level, RoomLoad> native = new();
    private readonly Dictionary<Guid, ObjectApplyState> deferred = [];
    private readonly Dictionary<Guid, PendingObject> pending = [];
    private readonly Dictionary<Guid, MapObject> applied = [];
    private bool tracksLifecycle;
    private NativeObjectFactory? factory;
    private RoomLoad? current;
    private RoomDocument? room;
    private MapObject[] requested = [];
    private static readonly FieldInfo? nativeData = typeof(Level).GetField("_currentEntityData", BindingFlags.Static | BindingFlags.NonPublic);
    private static readonly FieldInfo? nativeTriggers = typeof(Level).GetField("_isLoadingTriggers", BindingFlags.Static | BindingFlags.NonPublic);
    private static readonly FieldInfo? triggersInside = typeof(Player).GetField("triggersInside", BindingFlags.Instance | BindingFlags.NonPublic);

    public void Load()
    {
        IL.Monocle.EntityList.UpdateLists += ObserveLifecycle;
        On.Monocle.EntityList.UpdateLists += UpdateLists;
        On.Monocle.EntityList.Add_Entity += OnAdd;
        On.Celeste.Level.LoadCustomEntity += TrackCustomEntity;
    }

    public void Unload()
    {
        On.Monocle.EntityList.Add_Entity -= OnAdd;
        On.Celeste.Level.LoadCustomEntity -= TrackCustomEntity;
        On.Monocle.EntityList.UpdateLists -= UpdateLists;
        IL.Monocle.EntityList.UpdateLists -= ObserveLifecycle;
        current = null;
        room = null;
    }

    public void LoadRoom(Level level, RoomDocument? document, Action load)
    {
        var capture = new RoomLoad(level);
        RoomLoad? previous = loading;
        loading = capture;
        native.AddOrUpdate(level, capture);
        try
        {
            if (document != null && !document.Objects.SequenceEqual(document.OriginalObjects))
                LoadEditedObjects(level.Session.LevelData, document, load);
            else
                load();
        }
        finally { loading = previous; }
    }

    private static void LoadEditedObjects(LevelData data, RoomDocument document, Action load)
    {
        LevelData rebuilt = document.RebuildObjectData();
        var (entities, triggers, spawns) = (data.Entities, data.Triggers, data.Spawns);
        try
        {
            data.Entities = rebuilt.Entities;
            data.Triggers = rebuilt.Triggers;
            foreach (EntityData item in data.Entities.Concat(data.Triggers)) item.Level = data;
            if (rebuilt.Spawns.Count > 0) data.Spawns = rebuilt.Spawns;
            load();
        }
        finally { (data.Entities, data.Triggers, data.Spawns) = (entities, triggers, spawns); }
    }

    public void Bind(Level level, RoomDocument document)
    {
        var capture = native.GetValue(level, static target => new RoomLoad(target));
        if (current == capture && room == document) return;
        current = capture;
        room = document;
        requested = document.Objects;
        applied.Clear();
        foreach (var item in requested) applied[item.Key] = item;
        deferred.Clear();
        pending.Clear();
    }

    public void End(Level level)
    {
        native.Remove(level);
        if (current?.Level != level) return;
        current = null;
        room = null;
        requested = [];
        applied.Clear();
        deferred.Clear();
        pending.Clear();
    }

    private static bool TrackCustomEntity(On.Celeste.Level.orig_LoadCustomEntity orig, EntityData data, Level level)
    {
        if (loading?.Level != level) return orig(data, level);
        var previous = customData;
        customData = data;
        try { return orig(data, level); }
        finally { customData = previous; }
    }

    private void OnAdd(On.Monocle.EntityList.orig_Add_Entity orig, EntityList list, Entity entity)
    {
        if (staging is { } stage && list.Scene == stage.Room.Level && entity.Scene == null && !list.ToAdd.Contains(entity))
        {
            if (!stage.Group.Roots.Contains(entity)) stage.Group.Roots.Add(entity);
            return;
        }
        orig(list, entity);
        if (list.Scene is not Level level || !native.TryGetValue(level, out RoomLoad? capture)) return;
        if (adding is { } owner && lifecycleEntity != null && capture.Owners.ContainsKey(lifecycleEntity))
            capture.Register(owner, entity, false);
        else if (capture.Owners.ContainsKey(entity))
            return;
        else if (loading == capture && (customData ?? entity.SourceData ?? nativeData?.GetValue(null) as EntityData) is { } data)
        {
            ObjectKey key = new(nativeTriggers?.GetValue(null) is true ? ObjectLayer.Triggers : ObjectLayer.Entities, data.ID);
            if (!capture.Groups.TryGetValue(key, out var group)) capture.Groups[key] = group = new();
            group.Data ??= data;
            group.CustomLoader |= customData != null;
            capture.Register(group, entity, true);
        }
    }

    // Scope ownership around the native virtual calls, including generic entity types.
    // Leave the receiver, scene argument and call instruction together for other IL hooks.
    private void ObserveLifecycle(ILContext il)
    {
        var sites = new List<(Instruction Start, Instruction Call, int Entity, bool Awake)>();
        foreach (string name in new[] { nameof(Entity.Added), nameof(Entity.Awake), nameof(Entity.Removed) })
        {
            var calls = il.Instrs.Where(instruction => instruction.MatchCallvirt<Entity>(name)).ToArray();
            if (calls.Length == 0 || calls.Any(call =>
                call.Previous is not { } scene || !scene.MatchCallvirt<EntityList>("get_Scene") ||
                scene.Previous is not { } list || !list.MatchLdarg(0) ||
                list.Previous is not { } entity || !entity.MatchLdloc(out _)))
            {
                tracksLifecycle = false;
                Logger.Log(LogLevel.Warn, "LiveMapEditor", "Native entity lifecycle capture unavailable. Object changes will apply when reloading the room.");
                return;
            }
            foreach (var call in calls)
            {
                var start = call.Previous.Previous.Previous;
                start.MatchLdloc(out int entity);
                sites.Add((start, call, entity, name == nameof(Entity.Awake)));
            }
        }

        var prior = new VariableDefinition(il.Import(typeof(ValueTuple<Owned, Entity>)));
        il.Body.Variables.Add(prior);
        var cursor = new ILCursor(il);
        foreach (var site in sites)
        {
            cursor.Goto(site.Start, MoveType.AfterLabel);
            cursor.EmitLdarg0();
            cursor.EmitLdloc(site.Entity);
            cursor.EmitDelegate<Func<EntityList, Entity, (Owned?, Entity?)>>(BeginLifecycle);
            cursor.EmitStloc(prior);
            cursor.Goto(site.Call, MoveType.After);
            cursor.EmitLdloc(prior);
            if (site.Awake)
            {
                cursor.EmitLdarg0();
                cursor.EmitLdloc(site.Entity);
                cursor.EmitDelegate<Action<(Owned?, Entity?), EntityList, Entity>>(CompleteAwake);
            }
            else
                cursor.EmitDelegate<Action<(Owned?, Entity?)>>(EndLifecycle);
        }
        tracksLifecycle = true;
    }

    private static void UpdateLists(On.Monocle.EntityList.orig_UpdateLists orig, EntityList list)
    {
        var previous = (adding, lifecycleEntity);
        try { orig(list); }
        finally { EndLifecycle(previous); }
    }

    private (Owned?, Entity?) BeginLifecycle(EntityList list, Entity entity)
    {
        var previous = (adding, lifecycleEntity);
        if (list.Scene is Level level && native.TryGetValue(level, out var capture) &&
            capture.Owners.TryGetValue(entity, out var owner))
            (adding, lifecycleEntity) = (owner, entity);
        return previous;
    }

    private static void EndLifecycle((Owned?, Entity?) previous) => (adding, lifecycleEntity) = previous;

    private static void CompleteAwake((Owned?, Entity?) previous, EntityList list, Entity entity)
    {
        if (lifecycleEntity == entity && list.Scene is Level level &&
            adding is { Data: { } data, ColliderAtLoad: null } owner &&
            owner.Roots.FirstOrDefault() == entity && entity.Collider is { } collider)
        {
            Vector2 anchor = level.Session.LevelData.Bounds.Location.ToVector2() + data.Position;
            owner.ColliderAtLoad = new Rectangle((int)MathF.Floor(collider.AbsoluteLeft - anchor.X),
                (int)MathF.Floor(collider.AbsoluteTop - anchor.Y), (int)MathF.Ceiling(collider.Width), (int)MathF.Ceiling(collider.Height));
        }
        EndLifecycle(previous);
    }

    public Entity? Instance(MapObject item) => current?.Groups.GetValueOrDefault(item.RuntimeKey)?.Roots
        .FirstOrDefault(entity => entity.Scene == current.Level);
    public Rectangle? ColliderBounds(MapObject item, bool resizeX, bool resizeY)
    {
        if (current?.Groups.GetValueOrDefault(item.RuntimeKey) is not { Data: { } data, ColliderAtLoad: { } bounds }) return null;
        if (resizeX && data.Width > 0) bounds.Width = Math.Max(1, bounds.Width + item.Width - data.Width);
        if (resizeY && data.Height > 0) bounds.Height = Math.Max(1, bounds.Height + item.Height - data.Height);
        return bounds;
    }
    public bool Deferred(MapObject item) => deferred.ContainsKey(item.Key);
    public int Count(ObjectApplyState state) => deferred.Values.Count(value => value == state);
    public bool RequiresChapterReload(Level level) => current?.Level == level && deferred.Keys.Any(key =>
        applied.TryGetValue(key, out var item) && current.Groups.GetValueOrDefault(item.RuntimeKey) is { } group &&
        group.Members.Any(entity => entity.Scene == level && entity.TagCheck(Tags.Global)));
    public bool WaitingForPlayer(MapObject item) => pending.ContainsKey(item.Key);
    public bool CanConstruct(string name) => (factory ??= new()).Supports(name);

    public string? Sync(RoomDocument document, MapObject[]? preview = null)
    {
        if (current == null || room != document) return null;
        var desired = preview ?? document.Objects;
        var byKey = desired.ToDictionary(item => item.Key);
        var before = requested.ToDictionary(item => item.Key);
        string? issue = null;
        foreach (Guid key in before.Keys.Union(byKey.Keys))
        {
            MapObject? previous = before.GetValueOrDefault(key), item = byKey.GetValueOrDefault(key);
            if (ReferenceEquals(previous, item)) continue;
            MapObject identity = item ?? previous!;
            pending.Remove(key);
            var actual = applied.GetValueOrDefault(key);
            if (ReferenceEquals(actual, item)) { deferred.Remove(key); continue; }
            try
            {
                string? reason = Replace(current, actual, item);
                if (reason == null) MarkApplied(key, item);
                else
                {
                    deferred[key] = pending.ContainsKey(key) ? ObjectApplyState.WaitingForPlayer : ObjectApplyState.NeedsReload;
                    issue = $"{identity.Name}: {reason}";
                }
            }
            catch (Exception error)
            {
                deferred[key] = ObjectApplyState.Failed;
                issue = F($"{identity.Name}: {error.GetBaseException().Message}. Reset room to apply.");
            }
        }
        requested = desired;
        return issue;
    }

    private void MarkApplied(Guid key, MapObject? item)
    {
        deferred.Remove(key);
        if (item == null) applied.Remove(key); else applied[key] = item;
    }

    private string? Replace(RoomLoad capture, MapObject? before, MapObject? after)
    {
        if (!tracksLifecycle) return L("requires room initialization. Reset room to apply.");
        Level level = capture.Level;
        MapObject identity = after ?? before!;
        capture.Groups.TryGetValue(identity.RuntimeKey, out Owned? old);
        if (old?.Unsafe(level) == true) return L("requires room initialization. Reset room to apply.");
        if (before != null && (old == null || old.Roots.All(entity => entity.Scene != level)))
            return after == null ? null : L("runtime object is absent or consumed. Reset room to apply.");
        Owned? replacement = after == null ? null : BuildGroup(capture, after);
        if (replacement?.Roots.Count == 0) return L("requires normal room loading. Reset room to apply.");
        if (replacement?.Unsafe(level) == true) return L("requires room initialization. Reset room to apply.");
        if (replacement != null && after != null && OverlapsPlayer(level, replacement))
        {
            pending[after.Key] = new(after, replacement);
            return L("move the player clear to apply the edit.");
        }
        Install(capture, identity.RuntimeKey, old, replacement);
        return null;
    }

    private Owned BuildGroup(RoomLoad capture, MapObject item)
    {
        Level level = capture.Level;
        LevelData roomData = level.Session.LevelData;
        EntityData data = item.ToRuntime(roomData);
        var group = new Owned { Data = data, CustomLoader = true };
        var previousStage = staging;
        object? previousTriggers = nativeTriggers?.GetValue(null);
        object? previousData = nativeData?.GetValue(null);
        staging = (capture, group);
        try
        {
            nativeTriggers?.SetValue(null, item.Layer == ObjectLayer.Triggers);
            if (!Level.LoadCustomEntity(data, level) && group.Roots.Count == 0)
            {
                group.CustomLoader = false;
                var id = new EntityID(roomData.Name, item.Id + (item.Layer == ObjectLayer.Triggers ? 10_000_000 : 0));
                if ((factory ??= new()).CreateStock(roomData, data, id) is { } root) group.Roots.Add(root);
            }
        }
        finally
        {
            nativeData?.SetValue(null, previousData);
            if (previousTriggers != null) nativeTriggers?.SetValue(null, previousTriggers);
            staging = previousStage;
        }
        var sourceId = new EntityID(roomData.Name, item.Id + (item.Layer == ObjectLayer.Triggers ? 10_000_000 : 0));
        foreach (Entity root in group.Roots)
        {
            root.SourceData ??= data;
            if (root.SourceId.Level == null) root.SourceId = sourceId;
        }
        return group;
    }

    private static bool OverlapsPlayer(Level level, Owned group) => level.Tracker.GetEntity<Player>() is { } player &&
        group.Roots.OfType<Solid>().Any(solid => solid.CollideCheck(player));

    private void Install(RoomLoad capture, ObjectKey key, Owned? old, Owned? replacement)
    {
        Level level = capture.Level;
        if (old != null) RemoveGroup(capture, old);
        capture.Groups.Remove(key);
        if (replacement == null) return;
        capture.Groups[key] = replacement;
        try
        {
            foreach (Entity root in replacement.Roots)
            {
                capture.Register(replacement, root, true);
                level.Add(root);
            }
            FlushOwned(level, replacement);
        }
        catch
        {
            RemoveGroup(capture, replacement);
            capture.Groups.Remove(key);
            throw;
        }
    }

    public string? RetryPending(Level level)
    {
        if (pending.Count == 0 || current is not { } capture || capture.Level != level || capture.Name != level.Session.Level || level.Transitioning)
            return null;
        string? status = null;
        foreach (var (key, entry) in pending.ToArray())
        {
            if (OverlapsPlayer(level, entry.Group)) continue;
            pending.Remove(key);
            try
            {
                var nativeKey = entry.Item.RuntimeKey;
                Install(capture, nativeKey, capture.Groups.GetValueOrDefault(nativeKey), entry.Group);
                MarkApplied(key, entry.Item);
                status = F($"{entry.Item.Name}: applied after player cleared the area.");
            }
            catch (Exception error)
            {
                deferred[key] = ObjectApplyState.Failed;
                status = F($"{entry.Item.Name}: {error.GetBaseException().Message}. Reload room to retry.");
            }
        }
        return status;
    }

    private static bool UnsafeEntity(Entity entity) => entity is Player || entity.TagCheck(Tags.Global) || entity.TagCheck(Tags.Persistent);

    private static void RemoveGroup(RoomLoad capture, Owned group)
    {
        Level level = capture.Level;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Entity[] members = group.Members.Where(entity => entity.Scene == level || level.Entities.ToAdd.Contains(entity)).ToArray();
            if (members.Length == 0) break;
            foreach (Entity entity in members)
            {
                if (entity is Trigger trigger && level.Tracker.GetEntity<Player>() is { } player &&
                    triggersInside?.GetValue(player) is ICollection<Trigger> touching)
                    touching.Remove(trigger);
                level.Remove(entity);
            }
            level.Entities.UpdateLists();
        }
        foreach (Entity entity in group.Members) capture.Owners.Remove(entity);
    }

    private static void FlushOwned(Level level, Owned group)
    {
        for (int attempt = 0; attempt < 8 && level.Entities.ToAdd.Any(group.Members.Contains); attempt++)
            level.Entities.UpdateLists();
    }

}

