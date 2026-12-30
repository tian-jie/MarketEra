# market-trading Specification

## Purpose

单一主市场用限价订单簿撮合实物商品。价格只由实际成交形成，玩家不直接向 NPC 买卖，时段、佣金和涨跌停都由服务器执行。

## Requirements

### Requirement: One cash commodity market
当前版本 MUST 只有一个商品主市场，标的为经营世界商品目录中的实物。MUST NOT 提供玩家直接向 NPC 买卖，也 MUST NOT 把机器人当作真人。价格和余额 MUST 使用整数分。

#### Scenario: Order is a limit order on the main book
- **WHEN** 玩家为目录中的商品提交买单或卖单
- **THEN** 订单进入主市场限价簿，而不是与 NPC 直接成交

### Requirement: Price-time priority and partial fills
买单价高者 MUST 优先，卖单价低者 MUST 优先，同价 MUST 先到先得。连续交易 MUST 以先进入订单簿一方的限价成交，并 MUST 允许部分成交。未成交余量 MUST 可以撤销。自买自卖 MUST 被拒绝：连续交易中新单遇到自己的对手单时，新单余量 MUST 取消；闭市和集合竞价阶段 MUST 拒绝与本人挂单交叉的新单。

#### Scenario: Earlier order at the same price trades first
- **WHEN** 两笔卖单限价相同，且后一笔更晚进入订单簿
- **THEN** 买入先与更早的卖单成交

#### Scenario: Own crossing order does not trade
- **WHEN** 连续交易中一笔新买单会碰到同一账号自己的卖单
- **THEN** 该新单剩余数量被取消，不与自己成交

### Requirement: Cash and inventory are reserved
参与者（人类与 `IsBot` 机器人）的买单 MUST 冻结剩余货款和预计佣金，卖单 MUST 冻结剩余商品。若首笔卖出所得可能不足以支付最低佣金，MUST 再冻结相应差额。可用资金或库存不足时 MUST 拒绝下单。撤单或到期 MUST 解冻未成交余量占用的资金和库存。活动订单 MUST 只引用 `PlayerId`。城市采购不在本要求内冻结货款。

#### Scenario: Buy order locks funds
- **WHEN** 玩家提交一笔尚未成交的买单
- **THEN** 可用现金减少该单剩余货款和预计佣金，总现金仍包含被冻结部分

### Requirement: Commission is charged on cumulative fills
买卖双方 MUST 各自按该订单累计成交额收取万分之 5，四舍五入到分，最低 50 分。分笔成交 MUST 只补累计应付与已收的差额。未成交 MUST NOT 收费。买入佣金 MUST 计入成本，卖出佣金 MUST 从收益扣除。本期 MUST NOT 引入 T+1、整手限制、印花税、贷款或存款利息。

#### Scenario: Second fill pays only the increment
- **WHEN** 同一订单已经收过佣金，又发生一笔新成交
- **THEN** 本次只收取累计应付佣金与已收佣金的差额，且不低于规则要求的最低佣金差额

### Requirement: Daily price band
每种商品每日涨跌停 MUST 为参考昨收的 ±10%，四舍五入到分，且最低为 1 分。超出区间的限价单 MUST 被拒绝。新世界尚无昨收时 MUST 用该商品初始参考价。闭市期间的预约单 MUST 按即将开盘的次日价格区间校验。

#### Scenario: Limit outside the band is rejected
- **WHEN** 玩家提交的限价高于当日涨停或低于当日跌停
- **THEN** 请求失败且不产生活动订单

### Requirement: Trading sessions follow game clock
22:00 MUST 撤销当日未成交余量，收盘价 MUST 为当天最后成交价；当天无成交则 MUST 沿用昨收。收盘后 MUST 立即用该收盘价更新下一交易时段的昨收和涨跌停，预约单进入次日集合竞价。22:00 至次日 06:00 MUST NOT 撮合。06:00–07:00 MUST 只接受挂单和撤单。进入集合竞价时 MUST 清空上一交易时段的开盘价和收盘价。07:00 MUST 先按最大成交量、最小未匹配量、最接近昨收选出统一成交价，仍并列时 MUST 取较低价。竞价有成交时该价 MUST 为开盘价，否则开盘价 MUST 等连续交易第一笔成交。07:00–22:00 MUST 按价格、时间优先连续撮合。

