# Proposal

## Why

生产队列的「批」与扣料时点、持久化模型与用户预期不一致：`living_work_queue` 与 `ActiveWork` 叠加多批任务，人类在产批次未持久化到队列表，机器人整段生产状态重启后丢失；整点推进依赖全量内存 living 同步，机器人数上万时写入放大。需要统一「批 = 一次提交的一条队列记录、件 = 产出商品数量」，排队不扣料、开工按件数一次扣齐，并以 `living_batches` 为唯一生产队列真相源（含机器人），整点完工与拉起下一条尽量用集合化数据库操作。

## What Changes

- **BREAKING**：术语——**批**为点确定后进入队列的一条记录；**件**为该批要产出的商品数量（1 粮食 = 1 件粮食）。一次 `produce`/`craft` 提交创建**一条**批记录，携带产出件数，不再用 `RemainingBatches` 把多件折进单条 work 项。
- **BREAKING**：排队（`queued`）不扣料、不锁工具；仅当批进入**执行中**（`running`）时，按配方 × 产出件数一次性扣除工费、数量原料与工具/衣服耐久。整批在一个时间段内完工后一次性入库。
- **BREAKING**：移除 `living_work_queue` 与 `ActiveWork`/`WorkQueue` 对外语义；生产排队与在产状态由扩展后的 `living_batches`（含状态、队列序、计划结束小时）表达。`GET /living` 与读档均由此推导当前工单。
- **BREAKING**：机器人与人类共用同一套 `living_batches` 生产行；机器人无用户式 FIFO 队列，但**在产**批必须落库，重启后可恢复至 `running` 或按规则重新拉起。
- 整点（及空闲时立即开工）：先批量完工入库，再为每个账号在「无在产批」时按队列序尝试开工；若物料不足则将该批标为失败/跳过并**继续尝试该账号下一条排队批**，直到成功开工或无排队批可试。
- 取消：仅允许取消仍为 `queued` 的批；`running` 不可取消。

## Capabilities

### New Capabilities

- 无。

### Modified Capabilities

- `production`：批/件定义；排队不扣、开工整批扣与整批交付；FIFO 与跳过规则；取消范围；机器人无队列但有在产批持久化。
- `persistence`：合并队列表进 `living_batches`；删除 `living_work_queue` 读写；机器人写入在产/排队批（若适用）；整点集合化更新约定。
- `game-api`：`workQueue`/`activeWork` 响应形态改为批列表或等效字段；工单时间与件数语义。
- `bot-supply`：机器人投产经 `living_batches` 表达在产状态，重启不丢失当前生产进度（持仓仍用 `trading_holders`）。

## Impact

- 经济引擎：`TradingLivingWork`、`EnqueueWork`、`StartLivingJob`、`CompleteLivingJob`、机器人 `StartBotBatch` 路径。
- 数据层：`LivingRuntimeRows`、迁移、`living_batches` 新列（状态、队列位置、产出件数、计划结束小时等）。
- 服务：`AdvanceHour` 与 `ActLivingAsync` 调用开工/完工管线。
- 客户端：Web/小游戏生产队列展示与取消引用。
- 测试：Economy、Api 持久化、整点完工与跳过链、机器人重启恢复在产。

## 不在范围内

- 交易撮合、城市需求、佣金、住房、行情图表。
- 排队时预扣/冻结库存（明确不做；取消 queued 无需退料）。
- 将耐久扣减完全改为单条无循环 SQL（实现可在设计里折中，见 `design.md`）。

## 待确认事项

- 无（机器人选 A：与人类共用 `living_batches`；开工失败跳过并继续下一条；queued 不扣料已确认）。