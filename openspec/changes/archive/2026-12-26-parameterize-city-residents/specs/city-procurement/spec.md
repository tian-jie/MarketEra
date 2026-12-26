# Spec Delta

## MODIFIED Requirements

### Requirement: Daily reserve slice
城市对基础口粮和普通衣服的主动买单数量 MUST 等于本轮尚未满足的缺口，加上储备缺口，且储备缺口不得超过该商品一天的需求。一天需求为锁定居民数乘 24 再除以需求间隔，向零取整。普通衣服的一天需求按 240 小时期望间隔计算。居民数为 160 时衣服一天需求为 16 件，MUST NOT 用当日随机需求代替。30 天储备目标为这个整天需求乘 30。库存已达到储备目标时，城市不得挂出该商品的补货单。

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
