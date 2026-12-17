using System;
using System.Collections.Generic;
using AetherOS.Sdk;

namespace AetherOS.Apps.VenueGames.Engine;

/// <summary>What a game made of one roll: counted, or ignored with the reason the host sees in the log.
/// <see cref="Wrong"/> marks a roll in the wrong range, which the table shows as a notice until the next
/// counted roll.</summary>
internal readonly record struct Verdict(bool Accepted, string Text, bool Wrong = false)
{
    internal static Verdict Ok(string text = "") => new(true, text);
    internal static Verdict No(string text) => new(false, text);
    internal static Verdict WrongRoll(string text) => new(false, text, true);
}

/// <summary>One chat-read roll game. The table filters out unseated and eliminated players before a roll gets
/// here, so a game only decides whose turn it is, which range counts, and what the result means.</summary>
internal abstract class VenueGame
{
    internal const int MaxRoll = IVenueGamesHost.MaxRoll;

    private int _turn;

    protected Table Table { get; private set; } = null!;

    internal abstract string Title { get; }

    /// <summary>One line for the game picker.</summary>
    internal abstract string Blurb { get; }

    /// <summary>The rules as the host would explain them to the table.</summary>
    internal abstract string Rules { get; }

    /// <summary>The rules in one short chat line, for the start announcement.</summary>
    internal abstract string ChatRules { get; }

    /// <summary>The game's two-letter code in its chat tag ("DR" for Death Roll).</summary>
    internal abstract string Code { get; }

    /// <summary>What every chat line this game posts starts with.</summary>
    internal string ChatTag => ChatProtocol.Tag(Code);

    /// <summary>The chosen settings as a short phrase another app can read back ("head to head, first to 2").</summary>
    internal abstract string Descriptor { get; }

    /// <summary>Sets this game up from another host's <see cref="Descriptor"/>, before a followed copy starts.</summary>
    internal abstract void ApplyDescriptor(string descriptor);

    /// <summary>The channels this game can be played in, the first one the default.</summary>
    internal abstract IReadOnlyList<GameChannel> Channels { get; }

    /// <summary>True for a game one player plays against the house (Coin Flip, Higher or Lower).</summary>
    internal virtual bool AgainstHouse => false;

    /// <summary>Rolls go in party chat as /dice; anywhere else as /random, which players nearby see.</summary>
    internal bool RollsInParty => Table.Channel == GameChannel.Party;

    /// <summary>The roll command players type for a range in this game's channel.</summary>
    protected string RollText(int max) => RollsInParty ? $"/dice {max}" : $"/random {max}";

    /// <summary>True when every live player rolls in the same round, in any order (Battle Royale).</summary>
    internal virtual bool GroupRounds => false;

    /// <summary>True when nobody is seated up front: whoever rolls while the game takes newcomers is in.</summary>
    internal virtual bool OpenSeating => false;

    /// <summary>True while a roll from someone not yet seated seats them (an open game's first round).</summary>
    internal virtual bool AcceptsNewPlayers => false;

    /// <summary>For an open game: only party members may join by rolling.</summary>
    internal virtual bool PartyOnly => false;

    /// <summary>For a game played in rounds the host opens and closes: whether rolls count right now.</summary>
    internal virtual bool RoundOpen => true;

    /// <summary>True while the host may open the next round.</summary>
    internal virtual bool CanOpenRound => false;

    /// <summary>Opens the next round; the line the host posts with it.</summary>
    internal virtual void OpenRound()
    {
    }

    /// <summary>The line posted when the game starts: the game and its settings, who plays, optionally the rules,
    /// and who goes first.</summary>
    internal string Announcement(bool withRules)
    {
        var names = new List<string>();
        foreach (var p in Table.Players)
        {
            names.Add(p.Name);
        }
        var rules = withRules ? $"{ChatRules} " : "";
        var players = OpenSeating ? "" : $"Players: {string.Join(", ", names)}. ";
        return $"{ChatTag} {Title} ({Descriptor}). {players}{rules}{Prompt}";
    }

    /// <summary>One chat line in this game's voice.</summary>
    internal string ChatLine(string body) => $"{ChatTag} {body}";

    /// <summary>What the Tell button posts to the player who is up: the wrong-roll notice, or the prompt.</summary>
    internal virtual string TellText => Table.Notice ?? Prompt;

    /// <summary>What Stop does, under the Stop button of a game played in rounds.</summary>
    internal virtual string StopHint => "Stop ends the round. Anyone without a roll is out.";

