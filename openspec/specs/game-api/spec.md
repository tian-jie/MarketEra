# game-api Specification

## Purpose

游戏 HTTP 契约使用 camelCase JSON。需要登录的接口使用 `Authorization: Bearer`。金币字段为整数分。

## Requirements

### Requirement: Account and session endpoints
`POST /accounts` 和 `POST /sessions` MUST 接受 `{username,password}` 并返回 `{username,token}`。`GET /session` MUST 在 Bearer 有效时返回 `{username}`。

#### Scenario: Existing user logs in
- **WHEN** 已创建用户向 `POST /sessions` 提交正确的用户名和密码
- **THEN** 响应包含用户名和可用于后续 Bearer 请求的令牌

### Requirement: Public market endpoints
`GET /market` MUST 公开返回 `{hour,quotes,serverTime,phase,revision}`。每条报价 MUST 包含 `{category,price,bid,ask,previousClose,lowerLimit,upperLimit,open,close,bids,asks}`。`hour` MUST 是累计游戏小时。`open` 和 `close` 在尚无对应价格时 MUST 为 `null`。闭市期间的昨收和涨跌停 MUST 对应即将开盘的交易时段。`GET /market/chart?category=` MUST 公开返回 `{category,day,previousClose,intraday,candles,turnover}`，分时和 K 线按时间升序。MUST NOT 提供 `GET /market/history`。

#### Scenario: Chart is public
- **WHEN** 未登录客户端请求某商品的 `/market/chart`
- **THEN** 响应包含该商品的分时、日 K 和成交额结构

#### Scenario: Legacy hourly history endpoint is removed
- **WHEN** 客户端请求 `GET /market/history`
- **THEN** 响应为 `404 Not Found`

### Requirement: Chart fields keep unavailable history empty
图表顶层 `previousClose` MUST 是当前游戏日的固定参考价，收盘后不得提前换成次日参考。每根 K 线 MUST 带有该游戏日昨收，无法还原时为 `null`。`turnover` MUST 为 `{buy,sell,auction}` 整数分：顶层是当日累计，K 线内是该游戏日，分时点只是该小时。07:00 集合竞价金额 MUST 记在 07:00 的 `auction`。没有完整统计时 `turnover` MUST 为 `null`，不得用部分金额或零代替。`candles[].volume` 缺失、为 `null` 或无法精确表示时，客户端 MUST 显示 `—`。旧库 MUST NOT 把升级后的新增成交量当成完整日累计。

#### Scenario: Upgrade day without full turnover
- **WHEN** 升级时当天已有成交，但没有完整分类统计
- **THEN** 该日 `turnover` 为 `null`，升级后的新小时正常统计

### Requirement: Order endpoints
`POST /market/orders` MUST 接受 `{category,side,quantity,limitPrice,gameDay,sentAt}`，`side` 为 `buy` 或 `sell`，数量和限价 MUST 为正整数，限价单位为分。成功响应和 `GET /market/orders`、`POST /market/orders/{id}/cancel` MUST 使用订单对象 `{id,category,side,quantity,limitPrice,remaining,status,hour}`。活动订单 MUST 按 `id` 升序，且只包含本账号。活动状态为 `queued`、`open`、`partial`；响应也可以是 `filled` 或 `cancelled`。撤单 MUST 只取消余量。

#### Scenario: Cancel leaves prior fills intact
- **WHEN** 玩家撤销一笔已部分成交的活动订单
- **THEN** 剩余数量不再活动，已经发生的成交仍保留

### Requirement: Order errors use stable codes
限价超出区间 MUST 返回 HTTP 400 `price_out_of_band`。资金或库存不足 MUST 返回 `insufficient_cash` 或 `insufficient_inventory`。撤单目标不是本账号活动订单时 MUST 返回 HTTP 404 `order_not_found`。

#### Scenario: Missing order cannot be cancelled
- **WHEN** 玩家撤销一个已全部成交或不属于自己的订单
- **THEN** 响应为 HTTP 404 `order_not_found`

### Requirement: Portfolio endpoints
`GET /portfolio` MUST 返回 `{cash,availableCash,holdings}`。持仓项 MUST 包含 `{category,quantity,availableQuantity,totalCost,averageCost,bid,valuationUsesLastPrice,marketValue,unrealizedPnl,unrealizedPnlPercent}`。`averageCost` 可以是小数，盈亏率以百分数返回。未知成本或盈亏 MUST 为 `null`。`GET /portfolio/trades?offset=&limit=` MUST 返回 `{trades,nextOffset}`，没有下一页时 `nextOffset` 为 `null`。每笔 MUST 包含 `{hour,category,side,quantity,price,total,cash,realizedPnl,fee}`。`total` MUST 不含佣金。旧记录没有佣金时 `fee` MUST 为 `null`。

#### Scenario: Last page has no next offset
- **WHEN** 客户端请求的偏移已经覆盖全部成交
- **THEN** `nextOffset` 为 `null`

#### Scenario: Zero quantity holdings are omitted
- **WHEN** 某品类持仓数量为 0
- **THEN** `holdings` MUST NOT 包含该品类，且接口 MUST NOT 因计算均价而失败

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
