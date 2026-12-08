using AAEmu.Game.Models.Game.DoodadObj.Static;

namespace AAEmu.Game.Models.Game.Units;

/// <summary>Validation rules for public transport boarding (<c>CSBoardingTransferPacket</c>).</summary>
public static class TransferBoardingRules
{
    /// <summary>Fallback range when the exact seat position cannot be resolved (native 9 m).</summary>
    public const float FallbackRange = 9f;

    /// <summary>The client's unboard request uses attach point 0.</summary>
    public static bool IsUnboard(byte attachPoint) => attachPoint == 0;

    /// <summary>Passenger seats start at <see cref="AttachPointKind.Passenger0"/> (2).</summary>
    public static bool IsPassengerSeat(byte attachPoint) => attachPoint >= (byte)AttachPointKind.Passenger0;

    public static bool CanBoard(bool dead, bool seatedElsewhere, bool onTransfer, bool seatExists,
        float distance, float range) =>
        !dead && !seatedElsewhere && !onTransfer && seatExists && distance <= range;
}
