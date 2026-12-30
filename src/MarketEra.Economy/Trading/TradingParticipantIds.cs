using System.Buffers.Binary;

namespace MarketEra.Economy.Trading;

public static class TradingParticipantIds
{
    public static Guid BotPlayerId(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        Span<byte> bytes = stackalloc byte[16];
        bytes[0] = 0xB0;
        bytes[1] = 0x07;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[^4..], (uint)index);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    public static bool TryGetBotIndex(Guid playerId, out int index)
    {
        if (playerId.ToByteArray() is not { } bytes || bytes[0] != 0xB0 || bytes[1] != 0x07)
        {
            index = default;
            return false;
        }

        index = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4));
        return BotPlayerId(index) == playerId;
    }
}