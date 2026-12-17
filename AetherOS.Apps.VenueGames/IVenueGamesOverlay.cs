namespace AetherOS.Apps.VenueGames;

/// <summary>Venue Games windows that live outside the phone, such as a Bingo player's cards. The host draws it
/// every frame while the phone is on, outside its window system, so each window it opens is placed and moved
/// on its own.</summary>
public interface IVenueGamesOverlay
{
    /// <summary>Whether it should be on screen at all this frame.</summary>
    bool Visible { get; }

    /// <summary>Draws it, including its own windows.</summary>
    void Draw();
}