    /// <summary>The line posted when the host stops a round: "Round 2 is closed." plus what the round decided,
    /// for a game whose round has a result worth posting.</summary>
    internal virtual string RoundClosedLine(int round) => $"Round {round} is closed.";

    /// <summary>The line a call button posts, so the host's app and every follower learn the call.</summary>
    internal string CallLine(Player p, string call) => ChatLine($"{p.Name} calls {call}.");

    /// <summary>The finished game's result with its winners named, so a follower can trust the host's verdict.</summary>
    internal string ResultLine
    {
        get
        {
            var names = new List<string>();
            foreach (var w in Winners)
            {
                names.Add(w.Name);
            }
            var winners = names.Count == 0 ? "No winner." : $"Winners: {string.Join(", ", names)}.";
            return ChatLine($"{Outcome} {winners}");
        }
    }

    /// <summary>Puts a followed copy back in step from the host's turn line ("Bea, your turn: ..."). Turn games
    /// move the turn; a game with more state on the line (the current number) reads it too.</summary>
    internal virtual void Resync(Player current, string body)
    {
        if (Running && !current.Out && !GroupRounds)
        {
            SetTurn(current);
        }
    }

    /// <summary>A call from chat or a button ("Heads"), matched to the game's options regardless of case. Only the
    /// player who is up can call.</summary>
    internal bool TrySetCall(Player p, string word)
    {
        if (!Running || CallOptions is not { } options || Current != p)
        {
            return false;
        }
        foreach (var option in options)
        {
            if (string.Equals(option, word, StringComparison.OrdinalIgnoreCase))
            {
                SetCall(p, option);
                return true;
            }
        }
        return false;
    }

    /// <summary>True while the host may close the current round.</summary>
    internal virtual bool CanCloseRound => false;

    /// <summary>Ends the current round now; anyone without a roll is out.</summary>
    internal virtual void CloseRound()
    {
    }

    /// <summary>Takes the host's result line as the verdict, whether or not this copy already finished on its own.</summary>
    internal void FinishFromHost(string outcome, IReadOnlyList<string> winnerNames)
    {
        var winners = new List<Player>();
        foreach (var name in winnerNames)
        {
            if (Table.Find(name) is { } p)
            {
                winners.Add(p);
            }
        }
        Finish(outcome, winners);
    }

    /// <summary>A one-line summary of the chosen settings, for the start step.</summary>
    internal abstract string SettingsSummary { get; }

    internal virtual int MinPlayers => 2;

    internal virtual int MaxPlayers => 40;

    internal bool Running { get; private set; }

    internal bool Finished { get; private set; }

    internal string? Outcome { get; private set; }

    /// <summary>Who won the finished game; empty when nobody did (the house won, or the host ended it).</summary>
    internal IReadOnlyList<Player> Winners { get; private set; } = [];

    internal int Round { get; private set; }

    /// <summary>The player who has to act now, or null when every live player may roll (a group round).</summary>
    internal virtual Player? Current => Running && _turn < Table.Players.Count ? Table.Players[_turn] : null;

    /// <summary>The range the next roll must use.</summary>
    internal abstract int RollMax { get; }

    /// <summary>What the table needs next, as a line the host can post to chat.</summary>
    internal abstract string Prompt { get; }

    /// <summary>The calls a player may make before rolling, for the call buttons. Null when the game has no
    /// calls.</summary>
    internal virtual IReadOnlyList<string>? CallOptions => null;

    /// <summary>True while the player who is up still has to call before their roll counts.</summary>
    internal virtual bool NeedsCall(Player p) => false;

    internal void Attach(Table table)
    {
        Table = table;
    }

    internal bool TryStart(out string why)
    {
        var count = Table.Players.Count;
        if (count < MinPlayers)
        {
            why = MinPlayers == 1 ? "Seat a player first." : $"Seat at least {MinPlayers} players.";
            return false;
        }
        if (count > MaxPlayers)
        {
            why = $"This game takes at most {MaxPlayers} players.";
            return false;
        }
        foreach (var p in Table.Players)
        {
            p.Out = false;
            p.Score = 0;
            p.Best = 0;
            p.Call = null;
            p.RoundRoll = null;
            p.LastRoll = 0;
            p.Done = false;
        }
        _turn = 0;
        Round = 1;
        Running = true;
        Finished = false;
        Outcome = null;
        Winners = [];
        Table.CloseJoinWindow();
        Table.ClearNotice();
        Table.RollsFromUtc = DateTime.UtcNow;
        Table.BeginSession();
        OnStart();
        Table.Note(LogKind.Info, count == 1 ? $"{Title} started with 1 player." : $"{Title} started with {count} players.");
        why = string.Empty;
        return true;
    }

