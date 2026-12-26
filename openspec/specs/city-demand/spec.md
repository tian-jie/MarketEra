# city-demand Specification

## Purpose

160 名城市居民形成独立于玩家和机器人的口粮、衣服需求。采购数量和限价见 city-procurement。

## Requirements

### Requirement: Residents are separate from bots
新世界 MUST 有 160 名城市居民，不计入经营机器人。居民本身不生产。一个不能登录的市内买家 MUST 在主市场集中采购基础口粮和普通衣服。

#### Scenario: Resident count is not bot count
- **WHEN** 空存储完成初始化
- **THEN** 世界同时有 160 名城市居民和 160 个经营机器人，居民不能登录

### Requirement: Demand resets each cycle and does not accrue
每人每 24 游戏小时 MUST 需求 1 份基础口粮，每 240 游戏小时 MUST 需求 1 件普通衣服。新世界两种需求的首轮 MUST 从第 1 游戏小时开始。每轮 MUST 先用城市已有库存满足本轮需求。库存 MUST NOT 低于 0。缺口 MUST 单独记录，并在下一轮同类需求开始时作废，MUST NOT 积欠或补买上一轮缺额。买到的商品 MUST 先满足当期缺口，余量进入城市库存。可用天数 MUST 按实际库存除以日均需求计算，不计在制品和卖盘。日均需求为口粮 160 份、衣服 16 件；30 天储备目标分别为 4,800 份和 480 件。

#### Scenario: Unmet rations expire at the next cycle
- **WHEN** 一轮口粮需求结束后仍有未满足数量，且下一轮口粮需求开始
- **THEN** 上一轮缺口作废，本轮需求重新为 160 份

### Requirement: Clothing cycle survives an upgrade
旧存档的下一轮衣服需求 MUST 从升级前最后一次衣服需求刷新起算 240 小时。升级 MUST NOT 额外发放或重置当前缺口、库存和累计发放量。旧衣服采购单 MUST 撤销，并在下一个连续交易小时按新库存目标重挂。口粮采购 MUST NOT 因此被重置。

#### Scenario: Upgrade does not refill clothing
- **WHEN** 已有城市存档由新版启动，且当前衣服缺口尚未满足
- **THEN** 该缺口和城市库存保持原值，下一轮从上次刷新起 240 小时后开始

### Requirement: City history records actual warehouse flows
每个游戏日结束时 MUST 记录居民数，以及基础口粮和普通衣服的当日入库、当日出库和日末结余。入库 MUST 是实际买入量，出库 MUST 是实际发放量。买入后立即发放的数量 MUST 同时计入入库和出库。未成交订单和未满足需求 MUST NOT 计入流水。没有完整日流水的记录 MUST 保留日末数据，入库和出库显示 `—`，MUST NOT 回填。历史 MUST 随存档保留，只有显式清档才移除。

#### Scenario: Immediate distribution counts as both movements
- **WHEN** 城市在同一游戏日买入衣服并立即用于本轮发放
- **THEN** 该数量同时出现在当日入库和当日出库，日末结余只保留未发出的库存
