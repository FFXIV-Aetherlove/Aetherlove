namespace AetherOS.Apps.Racer.Rendering;

using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Shared.Racing;
using AetherOS.PetKit.Rendering;
using Dalamud.Bindings.ImGui;

/// <summary>The course's own element forms standing along the road, drawn at the racers' size. Grandstand
/// courses have none: their crowd is the stylised podium fans in <see cref="RaceSpectacle"/>.</summary>
internal sealed class RaceSpectators
{
    private const float BaseScale = 1.35f;

    private readonly List<(Vector2 At, int Variant)> sites = [];
    private readonly LumiMiniatures miniatures = new();
    private string element = "";
    private Vector4 tint;

    /// <summary>Places the spectators. <paramref name="scale"/> is the racers' size in camera zoom units, so a
    /// bigger spectator also stands further from the road and needs more clear ground.</summary>
    public void Build(AetherRaceLive.Track track, string ground, RaceRoadClearance clearance, float scale)
    {
        sites.Clear();
        element = ground;
        var look = ElementFx.For(ground);
        tint = look.Key.Length == 0 ? new Vector4(.64f, .62f, .70f, 1f) : look.Tint;
        if (track.Scenery == AetherRaceLive.SceneryKind.Grandstand)
        {
            return;
        }
        var reach = MathF.Max(1f, scale / BaseScale);
        var length = track.LapRows > 0 ? track.LapLength : track.Length;
        var variant = 0;
        for (var s = 14f; s < length - 12f; s += 18f)
        {
            for (var branch = 0; branch < (track.Roads == null ? 1 : 2); branch++)
            {
                var p = track.AtRoad(s, branch, true);
                var side = variant % 2 == 0 ? -1f : 1f;
                var lat = side * (p.Width * .5f + (1.6f * reach));
                var at = new Vector2(p.X - MathF.Sin(p.Heading) * lat, p.Y + MathF.Cos(p.Heading) * lat);
                var clear = clearance.Clear(at, .9f * reach);
                if (clear && track.Roads != null)
                {
                    clear = ClearOfRoads(track, at, length, 1.2f * reach);
                }
                if (clear)
                {
                    sites.Add((at, variant));
                }
                variant++;
            }
        }
    }

    public void Draw(ImDrawListPtr dl, in StageCam cam, Vector2 origin, Vector2 size, float petSize, float time, bool reduced)
    {
        var drawn = 0;
        foreach (var site in sites)
        {
            var p = cam.ToScreen(site.At);
            if (!StageCam.OnStage(p, origin, size, petSize * 1.4f))
            {
                continue;
            }
            miniatures.Draw(dl, element, tint, p, petSize, site.Variant, time, reduced);
            if (++drawn == 12)
            {
                break;
            }
        }
    }

    private static bool ClearOfRoads(AetherRaceLive.Track track, Vector2 at, float length, float margin)
    {
        for (var t = 0f; t < length; t += 1f)
        {
            for (var road = 0; road < 2; road++)
            {
                var sample = track.AtRoad(t, road, true);
                var radius = sample.Width * .5f + margin;
                if (Vector2.DistanceSquared(at, new(sample.X, sample.Y)) < radius * radius)
                {
                    return false;
                }
            }
        }
        return true;
    }
}
