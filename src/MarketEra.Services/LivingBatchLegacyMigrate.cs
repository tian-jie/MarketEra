using MarketEra.Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketEra.Api.Services;

public static class LivingBatchLegacyMigrate
{
    public const string RequiredConfirmation = "MIGRATE-LIVING-BATCHES";

    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        if (!string.Equals(configuration["Living:BatchMigrateConfirmation"], RequiredConfirmation, StringComparison.Ordinal))
            throw new InvalidOperationException("The living-batch migration requires the exact Living:BatchMigrateConfirmation value.");

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        var connectionString = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("Postgres connection string is missing.");
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        if (!await ColumnExistsOnConnectionAsync(connection, null, "living_batches", "ProducedHour"))
        {
            Console.WriteLine("living_batches has no ProducedHour; batch migration was not run.");
            return;
        }

        await MigrateAsync(connection);
        Console.WriteLine("Living batch migration completed.");
    }

    private static async Task MigrateAsync(NpgsqlConnection connection)
    {
        await using (var alter = new NpgsqlCommand(
                         """
                         ALTER TABLE living_batches
                             ADD COLUMN IF NOT EXISTS "CreatedHour" bigint,
                             ADD COLUMN IF NOT EXISTS "StartedHour" bigint,
                             ADD COLUMN IF NOT EXISTS "FinishedHour" bigint;
                         ALTER TABLE living_actors
                             ADD COLUMN IF NOT EXISTS "JobLedgerBatchId" bigint
                         """, connection))
        {
            alter.CommandTimeout = 0;
            await alter.ExecuteNonQueryAsync();
        }

        var catalog = new Dictionary<string, int>(StringComparer.Ordinal);
        await using (var catalogCmd = new NpgsqlCommand(
                         """SELECT "Item", "DurabilityHours" FROM living_catalog WHERE "WorldId" = 1""", connection))
        await using (var reader = await catalogCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                catalog[reader.GetString(0)] = reader.GetInt32(1);
        }

        var legacyRows = new List<LegacyBatchRow>();
        await using (var batchCmd = new NpgsqlCommand(
                         """
                         SELECT "Bot", "PlayerId", "BotIndex", "BatchId", "Position", "Item", "Quantity",
                                "ProducedHour", COALESCE("DurabilityHours", 0), "StartedHour", "FinishedHour"
                         FROM living_batches WHERE "WorldId" = 1
                         ORDER BY "Bot", "BotIndex", "PlayerId", "Position"
                         """, connection))
        {
            batchCmd.CommandTimeout = 0;
            await using var reader = await batchCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                legacyRows.Add(new(reader.GetBoolean(0), reader.GetGuid(1), reader.GetInt32(2), reader.GetInt64(3),
                    reader.GetInt32(4), reader.GetString(5), reader.GetInt32(6), reader.GetInt64(7), reader.GetInt32(8),
                    reader.IsDBNull(9) ? null : reader.GetInt64(9), reader.IsDBNull(10) ? null : reader.GetInt64(10)));
            }
        }

        long lastBatchId = 0;
        long lastAssetId = 0;
        await using (var worldCmd = new NpgsqlCommand(
                         """SELECT "LastBatchId", "LastAssetId" FROM living_world WHERE "WorldId" = 1""", connection))
        await using (var reader = await worldCmd.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                lastBatchId = reader.GetInt64(0);
                lastAssetId = reader.GetInt64(1);
            }
        }

        var assetInserts = new List<LivingAssetInsert>();
        var holdingAdjustments = new Dictionary<(bool Bot, Guid PlayerId, int BotIndex, string Item), int>();

        foreach (var row in legacyRows)
        {
            if (!catalog.TryGetValue(row.Item, out var design) || design <= 0) continue;
            var remaining = row.DurabilityHours > 0 ? row.DurabilityHours : design;
            if (remaining >= design) continue;
            var key = (row.Bot, row.PlayerId, row.BotIndex, row.Item);
            holdingAdjustments[key] = holdingAdjustments.GetValueOrDefault(key) + row.Quantity;
            for (var i = 0; i < row.Quantity; i++)
            {
                lastAssetId = checked(lastAssetId + 1);
                assetInserts.Add(new(row.Bot, row.PlayerId, row.BotIndex, lastAssetId, row.Item, remaining, design));
            }
        }

        await using var tx = await connection.BeginTransactionAsync();
        try
        {
            foreach (var column in LegacyColumns)
            {
                if (!await ColumnExistsOnConnectionAsync(connection, tx, "living_batches", column)) continue;
                await using var drop = new NpgsqlCommand(
                    $"""ALTER TABLE living_batches DROP COLUMN IF EXISTS "{column}" """, connection, tx);
                drop.CommandTimeout = 0;
                await drop.ExecuteNonQueryAsync();
            }

            foreach (var ((bot, playerId, botIndex, item), quantity) in holdingAdjustments)
            {
                if (quantity <= 0) continue;
                var sql = bot
                    ? """
                      UPDATE trading_bot_holdings SET "Quantity" = GREATEST(0, "Quantity" - $1) WHERE "BotIndex" = $2 AND "Category" = $3;
                      DELETE FROM trading_bot_holdings WHERE "BotIndex" = $2 AND "Category" = $3 AND "Quantity" = 0
                      """
                    : """
                      UPDATE trading_player_holdings SET "Quantity" = GREATEST(0, "Quantity" - $1) WHERE "PlayerId" = $2 AND "Category" = $3;
                      DELETE FROM trading_player_holdings WHERE "PlayerId" = $2 AND "Category" = $3 AND "Quantity" = 0
                      """;
                await using var command = new NpgsqlCommand(sql, connection, tx);
                command.Parameters.AddWithValue(quantity);
                if (bot) command.Parameters.AddWithValue(botIndex);
                else command.Parameters.AddWithValue(playerId);
                command.Parameters.AddWithValue(item);
                await command.ExecuteNonQueryAsync();
            }

            var nextAssetPosition = await ScalarLongAsync(connection, tx,
                """SELECT COALESCE(MAX("Position"), -1) + 1 FROM living_assets WHERE "WorldId" = 1""");
            for (var index = 0; index < assetInserts.Count; index++)
            {
                var asset = assetInserts[index];
                await using var command = new NpgsqlCommand(
                    """
                    INSERT INTO living_assets ("WorldId", "Bot", "PlayerId", "BotIndex", "Position", "AssetId", "Item",
                        "BatchId", "RemainingHours", "DesignHours", "AskingPrice", "HasSource")
                    VALUES (1, $1, $2, $3, $4, $5, $6, $5, $7, $8, NULL, false)
                    """, connection, tx);
                command.Parameters.AddWithValue(asset.Bot);
                command.Parameters.AddWithValue(asset.PlayerId);
                command.Parameters.AddWithValue(asset.BotIndex);
                command.Parameters.AddWithValue(nextAssetPosition + index);
                command.Parameters.AddWithValue(asset.AssetId);
                command.Parameters.AddWithValue(asset.Item);
                command.Parameters.AddWithValue(asset.RemainingHours);
                command.Parameters.AddWithValue(asset.DesignHours);
                await command.ExecuteNonQueryAsync();
            }

            await using (var delete = new NpgsqlCommand("""DELETE FROM living_batches WHERE "WorldId" = 1""", connection, tx))
            {
                delete.CommandTimeout = 0;
                await delete.ExecuteNonQueryAsync();
            }

            var actors = new List<JobActorRow>();
            await using (var actorCmd = new NpgsqlCommand(
                             """
                             SELECT "Bot", "PlayerId", "BotIndex", "JobItem", "JobQuantity", "JobStartedHour", "JobLedgerBatchId"
                             FROM living_actors WHERE "WorldId" = 1 AND "JobItem" IS NOT NULL
                             """, connection, tx))
            await using (var reader = await actorCmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    actors.Add(new(reader.GetBoolean(0), reader.GetGuid(1), reader.GetInt32(2), reader.GetString(3),
                        reader.GetInt32(4), reader.GetInt64(5),
                        reader.IsDBNull(6) ? null : reader.GetInt64(6)));
                }
            }

            var nextBatchPosition = new Dictionary<(bool Bot, Guid PlayerId, int BotIndex), int>();
            foreach (var actor in actors)
            {
                if (actor.JobLedgerBatchId is not null) continue;
                lastBatchId = checked(lastBatchId + 1);
                var actorKey = (actor.Bot, actor.PlayerId, actor.BotIndex);
                var position = nextBatchPosition.GetValueOrDefault(actorKey);
                nextBatchPosition[actorKey] = position + 1;
                await using (var insert = new NpgsqlCommand(
                                 """
                                 INSERT INTO living_batches ("WorldId", "Bot", "PlayerId", "BotIndex", "Position", "BatchId", "Item",
                                     "Quantity", "CreatedHour", "StartedHour", "FinishedHour")
                                 VALUES (1, $1, $2, $3, $4, $5, $6, $7, $8, $8, NULL)
                                 """, connection, tx))
                {
                    insert.Parameters.AddWithValue(actor.Bot);
                    insert.Parameters.AddWithValue(actor.PlayerId);
                    insert.Parameters.AddWithValue(actor.BotIndex);
                    insert.Parameters.AddWithValue(position);
                    insert.Parameters.AddWithValue(lastBatchId);
                    insert.Parameters.AddWithValue(actor.JobItem);
                    insert.Parameters.AddWithValue(actor.JobQuantity);
                    insert.Parameters.AddWithValue(actor.JobStartedHour);
                    await insert.ExecuteNonQueryAsync();
                }
                await using (var update = new NpgsqlCommand(
                                 """
                                 UPDATE living_actors SET "JobLedgerBatchId" = $1
                                 WHERE "WorldId" = 1 AND "Bot" = $2 AND "PlayerId" = $3 AND "BotIndex" = $4
                                 """, connection, tx))
                {
                    update.Parameters.AddWithValue(lastBatchId);
                    update.Parameters.AddWithValue(actor.Bot);
                    update.Parameters.AddWithValue(actor.PlayerId);
                    update.Parameters.AddWithValue(actor.BotIndex);
                    await update.ExecuteNonQueryAsync();
                }
            }

            await using (var worldUpdate = new NpgsqlCommand(
                             """UPDATE living_world SET "LastBatchId" = $1, "LastAssetId" = $2 WHERE "WorldId" = 1""",
                             connection, tx))
            {
                worldUpdate.Parameters.AddWithValue(lastBatchId);
                worldUpdate.Parameters.AddWithValue(lastAssetId);
                await worldUpdate.ExecuteNonQueryAsync();
            }

            await using (var created = new NpgsqlCommand(
                             """
                             ALTER TABLE living_batches
                                 ALTER COLUMN "CreatedHour" SET NOT NULL
                             """, connection, tx))
            {
                created.CommandTimeout = 0;
                await created.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private static async Task<bool> ColumnExistsOnConnectionAsync(NpgsqlConnection connection, NpgsqlTransaction? tx,
        string table, string column)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT EXISTS (
              SELECT 1 FROM information_schema.columns
              WHERE table_schema = current_schema() AND table_name = $1 AND column_name = $2
            )
            """, connection, tx);
        command.Parameters.AddWithValue(table);
        command.Parameters.AddWithValue(column);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? 0 : Convert.ToInt64(value);
    }

    private static readonly string[] LegacyColumns =
    [
        "ProducedHour", "Origin", "DurabilityHours", "ProducerId", "ProducerBotIndex", "Inputs",
        "CostBasis", "NextBatchId", "PreviousBatchId",
    ];

    private sealed record LegacyBatchRow(bool Bot, Guid PlayerId, int BotIndex, long BatchId, int Position, string Item,
        int Quantity, long ProducedHour, int DurabilityHours, long? StartedHour, long? FinishedHour);
    private sealed record JobActorRow(bool Bot, Guid PlayerId, int BotIndex, string JobItem, int JobQuantity,
        long JobStartedHour, long? JobLedgerBatchId);
    private sealed record LivingAssetInsert(bool Bot, Guid PlayerId, int BotIndex, long AssetId, string Item,
        int RemainingHours, int DesignHours);
}