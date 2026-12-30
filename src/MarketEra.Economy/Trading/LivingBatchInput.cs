namespace MarketEra.Economy.Trading;

public sealed record LivingBatchInput(long BatchId, string Item, int Quantity, Guid? ProducerId = null,
    int? ProducerBotIndex = null, long? ProducedHour = null, string? Origin = null);