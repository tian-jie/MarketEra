# city-procurement Specification

## Purpose

城市买家按真实库存和本轮缺口，在主市场为七种需求商品挂出有限数量的买单，让收购价能成交且不会一次买完整月储备。一天需求与 30 天储备按长期日均计算，不用当日随机发放量。

## Requirements

### Requirement: Daily reserve slice
城市对七种需求商品的主动买单数量 MUST 等于本轮尚未满足的缺口，加上储备缺口，且储备缺口不得超过该商品一天的需求。一天需求以长期日均向零取整；长期日均大于 0 但取整为 0 时，一天需求 MUST 为 1。30 天储备目标 MUST 是长期日均乘 30 后按一半远离零取整；长期日均大于 0 但取整为 0 时，目标 MUST 为 1。普通衣服和高级口粮的长期日均都按每 100 名居民每天 10 件计算。居民数为 160 时，普通衣服和高级口粮的一天需求都是 16，储备目标都是 480；华丽衣服和首饰的一天需求是 1，储备目标是 48；装饰品和精致家具的一天需求是 1，储备目标是 5。这些整数 MUST NOT 用当日随机发放量代替。库存已达到储备目标时，城市不得挂出该商品的补货单。

#### Scenario: Empty ration warehouse
- **WHEN** 160 名居民的口粮库存为 0，且本轮尚未满足 160 份
- **THEN** 城市口粮买单数量为 320 份，而不是补满 4,800 份储备的数量

#### Scenario: Smaller population buys a smaller ration slice
- **WHEN** 80 名居民的口粮库存为 0，且本轮尚未满足 80 份
- **THEN** 城市口粮买单数量为 160 份，而不是 320 份或 2,400 份

#### Scenario: Reserve already full
- **WHEN** 某商品的城市库存大于或等于其 30 天储备目标
- **THEN** 城市不为该商品挂出买单

#### Scenario: Reserve gap is smaller than one day
- **WHEN** 本轮缺口为 0，且距离储备目标只差不到一天需求
- **THEN** 买单数量等于剩余储备缺口

#### Scenario: Empty fine ration buys one extra day
- **WHEN** 160 名居民的高级口粮库存为 0，且本轮尚未满足 16 份
- **THEN** 城市高级口粮买单数量为 32 份，而不是 480 份

#### Scenario: Slow good buys one item toward reserve
- **WHEN** 160 名居民的装饰品库存为 0，且本轮缺口为 0
- **THEN** 城市装饰品买单数量为 1，储备目标为 5

### Requirement: Auction participation
城市MUST在 06:00 集合竞价阶段按上述数量和当时的收购限价挂单。该单在 07:00 未成交的余量MUST留在订单簿中进入连续交易。22:00 撤销当日未成交余量时，城市余量一并撤销。闭市的其余小时不得新挂城市买单。

#### Scenario: Bid rests from the auction into continuous trading
- **WHEN** 城市在 06:00 挂出买单，且 07:00 集合竞价没有把它全部成交
- **THEN** 剩余数量在连续交易开始时仍是城市的活动买单

#### Scenario: Close cancels the city bid
- **WHEN** 交易日到达 22:00，城市仍有未成交买单
- **THEN** 该余量被撤销，闭市期间不再补挂

### Requirement: Existing price damping
收购限价MUST继续只由库存可用天数和初始参考价阻尼决定：不少于 30 天不报价；10 天及以下倾向涨停，20 天为昨收，从 20 天到 30 天线性趋向跌停。昨收高于参考价时只增加向上阻力，低于参考价时只增加向下阻力。限价可以低于初始参考价。城市买单仍不冻结货款，成交时先用城市余额，不足部分由系统支付货款和买方佣金。

#### Scenario: Low stock can bid below the initial reference
- **WHEN** 库存不足 30 天，且阻尼公式给出的限价低于该商品初始参考价、并落在当日涨跌停内
- **THEN** 城市按该限价挂出买单

#### Scenario: Price change replaces the order
- **WHEN** 城市已有同商品买单，且新算出的限价与现有限价不同
- **THEN** 城市撤销原单，并按新限价和当前允许数量重新挂单

#### Scenario: Same price keeps a smaller remainder
- **WHEN** 限价没有变化，且现有买单剩余数量不超过当前允许数量
- **THEN** 城市保留该买单，不把它放大到新的允许数量

### Requirement: Player count does not change city buying
城市的购买商品、数量公式、限价和付款规则 MUST NOT 因当前玩家人数多少而改变。

#### Scenario: No players and many players use the same lot
- **WHEN** 世界里没有玩家，或有多名玩家，且城市库存与本轮缺口相同
- **THEN** 城市挂出的商品、数量和限价相同
