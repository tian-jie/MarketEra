# Design

## Context

见 `proposal.md`。现状：生产用 `living_work_queue` + 内存 `ActiveWork`/`Job`；扣料按旧「配方批」逐步开工；机器人 living 运行态不落库（`BuildBotLivingSnapshots` 为空），重启丢失在产。整点 `AdvanceLiving` 在内存完成再 EF 增量同步，日志显示大量 `living_batches` INSERT。

## Goals / Non-Goals

**Goals:**

- 批 = 一次提交一条 `living_batches` 行；件 = 该行 `OutputQuantity`（完工入库的商品件数）。
- `queued` 不扣料；`running` 一次性扣齐该批所需料/费/耐久；计划 `StartedHour`/`PlannedEndHour`；整批完工一次入库。
- 人类 FIFO 排队；无 `running` 时队头尝试链（失败则 `failed` 并试下一条）。
- 人类 + 机器人 `running` 批落库并可恢复。
- 整点完工路径尽量 set-based；控制万人级写入量。

**Non-Goals:**

- 排队预扣/取消退料。
- 执行中批取消。
- 100% 单语句、无循环的耐久扣减（见决策 4）。

## Decisions

### 1. 单一表 `living_batches` 承载排队、执行、历史

| 列（概念） | 说明 |
|-----------|------|
| `BatchId`, `PlayerId`, `Item` | 不变 |
| `OutputQuantity` | 目标产出件数 |
| `Status` | `queued` / `running` / `done` / `failed` |
| `QueuePosition` | 仅 `queued` 排序；执行/完工可 NULL |
| `CreatedHour` | 入队游戏小时 |
| `StartedHour`, `PlannedEndHour`, `FinishedHour` | 执行中与完工 |
| `FailureReason` | 可选，或仍用 `living_work_failures` 记摘要 |

删除 `living_work_queue`。API 的 `workQueue`/`activeWork` 改为从批列表投影。

**替代方案**：保留队列表——被否决，与用户「一批一行」及机器人共表冲突。

### 2. 工时与产出

`PlannedEndHour = StartedHour + durationHours`，其中  
`durationHours = recipe.Hours * (OutputQuantity / recipe.Quantity)`，除法 MUST 在规格验收中固定（建议：产出件数 MUST 为 `recipe.Quantity` 的整数倍，否则 API 拒绝或向上取整工时——**实现时选拒绝非整倍**，写入 tasks）。

完工入账：`trading_holders` += `OutputQuantity`（产出商品）。

### 3. 整点流水线（AdvanceHour）

顺序在一个数据库事务内：

1. **完工（set-based）**  
   `UPDATE living_batches SET status=done, FinishedHour=@h WHERE status=running AND PlannedEndHour=@h`  
   联动 `UPDATE trading_holders` 按 `(PlayerId, Item)` 汇总 `OutputQuantity`（JOIN 刚完工行）。

2. **拉起下一条（按账号）**  
   对每个满足「无 `running` 且存在 `queued`」的 `PlayerId`，需要尝试队头链直到一条进入 `running` 或队列耗尽。

### 4. 队头链：循环 SQL vs 应用层（对用户建议的评估）

**用户建议**：循环执行同一 SQL，直到 `UPDATE` 影响行数为 0。

**推荐方案（混合，优于纯循环 SQL）**：

```
AdvanceHour:
  1) SQL 批量完工（上）
  2) 查询候选 PlayerId：无 running ∧ 有 queued
  3) 对每个 PlayerId（或分批 500）:
       while true:
         取 queue_position 最小的 queued 行
         TryStartBatch(player, row)  // 事务内：JobRejection + SpendDurability + 更新 holders/cash/assets + row→running
         if 成功 → break
         else → row→failed，记录原因，继续 while
         if 无 queued → break
```

- **纯 `WHILE` + 单条 SQL**：在 PL/pgSQL 里可行，但耐久仍要内层循环 `living_assets`，与 C# 等价，调试成本高。
- **「重复调用直到 rowcount=0」的全局 SQL**：若语义是「每轮只处理当前所有队头各一条」，**一轮不够**——同一玩家队头失败后必须**同整点**再试下一条，不能等到下一轮 `rowcount=0` 才结束该玩家。因此内层应是 **per-player while**，不是全局 rowcount。
- **性能**：整点 hot path 避免 `LoadAsync` 全量 living；仅拉取「本小时完工 + 需试队头的玩家」相关行与 holders/assets。比现状少 diff 删除队列表。

下单时若账号无 `running`：在 `ActLiving` 事务内对**新插入行**（或队头）走同一 `TryStartBatch`，不必等整点。

### 5. 耐久与工具

`TryStartBatch` 复用（或提取）现有 `JobRejection` / `SpendDurabilityHours` 语义，按 `OutputQuantity` 缩放需求。可在存储过程里调用 **不可行**（逻辑复杂）；**方案**：C# 服务层 + 短事务，必要时对 `living_assets` 行级 UPDATE。

可选优化：在 `queued` 行上冗余快照列（`FeeTotal`、各数量耗材合计、工具小时合计）减少 JOIN `living_recipe_inputs`，**不**代替耐久实例扣减。

### 6. 内存 `Job` / `ActiveWork`

存档真相仅为 `living_batches`。内存 `TradingWorld` 可在加载时还原 `Job` 视图以少改撮合路径，但 MUST NOT 单独持久化；`ActiveWork` 删除。

### 7. 机器人

`StartBotBatch` → INSERT/UPDATE 一条 `running` 行（无 `queued`）。重启从 DB 恢复 `running`，`ActLivingBot` 在 `running` 存在时不再开工。整点与玩家共用完工 SQL。

`BotProductionTarget` 等策略字段仍可不落库（与 proposal 一致），仅在产批必须落库。

## Risks / Trade-offs

| 风险 | 缓解 |
|------|------|
| 迁移 `work_queue` + `ActiveWork` 丢失语义 | 一次性迁移脚本 + 停机或维护窗 |
| 非整倍 `OutputQuantity` | API 校验拒绝 |
| 整点事务变大 | 分批 commit 玩家组（需保证单玩家串行） |
| bot 批表行数 × 历史 `done` 膨胀 | 后期归档；首期同现表策略 |
| 跳过链同整点多次扣料试算 | per-player 事务，失败行不扣料 |

## Migration Plan

1. `ALTER living_batches` 加列 + 回填状态（有 `FinishedHour`→done，有 `StartedHour` 无结束→running，其余从 `living_work_queue` 迁 queued）。
2. 部署读写新列；双写窗口可省略（维护命令清档或短停机）。
3. 删 `living_work_queue` 读写；DROP 表可延后。
4. 回归：人类排队/跳过/取消、机器人重启在产、整点完工。

## Open Questions

- 无（机器人选 A、跳过续试、queued 不扣料已确认）。