# Design

## Context

见 `proposal.md`。实现已在 `simplify-living-batches` 中引入无投料 `living_batches` 与按 `BatchId` 保存，但参与者仍分裂、机器人仍走 `living_actors` 全量同步，行情表仍带 `Occurrence`。本设计在 **清档后新 schema** 上落地，不提供从旧 32 表布局的自动升级。

## Goals / Non-Goals

**Goals:**

- 单一参与者主键 `PlayerId`贯穿订单、成交、持仓与人类 living 子表。
- 删除 bot living 落库与 `trading_bot_work_days` / `living_quote_streaks` / `living_actors`。
- 人类在产状态：持久化 `living_batches` + `living_work_queue` + `living_work_failures`；响应中的「当前工单」由 **未完工批次 + 配方** 推导，不新增 Job 列。
- 整点保存：仅提交本 tick 变更的玩家 living 行、批次 diff、订单/成交/行情增量。
- 行情：分时主键含游戏日（或累计游戏小时），每键一行；写入前合并同小时 turnover/价。

**Non-Goals:**

- 缩减 `AdvanceLiving` CPU（仍可全量模拟，只是不写 DB）。
- 机器人 restart 后恢复目标/筹款/报价 streak（明确丢失，由内存逻辑重算）。
- 为旧库提供 DDL 迁移脚本（运维清档即可）。

## Decisions

1. **`trading_players` 扩展字段**  
   - 合并原 `trading_bots`：`IsBot`、`Aggressive`（或沿用类型枚举）、`Dormant`、人口 mix 相关字段与 `HasTrades` 删除。  
   - 备选：保留 `trading_bots` 视图 → 拒：双写与 OR 查询仍在。

2. **`trading_holders (PlayerId, GoodId)`**  
   - 机器人与玩家同一表；加载时按 `IsBot` 分流到内存 `Bot` / `Player` 类型即可。  
   - 备选：分区表 → 拒：无收益。

3. **订单 `trading_orders.PlayerId` only**  
   - 删除 `BotId` 列；城市买家使用固定 `PlayerId` 或 sentinel 行（与现城市买家账号一致）。

4. **机器人 living**  
   - `AdvanceLiving` 仍更新内存 `Living` 状态；`SaveAsync` 跳过 `IsBot` 的 `living_batches`、`living_work_queue`、`living_assets`（除人类玩家与城市浮动货等仍持久化的部分）。  
   - 机器人市场成交 **不** 调用 `CreditBatch`（人类仍每条成交 2 行批次）。  
   - 备选：机器人只持久化 holdings → 已选：仅交易侧行。

5. **在产推导**  
   - `CurrentJob`：取该玩家 `FinishedHour == null` 且 `StartedHour != null` 的批次（若多条，取队列头或最早开工）；结合 `living_recipes` 得剩余工时显示。  
   - 排队：`living_work_queue` 仍存待开工引用列表；不存 `JobGood`/`JobTarget` 快照列。

6. **行情去 `Occurrence`**  
   - `trading_intraday_points` PK：`(MarketId, GoodId, Day, Hour)`（或 `GameHour` 单调递增）。  
   - 保存时：若键已存在则 UPDATE 价与 turnover（与 `RecordIntraday` 一致）；`trading_price_history` / `trading_daily_candles` 同理一日一行。  
   - 加载：按 PK 排序即可，无需 `MIN(Occurrence)` 聚合。

7. **整点增量**  
   - 维护「本小时脏玩家集合」：人类 living 变更、订单、成交触发的 holder 变更。  
   - 禁止 `SyncBatchesAsync` 对全世界账号做全表对账；仅脏账号 + 本小时新成交相关批次。  
   - 备选：事件溯源 → 拒：改动过大。

8. **清档与启动**  
   - `EnsureSchemaAsync`：DROP 废弃表（若存在）+ 新 DDL；旧 schema 无自动迁移 → 启动检测缺列/多表时 **失败** 并提示清档。  
   - 删除 `--migrate-living-runtime` / `--migrate-living-batches` 命令（或保留为 no-op 并文档弃用）→ 规格 REMOVED。

## Risks / Trade-offs

- **[Risk] 重启丢失机器人在制进度** → 接受；机器人数量大，落库成本过高。休眠机器人内存批次在重启后同样丢失，与规格一致。  
- **[Risk] 脏集合漏标导致存档不一致** → 集成测试覆盖整点保存后冷启动对比；关键路径统一走 `MarkDirty(playerId)`。  
- **[Risk] 清档运维负担** → 在错误信息中写明 `DELETE-MARKETERA-DATA` 命令；开发/测试库可随意清。

## Migration Plan

1. 停 API。  
2. 执行现有 `--reset-living-world`（更新表清单）或手工 `DROP SCHEMA` + 重建。  
3. 部署新二进制；空库自动 seed。  
4. **Rollback**：回滚二进制无法读新 schema；需同样清档后回退版本。

## Open Questions

- 无。