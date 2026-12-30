namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private const int MaxWaitingBatches = 1_000;
    private const int MaxWorkFailures = 100;

    private static int RecipeRuns(LivingRecipe recipe, int outputQuantity) => outputQuantity / recipe.Quantity;

    private static void ValidateOutputQuantity(LivingRecipe recipe, int outputQuantity)
    {
        if (outputQuantity > 100) throw LivingError("batch_output_limit", "A batch may produce at most 100 items.");
        if (outputQuantity % recipe.Quantity != 0)
            throw LivingError("invalid_input", "Output quantity must be a whole multiple of the recipe output size.");
    }

    private int QueuedBatchCount(LivingAccount life) =>
        life.Ledger.Count(batch => batch.Status == LivingProductionStatus.Queued);

    private IEnumerable<LivingBatch> QueuedBatchesOrdered(LivingAccount life) =>
        life.Ledger.Where(batch => batch.Status == LivingProductionStatus.Queued)
            .OrderBy(batch => batch.QueuePosition ?? int.MaxValue).ThenBy(batch => batch.Id);

    private void EnqueueWork(Account account, LivingRecipe recipe, int outputQuantity)
    {
        var life = account.Living!;
        ValidateOutputQuantity(recipe, outputQuantity);
        if (life.LastWorkId == int.MaxValue) throw LivingError("limit_exceeded", "No more task IDs are available.");
        if (QueuedBatchCount(life) >= MaxWaitingBatches)
            throw LivingError("work_queue_full", $"At most {MaxWaitingBatches} batches may wait in the work queue.");

        var runs = RecipeRuns(recipe, outputQuantity);
        var idle = life.Job is null;
        if (idle && JobRejection(account, recipe, runs) is { } error)
            throw LivingError(error, "The first batch cannot start.");

        var batchId = checked(++_lastBatchId);
        var workId = checked(++life.LastWorkId);
        if (idle)
        {
            var batch = LivingBatch.Queued(batchId, recipe.Item, outputQuantity, Hour,
                NextQueuePosition(life), workId);
            life.Ledger.Add(batch);
            if (!TryStartQueuedBatch(account, batch, recipe)) throw LivingError("request_failed", "Unable to start production.");
            return;
        }

        life.Ledger.Add(LivingBatch.Queued(batchId, recipe.Item, outputQuantity, Hour, NextQueuePosition(life), workId));
    }

    private static int NextQueuePosition(LivingAccount life) =>
        life.Ledger.Where(batch => batch.Status == LivingProductionStatus.Queued)
            .Select(batch => batch.QueuePosition ?? 0).DefaultIfEmpty(-1).Max() + 1;

    private void CancelWork(Account account, string? reference)
    {
        if (!int.TryParse(reference, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var id) || id <= 0)
            throw LivingError("work_not_queued", "Choose a task that is still in the queue.");
        var life = account.Living!;
        var index = life.Ledger.FindIndex(batch => batch.WorkId == id && batch.Status == LivingProductionStatus.Queued);
        if (index < 0) throw LivingError("work_not_queued", "Choose a task that is still in the queue.");
        life.Ledger.RemoveAt(index);
    }

    private void AdvanceProductionQueue(Account account)
    {
        if (account.Living!.Dormant) return;
        while (account.Living.Job is null)
        {
            var head = QueuedBatchesOrdered(account.Living).FirstOrDefault();
            if (head is null) return;
            if (TryStartQueuedBatch(account, head, _livingRecipes[head.Item])) return;
            MarkBatchFailed(account, head, JobRejection(account, _livingRecipes[head.Item],
                RecipeRuns(_livingRecipes[head.Item], head.Quantity)) ?? "insufficient_inventory");
        }
    }

    private bool TryStartQueuedBatch(Account account, LivingBatch batch, LivingRecipe recipe)
    {
        var life = account.Living!;
        if (life.Job is not null || batch.Status != LivingProductionStatus.Queued) return false;
        var runs = RecipeRuns(recipe, batch.Quantity);
        if (JobRejection(account, recipe, runs) is { } error)
            return false;

        var hours = (long)recipe.Hours * runs;
        var plannedEnd = checked(Hour + hours);
        StartLivingJob(account, recipe, runs, batch.Id, batch.Quantity, plannedEnd);
        var index = life.Ledger.FindIndex(row => row.Id == batch.Id);
        if (index < 0) return false;
        life.Ledger[index] = batch with
        {
            Status = LivingProductionStatus.Running,
            StartedHour = Hour,
            PlannedEndHour = plannedEnd,
            QueuePosition = null,
        };
        return true;
    }

    private void MarkBatchFailed(Account account, LivingBatch batch, string reason)
    {
        var life = account.Living!;
        var index = life.Ledger.FindIndex(row => row.Id == batch.Id);
        if (index < 0) return;
        life.Ledger[index] = batch with
        {
            Status = LivingProductionStatus.Failed,
            QueuePosition = null,
            FailureReason = reason,
        };
        if (life.WorkFailures.Count == MaxWorkFailures)
        {
            life.WorkFailures.RemoveAt(0);
            life.OmittedWorkFailures = checked(life.OmittedWorkFailures + 1);
        }
        life.WorkFailures.Add(new(batch.WorkId, batch.Item, batch.Quantity, reason));
    }

    private string? JobRejection(Account account, LivingRecipe recipe, int runs)
    {
        var life = account.Living!;
        if (life.Job is not null) return "job_in_progress";
        if (recipe.Quantity > 100 || runs * recipe.Quantity > 100) return "batch_output_limit";
        if ((Int128)recipe.Fee * runs > account.AvailableCash) return "insufficient_cash";
        if ((long)recipe.Quantity * runs + account.Holdings.GetValueOrDefault(recipe.Item).Quantity +
                account.ReservedBuys.GetValueOrDefault(recipe.Item) > int.MaxValue ||
            (Int128)recipe.Hours * runs + Hour > long.MaxValue) return "limit_exceeded";
        foreach (var input in recipe.Inputs)
        {
            var required = (long)input.Quantity * runs;
            if (IsClothingHourInput(input.Item))
            {
                if (!HasDurabilityHours(account, input.Item, required)) return "insufficient_inventory";
            }
            else if (required > AvailableUnits(account, input.Item)) return "insufficient_inventory";
        }
        if (recipe.Tool is { } tool && !HasRecipeTool(account, recipe, tool, runs)) return "tool_required";
        return null;
    }

    private bool HasRecipeTool(Account account, LivingRecipe recipe, string tool, int runs)
    {
        if (recipe.ToolHours is { } wear) return HasDurabilityHours(account, tool, (long)wear * runs);
        var hours = (long)recipe.Hours * runs;
        return HasDurabilityHours(account, tool, hours);
    }

    private void StartLivingJob(Account account, LivingRecipe recipe, int runs, long? ledgerBatchId, int outputQuantity,
        long plannedEndHour)
    {
        var life = account.Living!;
        var hours = (long)recipe.Hours * runs;
        var fee = recipe.Fee * runs;
        foreach (var input in recipe.Inputs)
        {
            var required = (long)input.Quantity * runs;
            if (IsClothingHourInput(input.Item)) SpendDurabilityHours(account, input.Item, required);
            else DeductHolding(account, input.Item, checked((int)required));
        }
        account.Cash -= fee;
        long? toolId = null;
        if (recipe.Tool is { } tool && recipe.ToolHours is { } wear)
            toolId = SpendDurabilityHours(account, tool, (long)wear * runs, lockRemainingTool: true);
        else if (recipe.Tool is { } legacyTool)
            toolId = SpendDurabilityHours(account, legacyTool, hours, lockRemainingTool: true);
        var product = _livingItems[recipe.Item];
        var ledgerId = ledgerBatchId ?? checked(++_lastBatchId);
        if (ledgerBatchId is null)
            life.Ledger.Add(LivingBatch.InProgress(ledgerId, recipe.Item, outputQuantity, Hour, plannedEndHour));
        life.Job = new(recipe.Item, outputQuantity, Hour, plannedEndHour, fee, toolId,
            product.DurabilityHours, product.Kind == LivingItemKind.Housing ? recipe : null,
            product.Kind == LivingItemKind.Housing ? product : null, ledgerId);
    }

    private void StartBotProductionBatch(Account account, LivingRecipe recipe, int outputQuantity)
    {
        ValidateOutputQuantity(recipe, outputQuantity);
        var runs = RecipeRuns(recipe, outputQuantity);
        if (JobRejection(account, recipe, runs) is not null) return;
        var plannedEnd = checked(Hour + (long)recipe.Hours * runs);
        StartLivingJob(account, recipe, runs, null, outputQuantity, plannedEnd);
    }

    private void CompleteLivingJob(Account account)
    {
        var life = account.Living!;
        if (life.Job is not { } job || job.CompletesHour > Hour) return;
        life.Job = null;
        if (job.LedgerBatchId is { } ledgerId)
            FinishLedgerBatch(account, ledgerId, Hour);
        if (job.HousingItem is { } housingItem && job.HousingRecipe is { } housingRecipe)
            RequireHousing().AddCompleted(account.PlayerId!.Value, housingItem, housingRecipe);
        else CreditHolding(account, job.Item, job.Quantity);
        if (life.Dormant) return;
        AdvanceProductionQueue(account);
    }

    private static long ReadAssetId(string? reference) => long.TryParse(reference,
        System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0
        ? id : throw LivingError("invalid_input", "Use a positive asset ID as the reference.");

    private void ActOnUsedAsset(Account account, string action, long id, long? limitPrice)
    {
        var life = account.Living!;
        if (action == "buy-used")
        {
            var seller = LivingAccounts().FirstOrDefault(other => other.Living!.Assets.TryGetValue(id, out var listing) &&
                listing.AskingPrice is not null);
            if (seller is null || seller == account)
                throw LivingError("asset_unavailable", "Choose a listing from another account.");
            var asset = seller.Living!.Assets[id];
            var price = asset.AskingPrice!.Value;
            if (limitPrice is null or <= 0 || price > limitPrice)
                throw LivingError("price_out_of_band", "Supply a positive limit price at least equal to the listing price.");
            if (price > account.AvailableCash) throw LivingError("insufficient_cash", "Not enough available cash.");
            if ((Int128)seller.Cash + seller.ReservedProceeds + price > long.MaxValue)
                throw LivingError("limit_exceeded", "The seller cannot receive this payment.");
            account.Cash -= price;
            seller.Cash += price;
            seller.Living.Assets.Remove(id);
            life.Assets.Add(id, asset with { AskingPrice = null });
            return;
        }
        if (!life.Assets.TryGetValue(id, out var owned) || life.Job?.ToolId == id)
            throw LivingError("asset_unavailable", "Choose an owned asset that isn't equipped or in use.");
        if (IsFullyWornAsset(owned))
            throw LivingError("insufficient_inventory", "Only full-durability items can be listed.");
        if (action == "list-used" && limitPrice is null or <= 0)
            throw LivingError("invalid_input", "Supply a positive asking price.");
        life.Assets[id] = owned with { AskingPrice = action == "list-used" ? limitPrice : null };
    }
}