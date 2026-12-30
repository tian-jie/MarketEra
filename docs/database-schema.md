# MarketEra PostgreSQL 数据库设计

本文描述游戏 API 使用的 PostgreSQL 表结构，与 EF Core 映射（`src/MarketEra.Data`）及 `WorldDatabase.EnsureSchemaAsync` / `LivingWorldReset` 保持一致。业务规则以 [`openspec/specs/persistence/spec.md`](../openspec/specs/persistence/spec.md) 为准。

- 全世界只有一行 `trading_worlds`（`Id = 1`）。
- 不使用 EF 迁移历史表；空库由 `EnsureCreated` / `GenerateCreateScript` 建表，已有库由启动时检测与少量 `ALTER` 补丁演进。
- **统一参与者模型**：人类与经营机器人共用 `trading_players` + `trading_holders`；订单只写 `PlayerId`（机器人使用确定性 UUID，见 `TradingParticipantIds.BotPlayerId`）。
- **经营运行态**：人类与经营机器人都写入 **`living_batches`**（含排队 / 在产 / 历史）及 **`living_assets`**（磨损中的耐用品）；**不**再读写 `living_work_queue`，**不**持久化 `Job` 快照。读档与 `GET /living` 的 `job` 由 `status=running` 的批次 + `living_recipes` 推导。
- **清库重启**：生产队列改版**不提供** `living_work_queue` → 批次的数据迁移；旧库请 `--reset-living-world` 后冷启动。
- 清档（`--reset-living-world`，确认 `Living__ResetConfirmation=DELETE-MARKETERA-DATA`）会 `TRUNCATE` 下文「运行表」共 **29** 张表；另可能删除 `world_snapshots` 中 `Id ∈ {1,2}` 的旧行。
- 库中若仍存在 `trading_bots` 或 `living_actors`，启动**拒绝**并提示清档；**不提供**旧 schema 在线迁移（`--migrate-living-runtime` / `--migrate-living-batches` 已移除）。

## 参与者主键约定

| 主体 | `trading_players.IsBot` | `Id` | `BotIndex` | `Dormant` |
|------|-------------------------|------|------------|-----------|
| 人类玩家 | `false` | 玩家 UUID | `NULL` | `false` |
| 经营机器人 | `true` | `BotPlayerId(index)` | `0 … N-1`（唯一） | 可 `true`（休眠） |

`trading_accounts` 仅人类有行。`trading_holders`、`trading_fills` 按 `PlayerId` 关联（机器人与玩家同一套表）。  
`living_batches`、`living_assets` 等按 `(WorldId, PlayerId)` 关联；`PlayerId` 为人类 UUID 或 `BotPlayerId(index)`。  
`living_human_meta`、`living_work_failures`、`living_skills` 仍**仅人类**。

机器人 UUID 编码：`0xB0, 0x07` 前缀 + 末 4 字节小端 `index`（见 `TradingParticipantIds`）。

## 总览关系（逻辑）

```mermaid
erDiagram
    trading_worlds ||--o| living_world : WorldId
    trading_worlds ||--o| living_settings : WorldId
    trading_worlds ||--o{ trading_markets : WorldId
    trading_worlds ||--o{ trading_players : WorldId
    trading_players ||--o| trading_accounts : PlayerId
    trading_players ||--o{ trading_holders : PlayerId
    trading_players ||--o{ trading_fills : PlayerId
    trading_players ||--o{ trading_orders : PlayerId
    trading_markets ||--o{ trading_price_history : Category
    trading_markets ||--o{ trading_intraday_points : Category
    trading_markets ||--o{ trading_daily_candles : Category
    living_settings ||--o{ living_catalog : WorldId
    living_catalog ||--o| living_recipes : output_item
    living_recipes ||--o{ living_recipe_inputs : Recipe
    trading_worlds ||--o{ living_human_meta : WorldId
    trading_players ||--o{ living_batches : PlayerId
    trading_players ||--o{ living_assets : PlayerId
    living_human_meta ||--o{ living_work_failures : PlayerId
```

---

## 1. 世界与时间

### `trading_worlds`

| 列 | 类型 | 说明 |
|----|------|------|
| `Id` | `integer` | 主键，固定 `1` |
| `Hour` | `bigint` | 累计游戏小时 |
| `LastOrderId` | `bigint` | 已分配的最大订单 id |
| `HasOrders` | `boolean` | 是否持久化活动订单 |
| `LivingState` | `text`，可空 | **遗留列**；现行保存不写 |

