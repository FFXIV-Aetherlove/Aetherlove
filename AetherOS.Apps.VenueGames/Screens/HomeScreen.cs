using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.VenueGames.Screens;

internal sealed class HomeScreen
{
    private readonly IReadOnlyList<Table> _tables;
    private readonly Action<Table> _openTable;
    private readonly Func<Table?> _followed;
    private readonly Action _openBlackjack;
    private readonly Action _openBingo;
    private readonly Action _openPoker;
    private bool _scrollToTop;
    private bool _helpOpen;
    private float _helpPanelHeight;

    internal HomeScreen(IReadOnlyList<Table> tables, Action<Table> openTable, Func<Table?> followed, Action openBlackjack,
                        Action openBingo, Action openPoker)
    {
        _tables = tables;
        _openTable = openTable;
        _followed = followed;
        _openBlackjack = openBlackjack;
        _openBingo = openBingo;
        _openPoker = openPoker;
    }

    internal int Page { get; private set; }

    internal string Artwork(OsAppContext ctx) => $"home-{(Page == 0 ? "gamba" : "multiplayer")}-{VgArt.Language(ctx)}";

    internal void DrawHeader(OsAppContext ctx)
    {
        var at = ImGui.GetCursorScreenPos();
        var width = ImGui.GetWindowSize().X;
        var bottom = Page == 0 ? 480f : 500f;
        var height = width * bottom / 935f;
        var loaded = VgArt.ImageRegion(ctx, Artwork(ctx), at, new Vector2(width, height),
            Vector2.Zero, new Vector2(1f, bottom / 1683f), $"home-{(Page == 0 ? "gamba" : "multiplayer")}-en");
        var helpScale = width / 935f;
        var helpAt = at + new Vector2(835f, 20f) * helpScale;
        var helpSize = new Vector2(78f, 78f) * helpScale;
        if (!loaded)
        {
            var draw = ImGui.GetWindowDrawList();
            draw.AddCircle(helpAt + helpSize * 0.5f, helpSize.X * 0.46f,
                ImGui.GetColorU32(VgArt.MutedAccent), 32, ctx.Px(1f));
            draw.AddText(helpAt + (helpSize - ImGui.CalcTextSize("?")) * 0.5f,
                ImGui.GetColorU32(VgArt.Body), "?");
        }
        ImGui.SetCursorScreenPos(helpAt);
        if (ImGui.InvisibleButton("##vgHelp", helpSize))
        {
            _helpOpen = true;
            _helpPanelHeight = 0f;
        }
        if (ImGui.IsItemHovered())
        {
            HandOnHover();
            ImGui.SetTooltip(UiText.T(ctx, "How to host"));
            ImGui.GetWindowDrawList().AddCircle(helpAt + helpSize * 0.5f, helpSize.X * 0.46f,
                ImGui.GetColorU32(VgArt.Body), 32, ctx.Px(1.5f));
        }
        ImGui.SetCursorScreenPos(at + new Vector2(0f, height));
        ImGui.Dummy(Vector2.Zero);
    }

