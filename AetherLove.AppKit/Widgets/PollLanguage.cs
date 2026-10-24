using System;
using AetherLove.Shared.Polls;
using AetherLove.Shared.Profile.Enums;

namespace AetherLove.Widgets;

/// <summary>The plugin language as a poll text language, resolved live so a language switch re-renders polls
/// without a refetch. The server also records it with a vote for the staff language split.</summary>
public static class PollLanguage
{
    public static Language Current =>
        Enum.TryParse<Language>(UiHost.Configuration.PluginLanguage, ignoreCase: true, out var lang)
            ? lang
            : Language.English;

    public static string Text(PollTextDto text) => text.For(Current);
}
