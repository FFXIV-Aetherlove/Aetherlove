using System;
using System.Numerics;
using System.Threading.Tasks;
using AetherLove.Services.Localization;
using AetherLove.Shared.Yapper;
using AetherLove.UI;
using AetherOS.Sdk;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace AetherOS.Apps.Yapper;

/// <summary>The pinned-post block at the top of a profile's Posts tab: a "Pinned" marker line plus the
/// full card, fetched once through the host when the store doesn't hold the yap yet.</summary>
internal sealed class PinnedYapSlot(IYapperHost host, YapperStore store)
{
    private bool _fetching;

    public void Draw(OsAppContext ctx, YapCard card, Guid? pinnedYapId)
    {
        if (pinnedYapId is not { } id)
        {
            return;
        }
        var dto = store.Get(id);
        if (dto is null)
        {
            if (!_fetching)
            {
                _fetching = true;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        store.Upsert(await host.GetYapAsync(id).ConfigureAwait(false));
                    }
                    catch (Exception)
                    {
                    }
                });
            }
            return;
        }
        if (dto.Deleted)
        {
            return;
        }
        var pad = Px(24f);
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            var tl = ImGui.GetCursorScreenPos();
            IconDraw.AddCentered(ImGui.GetWindowDrawList(), FontAwesomeIcon.Thumbtack, Px(10f),
                tl + new Vector2(pad + Px(5f), ImGui.GetTextLineHeight() * 0.5f), YapperTheme.U32(YapperTheme.Accent));
            ImGui.SetCursorPosX(pad + Px(18f));
            ImGui.TextColored(YapperTheme.MutedInk, Loc.T("os.yapper_pinned"));
        }
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        card.Draw(ctx, dto);
    }
}

/// <summary>Small UI helpers shared by more than one Yapper screen.</summary>
internal static class YapperUi
{
    public const float BannerH = 122f;
    public const float ProfileAvatarR = 36f;

    /// <summary>A "12 Followers" stat pair rendered as one clickable unit: a bright count and a quiet label.</summary>
    public static void DrawStatLink(string id, int count, string label, Action onClick)
    {
        using (YapperFonts.Get(YapperText.Support)?.Push())
        {
            var countText = count.ToString();
            var countW = ImGui.CalcTextSize(countText).X;
            var gap = Px(4f);
            var tl = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton(id, new Vector2(countW + gap + ImGui.CalcTextSize(label).X, ImGui.GetTextLineHeight())))
            {
                onClick();
            }
            HandOnHover();
            var hovered = ImGui.IsItemHovered();
            var dl = ImGui.GetWindowDrawList();
            dl.AddText(tl, YapperTheme.U32(YapperTheme.AuthorInk), countText);
            dl.AddText(tl + new Vector2(countW + gap, 0f), YapperTheme.U32(hovered ? YapperTheme.Ink : YapperTheme.MutedInk), label);
        }
    }

    /// <summary>The profile banner across the full width: the picture, or an accent wash when there is none.</summary>
    public static void DrawBanner(ImDrawListPtr dl, Vector2 origin, float width,
        Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? banner)
    {
        var size = new Vector2(width, Px(BannerH));
        if (banner is not null)
        {
            var (uv0, uv1) = CoverFitUvs(banner.Width, banner.Height, size.X, size.Y);
            dl.AddImage(banner.Handle, origin, origin + size, uv0, uv1);
            return;
        }
        dl.AddRectFilledMultiColor(origin, origin + size,
            YapperTheme.U32(YapperTheme.Wash), YapperTheme.U32(YapperTheme.AccentInput with { W = 0.55f }),
            YapperTheme.U32(YapperTheme.Accent with { W = 0.25f }), YapperTheme.U32(YapperTheme.Surface));
    }

    /// <summary>The avatar straddling the banner's lower edge, framed in the background colour.</summary>
    public static Vector2 DrawProfileAvatar(ImDrawListPtr dl, YapperMediaCache cache, Vector2 origin, float pad,
        Guid profileId, byte[]? avatar, string? name, string? frameRef)
    {
        var r = Px(ProfileAvatarR);
        var center = origin + new Vector2(pad + r, Px(BannerH) + r - Px(30f));
        dl.AddCircleFilled(center, r + Px(4f), YapperTheme.U32(YapperTheme.GradientTop));
        YapperChrome.Avatar(dl, cache, profileId, avatar, name, frameRef, center, r);
        return center;
    }

    /// <summary>Name, handle (and "Follows you"), bio, joined date and the two follow counts.</summary>
    public static void DrawIdentity(string idPrefix, float pad, float width, string name, string handle, bool followsMe,
        string? bio, DateTimeOffset joinedUtc, int following, int followers, Action openFollowing, Action openFollowers)
    {
        var textW = width - pad * 2f;
        using (YapperFonts.Get(YapperText.Display)?.Push())
        {
            ImGui.SetCursorPosX(pad);
            ImGui.PushTextWrapPos(pad + textW);
            ImGui.TextColored(YapperTheme.AuthorInk, name);
            ImGui.PopTextWrapPos();
        }
        using (YapperFonts.Get(YapperText.Support)?.Push())
        {
            ImGui.SetCursorPosX(pad);
            var meta = $"@{handle}";
            if (followsMe)
            {
                meta += $"  ·  {Loc.T("os.yapper_follows_you")}";
            }
            ImGui.TextColored(YapperTheme.MutedInk, TruncateToWidth(meta, textW));
        }
        if (!string.IsNullOrEmpty(bio))
        {
            ImGui.Dummy(new Vector2(0f, Px(8f)));
            ImGui.SetCursorPosX(pad);
            AetherLove.Emoji.ParsedMessage.Parse(bio).DrawWrapped($"##{idPrefix}Bio", textW);
        }
        ImGui.Dummy(new Vector2(0f, Px(6f)));
        using (YapperFonts.Get(YapperText.Meta)?.Push())
        {
            ImGui.SetCursorPosX(pad);
            ImGui.TextColored(YapperTheme.MutedInk, string.Format(Loc.T("os.yapper_joined"),
                joinedUtc.ToLocalTime().ToString("MMMM yyyy", AetherLove.Services.Localization.LanguageProvider.CurrentCulture)));
        }
        ImGui.Dummy(new Vector2(0f, Px(4f)));
        ImGui.SetCursorPosX(pad);
        DrawStatLink($"##{idPrefix}FollowingStat", following, Loc.T("os.yapper_following"), openFollowing);
        ImGui.SameLine(0f, Px(18f));
        DrawStatLink($"##{idPrefix}FollowersStat", followers, Loc.T("os.yapper_followers"), openFollowers);
        ImGui.Dummy(new Vector2(0f, Px(8f)));
    }

    public static string ProfileTabLabel(YapperProfileTab tab) => Loc.T(tab switch
    {
        YapperProfileTab.Replies => "os.yapper_tab_replies",
        YapperProfileTab.Liked => "os.yapper_tab_liked",
        YapperProfileTab.Media => "os.yapper_tab_media",
        _ => "os.yapper_tab_posts",
    });
}