---

## 2. 交易市场

### `trading_markets`

每个可交易商品一行现价与当日状态（列含义同前：`MidFen`、`Turnover*`、`HasIntraday` / `HasCandles` 等）。  
**外键**：`WorldId` → `trading_worlds`。

### `trading_price_history`

按游戏小时一个价格点；**同一 `(Category, Hour)` 仅一行**（保存时合并同小时更新）。

| 列 | 说明 |
|----|------|
| `Category`, `Hour` | 主键 |
| `Position` | 序列内排序，可空 |
| `Price` | 价格（分） |

**已移除**：`Occurrence`。

### `trading_intraday_points`

当日分时；主键 **`(Category, Day, Hour)`**（`Day = worldHour / 24`）。同键多次更新在保存时**合并成交额**、保留最新价。

| 列 | 说明 |
|----|------|
| `Hour` | 游戏日内小时 `0–23` |
| `Price`, `TurnoverBuy` / `Sell` / `Auction` | 价格与成交额分量 |

**已移除**：`Occurrence`。

### `trading_daily_candles`

日 K；主键 **`(Category, Day)`**。**已移除**：`Occurrence`。

---

## 3. 交易参与者与订单

### `trading_players`

人类与机器人统一资金行。

| 列 | 类型 | 说明 |
|----|------|------|
| `Id` | `uuid` | 主键 |
| `WorldId` | `integer` | → `trading_worlds` |
| `Position` | `integer` | 列表排序 |
| `Cash` | `bigint` | 现金（分） |
| `IsBot` | `boolean` | 是否机器人 |
| `BotIndex` | `integer`，可空 | 机器人编号；人类为 `NULL` |
| `Dormant` | `boolean` | 机器人休眠；人类为 `false` |

索引：`(WorldId, BotIndex)` 唯一，过滤 `IsBot = true`。  
种子：空库冷启动写入 **160** 个 `IsBot = true` 行及对应 `trading_holders`。

**已移除表**：`trading_bots`。

### `trading_accounts`

与 `trading_players` 一对一（仅人类）。

| 列 | 说明 |
|----|------|
| `PlayerId` | 主键 |
| `Username` | 唯一 |
| `PasswordHash` | |
| `Position` | |
| `LastAuthenticatedAt` | `timestamptz`，可空 |

### `trading_holders`

统一持仓（人类 + 机器人）。

| 列 | 说明 |
|----|------|
| `PlayerId`, `Category` | 主键 |
| `Quantity`, `CostBasis`, `Position` | 数量、成本、排序 |

**外键**：`Category` → `trading_markets`，`RESTRICT`。  
**已移除表**：`trading_player_holdings`、`trading_bot_holdings`。

### `trading_fills`

成交流水（**仅人类**玩家；`PlayerId` 为人类 id）。

主键：`(PlayerId, Position)`。

### `trading_orders`

| 列 | 说明 |
|----|------|
| `Id` | 主键 |
| `Category`, `Side`, `Quantity`, `LimitPrice`, `Remaining`, `Status`, `Hour` | |
| `PlayerId` | **必填**；机器人单使用 `BotPlayerId(index)` |
| `FilledNotional` | |

**已移除**：`BotIndex` 与 `ck_trading_order_owner` 互斥约束。

---

## 4. 经营规则（ quasi-static ）

`living_settings`、`living_catalog`、`living_recipes`、`living_recipe_inputs`、`living_housing_settings`、`living_housing_plans` — 列含义与 `LivingRuleRows` 一致（含 `ToolHours` 等补丁列）。

---

## 5. 经营运行态（living runtime）

### `living_world` / `living_floating_goods`

城市与全局计数器（与 `LivingRuntimeRows.LivingWorldRow` 一致）。

### `living_human_meta`

**替代** `living_actors`：每人一行，仅存队列/失败元数据，**无 Job 列**。

| 列 | 说明 |
|----|------|
| `WorldId`, `PlayerId` | 主键 |
| `Position` | 排序 |
| `LastWorkId`, `OmittedWorkFailures` | |
| `KeepWorkQueue` | **遗留布尔**；现行保存恒 `false`（队列表已废弃） |
| `KeepWorkFailures` | 子表是否有失败记录 |

机器人**无** `living_human_meta` 行；bot 投产/挂牌逻辑在内存。

### `living_batches`

生产批与账本批次（**人类 + 机器人**）；主键 **`(WorldId, PlayerId, BatchId)`**；`Position` 为同一账号下的行序（保存时重排，非业务队列序）。

