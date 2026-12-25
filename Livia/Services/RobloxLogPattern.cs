namespace Livia.Services;

/// <summary>
/// Identifies commonly used Roblox log patterns.
/// </summary>
public enum RobloxLogPattern
{
    /// <summary>
    /// Identifies a game-joining event and captures its JobId and PlaceId.
    /// </summary>
    JoiningGame,

    /// <summary>
    /// Identifies the network replication disconnect timing message.
    /// </summary>
    DisconnectReplicationData
}