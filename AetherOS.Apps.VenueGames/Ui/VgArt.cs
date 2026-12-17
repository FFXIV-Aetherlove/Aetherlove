using System;
using System.Numerics;
using AetherLove.Services.Media;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;

namespace AetherOS.Apps.VenueGames.Ui;

internal static class VgArt
{
    internal static readonly Vector4 Background = new(0.035f, 0.04f, 0.06f, 1f);
    internal static readonly Vector4 PanelFill = new(0.157f, 0.114f, 0.188f, 1f);
    internal static readonly Vector4 PanelHover = new(0.224f, 0.161f, 0.263f, 1f);
    internal static readonly Vector4 InputFill = new(0.086f, 0.059f, 0.106f, 1f);
    internal static readonly Vector4 Accent = new(0.843f, 0.718f, 0.467f, 1f);
    internal static readonly Vector4 AccentHover = new(0.918f, 0.812f, 0.592f, 1f);
    internal static readonly Vector4 AccentPressed = new(0.749f, 0.600f, 0.349f, 1f);
    internal static readonly Vector4 MutedAccent = new(0.659f, 0.545f, 0.380f, 1f);
    internal static readonly Vector4 OnGold = new(0.125f, 0.086f, 0.149f, 1f);
    internal static readonly Vector4 Body = new(1f, 0.957f, 0.867f, 1f);
    internal static readonly Vector4 Hint = new(0.894f, 0.843f, 0.784f, 1f);
    internal static readonly Vector4 DisabledFill = new(0.247f, 0.208f, 0.271f, 1f);
    internal static readonly Vector4 DisabledInk = new(0.796f, 0.749f, 0.808f, 1f);

    private static string PathFor(string name) => MediaPaths.Downloaded("venuegames", name + ".jpg");

    internal static string Language(OsAppContext ctx)
    {
        var language = ctx.Culture.TwoLetterISOLanguageName;
        return language is "de" or "es" or "fr" or "pt" or "ru" ? language : "en";
    }

    /// <summary>A game's header art. The server-dealt card games have no header of their own and draw their
    /// Multiplayer card instead.</summary>
    internal static float GameHeader(OsAppContext ctx, string art, Vector2 at, float width)
    {
        if (art is "blackjack" or "bingo" or "poker")
        {
            var (source, cardTop, cardBottom) = Screens.HomeScreen.CardRegion(art);
            var cardHeight = width * (cardBottom - cardTop) * 1683f / 872f;
            if (!ImageRegion(ctx, $"{source}-{Language(ctx)}", at, new Vector2(width, cardHeight),
                    new Vector2(32f / 935f, cardTop), new Vector2(904f / 935f, cardBottom), $"{source}-en"))
            {
                FallbackTitle(ctx, ctx.Localize(TitleKey(art)), at + new Vector2(ctx.Px(16f), 0f),
                    new Vector2(width - ctx.Px(32f), cardHeight));
            }
            return cardHeight;
        }
        var (top, bottom) = art switch
        {
            "coin-flip" => (306f, 595f),
            "higher-lower" => (596f, 909f),
            "roulette" => (910f, 1226f),
            "battle-royale" => (1227f, 1619f),
            _ => (0f, 305f),
        };
        var height = width * (bottom - top) / 971f;
        if (!ImageRegion(ctx, "game-headers-" + Language(ctx), at, new Vector2(width, height),
                new Vector2(0f, top / 1619f), new Vector2(1f, bottom / 1619f), "game-headers-en"))
        {
            var inset = ctx.Px(52f);
            FallbackTitle(ctx, ctx.Localize(TitleKey(art)), at + new Vector2(inset, 0f),
                new Vector2(width - inset - ctx.Px(16f), height));
        }
        return height;
    }

    internal static string TitleKey(string art) => art switch
    {
        "death-roll" => "os.venuegames_game_dr",
        "coin-flip" => "os.venuegames_game_cf",
        "higher-lower" => "os.venuegames_game_hl",
        "roulette" => "os.venuegames_game_rr",
        "battle-royale" => "os.venuegames_game_br",
        "blackjack" => "os.venuegames_blackjack",
        "bingo" => "os.venuegames_bingo",
        "poker" => "os.venuegames_poker",
        _ => "os.venuegames_game_dr",
    };

