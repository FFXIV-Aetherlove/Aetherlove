using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove.Shared.Yapper;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AetherOS.Apps.Yapper;

/// <summary>@mention completion for a text field: a trailing "@tok" is looked up through people search (debounced
/// by the in-flight guard) and the matches float as accent pills; tapping one completes the handle. Shared by the
/// composer and the conversation's reply dock.</summary>
internal sealed class MentionAutocomplete(IYapperHost host)
{
    private string? _fetchedToken;
    private volatile YapperUserRowDto[]? _results;
    private volatile bool _fetching;

    /// <summary>A trailing "@tok" (3+ handle chars, at the start or after whitespace) is the live mention query;
    /// soft-wrap newlines count as whitespace so wrapping never breaks detection.</summary>
    public static string? TrailingToken(string text)
    {
        var i = text.Length - 1;
        while (i >= 0 && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
        {
            i--;
        }
        if (i < 0 || text[i] != '@' || (i > 0 && !char.IsWhiteSpace(text[i - 1])))
        {
            return null;
        }
        var token = text[(i + 1)..];
        return token.Length >= 3 ? token : null;
    }

    /// <summary>Draws the pills in a row starting at <paramref name="origin"/>, at most <paramref name="width"/> wide,
    /// in their own child so they hit-test above the field. Returns true when a pick changed <paramref name="text"/>.</summary>
    public bool Draw(string id, ref string text, Vector2 origin, float width)
    {
        var token = TrailingToken(text);
        if (token is null)
        {
            _fetchedToken = null;
            _results = null;
            return false;
        }
        if (token != _fetchedToken && !_fetching)
        {
            _fetching = true;
            _fetchedToken = token;
            _ = Task.Run(async () =>
            {
                try
                {
                    var rows = await host.SearchUsersAsync(token).ConfigureAwait(false);
                    _results = rows.Length > 5 ? rows[..5] : rows;
                }
                catch (Exception)
                {
                    _results = null;
                }
                finally
                {
                    _fetching = false;
                }
            });
        }
        if (_results is not { Length: > 0 } results)
        {
            return false;
        }

        var rowH = Px(28f);
        var picked = false;
        var saved = ImGui.GetCursorPos();
        ImGui.SetCursorScreenPos(origin);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        using (var layer = ImRaii.Child($"##{id}Mentions", new Vector2(width, rowH), false,
                   ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground))
        {
            if (layer)
            {
                var dl = ImGui.GetWindowDrawList();
                var x = 0f;
                using (YapperFonts.Get(YapperText.Support)?.Push())
                {
                    foreach (var row in results)
                    {
                        var label = $"@{row.Handle}";
                        var pillW = ImGui.CalcTextSize(label).X + Px(18f);
                        if (x + pillW > width)
                        {
                            break;
                        }
                        ImGui.SetCursorPos(new Vector2(x, 0f));
                        var tl = ImGui.GetCursorScreenPos();
                        var clicked = ImGui.InvisibleButton($"##{id}Mention{row.ProfileId:N}", new Vector2(pillW, rowH));
                        HandOnHover();
                        var fill = ImGui.IsItemHovered() ? Vector4.Lerp(YapperTheme.Accent, Vector4.One, 0.12f) : YapperTheme.Accent;
                        dl.AddRectFilled(tl, tl + new Vector2(pillW, rowH), YapperTheme.U32(fill), rowH * 0.5f);
                        dl.AddText(tl + new Vector2(Px(9f), (rowH - ImGui.GetTextLineHeight()) * 0.5f),
                            YapperTheme.U32(YapperTheme.OnAccent), label);
                        if (clicked)
                        {
                            if (TrailingToken(text) is { } current)
                            {
                                text = text[..^current.Length] + row.Handle + " ";
                            }
                            _fetchedToken = null;
                            _results = null;
                            picked = true;
                            break;
                        }
                        x += pillW + Px(6f);
                    }
                }
            }
        }
        ImGui.PopStyleVar();
        ImGui.SetCursorPos(saved);
        return picked;
    }

    public bool HasResults => TrailingTokenPending && _results is { Length: > 0 };

    private bool TrailingTokenPending => _fetchedToken is not null;
}