    internal void DrawHelp(OsAppContext ctx, Vector2 origin, Vector2 size)
    {
        if (!_helpOpen)
        {
            return;
        }
        ImGui.SetCursorScreenPos(origin);
        using var layer = ImRaii.Child("##vgHelpLayer", size, false,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        if (!layer)
        {
            return;
        }
        var close = false;
        var dismissed = DrawPageOverlayPanel("vgHelp", ImGui.GetWindowPos(), ImGui.GetWindowSize(),
            ref _helpPanelHeight, ctx.Px(320f), w =>
            {
                using (ctx.HeadingFont?.Push())
                {
                    VgUi.Wrapped(ctx, "How to host", VgArt.Body, w);
                }
                ImGui.Dummy(new Vector2(0f, ctx.Px(8f)));
                VgUi.Wrapped(ctx, "Choose a game, set its rules, then pick the players.", VgArt.Body, w);
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
                VgUi.Wrapped(ctx, "Only the host needs the phone. Players roll in FFXIV chat.", VgArt.Hint, w);
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
                VgUi.Wrapped(ctx, "Start posts the game. Tell reminds the next player. Nothing posts automatically.", VgArt.Hint, w);
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
                VgUi.Wrapped(ctx, "Blackjack and Poker are dealt by the app and need a signed-in phone.", VgArt.Hint, w);
                ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
                VgUi.Wrapped(ctx, "In Bingo, every player needs the app.", VgArt.Hint, w);
                ImGui.Dummy(new Vector2(0f, ctx.Px(10f)));
                close = VgUi.Button(ctx, "Close", w, primary: true);
            }, panelColor: VgArt.PanelFill, borderColor: VgArt.MutedAccent,
            panelWidth: MathF.Min(ctx.Px(340f), size.X - ctx.Px(24f)));
        if (dismissed || close)
        {
            _helpOpen = false;
        }
    }

    internal void Draw(OsAppContext ctx, Table? active)
    {
        if (_scrollToTop)
        {
            ImGui.SetScrollY(0f);
            _scrollToTop = false;
        }
        var width = ImGui.GetWindowSize().X - ctx.Px(VgUi.PadX) * 2f;
        ImGui.Dummy(new Vector2(0f, ctx.Px(6f)));
        if (_followed() is { FollowedHost: { } host } followed)
        {
            DrawJoined(ctx, followed, host, width);
        }

        if (Page == 0)
        {
            for (var i = 0; i < _tables.Count; i++)
            {
                var table = _tables[i];
                var code = table.Game.Code;
                if (DrawCard(ctx, $"##vgGame{i}", ArtFor(code), width, table.Game.Running || table == active, true))
                {
                    _openTable(table);
                }
            }
        }
        else
        {
            if (DrawCard(ctx, "##vgBlackjack", "blackjack", width, false, true))
            {
                _openBlackjack();
            }
            if (DrawCard(ctx, "##vgBingo", "bingo", width, false, true))
            {
                _openBingo();
            }
            if (DrawCard(ctx, "##vgPoker", "poker", width, false, true))
            {
                _openPoker();
            }
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(12f)));
    }

    internal void DrawFooter(OsAppContext ctx)
    {
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetWindowSize().X;
        var height = FooterHeight(width);
        var half = width * 0.5f;
        var loaded = VgArt.ImageRegion(ctx, Artwork(ctx), start, new Vector2(width, height),
            new Vector2(0f, 1515f / 1683f), Vector2.One, $"home-{(Page == 0 ? "gamba" : "multiplayer")}-en");
        DrawTab(ctx, 0, start, half, height, loaded);
        DrawTab(ctx, 1, start + new Vector2(half, 0f), half, height, loaded);
        ImGui.SetCursorScreenPos(start + new Vector2(0f, height));
        ImGui.Dummy(Vector2.Zero);
    }

    internal static float FooterHeight(float width) => width * 168f / 935f;

