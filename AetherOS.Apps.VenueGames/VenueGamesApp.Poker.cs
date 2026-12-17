using System;
using AetherLove.Services.Localization;
using AetherLove.Shared.VenueGames;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Apps.VenueGames.Screens;

namespace AetherOS.Apps.VenueGames;

/// <summary>Poker's part of the app: its screen and its party-chat invites. Like Blackjack it is dealt by the
/// server, so its lines never claim a channel and a roll never accepts its invite.</summary>
public sealed partial class VenueGamesApp
{
    private const string PokerCode = "PK";

    private PokerScreen _poker = null!;

    /// <summary>True for the games the server deals, which are joined by table code instead of followed in chat.</summary>
    private static bool ServerDealt(string code) => code is BlackjackCode or PokerCode;

    private void OpenPoker()
    {
        _view = View.Poker;
    }

    /// <summary>A Poker host's line: an open table becomes an invite (unless this phone is already at a table), and
    /// the host's closing line withdraws it.</summary>
    private void OnPokerLine(ChatLine line, AosMessage msg)
    {
        var open = PokerTablePattern().Match(msg.Body);
        if (open.Success)
        {
            if (_poker.Table is not null)
            {
                return;
            }
            var invite = new Invite(PokerCode, "Poker", open.Groups["code"].Value, line.Name, line.World, [], msg.Body,
                null, line.Utc, ChannelOf(line), true);
            lock (_inviteLock)
            {
                _invite = invite;
                _joinVia = VenueJoinSource.None;
            }
            _shell.PostNotification(Id, Name,
                Loc.T("os.venuegames_ui_invite_detected", Loc.T(HomeScreen.NameKey(PokerCode))), () =>
            {
                lock (_inviteLock)
                {
                    _joinVia = VenueJoinSource.Notification;
                }
                _shell.OpenApp(Id);
            }, InviteTag);
            return;
        }
        var withdrawn = false;
        lock (_inviteLock)
        {
            if (_invite is { Code: PokerCode } pending && string.Equals(pending.Host, line.Name, StringComparison.OrdinalIgnoreCase))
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

    [System.Text.RegularExpressions.GeneratedRegex(@"Poker table (?<code>[A-Z2-9]{5})\b")]
    private static partial System.Text.RegularExpressions.Regex PokerTablePattern();
}
