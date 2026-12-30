# Spec Delta

## MODIFIED Requirements

### Requirement: Living actions
`GET /living` 和 `POST /living/actions` MUST 要求游戏 Bearer。响应 MUST 包含 `playerId`、目录、配方、可用和总库存、批次、进行中工单、耐用品、二手挂牌和房源。批次 MUST 包含商品、数量和完工游戏小时（未完工则为空），MUST NOT 包含投料、生产来源或墙钟时间。进行中工单 MUST 由未完工 `living_batches` 与配方推导，MUST NOT 依赖持久化的 Job 快照字段。普通衣服的库存项 MUST 给出剩余耐久小时合计，可交易数量 MUST 只计满耐久件数。原料生产和成品制造 MUST 使用 `action` `produce` 或 `craft`、`item` 和可选 `quantity`（批数，默认 1）。取消尚未开始的任务 MUST 使用 `cancel-work` 和 `reference`。清除跳过记录 MUST 使用 `clear-work-failures`。等待队列超过 1000 批时 MUST 返回 `work_queue_full`。二手操作 `list-used`、`unlist-used`、`buy-used` MUST 使用 `reference`，出价或购买时带 `limitPrice`。对剩余耐久低于设计耐久的农具、工具或衣服，这些操作 MUST 拒绝。

#### Scenario: Default batch count is one
- **WHEN** 已登录玩家提交 `produce` 且没有 `quantity`
- **THEN** 服务器按 1 批安排该原料生产

#### Scenario: Living batch omits provenance
- **WHEN** 已登录玩家读取 `GET /living`，且账号有一批已完工商品
- **THEN** 该批次有商品和数量，响应中没有投料或来源字段

#### Scenario: Active job follows the open batch
- **WHEN** 已登录玩家有一批已开工且 `FinishedHour` 为空的口粮批次，并读取 `GET /living`
- **THEN** 进行中工单显示口粮且剩余时间与配方工时一致，响应中没有单独的持久化 Job 字段

#### Scenario: Clothing inventory reports remaining hours
- **WHEN** 已登录玩家持有一件剩余 216 小时的普通衣服并读取 `GET /living`
- **THEN** 普通衣服仍计 1 件、剩余耐久小时合计为 216，可交易数量为 0

#### Scenario: Listing a worn tool is rejected
- **WHEN** 已登录玩家对一件剩余 99 小时的农具提交 `list-used`
- **THEN** 请求被拒绝，二手挂牌中没有这件农具