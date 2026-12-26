# city-demand Specification

## Purpose

160 名城市居民形成独立于玩家和机器人的口粮、衣服需求。采购数量和限价见 city-procurement。

## Requirements

### Requirement: Residents are separate from bots
新世界在默认人口参数下 MUST 锁定 160 名城市居民，不计入经营机器人。居民本身不生产。一个不能登录的市内买家 MUST 在主市场集中采购基础口粮和普通衣服。实际居民数 MUST 使用本轮锁定值，MUST NOT 把在岗机器人数量直接当作居民数。

#### Scenario: Resident count is not bot count
- **WHEN** 空存储完成初始化，使用默认人口参数，且没有近 7 日活跃玩家
- **THEN** 世界同时有 160 名城市居民和 160 个经营机器人，居民不能登录

#### Scenario: A later login keeps the locked count
- **WHEN** 本轮居民数已经锁定，之后有新的玩家登录
- **THEN** 当前居民数保持锁定值，直到下一轮口粮需求小时

### Requirement: Demand resets each cycle and does not accrue
每人每 24 游戏小时 MUST 需求 1 份基础口粮。普通衣服 MUST NOT 按 240 小时集中到同一小时。每个口粮需求小时（第 1、25、49… 游戏小时）MUST 同时产生当日衣服需求。新世界两种需求的首轮 MUST 从第 1 游戏小时开始。每轮 MUST 先用城市已有库存满足本轮需求。库存 MUST NOT 低于 0。缺口 MUST 单独记录，并在下一轮同类需求开始时作废，MUST NOT 积欠或补买上一轮缺额。买到的商品 MUST 先满足当期缺口，余量进入城市库存。可用天数 MUST 按实际库存除以日均需求计算，不计在制品和卖盘。

#### Scenario: Unmet rations expire at the next cycle
- **WHEN** 一轮口粮需求结束后仍有未满足数量，下一轮口粮需求开始，且本轮锁定居民数为 160
- **THEN** 上一轮缺口作废，本轮需求重新为 160 份

#### Scenario: Daily clothing demand replaces the previous gap
- **WHEN** 连续两个衣服需求小时城市都没有衣服库存，且两轮锁定居民数都是 160
- **THEN** 第一日未满足数量被第二日的新需求替换，两日数量都在 8 到 24 之间，且不相加

#### Scenario: Stock covers the day's clothing
- **WHEN** 衣服需求小时开始时，城市库存不少于当日需求
- **THEN** 发放数量等于当日需求，本轮缺口为 0，库存减少该数量

### Requirement: Locked population sets ration and clothing quantities
本轮口粮数量 MUST 等于锁定居民数。当日衣服数量 MUST 等于该小时在 160 名居民下的 8 到 24 基准值，乘以锁定居民数再除以 160，并按一半远离零取整。居民数为 0 时衣服需求 MUST 为 0。160 名居民时衣服区间 MUST 仍是 8 到 24，期望 MUST 仍是 16。该数量只由该游戏小时和本轮居民数决定，MUST NOT 随机器人抽签或存档恢复而改变。日均口粮 MUST 等于锁定居民数。日均衣服 MUST 等于锁定居民数乘 24 后向零整除 240。160 名居民时日均需求为口粮 160 份、衣服 16 件，30 天储备目标分别为 4,800 份和 480 件。日均需求和储备目标 MUST 使用这个长期平均值，MUST NOT 改成当日随机衣服需求。

#### Scenario: Scaled ration demand replaces the previous gap
- **WHEN** 下一轮口粮需求开始，且本轮锁定居民数为 82
- **THEN** 上一轮缺口作废，本轮口粮需求为 82 份

#### Scenario: Clothing scales with the locked population
- **WHEN** 某衣服需求小时的 160 人基准值是 16，且本轮锁定居民数为 80
- **THEN** 当日衣服需求为 8

### Requirement: Clothing cycle survives an upgrade
旧存档升级 MUST NOT 在 240 小时后按全体居民的衣服集中补发。下一轮衣服需求 MUST 落在下一个口粮需求小时，数量按该小时和当时锁定的居民数缩放。升级 MUST NOT 额外发放或重置当前缺口、库存和累计发放量。旧衣服采购单 MUST 撤销，并在下一个连续交易小时按新库存目标重挂。口粮采购 MUST NOT 因此被重置。尚未到达下一轮时 MUST 继续沿用存档中的居民数。旧档没有人口参数时，下一轮开始前居民数 MUST 按 160 解释。

#### Scenario: Upgrade does not refill clothing
- **WHEN** 已有城市存档由新版启动，且当前衣服缺口尚未满足
- **THEN** 该缺口和城市库存保持原值，直到下一个口粮需求小时才被按当时居民数算出的当日衣服需求替换

### Requirement: City history records actual warehouse flows
每个游戏日结束时 MUST 记录该日使用的锁定居民数，以及基础口粮和普通衣服的当日入库、当日出库和日末结余。入库 MUST 是实际买入量，出库 MUST 是实际发放量。买入后立即发放的数量 MUST 同时计入入库和出库。未成交订单和未满足需求 MUST NOT 计入流水。没有完整日流水的记录 MUST 保留日末数据，入库和出库显示 `—`，MUST NOT 回填。历史 MUST 随存档保留，只有显式清档才移除。日末居民数 MUST 是该日需求轮次的锁定值，MUST NOT 改成日末即时配比。

#### Scenario: Immediate distribution counts as both movements
- **WHEN** 城市在同一游戏日买入衣服并立即用于本轮发放
- **THEN** 该数量同时出现在当日入库和当日出库，日末结余只保留未发出的库存

#### Scenario: Same-day login does not rewrite the recorded population
- **WHEN** 一个游戏日的居民数已在需求小时锁定，当天稍后又有玩家登录
- **THEN** 日末记录的居民数仍是锁定值