| 列 | 类型 | 说明 |
|----|------|------|
| `Item` | `text` | 产出商品 id |
| `Quantity` | `integer` | **产出件数**（一次提交的目标产量；完工时按此数记入 `trading_holders`） |
| `CreatedHour` | `bigint` | 入队游戏小时 |
| `StartedHour` | `bigint`，可空 | 开工游戏小时；`queued` 时为 `NULL` |
| `PlannedEndHour` | `bigint`，可空 | 计划完工游戏小时；仅 `running` |
| `FinishedHour` | `bigint`，可空 | 实际完工游戏小时；未完工为 `NULL` |
| `Status` | `integer` | `LivingProductionStatus`：`0=Done`，`1=Queued`，`2=Running`，`3=Failed` |
| `QueuePosition` | `integer`，可空 | 仅 `Queued` 时用于 FIFO；开工或失败后置 `NULL` |
| `WorkId` | `integer` | 队列任务 id（`cancel-work` 的 `reference`）；历史完工批可为 `0` |
| `FailureReason` | `text`，可空 | 可选；人类失败摘要仍主要落在 `living_work_failures` |

语义要点：

- **一次** `produce` / `craft` **插入一行**；`queued` 不扣料，`running` 时一次性扣齐该批所需料、费、耐久。
- API / 内存中的 **`Job`** 由 `Status=Running` 且 `FinishedHour IS NULL` 的批次 + 配方推导，**无**独立 Job 表或列。
- 成交等产生的已完工批次仍为 `Status=Done`，`StartedHour`/`FinishedHour` 通常等于成交小时。

空库建表与补丁见 `WorldDatabase.EnsureSchemaAsync`（`Status` 等列的 `ALTER` + `LivingProductionMigrate.ApplySchemaPatchesAsync` 仅用于同版本空列回填；**不**承接旧 `living_work_queue` 数据）。

### `living_assets` / `living_work_failures` / `living_skills`

| 表 | `PlayerId` | 说明 |
|----|------------|------|
| `living_assets` | 人类 + 机器人 | 磨损中的农具 / 工具 / 衣服等；`BatchId` 列写入时常等于 `AssetId` |
| `living_work_failures` | 仅人类 | 队头开工失败摘要；`RemainingBatches` 存**跳过的产出件数** |
| `living_skills` | 仅人类 | 遗留技能行（现行规则不增长） |

### `living_work_queue`（废弃）

表结构可能仍存在于旧库或 `GenerateCreateScript` 中，但 **`LivingRuntimeRows.ApplyAsync` 不再读写**。新部署清档后无需该表数据；可选在确认无回滚需求后 `DROP TABLE living_work_queue`。

**已移除表 / 不再读写**：`living_actors`、`living_quote_streaks`、`living_batch_inputs`、`living_job_inputs`。

---

## 6. 历史与审计

### `trading_city_warehouse_days` / `trading_city_stock_adjustments`

城市日末仓库与管理员改库存审计（列与 `CityWarehouseDays` 补丁一致）。

### `trading_bot_work_days`

**遗留表**：管理端「机器人历史」不再读写信数据；工时自内存/规则推导展示。该表**不在**清档 `TRUNCATE` 列表中，正常启动不写入。

---

## 7. 遗留与清档

| 对象 | 说明 |
|------|------|
| `trading_bots`, `living_actors` | 旧 schema 标志；存在则拒绝启动 |
| `trading_worlds.LivingState` | 整包 JSON，不写入 |
| `living_batch_inputs`, `living_job_inputs`, `living_quote_streaks` | 旧库可能残留；清档不包含时需手工 DROP 或随全库重建 |
| `world_snapshots` | 清档时删 `Id ∈ {1,2}` |

---

## 8. 代码索引

| 区域 | 主要源码 |
|------|----------|
| 建表与补丁 | `src/MarketEra.Services/WorldDatabase.cs` |
| EF 映射 | `TradingParticipantRows.cs`, `TradingMarketRows.cs`, `LivingRuntimeRows.cs`, `LivingRuleRows.cs`, `WorldDbContext.cs` |
| 保存顺序 | `TradingPersistence.WriteWorldAsync` |
| 清档表清单 | `LivingWorldReset.cs`（29 表） |
| 机器人 PlayerId | `TradingParticipantIds.cs` |

文档版本：**统一 trading/living 持久化** + **db-driven-production-batches**（单表队列、机器人共表、无 Job 快照）。清库重启见 §7。