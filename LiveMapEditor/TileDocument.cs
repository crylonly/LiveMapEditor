using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Element = Celeste.BinaryPacker.Element;

namespace Celeste.Mod.LiveMapEditor;

internal enum TileLayer { Foreground, Background }

internal readonly record struct TileChange(int Index, char Before, char After);
internal sealed record TileEdit(RoomDocument Room, TileLayer Layer, TileChange[] Changes)
{
    public void Apply(bool forward)
    {
        RoomTileLayer tiles = Room.Tiles(Layer);
        foreach (TileChange change in Changes)
            tiles[change.Index] = forward ? change.After : change.Before;
    }
}

internal sealed class RoomTileLayer
{
    private static readonly Regex Lines = new("\r\n|\n\r|\n|\r");
    private readonly string[] originalRows;
    private readonly char[] original;
    private readonly char[] current;
    private char[] saved;

    public RoomTileLayer(string data, int width, int height)
    {
        Width = width;
        Height = height;
        originalRows = Split(data);
        current = new char[checked(width * height)];
        Array.Fill(current, '0');
        for (int y = 0; y < Math.Min(height, originalRows.Length); y++)
            originalRows[y].AsSpan(0, Math.Min(width, originalRows[y].Length)).CopyTo(current.AsSpan(y * width));
        saved = original = (char[])current.Clone();
    }

    public int Width { get; }
    public int Height { get; }
    public Rectangle Bounds => new(0, 0, Width, Height);
    public int Revision { get; private set; }
    public char this[int index]
    {
        get => current[index];
        set
        {
            if (current[index] == value) return;
            current[index] = value;
            ++Revision;
        }
    }
    public char At(Point p) => current[Index(p)];
    public int Index(Point p) => p.Y * Width + p.X;
    public Point PointAt(int index) => new(index % Width, index / Width);
    public bool Changed => !current.AsSpan().SequenceEqual(original);
    public bool Dirty => !current.AsSpan().SequenceEqual(saved);
    public void MarkSaved() => saved = (char[])current.Clone();
    public static string[] Split(string data) => Lines.Split(data);

    public string Text()
    {
        string[] rows = new string[Math.Max(Height, originalRows.Length)];
        int count = originalRows.Length;
        for (int y = 0; y < Height; y++)
        {
            string originalRow = y < originalRows.Length ? originalRows[y] : "";
            int length = Math.Min(originalRow.Length, Width);
            for (int x = Width - 1; x >= length; x--)
            {
                if (current[y * Width + x] == '0')
                    continue;
                length = x + 1;
                break;
            }
            string extra = originalRow.Length > Width ? originalRow[Width..] : "";
            rows[y] = new string(current, y * Width, length) + extra;
            if (length > 0)
                count = Math.Max(count, y + 1);
        }
        for (int y = Height; y < originalRows.Length; y++)
            rows[y] = originalRows[y];
        return string.Join('\n', rows.AsSpan(0, count).ToArray());
    }

    public void Pack(Element room, string name)
    {
        if (!Changed)
            return;
        var children = room.Children ??= [];
        Element? element = children.Find(child => child.Name == name);
        if (element == null)
        {
            element = new Element { Name = name };
            children.Add(element);
        }
        (element.Attributes ??= new())["innerText"] = Text();
    }
}
