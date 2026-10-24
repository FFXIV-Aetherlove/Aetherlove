using System;
using AetherOS.Apps.VenueGames.Engine;
using AetherOS.Sdk;

namespace AetherOS.Apps.VenueGames.Ui;

/// <summary>How the host's posts go out, remembered across sessions: the channel each game is played in, and
/// whether the start post carries the rules or only the players and the first turn.</summary>
internal sealed class PostSettings
{
    internal static readonly string[] StyleLabels = ["Short", "With rules"];

    private const string RulesKey = "postRules";

    private readonly IAppStorage _storage;
    private bool? _withRules;

    internal PostSettings(IAppStorage storage)
    {
        _storage = storage;
    }

    /// <summary>The channel last used for this game, or its first allowed channel.</summary>
    internal GameChannel ChannelFor(VenueGame game)
    {
        if (_storage.Get<int?>(Key(game)) is { } stored)
        {
            foreach (var channel in game.Channels)
            {
                if ((int)channel == stored)
                {
                    return channel;
                }
            }
        }
        return game.Channels[0];
    }

    internal void SetChannel(VenueGame game, GameChannel channel)
    {
        _storage.Set(Key(game), (int?)channel);
    }

    internal bool WithRules
    {
        get => _withRules ??= _storage.Get<bool?>(RulesKey) ?? true;
        set
        {
            _withRules = value;
            _storage.Set(RulesKey, (bool?)value);
        }
    }

    private static string Key(VenueGame game) => $"channel.{game.Code}";
}
