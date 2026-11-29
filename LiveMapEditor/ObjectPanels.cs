using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed partial class EditorOverlay
{
    private static readonly string[] ObjectTools = ["Select", "Snap 8", "Save", "Undo", "Redo", "Reset room"];
    private static Rectangle ObjectTool(int i) => i == 5 ? new(267, 6, 75, 19) : new(8 + 51 * i, 6, 47, 19);
    private enum NodeAction { Add, Delete, Up, Down }
    private const string NodeSection = "Object/Nodes";
    private static Rectangle NodeHeader(int width) => InspectorGroup(width, StyleFieldTop);
    private static Rectangle NodeTool(int i) => new(7 + 25 * i, 65, 24, 17);
    private static Rectangle NodeValue(int i, int width) => new(7, 85 + i * 18, width - 14, 17);
    private UiTrack nodeSectionMotion;
    private Guid? nodeSectionTarget;
    private static bool HasSelectedNode(MapObject item, int selected) => (uint)selected < (uint)item.Nodes.Length;
    private bool HasNodeSection(MapObject item) => objects.Geometry(item)?.MaxNodes > 0 || item.Nodes.Length > 0;
    private IEnumerable<NodeAction> NodeActions(MapObject item)
    {
        var geometry = objects.Geometry(item);
        int count = item.Nodes.Length, selected = objects.SelectedNode;
        if (count < (geometry?.MaxNodes ?? 0)) yield return NodeAction.Add;
        if ((uint)selected >= (uint)count) yield break;
        if (count > (geometry?.MinNodes ?? 0)) yield return NodeAction.Delete;
        if (selected > 0) yield return NodeAction.Up;
        if (selected < count - 1) yield return NodeAction.Down;
    }

    private void ObjectSidebar(float width)
    {
        if (objects.Asset is { } asset)
        {
            Text(L("Placing"), 7, CategoryEnd + 9, Accent, .18f);
            Text(Trim(asset.Label, width - 14, .17f), 7, CategoryEnd + 27, Color.White, .17f);
            if (asset.Texture != null) DrawThumbnail(asset.Texture, new Rectangle(8, CategoryEnd + 49, (int)width - 16, 69));
        }
        else if (objects.Selected is { } item)
        {
            Text(Trim(item.Name, width - 14, .18f), 7, CategoryEnd + 9, Accent, .18f);
            Text(Trim(objects.Status(item), width - 14, .15f), 7, CategoryEnd + 28, Muted, .15f);
        }
    }

    private void ObjectProperties(float width, float height, DecalEditor document)
    {
        if (objects.Selected is not { } item) return;
        Rectangle title = new(7, 4, (int)width - 33, 18);
        Text(Trim(item.Name, title.Width, EditorTheme.Group), title.X, title.Y + 4, EditorTheme.Text, EditorTheme.Group);
        if (PointOver(title) && UiTypography.Measure(item.Name).X * EditorTheme.Group > title.Width) TooltipAt(title, item.Name);
        DrawInspectorSearch(width, document);
        var fields = objects.Fields();
        var geometry = objects.Geometry(item);
        int top = ObjectFieldTop(item);
        if (HasNodeSection(item))
        {
            bool polygon = geometry is { Polygon: not LoennPolygon.None };
            Rectangle header = NodeHeader((int)width);
            DrawGroup(header, objects.SelectedNode < 0 ? L(polygon ? "Polygon" : "Nodes") :
                F($"Node {objects.SelectedNode + 1}"), !collapsedInspector.Contains(NodeSection), NodeSection);
            if (polygon && PointOver(header))
                TooltipAt(header, L("Alt-click an edge to insert a vertex · Drag inside to move the polygon"));
            int i = 0;
            foreach (var action in NodeActions(item))
            {
                Rectangle button = NodeTool(i++);
                if (button.Bottom > top) break;
                IconButton(button, action switch { NodeAction.Add => EditorIcon.Plus, NodeAction.Delete => EditorIcon.Minus,
                    NodeAction.Up => EditorIcon.Up, _ => EditorIcon.Down }, action switch { NodeAction.Add => L("Add node"), NodeAction.Delete => L("Delete node"),
                    NodeAction.Up => L("Move node earlier"), _ => L("Move node later") });
            }
            if (HasSelectedNode(item, objects.SelectedNode))
            {
                Vector2 p = MapObject.NodePosition(item.Nodes[objects.SelectedNode]);
                string x = document.EditingField("Node/x") ? document.FieldCaption("Node/x") : LoennDefinitions.Text(p.X);
                string y = document.EditingField("Node/y") ? document.FieldCaption("Node/y") : LoennDefinitions.Text(p.Y);
                var first = NodeValue(0, (int)width);
                var second = NodeValue(1, (int)width);
                if (first.Bottom <= top)
                {
                    Text(L("Node X"), first.X, first.Y + 4, Muted, EditorTheme.Small);
                    FieldBox(MetadataValue(first), x, document.EditingField("Node/x"));
                }
                if (second.Bottom <= top)
                {
                    Text(L("Node Y"), second.X, second.Y + 4, Muted, EditorTheme.Small);
                    FieldBox(MetadataValue(second), y, document.EditingField("Node/y"));
                }
            }
        }
        objects.FieldScroll = Math.Min(objects.FieldScroll, MetadataScrollLimit(height, top, FieldGroups(fields, "Object/")));
        RenderFieldRows(width, height, fields, objects.FieldScroll, document, "Object/",
            objects.Value, top);
    }

    private int ObjectFieldTop(MapObject item)
    {
        if (!HasNodeSection(item)) return StyleFieldTop;
        if (nodeSectionTarget != item.Key)
        {
            nodeSectionTarget = item.Key;
            nodeSectionMotion = default;
        }
        int target = collapsedInspector.Contains(NodeSection) ? 64 : HasSelectedNode(item, objects.SelectedNode) ? 124 :
            NodeActions(item).Any() ? 84 : 64;
        return (int)MathF.Round(Step(ref nodeSectionMotion, target, .16f, UiEase.InOut));
    }

    private bool ClickObjects(EditorLayout layout, Vector2 pixel, DecalEditor document)
    {
        if (!EditorLayout.Contains(layout.Right, pixel)) return false;
        if (objects.Selected is not { } item) return true;
        Point right = Local(layout, layout.Right, pixel);
        float width = layout.Right.Width / layout.UiScale;
        if (StartInspectorSearch(width, right, document)) return true;
        int top = ObjectFieldTop(item);
        var fields = objects.Fields();
        if (top > StyleFieldTop && right.Y < top)
        {
            if (NodeHeader((int)width).Contains(right))
            {
                document.AcceptText();
                if (!collapsedInspector.Add(NodeSection)) collapsedInspector.Remove(NodeSection);
                return true;
            }
            int slot = 0;
            foreach (var action in NodeActions(item))
            {
                Rectangle tool = NodeTool(slot++);
                if (tool.Bottom > top || !tool.Contains(right)) continue;
                switch (action)
                {
                    case NodeAction.Add: objects.AddNode(); break;
                    case NodeAction.Delete: objects.DeleteNode(); break;
                    case NodeAction.Up: objects.MoveNode(-1); break;
                    case NodeAction.Down: objects.MoveNode(1); break;
                }
                return true;
            }
            for (int i = 0; i < 2; i++)
                if (NodeValue(i, (int)width).Bottom <= top && MetadataValue(NodeValue(i, (int)width)).Contains(right) &&
                    HasSelectedNode(item, objects.SelectedNode))
                {
                    bool x = i == 0;
                    int index = objects.SelectedNode;
                    Vector2 position = MapObject.NodePosition(item.Nodes[index]);
                    QueueNumber(pixel, objects.BeginFieldPreview, delta => objects.PreviewNode(index, x, (x ? position.X : position.Y) + delta),
                        objects.EndFieldPreview, () => objects.EditNode(x), 1);
                    break;
                }
            return true;
        }
        var row = MetadataAt(layout, right, top, objects.FieldScroll, "Object/", fields);
        if (ClickMetadataHeader("Object/", row, right) || row.Field is not { } field) return true;
        if (CanBindGizmo(field) && GizmoEntry(row.Bounds).Contains(right))
        { OpenGizmo(field, document); return true; }
        if (MetadataReset(row.Bounds).Contains(right))
        {
            bool placement = chromeInput?.Held(Keys.LeftAlt) == true || chromeInput?.Held(Keys.RightAlt) == true;
            objects.ResetField(field, placement);
            return true;
        }
        if (!MetadataValue(row.Bounds).Contains(right)) return true;
        if (field.Type == "boolean" && field.Options.Length == 0 && objects.Value(field) is bool flag) objects.Set(field, !flag);
        else if (field.Options.Length > 0) { choices = field; objectPropertyPopup = true; optionOffset = 0; }
        else if (field.Type == "color") styles.OpenExternalPalette(field, objects.Value, objects.Set);
        else if (InspectorNumber.Supports(field) && InspectorNumber.Read(objects.Value(field), out double original))
            QueueNumber(pixel, objects.BeginFieldPreview, delta =>
            {
                if (InspectorNumber.TryValue(field, original + delta, out var value, objects.Value(field))) objects.PreviewFields((field, value));
            }, objects.EndFieldPreview, () => { if (field.Type == "alpha") EditPercentage(document, "Object/", field, original, value => objects.Set(field, value));
                else objects.Edit(field); }, InspectorNumber.Step(field),
                InspectorNumber.Range(field, out _, out _) ? $"Object/{objects.Selected?.Key}/{field.Name}" : null);
        else
        {
            if (Multi(field)) { multiline = field; objectPropertyPopup = true; }
            objects.Edit(field);
        }
        return true;
    }

    public bool UpdateObjectPointer(EditorLayout layout, Vector2 pixel, EditorInput input)
    {
        if (layout.Right.IsEmpty || objects.Selected is not { } item) return false;
        var inspector = MetadataView(layout.Right.Width / layout.UiScale, layout.Right.Height / layout.UiScale,
            ObjectFieldTop(item), objects.FieldScroll, "Object/", FieldGroups(objects.Fields(), "Object/"));
        if (!InputScroll("Object/ inspector", inspector, Local(layout, layout.Right, pixel), input, objects.FieldScroll, out int offset))
            return false;
        objects.FieldScroll = offset;
        return true;
    }

    private void InputObjectLibrary(LibraryLayout lib, Point p, EditorInput input, DecalEditor document)
    {
        document.UpdateText(input);
        string[] sources = ["", ..objects.Sources];
        var gallery = GalleryView(lib, objects.Assets.Count, objects.Scroll);
        var tree = DirectoryView(lib, sources.Length, objects.SourceScroll);
        if (InputScroll(GalleryKey, gallery, p, input, objects.Scroll, out int next)) { objects.Scroll = next; return; }
        if (InputScroll(TreeKey, tree, p, input, objects.SourceScroll, out next)) { objects.SourceScroll = next; return; }
        lib = lib with { GalleryOffset = gallery.Remainder, TreeOffset = tree.Remainder };
        if (!input.LeftPressed) return;
        if (lib.Search.Contains(p))
        {
            document.FocusExternal("Object search", objects.Search, text => { objects.Search = text; objects.Filter(); }, live: true);
            return;
        }
        document.AcceptText();
        if (tree.Content.Contains(p))
        {
            int index = (tree.Offset + p.Y - lib.Tree.Y) / 18;
            if (index < sources.Length) { objects.Source = sources[index]; objects.Filter(); }
        }
        else if (gallery.Content.Contains(p))
        {
            int first = gallery.First * lib.Columns;
            for (int i = 0; i < lib.Columns * gallery.Visible && i + first < objects.Assets.Count; i++)
                if (lib.Tile(i).Contains(p))
                {
                    ObjectAsset item = objects.Assets[first + i];
                    if (FavoriteClick(document, lib.Tile(i), p, MaterialKey.Object(item), item.Label)) return;
                    objects.Choose(item);
                    if (!libraryPinned) CloseLibrary(document);
                    break;
                }
        }
    }

    private void RenderObjectGallery(EditorLayout layout, LibraryLayout lib, DecalEditor document)
    {
        Text(L(objects.Layer.ToString()), lib.Tree.X, lib.Frame.Y + 11, Accent);
        bool typing = document.EditingField("Object search");
        FieldBox(lib.Search, typing ? document.FieldCaption("Object search") : objects.Search.Length > 0 ? objects.Search : L("Search objects"), typing);
        string[] sources = ["", ..objects.Sources];
        var tree = DirectoryView(lib, sources.Length, objects.SourceScroll);
        var gallery = GalleryView(lib, objects.Assets.Count, objects.Scroll);
        lib = lib with { GalleryOffset = gallery.Remainder, TreeOffset = tree.Remainder };
        ClipUi(tree.Content, () =>
        {
            for (int i = 0; i < tree.Visible && tree.First + i < sources.Length; i++)
            {
                string source = sources[tree.First + i];
                Rectangle rect = lib.FolderRow(i);
                Button(rect, source == "" ? L("All sources") : source, source == objects.Source, alignment: UiTextAlignment.Left);
            }
        });
        DrawScroll(TreeKey, tree);
        int first = gallery.First * lib.Columns;
        string? footer = null;
        ClipUi(gallery.Content, () =>
        {
            for (int i = 0; i < lib.Columns * gallery.Visible && i + first < objects.Assets.Count; i++)
            {
                ObjectAsset item = objects.Assets[first + i];
                Rectangle rect = lib.Tile(i);
                MaterialCard(lib, rect, item.Label, item.Definition.Name, item.Source,
                    item.Placement.Description ?? item.Definition.Description, item.Texture,
                    objects.Layer == ObjectLayer.Triggers ? EditorIcon.Trigger : EditorIcon.Entity, item == objects.Asset,
                    objects.Layer != ObjectLayer.Triggers || lib.Presentation == MaterialPresentation.Grid);
                FavoriteButton(document, rect, MaterialKey.Object(item));
                MarkLocated(rect, MaterialKey.Object(item));
                if (PointOver(rect)) footer = $"{item.Label}  •  {item.Source}";
            }
        });
        DrawScroll(GalleryKey, gallery);
        ShowLibraryHoverFooter(lib, footer);
        if (objects.Loading) Text(L("Reading Loenn definitions…"), lib.Gallery.X, lib.Gallery.Y + 2, Muted, .16f);
        else if (objects.Assets.Count == 0) Text(L("No matching objects"), lib.Gallery.X, lib.Gallery.Y + 2, Muted, .16f);
    }

    private void RenderWorldObjects(GraphicsDevice graphics, ViewCoordinates view, Vector2? world, float uiScale)
    {
        Rectangle clip = view.Content;
        if (clip.Width < 1 || clip.Height < 1) return;
        if (objects.Selected != null) objects.Fields();
        graphics.Viewport = new Viewport(clip);
        Begin(Matrix.CreateTranslation(-clip.X, -clip.Y, 0));
        try
        {
            foreach (MapObject item in objects.Visible)
            {
                bool selected = objects.Selection.Contains(item.Key);
                Rectangle bounds = objects.Bounds(item);
                var screen = Screen(bounds);
                bool deferred = selected && objects.WaitingForRuntime(item);
                Color color = deferred ? Color.Gold : selected ? Accent : new Color(125, 188, 231) * .65f;
                Vector2 center = bounds.Location.ToVector2() + new Vector2(bounds.Width, bounds.Height) * .5f;
                if (clip.Intersects(screen))
                {
                    if (item.Layer == ObjectLayer.Triggers) Draw.Rect(screen, color * .22f);
                    Draw.HollowRect(screen, color);
                    if (selected || item.Layer == ObjectLayer.Triggers || screen.Width < 20)
                        Text(item.Name, screen.X + 2, screen.Y + 2, color, .28f);
                    if (selected && objects.Selected?.Key == item.Key)
                    {
                        bool horizontal = objects.CanSize(item, true), vertical = objects.CanSize(item, false);
                        if (horizontal)
                        {
                            HandleAt(new Vector2(bounds.Left, center.Y), color);
                            HandleAt(new Vector2(bounds.Right, center.Y), color);
                        }
                        if (vertical)
                        {
                            HandleAt(new Vector2(center.X, bounds.Top), color);
                            HandleAt(new Vector2(center.X, bounds.Bottom), color);
                        }
                        if (horizontal && vertical)
                            foreach (int x in new[] { bounds.Left, bounds.Right })
                                foreach (int y in new[] { bounds.Top, bounds.Bottom }) HandleAt(new Vector2(x, y), color);
                    }
                }
                var nodes = item.Nodes;
                var ring = objects.PolygonPoints(item);
                DrawRing(ring, color);
                if (!selected && ring.Length < 3 && objects.Geometry(item)?.NodeVisibility != "always") continue;
                Vector2 origin = Position(center), previous = origin;
                string line = objects.Geometry(item)?.NodeLine ?? "line";
                for (int i = 0; i < nodes.Length; i++)
                {
                    Vector2 local = objects.NodeMarker(item, nodes[i], i);
                    Vector2 node = Position(local);
                    if (ring.Length < 3 && line is not ("none" or "false" or "circle"))
                        Draw.Line(line == "fan" ? origin : previous, node, color, 1);
                    else if (ring.Length < 3 && line == "circle")
                        Draw.Circle(origin, Vector2.Distance(origin, node), color, 24);
                    previous = node;
                    HandleAt(local, objects.Selected?.Key == item.Key && objects.SelectedNode == i ? Color.Gold : color);
                    Text((i + 1).ToString(), node.X + 4, node.Y - 9, color, .28f);
                }
            }
            DrawPropertyGizmo(view, uiScale);
            if (objects.SelectionBox is { } box)
            {
                var screen = Screen(box);
                Draw.Rect(screen, Accent * .17f);
                Draw.HollowRect(screen, Accent);
            }
            if (world is { } point && objects.Placement(point) is { } placement)
            {
                var screen = Screen(objects.Bounds(placement));
                if (placement.Layer == ObjectLayer.Entities && objects.Geometry(placement) is { } geometry &&
                    objects.ObjectTexture(placement) is { } texture)
                {
                    Vector2 projection = new(view.WorldToScreen.M11, view.WorldToScreen.M22);
                    Vector2 scale = projection * geometry.SpriteScale;
                    if (float.IsFinite(scale.X) && float.IsFinite(scale.Y) && Math.Abs(scale.X) < 4096 && Math.Abs(scale.Y) < 4096)
                        texture.Draw(Position(placement.Position + geometry.SpriteOffset),
                            new Vector2(texture.Width, texture.Height) * geometry.Justification + geometry.SpriteOriginOffset,
                            Color.White * .56f, scale, geometry.SpriteRotation * Math.Sign(projection.X * projection.Y));
                }
                Draw.Rect(screen, Accent * .23f);
                Draw.HollowRect(screen, Accent);
                var ring = objects.PolygonPoints(placement);
                DrawRing(ring, Accent);
                foreach (var vertex in ring) HandleAt(vertex, Accent);
            }
        }
        finally { Draw.SpriteBatch.End(); }

        Vector2 Position(Vector2 room) => view.GridVertex(objects.Origin + room);
        void DrawRing(Vector2[] ring, Color color)
        {
            if (ring.Length < 3) return;
            for (int i = 0; i < ring.Length; i++)
                Draw.Line(Position(ring[i]), Position(ring[(i + 1) % ring.Length]), color, 1);
        }
        Rectangle Screen(Rectangle bounds)
        {
            Vector2 a = Position(bounds.Location.ToVector2());
            Vector2 b = Position(new Vector2(bounds.Right, bounds.Bottom));
            Vector2 lo = Vector2.Min(a, b), hi = Vector2.Max(a, b);
            return new((int)lo.X, (int)lo.Y, Math.Max(1, (int)(hi.X - lo.X)), Math.Max(1, (int)(hi.Y - lo.Y)));
        }
        void HandleAt(Vector2 local, Color color)
        {
            Vector2 p = Position(local);
            Draw.Rect(p.X - 3, p.Y - 3, 7, 7, color);
        }
    }
}
