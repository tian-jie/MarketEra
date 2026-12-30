namespace MarketEra.Economy.Trading;

public static class LivingProductionView
{
    public static IEnumerable<LivingBatch> QueuedBatches(this LivingView view) =>
        view.Batches.Where(batch => batch.Status == LivingProductionStatus.Queued)
            .OrderBy(batch => batch.QueuePosition ?? int.MaxValue);

    public static LivingBatch? RunningBatch(this LivingView view) =>
        view.Batches.FirstOrDefault(batch => batch.Status == LivingProductionStatus.Running);
}