using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.LiveMapEditor;

internal readonly record struct EnvironmentDefaults(float? Darkness = null, float? BloomBase = null,
    float? BloomStrength = null, string? Grade = null)
{
    public bool Empty => Darkness == null && BloomBase == null && BloomStrength == null && Grade == null;
}

internal sealed class EnvironmentPreview
{
    public Level? Level { get; private set; }
    public EnvironmentDefaults Draft { get; set; }
    private EnvironmentDefaults initial;
    private EnvironmentDefaults observed;
    private Level? committedLevel;
    private MapDocument? committedDocument;
    private EnvironmentDefaults applied;
    private EnvironmentDefaults restore;
    private string? appliedRoom;
    private bool reportedOverride;
    public bool Lighting = true, Bloom = true, Grade = true, Distortion = true;
    private bool bypassDistortion;
    public bool Open => Level != null;

    public void Load() => On.Celeste.Distort.Render += RenderDistortion;
    public void Unload() => On.Celeste.Distort.Render -= RenderDistortion;

    public void Show(Level level, EnvironmentDefaults defaults)
    {
        Level = level;
        initial = defaults;
        observed = Read(level);
        Reset();
    }

    public void Close() { Level = null; initial = observed = default; Reset(); }
    public void Reset()
    {
        Draft = initial;
        Lighting = Bloom = Grade = Distortion = true;
    }

    private static EnvironmentDefaults Read(Level level) =>
        new(level.Lighting.Alpha, level.Bloom.Base, level.Bloom.Strength, level.Session.ColorGrade ?? "none");

    public bool Synchronize(Level level, MapDocument document, bool submitting = false, bool reportRuntimeChanges = false)
    {
        string room = level.Session.Level;
        if (committedLevel != level || committedDocument != document || appliedRoom != room)
        {
            committedLevel = level;
            committedDocument = document;
            appliedRoom = room;
            applied = default;
            restore = Read(level);
            reportedOverride = false;
        }
        EnvironmentDefaults next = document.Environment;
        if (applied == next)
        {
            if (!reportRuntimeChanges || reportedOverride || applied.Empty) return false;
            var present = Read(level);
            return reportedOverride = (applied.Darkness is float darkness && Math.Abs(darkness - present.Darkness!.Value) > .001f) ||
                (applied.BloomBase is float bloomBase && Math.Abs(bloomBase - present.BloomBase!.Value) > .001f) ||
                (applied.BloomStrength is float observedStrength && Math.Abs(observedStrength - present.BloomStrength!.Value) > .001f) ||
                (applied.Grade is string grade && grade != present.Grade);
        }
        EnvironmentDefaults current = Read(level);
        EnvironmentDefaults expected = submitting ? observed : restore;
        bool overridden = false;
        float? Choose(float? previous, float? value, float? live, float? baseline, float? start)
        {
            if (previous == value) return null;
            float? desired = value ?? baseline;
            if (live == desired) return null;
            if (live != (submitting ? start : previous ?? baseline)) { overridden = true; return null; }
            return desired;
        }
        if (Choose(applied.Darkness, next.Darkness, current.Darkness, restore.Darkness, expected.Darkness) is float light)
        {
            if (level.DarkRoom || level.Session.LightingAlphaAdd != 0) overridden = true;
            else level.Lighting.Alpha = light;
        }
        if (Choose(applied.BloomBase, next.BloomBase, current.BloomBase, restore.BloomBase, expected.BloomBase) is float bloom)
        {
            if (level.Session.BloomBaseAdd != 0) overridden = true;
            else level.Bloom.Base = bloom;
        }
        if (Choose(applied.BloomStrength, next.BloomStrength, current.BloomStrength, restore.BloomStrength, expected.BloomStrength) is float strength)
            level.Bloom.Strength = strength;
        if (applied.Grade != next.Grade)
        {
            string selected = next.Grade ?? restore.Grade ?? "none";
            if (current.Grade != selected)
            {
                if (current.Grade == (submitting ? expected.Grade : applied.Grade ?? restore.Grade))
                {
                    level.Session.ColorGrade = LastGrade(level) = selected;
                    GradeEase(level) = 1;
                }
                else overridden = true;
            }
        }
        applied = next;
        reportedOverride = overridden;
        return overridden;
    }

    public void Forget(Level level)
    {
        if (committedLevel == level) { committedLevel = null; committedDocument = null; appliedRoom = null; }
    }

    public void Render(Level level, bool active, Action render)
    {
        if (!active || !ReferenceEquals(level, Level)) { render(); return; }
        float light = level.Lighting.Alpha, bloomBase = level.Bloom.Base, bloomStrength = level.Bloom.Strength;
        string? grade = level.Session.ColorGrade, lastGrade = LastGrade(level);
        float ease = GradeEase(level);
        try
        {
            level.Lighting.Alpha = !Lighting ? 0 : Draft.Darkness ?? light;
            level.Bloom.Base = Draft.BloomBase ?? bloomBase;
            level.Bloom.Strength = !Bloom ? 0 : Draft.BloomStrength ?? bloomStrength;
            if ((!Grade ? "none" : Draft.Grade) is { } selected)
            {
                level.Session.ColorGrade = LastGrade(level) = selected;
                GradeEase(level) = 1;
            }
            bypassDistortion = !Distortion;
            render();
        }
        finally
        {
            bypassDistortion = false;
            level.Lighting.Alpha = light;
            level.Bloom.Base = bloomBase;
            level.Bloom.Strength = bloomStrength;
            level.Session.ColorGrade = grade;
            LastGrade(level) = lastGrade;
            GradeEase(level) = ease;
        }
    }

    private void RenderDistortion(On.Celeste.Distort.orig_Render orig, Texture2D source, Texture2D displacement, bool hasDisplacement)
    {
        if (!bypassDistortion) { orig(source, displacement, hasDisplacement); return; }
        float anxiety = Distort.Anxiety, rate = Distort.GameRate;
        try
        {
            Distort.Anxiety = 0;
            Distort.GameRate = 1;
            orig(source, displacement, false);
        }
        finally
        {
            Distort.Anxiety = anxiety;
            Distort.GameRate = rate;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "lastColorGrade")]
    private static extern ref string? LastGrade(Level level);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "colorGradeEase")]
    private static extern ref float GradeEase(Level level);
}