#### Scenario: Auction does not trade before 07:00
- **WHEN** 游戏时间处于 06:00 至 07:00，且订单簿两侧价格可以交叉
- **THEN** 这一小时不产生成交

#### Scenario: Close cancels the day's remainder
- **WHEN** 游戏时间到达 22:00，且订单仍有未成交数量
- **THEN** 该余量被撤销，收盘价取当天最后成交价

### Requirement: Marketable limit shortcuts
买入委托 MUST 提供「以涨停价买入」，卖出委托 MUST 提供「以跌停价卖出」。按钮 MUST 使用已填写的正整数数量和当前行情区间端点提交限价单，并 MUST 仍然执行资金、持仓、区间和数量校验。提交 MUST NOT 保证成交。

#### Scenario: Limit-up buy still checks cash
- **WHEN** 玩家已填写数量，但可用资金不足以按涨停价买入该数量
- **THEN** 「以涨停价买入」被拒绝，不生成活动买单

### Requirement: Each fill records two completed batches
每一笔撮合成交 MUST 为买方和卖方各写入一条已完工批次，但 **仅当** 该方是人类玩家（`IsBot = false`）。两条批次的商品 MUST 是该笔品类，数量 MUST 是该笔成交数量，开工游戏小时与完工游戏小时 MUST 都是成交当时的游戏小时。MUST NOT 另存墙钟时间。买方持仓 MUST 立即增加该数量，卖方持仓 MUST 立即减少该数量。MUST NOT 把成交数量留在未完工批次里，也 MUST NOT 复制投料或来源。部分成交 MUST 只按该笔实际数量各记一条，MUST NOT 按件数拆成多对批次。若买方或卖方为机器人，则该方 MUST NOT 新增 `living_batches` 行，但仍 MUST 更新 `trading_holders` 与 `trading_fills`。

#### Scenario: One partial fill writes two batches
- **WHEN** 两名人类玩家之间一笔卖单与买单成交 5 件口粮
- **THEN** 卖方和买方各有一条数量为 5 的已完工口粮批次，双方持仓立即按 5 件交割，且两条批次都没有投料

#### Scenario: Bot side of a trade has no batch row
- **WHEN** 机器人卖给人类玩家 3 件粮食并成交
- **THEN** 人类买方有一条成交批次，`living_batches` 中没有该机器人的批次行，双方持仓与 `trading_fills` 仍正确

### Requirement: Partial durability cannot be traded
剩余耐久低于设计耐久的农具、工具、普通衣服和华丽衣服 MUST NOT 提交买单或卖单，MUST NOT 被撮合交割，也 MUST NOT 二手挂牌。可卖数量只计算剩余耐久等于设计耐久的件数。成交交给买方的这些商品 MUST 是满耐久件数。已存在的二手挂牌在世界读取时 MUST 取消，对应实例仍留在原账号。

#### Scenario: Partial clothing cannot be sold
- **WHEN** 账号只有一件剩余 216 小时的普通衣服，并提交卖单或二手挂牌
- **THEN** 该请求被拒绝，订单簿和挂牌都没有这件衣服

#### Scenario: Partial tool cannot be sold
- **WHEN** 账号只有一件剩余 99 小时的农具，并提交卖单或二手挂牌
- **THEN** 该请求被拒绝，订单簿和挂牌都没有这件农具

#### Scenario: Full clothing is what the fill delivers
- **WHEN** 账号同时有一件满耐久普通衣服和一件剩余 216 小时的普通衣服，并卖出 1 件且成交
- **THEN** 买方得到 1 件满耐久普通衣服，卖方仍留着那件 216 小时的衣服
