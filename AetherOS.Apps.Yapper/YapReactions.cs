using System;
using System.Collections.Generic;
using System.Numerics;
using AetherLove.Shared.Yapper;
using AetherLove.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Yapper;

/// <summary>The five public reactions: how each draws (an emoji from the shared pack, or an icon until the pack has
/// landed), its accessible name, and the optimistic count change when the viewer picks one.</summary>
internal static class YapReactions
{
    public static readonly YapReactionKind[] Kinds =
    [
        YapReactionKind.Laugh,
        YapReactionKind.Wow,
        YapReactionKind.Sad,
        YapReactionKind.Fire,
        YapReactionKind.Hug,
    ];

    private static string EmojiName(YapReactionKind kind) => kind switch
    {
        YapReactionKind.Laugh => "joy",
        YapReactionKind.Wow => "astonished",
        YapReactionKind.Sad => "cry",
        YapReactionKind.Fire => "fire",
        _ => "hugging",
    };

    private static FontAwesomeIcon Fallback(YapReactionKind kind) => kind switch
    {
        YapReactionKind.Laugh => FontAwesomeIcon.LaughSquint,
        YapReactionKind.Wow => FontAwesomeIcon.Surprise,
        YapReactionKind.Sad => FontAwesomeIcon.SadTear,
        YapReactionKind.Fire => FontAwesomeIcon.Fire,
        _ => FontAwesomeIcon.HandHoldingHeart,
    };

    public static string NameKey(YapReactionKind kind) => kind switch
    {
        YapReactionKind.Laugh => "os.yapper_react_laugh",
        YapReactionKind.Wow => "os.yapper_react_wow",
        YapReactionKind.Sad => "os.yapper_react_sad",
        YapReactionKind.Fire => "os.yapper_react_fire",
        _ => "os.yapper_react_hug",
    };

    /// <summary>Draws one reaction centred at <paramref name="center"/>, <paramref name="size"/> px across.</summary>
    public static void Draw(ImDrawListPtr dl, YapReactionKind kind, Vector2 center, float size)
    {
        var tex = AetherLove.UiHost.EmojiService.GetEmoji(EmojiName(kind))?.GetWrapOrDefault();
        if (tex is not null)
        {
            var half = new Vector2(size, size) * 0.5f;
            dl.AddImage(tex.Handle, center - half, center + half);
            return;
        }
        IconDraw.AddCentered(dl, Fallback(kind), size * 0.85f, center, YapperTheme.U32(YapperTheme.Accent));
    }

    /// <summary>The yap with the viewer's reaction set to <paramref name="kind"/> and the counts moved to match,
    /// most given first, kinds at zero dropped.</summary>
    public static YapDto WithMine(YapDto dto, YapReactionKind kind)
    {
        var counts = new Dictionary<YapReactionKind, int>();
        foreach (var r in dto.Reactions ?? [])
        {
            counts[r.Kind] = r.Count;
        }
        if (dto.MyReaction != YapReactionKind.None && counts.TryGetValue(dto.MyReaction, out var old))
        {
            counts[dto.MyReaction] = old - 1;
        }
        if (kind != YapReactionKind.None)
        {
            counts[kind] = counts.GetValueOrDefault(kind) + 1;
        }
        var list = new List<YapReactionCountDto>();
        foreach (var (k, c) in counts)
        {
            if (c > 0)
            {
                list.Add(new YapReactionCountDto(k, c));
            }
        }
        list.Sort((a, b) => b.Count != a.Count ? b.Count.CompareTo(a.Count) : a.Kind.CompareTo(b.Kind));
        return dto with { MyReaction = kind, Reactions = list.Count > 0 ? list.ToArray() : null };
    }
}