    private void DrawTab(OsAppContext ctx, int page, Vector2 at, float width, float height, bool hasArtwork)
    {
        if (!hasArtwork)
        {
            var draw = ImGui.GetWindowDrawList();
            var color = ImGui.GetColorU32(Page == page ? VgArt.Accent : VgArt.Hint);
            IconDraw.AddCentered(draw, page == 0 ? FontAwesomeIcon.Dice : FontAwesomeIcon.Users,
                height * 0.3f, at + new Vector2(width * 0.5f, height * 0.32f), color);
            var caption = ctx.Localize(page == 0 ? "os.venuegames_gamba" : "os.venuegames_multiplayer");
            var textSize = ImGui.CalcTextSize(caption, false, width - ctx.Px(16f));
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(),
                at + new Vector2((width - textSize.X) * 0.5f, height * 0.58f), color, caption, width - ctx.Px(16f));
            if (Page == page)
            {
                draw.AddLine(at + new Vector2(width * 0.32f, height * 0.9f),
                    at + new Vector2(width * 0.68f, height * 0.9f), color, ctx.Px(2f));
            }
        }
        ImGui.SetCursorScreenPos(at);
        var clicked = ImGui.InvisibleButton($"##vgHomeTab{page}", new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            HandOnHover();
        }
        if (clicked && Page != page)
        {
            Page = page;
            _scrollToTop = true;
        }
        if (hovered)
        {
            var draw = ImGui.GetWindowDrawList();
            var iconCenter = at + new Vector2(width * 0.5f, height * 0.32f);
            for (var radius = 20; radius >= 8; radius -= 2)
            {
                draw.AddCircleFilled(iconCenter, ctx.Px(radius),
                    ImGui.GetColorU32(VgArt.Body with { W = 0.012f }), 32);
            }
            draw.AddLine(at + new Vector2(width * 0.32f, height * 0.9f),
                at + new Vector2(width * 0.68f, height * 0.9f),
                ImGui.GetColorU32(VgArt.Accent), ctx.Px(2f));
        }
    }

    private void DrawJoined(OsAppContext ctx, Table table, string host, float width)
    {
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var at = ImGui.GetCursorScreenPos();
        var text = string.Format(ctx.Localize("os.venuegames_joined_by"), ctx.Localize(NameKey(table.Game.Code)), host);
        var state = ctx.Localize(table.Game.Running ? "os.venuegames_running" : "os.venuegames_finished");
        var caption = $"{ctx.Localize("os.venuegames_joined")} · {state}";
        var innerW = width - ctx.Px(24f);
        var captionH = ImGui.CalcTextSize(caption, false, innerW).Y;
        var textH = ImGui.CalcTextSize(text, false, innerW).Y;
        var height = captionH + textH + ctx.Px(20f);
        var clicked = ImGui.InvisibleButton("##vgFollowed", new Vector2(width, height));
        if (ImGui.IsItemHovered())
        {
            HandOnHover();
        }
        VgArt.Panel(ctx, at, new Vector2(width, height));
        var draw = ImGui.GetWindowDrawList();
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), at + new Vector2(ctx.Px(12f), ctx.Px(8f)),
            ImGui.GetColorU32(VgArt.Accent), caption, innerW);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), at + new Vector2(ctx.Px(12f), ctx.Px(12f) + captionH),
            ImGui.GetColorU32(VgArt.Body), text, innerW);
        ImGui.Dummy(new Vector2(0f, ctx.Px(8f)));
        if (clicked)
        {
            _openTable(table);
        }
    }

    private static bool DrawCard(OsAppContext ctx, string id, string art, float width, bool highlighted, bool enabled)
    {
        var (source, top, bottom) = CardRegion(art);
        var height = width * (bottom - top) * 1683f / 872f;
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var at = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(width, height)) && enabled;
        var hovered = ImGui.IsItemHovered();
        if (hovered && enabled)
        {
            HandOnHover();
        }
        var loaded = VgArt.ImageRegion(ctx, $"{source}-{VgArt.Language(ctx)}", at, new Vector2(width, height),
            new Vector2(32f / 935f, top), new Vector2(904f / 935f, bottom), $"{source}-en",
            hovered && enabled ? 0xFFFFFFFF : 0xFFEAEAEA);
        if (!loaded)
        {
            var inset = ctx.Px(16f);
            VgArt.FallbackTitle(ctx, ctx.Localize(VgArt.TitleKey(art)), at + new Vector2(inset, 0f),
                new Vector2(width - inset * 2f, height));
        }
        var draw = ImGui.GetWindowDrawList();
        if (highlighted || hovered && enabled)
        {
            draw.AddRect(at, at + new Vector2(width, height), ImGui.GetColorU32(VgArt.Accent),
                ctx.Px(8f), ImDrawFlags.None, ctx.Px(2f));
        }
        ImGui.Dummy(new Vector2(0f, ctx.Px(8f)));
        return clicked;
    }

    internal static string ArtFor(string code) => code switch
    {
        "DR" => "death-roll", "CF" => "coin-flip", "HL" => "higher-lower",
        "RR" => "roulette", "BR" => "battle-royale", "BJ" => "blackjack", "BG" => "bingo", "PK" => "poker",
        _ => "home-header",
    };

    internal static (string Source, float Top, float Bottom) CardRegion(string art) => art switch
    {
        "death-roll" => ("home-gamba", 486f / 1683f, 675f / 1683f),
        "coin-flip" => ("home-gamba", 691f / 1683f, 881f / 1683f),
        "higher-lower" => ("home-gamba", 898f / 1683f, 1087f / 1683f),
        "roulette" => ("home-gamba", 1106f / 1683f, 1304f / 1683f),
        "battle-royale" => ("home-gamba", 1320f / 1683f, 1514f / 1683f),
        "blackjack" => ("home-multiplayer", 508f / 1683f, 866f / 1683f),
        "bingo" => ("home-multiplayer", 881f / 1683f, 1212f / 1683f),
        "poker" => ("home-multiplayer", 1228f / 1683f, 1514f / 1683f),
        _ => ("home-gamba", 486f / 1683f, 675f / 1683f),
    };

    internal static string NameKey(string code) => code switch
    {
        "BJ" => "os.venuegames_blackjack",
        "BG" => "os.venuegames_bingo",
        "PK" => "os.venuegames_poker",
        _ => "os.venuegames_game_" + code.ToLowerInvariant(),
    };

}
