using System;
using System.Numerics;
using AetherLove.UI;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.VenueGames.Screens;

/// <summary>Bingo's drawn pieces: the card with its daubed stamps, the pulled ball, the recent numbers and the
/// board of all 75.</summary>
internal sealed partial class BingoScreen
{
    private const double StampPop = 0.24;
    private const double BallPop = 0.3;

    /// <summary>The neon pink of the Bingo artwork's stamps, for the daub on a card.</summary>
    private static readonly Vector4 Dauber = new(0.902f, 0.235f, 0.612f, 1f);
    private static readonly Vector4 DauberDeep = new(0.588f, 0.094f, 0.384f, 1f);

    private int _ballSeen;
    private double _ballAt = -1d;

    /// <summary>Draws one card and returns the cell the player clicked, or -1. <paramref name="marked"/> says which
    /// cells carry a stamp; <paramref name="stampedAt"/> gives when a stamp went down, for its pop.</summary>
    private static int DrawCard(OsAppContext ctx, string id, int[] numbers, float width, Func<int, bool> marked,
                                Func<int, double> stampedAt, bool interactive, bool indent = true, float maxCard = 380f)
    {
        var cardW = MathF.Min(width, ctx.Px(maxCard));
        var offset = (width - cardW) * 0.5f + (indent ? ctx.Px(VgUi.PadX) : 0f);
        ImGui.SetCursorPosX(indent ? offset : ImGui.GetCursorPosX() + offset);
        var tl = ImGui.GetCursorScreenPos();
        var pad = ctx.Px(8f);
        var gap = ctx.Px(5f);
        var cell = (cardW - pad * 2f - gap * (BingoCards.Side - 1)) / BingoCards.Side;
        var headerH = cell * 0.66f;
        var cardH = headerH + pad * 2f + cell * BingoCards.Side + gap * (BingoCards.Side - 1);
        var dl = ImGui.GetWindowDrawList();
        var rounding = ctx.Px(12f);

        dl.AddRectFilled(tl + new Vector2(0f, ctx.Px(3f)), tl + new Vector2(cardW, cardH + ctx.Px(3f)),
            ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.35f)), rounding);
        dl.AddRectFilled(tl, tl + new Vector2(cardW, cardH), ImGui.GetColorU32(VgArt.PanelFill), rounding);
        dl.AddRectFilled(tl, tl + new Vector2(cardW, headerH + pad * 0.5f), ImGui.GetColorU32(VgArt.Accent), rounding,
            ImDrawFlags.RoundCornersTop);
        dl.AddRectFilled(tl + new Vector2(0f, headerH * 0.5f), tl + new Vector2(cardW, headerH + pad * 0.5f),
            ImGui.GetColorU32(VgArt.AccentPressed with { W = 0.45f }));
        dl.AddRect(tl, tl + new Vector2(cardW, cardH), ImGui.GetColorU32(VgArt.Accent), rounding, ImDrawFlags.None, ctx.Px(1.5f));

        using (VgFonts.Value("O", cell * 0.7f, headerH * 0.95f)?.Push())
        {
            for (var col = 0; col < BingoCards.Side; col++)
            {
                var letter = BingoCards.Letters[col].ToString();
                var size = ImGui.CalcTextSize(letter);
                var center = tl + new Vector2(pad + col * (cell + gap) + cell * 0.5f, (headerH + pad * 0.5f) * 0.5f);
                dl.AddText(center - size * 0.5f, ImGui.GetColorU32(VgArt.OnGold), letter);
            }
        }

        var now = ImGui.GetTime();
        var clicked = -1;
        var numberFont = VgFonts.Value("75", cell * 0.8f, cell * 0.62f);
        for (var i = 0; i < BingoCards.Cells; i++)
        {
            var row = i / BingoCards.Side;
            var col = i % BingoCards.Side;
            var at = tl + new Vector2(pad + col * (cell + gap), headerH + pad + row * (cell + gap));
            var size = new Vector2(cell, cell);
            var free = i == BingoCards.FreeCell;
            var hovered = false;
            if (interactive && !free)
            {
                ImGui.SetCursorScreenPos(at);
                if (ImGui.InvisibleButton($"##{id}c{i}", size))
                {
                    clicked = i;
                }
                hovered = ImGui.IsItemHovered();
                if (hovered)
                {
                    HandOnHover();
                }
            }
            var cellRound = ctx.Px(7f);
            dl.AddRectFilled(at, at + size, ImGui.GetColorU32(hovered ? VgArt.AccentHover : VgArt.Body), cellRound);
            dl.AddRect(at, at + size, ImGui.GetColorU32(hovered ? Dauber : VgArt.MutedAccent with { W = 0.7f }),
                cellRound, ImDrawFlags.None, ctx.Px(hovered ? 2f : 1f));

            var center = at + size * 0.5f;
            var on = marked(i);
            if (on)
            {
                var scale = 1f;
                var since = ctx.ReduceMotion ? -1d : now - stampedAt(i);
                if (since is >= 0d and < StampPop)
                {
                    var t = (float)(since / StampPop);
                    scale = 1f + 0.35f * (1f - t) * (1f - t);
                    dl.AddCircle(center, cell * 0.43f * (1f + t * 0.6f),
                        ImGui.GetColorU32(Dauber with { W = 1f - t }), 32, ctx.Px(2.5f));
                }
                var r = cell * 0.43f * scale;
                dl.AddCircleFilled(center, r * 1.1f, ImGui.GetColorU32(Dauber with { W = 0.22f }), 32);
                dl.AddCircleFilled(center, r, ImGui.GetColorU32(Dauber with { W = 0.88f }), 32);
                dl.AddCircleFilled(center - new Vector2(r * 0.32f, r * 0.36f), r * 0.28f,
                    ImGui.GetColorU32(VgArt.Body with { W = 0.28f }), 20);
                dl.AddCircle(center, r, ImGui.GetColorU32(DauberDeep), 32, ctx.Px(1.5f));
            }
            if (free)
            {
                IconDraw.AddCentered(dl, FontAwesomeIcon.Star, cell * 0.36f, center, ImGui.GetColorU32(VgArt.Body));
                continue;
            }
            var text = numbers[i].ToString();
            using (numberFont?.Push())
            {
                var textSize = ImGui.CalcTextSize(text);
                dl.AddText(center - textSize * 0.5f, ImGui.GetColorU32(on ? VgArt.Body : VgArt.OnGold), text);
            }
        }

        ImGui.SetCursorScreenPos(tl + new Vector2(-offset, cardH + ctx.Px(8f)));
        ImGui.Dummy(Vector2.Zero);
        return clicked;
    }

    /// <summary>The latest pulled number on a big ball, or "Session starting" before the first one.</summary>
    private void DrawBall(OsAppContext ctx, float width)
    {
        if (_pulled.Count != _ballSeen)
        {
            _ballSeen = _pulled.Count;
            _ballAt = ImGui.GetTime();
        }
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var tl = ImGui.GetCursorScreenPos();
        var radius = ctx.Px(46f);
        var height = radius * 2f + ctx.Px(28f);
        VgArt.Panel(ctx, tl, new Vector2(width, height), _pulled.Count > 0);
        var dl = ImGui.GetWindowDrawList();
        var center = tl + new Vector2(ctx.Px(16f) + radius, height * 0.5f);
        var textX = center.X + radius + ctx.Px(16f);
        var textW = tl.X + width - textX - ctx.Px(12f);

        if (_pulled.Count == 0)
        {
            DrawBallShape(ctx, dl, center, radius, null);
            var y = tl.Y + ctx.Px(22f);
            using (VgFonts.Heading?.Push())
            {
                var title = UiText.T(ctx, "Session starting");
                dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(textX, y), ImGui.GetColorU32(VgArt.Accent), title, textW);
                y += ImGui.CalcTextSize(title, false, textW).Y + ctx.Px(6f);
            }
            var hint = UiText.T(ctx, _role == Role.Host ? "Pull the first number when everyone is ready." : "The first number comes soon.");
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(textX, y), ImGui.GetColorU32(VgArt.Hint), hint, textW);
        }
        else
        {
            var scale = 1f;
            var since = ImGui.GetTime() - _ballAt;
            if (!ctx.ReduceMotion && since is >= 0d and < BallPop)
            {
                var t = (float)(since / BallPop);
                scale = 1f + 0.18f * MathF.Sin(t * MathF.PI) * (1f - t);
            }
            DrawBallShape(ctx, dl, center, radius * scale, _pulled[^1]);
            var y = tl.Y + ctx.Px(22f);
            using (VgFonts.Heading?.Push())
            {
                var ball = BingoCards.Ball(_pulled[^1]);
                dl.AddText(new Vector2(textX, y), ImGui.GetColorU32(VgArt.Accent), ball);
                y += ImGui.GetFontSize() + ctx.Px(6f);
            }
            var count = UiText.T(ctx, $"Number {_pulled.Count} of {BingoCards.Balls}");
            dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(textX, y), ImGui.GetColorU32(VgArt.Hint), count, textW);
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(-ctx.Px(VgUi.PadX), height + ctx.Px(10f)));
        ImGui.Dummy(Vector2.Zero);
    }

    private static void DrawBallShape(OsAppContext ctx, ImDrawListPtr dl, Vector2 center, float radius, int? number)
    {
        dl.AddCircleFilled(center + new Vector2(0f, ctx.Px(3f)), radius, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.35f)), 48);
        dl.AddCircleFilled(center, radius, ImGui.GetColorU32(VgArt.Accent), 48);
        dl.AddCircleFilled(center, radius * 0.7f, ImGui.GetColorU32(VgArt.Body), 48);
        dl.AddCircle(center, radius * 0.7f, ImGui.GetColorU32(VgArt.AccentPressed), 48, ctx.Px(1.5f));
        dl.AddCircleFilled(center - new Vector2(radius * 0.42f, radius * 0.48f), radius * 0.16f,
            ImGui.GetColorU32(VgArt.Body with { W = 0.35f }), 24);
        if (number is not { } n)
        {
            IconDraw.AddCentered(dl, FontAwesomeIcon.Star, radius * 0.62f, center, ImGui.GetColorU32(VgArt.AccentPressed));
            return;
        }
        var letter = BingoCards.Letter(n).ToString();
        var digits = n.ToString();
        var font = VgFonts.Value("75", radius * 1.2f, radius * 0.9f);
        using (VgFonts.Body?.Push())
        {
            var letterSize = ImGui.CalcTextSize(letter);
            dl.AddText(center + new Vector2(-letterSize.X * 0.5f, -radius * 0.66f), ImGui.GetColorU32(VgArt.AccentPressed), letter);
        }
        using (font?.Push())
        {
            var size = ImGui.CalcTextSize(digits);
            dl.AddText(center - size * 0.5f + new Vector2(0f, radius * 0.18f), ImGui.GetColorU32(VgArt.OnGold), digits);
        }
    }

    /// <summary>The numbers pulled before the latest one, newest first, as small balls.</summary>
    private void DrawRecent(OsAppContext ctx, float width)
    {
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        if (_pulled.Count < 2)
        {
            VgUi.Text(ctx, VgArt.Hint, _pulled.Count == 0 ? "No numbers yet." : "The latest number is on the ball above.");
            return;
        }
        VgUi.Text(ctx, VgArt.Hint, "Before that:");
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var tl = ImGui.GetCursorScreenPos();
        var radius = ctx.Px(19f);
        var gap = ctx.Px(6f);
        var fit = Math.Max(1, (int)((width + gap) / (radius * 2f + gap)));
        var shown = Math.Min(fit, _pulled.Count - 1);
        var dl = ImGui.GetWindowDrawList();
        for (var i = 0; i < shown; i++)
        {
            var n = _pulled[_pulled.Count - 2 - i];
            var center = tl + new Vector2(radius + i * (radius * 2f + gap), radius);
            var fade = 1f - i / (float)(shown + 2);
            dl.AddCircleFilled(center, radius, ImGui.GetColorU32(VgArt.Accent with { W = fade }), 32);
            dl.AddCircleFilled(center, radius * 0.78f, ImGui.GetColorU32(VgArt.Body with { W = fade }), 32);
            var text = n.ToString();
            var size = ImGui.CalcTextSize(text);
            dl.AddText(center - size * 0.5f, ImGui.GetColorU32(VgArt.OnGold), text);
        }
        ImGui.SetCursorScreenPos(tl + new Vector2(-ctx.Px(VgUi.PadX), radius * 2f + ctx.Px(10f)));
        ImGui.Dummy(Vector2.Zero);
    }

    /// <summary>All 75 numbers in five rows under their letters; pulled ones are gold, the latest is outlined.</summary>
    private void DrawBoard(OsAppContext ctx, float width)
    {
        ImGui.SetCursorPosX(ctx.Px(VgUi.PadX));
        var tl = ImGui.GetCursorScreenPos();
        var gap = ctx.Px(2f);
        var cell = (width - gap * 15f) / 16f;
        var rowH = cell * 1.05f;
        var dl = ImGui.GetWindowDrawList();
        var fontSize = MathF.Min(ImGui.GetFontSize(), cell * 0.62f);
        var latest = _pulled.Count > 0 ? _pulled[^1] : 0;
        for (var row = 0; row < BingoCards.Side; row++)
        {
            var y = tl.Y + row * (rowH + gap);
            var letter = BingoCards.Letters[row].ToString();
            var letterAt = new Vector2(tl.X, y);
            dl.AddRectFilled(letterAt, letterAt + new Vector2(cell, rowH), ImGui.GetColorU32(VgArt.Accent), ctx.Px(4f));
            var letterSize = ImGui.CalcTextSize(letter) * (fontSize / ImGui.GetFontSize());
            dl.AddText(ImGui.GetFont(), fontSize, letterAt + (new Vector2(cell, rowH) - letterSize) * 0.5f,
                ImGui.GetColorU32(VgArt.OnGold), letter);
            for (var i = 0; i < 15; i++)
            {
                var n = row * 15 + i + 1;
                var at = new Vector2(tl.X + (i + 1) * (cell + gap), y);
                var pulled = _pulled.Contains(n);
                dl.AddRectFilled(at, at + new Vector2(cell, rowH), ImGui.GetColorU32(pulled ? VgArt.Accent : VgArt.InputFill), ctx.Px(4f));
                if (n == latest)
                {
                    dl.AddRect(at, at + new Vector2(cell, rowH), ImGui.GetColorU32(VgArt.Body), ctx.Px(4f), ImDrawFlags.None, ctx.Px(2f));
                }
                var text = n.ToString();
                var size = ImGui.CalcTextSize(text) * (fontSize / ImGui.GetFontSize());
                dl.AddText(ImGui.GetFont(), fontSize, at + (new Vector2(cell, rowH) - size) * 0.5f,
                    ImGui.GetColorU32(pulled ? VgArt.OnGold : VgArt.DisabledInk with { W = 0.75f }), text);
            }
        }
        ImGui.SetCursorScreenPos(new Vector2(tl.X - ctx.Px(VgUi.PadX), tl.Y + BingoCards.Side * (rowH + gap) + ctx.Px(8f)));
        ImGui.Dummy(Vector2.Zero);
    }

    /// <summary>The big gold Bingo button under the player's cards. Disabled while the host checks a call.</summary>
    private static bool DrawBingoButton(OsAppContext ctx, float width, bool enabled)
    {
        var height = ctx.Px(64f);
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, height);
        var clicked = ImGui.InvisibleButton("##bgBingo", size) && enabled;
        var hovered = enabled && ImGui.IsItemHovered();
        var pressed = enabled && ImGui.IsItemActive();
        if (hovered)
        {
            HandOnHover();
        }
        var dl = ImGui.GetWindowDrawList();
        var rounding = ctx.Px(14f);
        var fill = !enabled ? VgArt.DisabledFill : pressed ? VgArt.AccentPressed : hovered ? VgArt.AccentHover : VgArt.Accent;
        dl.AddRectFilled(at + new Vector2(0f, ctx.Px(3f)), at + size + new Vector2(0f, ctx.Px(3f)),
            ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.35f)), rounding);
        dl.AddRectFilled(at, at + size, ImGui.GetColorU32(fill), rounding);
        if (enabled)
        {
            dl.AddRectFilled(at + new Vector2(ctx.Px(4f), ctx.Px(4f)), at + new Vector2(width - ctx.Px(4f), height * 0.45f),
                ImGui.GetColorU32(VgArt.Body with { W = 0.18f }), rounding * 0.8f);
        }
        dl.AddRect(at, at + size, ImGui.GetColorU32(enabled ? VgArt.AccentPressed : VgArt.DisabledInk with { W = 0.5f }),
            rounding, ImDrawFlags.None, ctx.Px(1.5f));
        var label = UiText.T(ctx, enabled ? "Bingo!" : "Waiting for the host");
        using (VgFonts.Value(label, width - ctx.Px(24f), height * 0.7f)?.Push())
        {
            var textSize = ImGui.CalcTextSize(label);
            dl.AddText(at + (size - textSize) * 0.5f, ImGui.GetColorU32(enabled ? VgArt.OnGold : VgArt.DisabledInk), label);
        }
        return clicked;
    }
}
