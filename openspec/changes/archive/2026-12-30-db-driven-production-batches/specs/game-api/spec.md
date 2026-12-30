# Spec Delta

## MODIFIED Requirements

### Requirement: Living actions
`GET /living` 和 `POST /living/actions` MUST 要求游戏 Bearer，并返回经营目录、库存、生产批、进行中工单、耐用品、二手与房源。生产批与工单 MUST 由 `living_batches` 与配方推导，MUST NOT 含投料或 Job 快照字段。`produce`/`craft` 的 `quantity` 表示目标产出件数（默认 1）。`cancel-work` 与 `clear-work-failures` 语义不变。排队超过 1000 条时 MUST 返回 `work_queue_full`。二手与耐久不足拒绝规则不变。

#### Scenario: Default batch count is one
- **WHEN** 已登录玩家提交 `produce` 且没有 `quantity`
- **THEN** 服务器创建一条目标产出件数为 1 的生产批

#### Scenario: Living batch omits provenance
- **WHEN** 已登录玩家读取 `GET /living`，且账号有一批已完工商品
- **THEN** 该批次有商品和数量，响应中没有投料或来源字段

#### Scenario: Active job follows the open batch
- **WHEN** 已登录玩家有一批已开工且尚未完工的口粮批，并读取 `GET /living`
- **THEN** 进行中工单显示口粮且剩余时间与该批计划结束小时一致，响应中没有单独的持久化 Job 字段

#### Scenario: Clothing inventory reports remaining hours
- **WHEN** 已登录玩家持有一件剩余 216 小时的普通衣服并读取 `GET /living`
- **THEN** 普通衣服仍计 1 件、剩余耐久小时合计为 216，可交易数量为 0

#### Scenario: Listing a worn tool is rejected
- **WHEN** 已登录玩家对一件剩余 99 小时的农具提交 `list-used`
- **THEN** 请求被拒绝，二手挂牌中没有这件农具

## ADDED Requirements

### Requirement: Living API exposes production batches not legacy work queue
`GET /living` MUST NOT 再暴露 `activeWork` 或带 `remainingBatches` 的独立 `workQueue`；排队与失败 MUST 由生产批列表表达。生产批 MUST 包含商品、目标产出件数、状态、开工、计划结束与完工游戏小时。

#### Scenario: Production batches replace work queue fields
- **WHEN** 已登录玩家有一条排队批与一条执行中批并读取 `GET /living`
- **THEN** 响应以生产批列表表示这两行，且不包含 `activeWork` 或 `workQueue.remainingBatches`

### Requirement: One living action creates one production batch row
每次成功的 `produce` 或 `craft` MUST 只新增一条生产批记录；`quantity` 表示该条记录的目标产出件数。

#### Scenario: One action creates one queue row
- **WHEN** 已登录玩家提交 `craft` 且 `quantity` 为 2
- **THEN** 响应中新增一条目标产出件数为 2 的生产批，而不是两条各 1 件或带剩余批数的内部任务