# Spec Delta

## MODIFIED Requirements

### Requirement: Trading rows use the named tables
世界状态 MUST 在 `trading_worlds`。经营运行状态 MUST 使用 `living_world`、`living_floating_goods`、`living_batches`、`living_assets`、`living_work_failures`、`living_skills` 读写；人类与机器人的生产批与耐久资产 MUST 写入对应账号的 `living_batches` 与 `living_assets`。MUST NOT 读写 `living_work_queue`。MUST NOT 使用 `living_actors`、`living_quote_streaks`、`living_batch_inputs` 或 `living_job_inputs`。启动与保存 MUST NOT 读取或写入 `trading_worlds.LivingState`。已有库在 `trading_worlds` 存在时 MUST 在每次启动执行上述 living 运行表的 `CREATE TABLE IF NOT EXISTS`。`living_batches` MUST 保存标识、账号、商品、目标产出件数、队列序、状态、创建游戏小时、开工游戏小时、计划结束游戏小时与完工游戏小时，MUST NOT 保存投料、来源、墙钟时间或 Job 快照字段。耐久已不满的农具、工具、普通衣服和华丽衣服 MUST 写入 `living_assets` 的剩余小时，MUST NOT 带有可成交的挂牌价。账号与参与者 MUST 使用 `trading_accounts` 与 `trading_players`（含 `IsBot`）；持仓 MUST 使用 `trading_holders`。成交和订单 MUST 使用 `trading_fills`、`trading_orders`。市场与价格历史规则不变。人类玩家的失败记录 MUST 区分「没有」和「空列表」。整点保存 MUST 同步有脏数据的 living 子表（含机器人执行中批），MUST NOT 依赖把机器人 living 内存快照整包丢弃。

#### Scenario: Fills and orders stay on their tables
- **WHEN** 一笔成交被持久化
- **THEN** 成交写入 `trading_fills`，对应订单写入 `trading_orders`，且不写入 `living_batch_inputs`

#### Scenario: Unchanged history is not submitted
- **WHEN** 玩家下单没有改变成交列表、价格历史、分时和日 K
- **THEN** 这次提交不包含这些表的行

#### Scenario: Legacy living JSON blocks startup until migrate
- **WHEN** 数据库仍存有 `trading_worlds.LivingState` 旧 JSON 或缺少新参与者 schema
- **THEN** 启动加载失败并提示执行清档命令，MUST NOT 提供 `--migrate-living-runtime`

#### Scenario: An empty work queue stays empty
- **WHEN** 一名人类玩家没有任何排队生产批并成功保存，然后重新读取
- **THEN** 排队生产批列表仍为空列表，而不是缺失

#### Scenario: Batch row has no inputs
- **WHEN** 一批生产完工并成功保存，然后重新读取
- **THEN** 该批次仍有商品、产出件数和完工时间，且没有投料行

#### Scenario: Batch save matches rows by batch id
- **WHEN** `living_batches` 中某行的 `Position` 与当前内存顺序不一致，但 `BatchId` 仍对应该账号的批次
- **THEN** 普通保存 MUST 按 `BatchId` 对账并改写该行，且 MUST NOT 因乐观并发而失败

#### Scenario: Zero quantity holdings are not loaded
- **WHEN** `trading_holders` 某行数量为 0
- **THEN** 读取世界时 MUST NOT 把它载入可用持仓

#### Scenario: Bot living rows are not written
- **WHEN** 整点推进结束且若干机器人仍在执行中生产
- **THEN** 本次提交包含这些机器人对应的执行中 `living_batches` 行（不再省略机器人 living 生产行）

#### Scenario: Intraday is one row per hour key
- **WHEN** 同一游戏日同一商品小时内有两次价格或 turnover 更新
- **THEN** 持久化后 `trading_intraday_points` 该键只有一行，数值为合并结果
