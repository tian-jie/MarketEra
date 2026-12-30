# Proposal

## Why

当前交易主体拆成 `trading_players` / `trading_bots` 两套表，living 用 `living_actors` 为每个机器人持久化整行状态；整点存档时对上万 bot 做全量 diff，单次落库可达十余秒。行情子表用 `Occurrence` 承载 legacy 乱序，与内存「每小时内汇总为一条」不一致。需要统一参与者模型、删掉不再服务的表与字段，并把在产工单改为仅从 `living_batches` 推导，且 **不兼容旧存档**。

## What Changes

- **BREAKING**：`trading_players` 与 `trading_bots` 合并。每条参与者一行，用 **`IsBot`** 区分机器人；订单与持仓只认 **`PlayerId`**。
- **BREAKING**：`trading_player_holdings` 与 `trading_bot_holdings` 合并为 **`trading_holders`**。
- **BREAKING**：删除 `trading_players.HasTrades`；凡可成交的主体均使用 `trading_fills`（无成交则为空列表）。
- **BREAKING**：`trading_price_history`、`trading_intraday_points`、`trading_daily_candles` 删除 **`Occurrence`**；每个时间键最多一行，小时内数据在写入前汇总（与内存 `Record` / `RecordIntraday` 一致）。
- **BREAKING**：删除表 **`living_actors`**、**`trading_bot_work_days`**、**`living_quote_streaks`**，以及已废弃的 **`living_batch_inputs`** / **`living_job_inputs`**（清档列表也不再保留）。机器人 **不** 持久化 living 子表行（目标、在产、报价 streak、工时历史）。
- **BREAKING**：**不**持久化 `Job*` 列；玩家在产状态 **仅** 由未完工 `living_batches` 与配方推导。机器人成交 **不** 写入 `living_batches`（仅人类玩家与城市规则需要的 ledger 行为按现行 production/market 规格保留）。
- **BREAKING**：不迁移旧 PostgreSQL 数据；上线前 **清档** 或删表后按新 DDL 建库。
- 整点存档改为 **按本小时变更增量** 写入，禁止为全体 bot 重写 `living_actors` 类宽行。

## Capabilities

### New Capabilities

- 无。

### Modified Capabilities

- `persistence`：参与者、持仓、living 表集合与主键；删除 bot 工时历史；Job 不落库；增量保存。
- `living-world`：机器人为 `trading_players` 中的 `IsBot` 行；休眠等标志落在参与者行或配置，不再使用 `living_actors`。
- `bot-supply`：机器人仍可在内存中按规则选产/报价，但 **重启不恢复** 目标、筹款计时、报价 streak；不要求 `trading_bot_work_days`。
- `market-trading`：活动订单仅绑定 `PlayerId`。
- `market-chart`：行情序列主键去掉 `Occurrence`，每小时一行。
- `game-api`：`GET /living` 在产工单由批次推导；移除依赖 bot 持久化工时的接口语义（若有）。
- `admin-console`：移除机器人每日工时历史（原 `trading_bot_work_days`）相关页面或改为只读空态。
- `production`：在产批次与 `living_batches` 一一对应；禁止持久化 Job 快照字段。

## Impact

- `MarketEra.Data`：`TradingParticipantRows`、`TradingMarketRows`、`LivingRuntimeRows`、EF 模型与 `WorldDatabase` DDL。
- `MarketEra.Economy`：统一 `Account`、订单归属、开工/完工只写 batch、机器人不写 living 持久化。
- `MarketEra.Services`：`TradingPersistence`（去掉 `BotWorkDays.RecordHourAsync`）、`LivingWorldReset` 表清单。
- `MarketEra.Admin.Api` / admin UI：bot history。
- 测试：Postgres 集成、Economy、API、Admin； **`docs/database-schema.md`** 与实现同步（实现阶段）。
- 不在范围内：缩小 `AdvanceLiving` 内存计算量（仅删持久化，模拟逻辑可后续单独立项）；`track-game-api-latency`；华丽衣服耗材等已由 `simplify-living-batches` 覆盖的规则。

## 不在范围内

- 旧存档自动迁移或双轨读逻辑。
- 把机器人从内存模拟中完全移除（仅删 **落库** 与 **重启恢复**）。
- 合并 `simplify-living-batches` 未归档条目的重复讨论（本变更假设其 ledger 规则已成立）。

## 待确认事项

- 无（Job 推导、不兼容旧数据、bot 不写 living_batches 已在对话中确认）。