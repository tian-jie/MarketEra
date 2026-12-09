namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private const int MaxWaitingBatches = 100;
    private const int MaxWorkFailures = 100;

    private void EnqueueWork(Account account, LivingRecipe recipe, int batches)
    {
        var life = account.Living!;
        if (life.LastWorkId == int.MaxValue) throw LivingError("limit_exceeded", "No more task IDs are available.");
        if (recipe.Quantity > 100) throw LivingError("batch_output_limit", "A batch may produce at most 100 items.");
        var waiting = (long)(life.ActiveWork?.RemainingBatches ?? 0) + life.WorkQueue.Sum(work => (long)work.RemainingBatches);
        var added = (long)batches - (life.Job is null ? 1 : 0);
        if (waiting + added > MaxWaitingBatches)
            throw LivingError("work_queue_full", "At most 100 batches may wait in the work queue.");
        if (life.Job is null && JobRejection(account, recipe, 1) is { } error)
            throw LivingError(error, "The first batch cannot start.");
        var work = new LivingWork(++life.LastWorkId, recipe.Item, batches);
        if (life.Job is null)
        {
            life.ActiveWork = work with { RemainingBatches = batches - 1 };
            StartLivingJob(account, recipe, 1);
        }
        else life.WorkQueue.Add(work);
    }

    private static void CancelWork(Account account, string? reference)
    {
        if (!int.TryParse(reference, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var id) || id <= 0)
            throw LivingError("work_not_queued", "Choose a task that is still in the queue.");
        var queue = account.Living!.WorkQueue;
        var index = queue.FindIndex(work => work.Id == id);
        if (index < 0) throw LivingError("work_not_queued", "Choose a task that is still in the queue.");
        queue.RemoveAt(index);
    }

    private void StartNextWork(Account account)
    {
        var life = account.Living!;
        while (life.Job is null)
        {
            var work = life.ActiveWork;
            if (work is null || work.RemainingBatches == 0)
            {
                life.ActiveWork = null;
                if (life.WorkQueue.Count == 0) return;
                work = life.WorkQueue[0];
                life.WorkQueue.RemoveAt(0);
            }
            var recipe = _livingRecipes[work.Item];
            if (JobRejection(account, recipe, 1) is { } error)
            {
                if (life.WorkFailures.Count == MaxWorkFailures)
                {
                    life.WorkFailures.RemoveAt(0);
                    life.OmittedWorkFailures = checked(life.OmittedWorkFailures + 1);
                }
                life.WorkFailures.Add(new(work.Id, work.Item, work.RemainingBatches, error));
                life.ActiveWork = null;
                continue;
            }
            life.ActiveWork = work with { RemainingBatches = work.RemainingBatches - 1 };
            StartLivingJob(account, recipe, 1);
        }
    }

    private string? JobRejection(Account account, LivingRecipe recipe, int batches)
    {
        var life = account.Living!;
        if (life.Job is not null) return "job_in_progress";
        if (recipe.Quantity > 100) return "batch_output_limit";
        var skill = LivingRules.SkillFor(recipe);
        if (life.Skills.GetValueOrDefault(skill) < recipe.MinimumSkill) return "insufficient_skill";
        if ((Int128)recipe.Fee * batches > account.AvailableCash) return "insufficient_cash";
        if ((long)recipe.Quantity * batches + account.Holdings.GetValueOrDefault(recipe.Item).Quantity +
                account.ReservedBuys.GetValueOrDefault(recipe.Item) > int.MaxValue ||
            (Int128)recipe.Hours * batches + Hour > long.MaxValue) return "limit_exceeded";
        foreach (var input in recipe.Inputs)
            if ((long)input.Quantity * batches > AvailableUnits(account, input.Item)) return "insufficient_inventory";
        if (recipe.Tool is { } tool)
        {
            var hours = (long)recipe.Hours * batches;
            if (FindTool(life, tool, hours) is null && (AvailableUnits(account, tool) == 0 ||
                life.Batches[tool].First!.Value.DurabilityHours < hours)) return "tool_required";
        }
        return null;
    }

    private void StartLivingJob(Account account, LivingRecipe recipe, int batches)
    {
        var life = account.Living!;
        var hours = (long)recipe.Hours * batches;
        var fee = recipe.Fee * batches;
        var inputs = BatchInputs(recipe.Inputs.SelectMany(input => UseUnits(account, input.Item, input.Quantity * batches)));
        account.Cash -= fee;
        long? toolId = null;
        if (recipe.Tool is { } tool)
        {
            var asset = FindTool(life, tool, hours) ?? OpenAsset(account, tool);
            toolId = asset.Id;
            Wear(life, asset, (int)hours);
        }
        var product = _livingItems[recipe.Item];
        life.Job = new(recipe.Item, recipe.Quantity * batches, Hour, Hour + hours, fee, inputs, toolId,
            product.DurabilityHours, product.Kind == LivingItemKind.Housing ? recipe : null,
            product.Kind == LivingItemKind.Housing ? product : null);
    }

    private void CompleteLivingJob(Account account)
    {
        var life = account.Living!;
        if (life.Job is not { } job || job.CompletesHour > Hour) return;
        life.Job = null;
        if (job.HousingItem is { } housingItem && job.HousingRecipe is { } housingRecipe)
            RequireHousing().AddCompleted(account.PlayerId!.Value, housingItem, housingRecipe);
        else CreditBatch(account, job.Item, job.Quantity, "production", job.Inputs, job.DurabilityHours);
        var skill = life.Skills.GetValueOrDefault(job.Item);
        if (skill < int.MaxValue) life.Skills[job.Item] = skill + 1;
        StartNextWork(account);
    }

    private static LivingAsset? FindTool(LivingAccount life, string item, long hours) => life.Assets.Values
        .Where(asset => asset.Item == item && asset.AskingPrice is null && asset.RemainingHours >= hours)
        .MinBy(asset => (asset.RemainingHours, asset.Id));

    private LivingAsset OpenAsset(Account account, string item)
    {
        var batch = UseUnits(account, item, 1)[0];
        var asset = new LivingAsset(checked(++_lastAssetId), item, batch.Id, batch.DurabilityHours, batch.DurabilityHours,
                    Source: BatchInput(batch));
        account.Living!.Assets.Add(asset.Id, asset);
        return asset;
    }

    private void EquipClothing(Account account, string? item, string? reference)
    {
        var life = account.Living!;
        LivingAsset asset;
        if (reference is not null)
        {
            if (!life.Assets.TryGetValue(ReadAssetId(reference), out var selected) || selected.AskingPrice is not null ||
                _livingItems[selected.Item].Kind != LivingItemKind.Clothing || (item is not null && selected.Item != item))
                throw LivingError("asset_unavailable", "Choose an owned, unlisted clothing asset.");
            asset = selected;
        }
        else
        {
            if (item is null || !_livingItems.TryGetValue(item, out var clothing) || clothing.Kind != LivingItemKind.Clothing)
                throw LivingError("invalid_input", "Choose a clothing item.");
            if (life.EquippedClothingId is { } equipped && life.Assets[equipped].Item == item) return;
            asset = life.Assets.Values.FirstOrDefault(candidate => candidate.Item == item && candidate.AskingPrice is null)
                ?? (AvailableUnits(account, item) > 0 ? OpenAsset(account, item)
                    : throw LivingError("insufficient_inventory", "No available clothing of this kind."));
        }
        SetClothing(account, asset);
    }

    private void SetClothing(Account account, LivingAsset? asset)
    {
        var life = account.Living!;
        life.EquippedClothingId = asset?.Id;
        life.Status = DeriveStatus(life.Status with { ClothingTier = asset is null ? 0 : _livingItems[asset.Item].Tier });
    }

    private static bool Wear(LivingAccount life, LivingAsset asset, int hours)
    {
        if (asset.RemainingHours <= hours)
        {
            life.Assets.Remove(asset.Id);
            return false;
        }
        life.Assets[asset.Id] = asset with { RemainingHours = asset.RemainingHours - hours };
        return true;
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
        if (!life.Assets.TryGetValue(id, out var owned) || life.EquippedClothingId == id || life.Job?.ToolId == id ||
            life.LastLuxuryUse?.AssetId == id)
            throw LivingError("asset_unavailable", "Choose an owned asset that isn't equipped or in use.");
        if (action == "list-used" && limitPrice is null or <= 0)
            throw LivingError("invalid_input", "Supply a positive asking price.");
        life.Assets[id] = owned with { AskingPrice = action == "list-used" ? limitPrice : null };
    }
}