    internal static void FallbackTitle(OsAppContext ctx, string title, Vector2 at, Vector2 size)
    {
        using var font = VgFonts.Heading?.Push();
        var textSize = ImGui.CalcTextSize(title, false, size.X);
        ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), ImGui.GetFontSize(),
            at + new Vector2(0f, MathF.Max(0f, (size.Y - textSize.Y) * 0.5f)),
            ImGui.GetColorU32(Body), title, size.X);
    }

    internal static void ResultBanner(OsAppContext ctx, float width, bool celebrate)
    {
        var row = Language(ctx) switch
        {
            "de" => 1,
            "es" => 2,
            "fr" => 3,
            "pt" => 4,
            "ru" => 5,
            _ => 0,
        };
        var size = new Vector2(width, width * 0.25f);
        var at = ImGui.GetCursorScreenPos();
        var art = celebrate ? "result-banners" : "controls/result-quiet";
        if (!ImageRegion(ctx, art, at, size, new Vector2(0f, row / 6f), new Vector2(1f, (row + 1) / 6f)))
        {
            ImGui.GetWindowDrawList().AddText(at + new Vector2(ctx.Px(16f), ctx.Px(16f)),
                ImGui.GetColorU32(Body), UiText.T(ctx, "Result"));
        }
        ImGui.Dummy(size);
    }

    internal static bool ImageRegion(OsAppContext ctx, string name, Vector2 at, Vector2 size, Vector2 uv0, Vector2 uv1,
        string? fallbackName = null, uint tint = 0xFFFFFFFF)
    {
        var found = ctx.Capabilities.Textures.Get(PathFor(name));
        if (found is null && fallbackName is not null)
        {
            found = ctx.Capabilities.Textures.Get(PathFor(fallbackName));
        }
        if (found is not { } texture)
        {
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(at, at + size, ImGui.GetColorU32(PanelFill), ctx.Px(8f));
            draw.AddRect(at, at + size, ImGui.GetColorU32(Accent), ctx.Px(8f));
            return false;
        }
        ImGui.GetWindowDrawList().AddImage(texture, at, at + size, uv0, uv1, tint);
        return true;
    }

    internal static bool Image(OsAppContext ctx, string name, Vector2 at, Vector2 size, string? fallbackName = null)
    {
        var path = PathFor(name);
        var texture = ctx.Capabilities.Textures.Get(path);
        if (texture is null && fallbackName is not null)
        {
            path = PathFor(fallbackName);
            texture = ctx.Capabilities.Textures.Get(path);
        }
        if (texture is not { } found)
        {
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(at, at + size, ImGui.GetColorU32(PanelFill), ctx.Px(10f));
            draw.AddRect(at, at + size, ImGui.GetColorU32(Accent), ctx.Px(10f));
            return false;
        }

        var sourceSize = ctx.Capabilities.Textures.GetSize(path) ?? new Vector2(2172f, 724f);
        var sourceAspect = sourceSize.X / sourceSize.Y;
        var targetAspect = size.X / MathF.Max(1f, size.Y);
        var uv0 = Vector2.Zero;
        var uv1 = Vector2.One;
        if (targetAspect > sourceAspect)
        {
            var visible = sourceAspect / targetAspect;
            uv0.Y = (1f - visible) * 0.5f;
            uv1.Y = 1f - uv0.Y;
        }
        else
        {
            var visible = targetAspect / sourceAspect;
            uv0.X = (1f - visible) * 0.5f;
            uv1.X = 1f - uv0.X;
        }
        ImGui.GetWindowDrawList().AddImage(found, at, at + size, uv0, uv1);
        return true;
    }

    internal static void Panel(OsAppContext ctx, Vector2 at, Vector2 size, bool highlighted = false)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(highlighted ? PanelHover : PanelFill), ctx.Px(8f));
        draw.AddRect(at, at + size, ImGui.GetColorU32(highlighted ? Accent : MutedAccent),
            ctx.Px(8f), ImDrawFlags.None, ctx.Px(1f));
    }
}
