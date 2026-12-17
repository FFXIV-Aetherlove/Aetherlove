using System.Globalization;
using AetherLove.Services.Localization;
using AetherLove.Shared.VenueGames;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Screens;
using AetherOS.Apps.VenueGames.Ui;
using AetherOS.Sdk;

namespace AetherOS.Apps.VenueGames;

/// <summary>Bingo's place in the app: an invite from another host's open or start line, the join, and the
/// Home card. The game itself is <see cref="BingoScreen"/>.</summary>
public sealed partial class VenueGamesApp
{
    /// <summary>Runs on the game's framework thread. A host's open or start line becomes an invite unless this phone
    /// already hosts or plays Bingo; their result line withdraws it. Bingo lines never claim a channel.</summary>
    private void OnBingoLine(ChatLine line)
    {
        if (line.Source == ChatSource.Tell || BingoProtocol.TryParse(line.Text) is not { } msg)
        {
            return;
        }
        if (msg.Kind is BingoLineKind.Open or BingoLineKind.Start)
        {
            if (_bingo.Busy)
            {
                return;
            }
            lock (_inviteLock)
            {
                if (_invite is { Code: BingoProtocol.Code } same && string.Equals(same.Host, line.Name, System.StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                var price = msg.Kind == BingoLineKind.Open ? msg.Price.ToString(CultureInfo.InvariantCulture) : string.Empty;
                _invite = new Invite(BingoProtocol.Code, "Bingo", price, line.Name, line.World, [], msg.Kind.ToString(),
                    null, line.Utc, ChannelOf(line), true);
                _joinVia = VenueJoinSource.None;
            }
            _shell.PostNotification(Id, Name,
                Loc.T("os.venuegames_ui_invite_detected", Loc.T("os.venuegames_bingo")), () =>
                {
                    lock (_inviteLock)
                    {
                        _joinVia = VenueJoinSource.Notification;
                    }
                    _shell.OpenApp(Id);
                }, InviteTag);
            return;
        }
        if (msg.Kind != BingoLineKind.Result)
        {
            return;
        }
        var withdrawn = false;
        lock (_inviteLock)
        {
            if (_invite is { Code: BingoProtocol.Code } pending && string.Equals(pending.Host, line.Name, System.StringComparison.OrdinalIgnoreCase))
            {
                _invite = null;
                withdrawn = true;
            }
        }
        if (withdrawn)
        {
            _shell.DismissByTag(InviteTag);
        }
    }

    private static void DrawBingoInviteText(OsAppContext ctx, Invite invite, float width)
    {
        if (int.TryParse(invite.Descriptor, NumberStyles.None, CultureInfo.InvariantCulture, out var price))
        {
            VgUi.Wrapped(ctx, $"A ticket costs {price.ToString("N0", ctx.Culture)} gil. Trade the gil to the host for a card.", VgArt.Body, width);
        }
        else
        {
            VgUi.Wrapped(ctx, "The game is starting. Your card shows up if the host sold you a ticket.", VgArt.Body, width);
        }
    }

    private void JoinBingo(Invite invite)
    {
        _bingo.Follow(invite.Host, invite.Channel == GameChannel.Whisper ? GameChannel.Party : invite.Channel);
        _view = View.Bingo;
        _shell.DismissByTag(InviteTag);
    }

    private void OpenBingo()
    {
        _view = View.Bingo;
    }
}
