using System;
using System.Text;

namespace AetherOS.Apps.VenueGames.Engine;

/// <summary>Bingo's 75-ball cards. A card is five columns under B, I, N, G and O, each holding five numbers from
/// its own fifteen (B 1-15 up to O 61-75), with a free centre. A card is worked out from the game number, the
/// player's name and the ticket's position, so the host's phone draws the same card the player sees without the
/// card ever being sent, and a player cannot pick a card.</summary>
internal static class BingoCards
{
    internal const int Side = 5;
    internal const int Cells = Side * Side;
    internal const int Balls = 75;
    internal const int FreeCell = 12;
    internal const string Letters = "BINGO";

    /// <summary>The card's 25 numbers in reading order, row by row; the free centre is 0.</summary>
    internal static int[] Card(int gameId, string name, int ticket)
    {
        var state = Seed($"{gameId}|{name.Trim().ToLowerInvariant()}|{ticket}");
        var card = new int[Cells];
        Span<int> column = stackalloc int[15];
        for (var col = 0; col < Side; col++)
        {
            for (var i = 0; i < column.Length; i++)
            {
                column[i] = col * 15 + i + 1;
            }
            for (var row = 0; row < Side; row++)
            {
                var pick = row + (int)(Next(ref state) % (ulong)(column.Length - row));
                (column[row], column[pick]) = (column[pick], column[row]);
                card[row * Side + col] = column[row];
            }
        }
        card[FreeCell] = 0;
        return card;
    }

    internal static char Letter(int number) => Letters[Math.Clamp((number - 1) / 15, 0, Side - 1)];

    internal static string Ball(int number) => $"{Letter(number)} {number}";

    /// <summary>FNV-1a over the UTF-8 text. string.GetHashCode is salted per process, so it cannot be shared.</summary>
    private static ulong Seed(string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }
        return hash;
    }

    /// <summary>SplitMix64: small and the same on every phone, unlike System.Random's seeded sequence.</summary>
    private static ulong Next(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        var z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