    internal void Stop()
    {
        if (!Running)
        {
            return;
        }
        Running = false;
        Table.Note(LogKind.Info, "The host ended the game.");
    }

    internal void Reset()
    {
        Running = false;
        Finished = false;
        Outcome = null;
        Winners = [];
    }

    internal bool IsUp(Player p) => Running && !p.Out && WaitingFor(p);

    internal virtual bool WaitingFor(Player p) => Current == p;

    internal abstract Verdict OnRoll(Player p, ChatRoll roll);

    /// <summary>A seated player's chat line. Returns a log line when the game took something from it.</summary>
    internal virtual string? OnChat(Player p, string text) => null;

    /// <summary>The host sets a call for a player who did not type one.</summary>
    internal virtual void SetCall(Player p, string call)
    {
    }

    /// <summary>A short status for the player's row: a score, a streak, "out".</summary>
    internal virtual string PlayerStatus(Player p) => p.Out ? "Out" : "";

    internal virtual void DrawSettings(OsAppContext ctx, float width)
    {
    }

    internal virtual void DrawBoard(OsAppContext ctx, float width)
    {
    }

    /// <summary>Extra host controls under the board (close a round, set a call).</summary>
    internal virtual void DrawHostActions(OsAppContext ctx, float width)
    {
    }

    protected abstract void OnStart();

    /// <summary>Ends the game. The winners are the players still in unless the game names them (a points or
    /// streak leader, where nobody is ever out).</summary>
    protected void Finish(string outcome, IReadOnlyList<Player>? winners = null)
    {
        var repeat = Finished && Outcome == outcome;
        Running = false;
        Finished = true;
        Outcome = outcome;
        Winners = winners ?? new List<Player>(Alive);
        if (!repeat)
        {
            Table.Note(LogKind.Result, outcome);
        }
    }

    protected IEnumerable<Player> Alive
    {
        get
        {
            foreach (var p in Table.Players)
            {
                if (!p.Out)
                {
                    yield return p;
                }
            }
        }
    }

    protected int AliveCount
    {
        get
        {
            var n = 0;
            foreach (var p in Table.Players)
            {
                if (!p.Out)
                {
                    n++;
                }
            }
            return n;
        }
    }

    protected Player? FirstAlive()
    {
        foreach (var p in Table.Players)
        {
            if (!p.Out)
            {
                return p;
            }
        }
        return null;
    }

    /// <summary>Moves the turn to the next live player in seat order. A wrap past the first seat starts a new
    /// round.</summary>
    protected void AdvanceTurn()
    {
        var count = Table.Players.Count;
        for (var step = 1; step <= count; step++)
        {
            var next = _turn + step;
            if (next >= count)
            {
                Round++;
                OnNewRound();
            }
            next %= count;
            if (!Table.Players[next].Out)
            {
                _turn = next;
                return;
            }
        }
    }

    protected void SetTurn(Player p)
    {
        var i = Table.Players.IndexOf(p);
        if (i >= 0)
        {
            _turn = i;
        }
    }

    protected void NextRound()
    {
        Round++;
        OnNewRound();
    }

    protected virtual void OnNewRound()
    {
    }

    /// <summary>Rejects a roll that printed a different range, or a value the range cannot produce. The player
    /// rolls again.</summary>
    protected Verdict? CheckRange(ChatRoll roll, int max)
    {
        var wrongRange = roll.Max is { } printed && printed != max;
        return wrongRange || roll.Value > max ? Verdict.WrongRoll($"Roll again with {RollText(max)}.") : null;
    }

    protected static string Points(int n) => n == 1 ? "1 point" : $"{n} points";

    /// <summary>The lowercase words in a chat line, for matching calls like "heads" or "higher".</summary>
    protected static HashSet<string> Words(string text)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var letter = i < text.Length && char.IsLetter(text[i]);
            if (letter && start < 0)
            {
                start = i;
            }
            else if (!letter && start >= 0)
            {
                words.Add(text[start..i].ToLowerInvariant());
                start = -1;
            }
        }
        return words;
    }
}
