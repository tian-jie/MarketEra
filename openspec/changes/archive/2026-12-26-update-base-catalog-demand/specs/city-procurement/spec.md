# Spec Delta

## MODIFIED Requirements

### Requirement: Daily reserve slice
城市对七种需求商品的主动买单数量 MUST 等于本轮尚未满足的缺口，加上储备缺口，且储备缺口不得超过该商品一天的需求。一天需求以长期日均向零取整；长期日均大于 0 但取整为 0 时，一天需求 MUST 为 1。30 天储备目标 MUST 是长期日均乘 30 后按一半远离零取整；长期日均大于 0 但取整为 0 时，目标 MUST 为 1。普通衣服和高级口粮的长期日均都按每 100 名居民每天 10 件计算。居民数为 160 时，普通衣服和高级口粮的一天需求都是 16，储备目标都是 480；华丽衣服和首饰的一天需求是 1，储备目标是 48；装饰品和精致家具的一天需求是 1，储备目标是 5。这些整数 MUST NOT 用当日随机发放量代替。库存已达到储备目标时，城市不得挂出该商品的补货单。

#### Scenario: Empty ration warehouse
- **WHEN** 160 名居民的基础口粮库存为 0，且本轮尚未满足 160 份
- **THEN** 城市基础口粮买单数量为 320 份，而不是补满 4,800 份储备的数量

#### Scenario: Smaller population buys a smaller ration slice
- **WHEN** 80 名居民的基础口粮库存为 0，且本轮尚未满足 80 份
- **THEN** 城市基础口粮买单数量为 160 份，而不是 320 份或 2,400 份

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
