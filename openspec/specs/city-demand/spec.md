# city-demand Specification

## Purpose

160 名城市居民形成独立于玩家和机器人的七种需求。采购数量和限价见 city-procurement。每 100 名居民每天的长期日均为基础口粮 100、高级口粮 10、普通衣服 10、华丽衣服 1、首饰 1、装饰品 0.1、精致家具 0.1。

## Requirements

### Requirement: Residents are separate from bots
新世界在默认人口参数下 MUST 锁定 160 名城市居民，不计入经营机器人。居民本身不生产。一个不能登录的市内买家 MUST 在主市场集中采购基础口粮、高级口粮、普通衣服、华丽衣服、首饰、装饰品和精致家具。实际居民数 MUST 使用本轮锁定值，MUST NOT 把在岗机器人数量直接当作居民数。

#### Scenario: Resident count is not bot count
- **WHEN** 空存储完成初始化，使用默认人口参数，且没有近 7 日活跃玩家
- **THEN** 世界同时有 160 名城市居民和 160 个经营机器人，居民不能登录

#### Scenario: A later login keeps the locked count
- **WHEN** 本轮居民数已经锁定，之后有新的玩家登录
- **THEN** 当前居民数保持锁定值，直到下一轮口粮需求小时

### Requirement: Demand resets each cycle and does not accrue
每个口粮需求小时（第 1、25、49… 游戏小时）MUST 同时生成七种商品的当日需求。新世界首轮 MUST 从第 1 游戏小时开始。只有基础口粮按日均固定。普通衣服 MUST NOT 按 240 小时集中到同一小时。高级口粮、华丽衣服、首饰、装饰品和精致家具的当日增量 MUST 落在该商品长期日均的 50% 到 150%（含端点）。这五项目均按每 100 名居民每天 10、1、1、0.1、0.1 件乘以锁定居民数。不足 1 件的增量以千分之一件结转，结满 1 件才计入当日需求。结转余量 MUST 保留，MUST NOT 随缺口作废清零。每轮 MUST 先用城市已有库存满足本轮整数需求。库存 MUST NOT 低于 0。缺口 MUST 单独记录，并在下一轮同类需求开始时作废，MUST NOT 积欠或补买上一轮缺额。买到的商品 MUST 先满足当期缺口，余量进入城市库存。可用天数 MUST 按实际库存除以长期日均计算，不计在制品和卖盘；长期日均为 0 时 MUST NOT 显示可维持天数。

#### Scenario: Unmet rations expire at the next cycle
- **WHEN** 一轮口粮需求结束后仍有未满足数量，下一轮口粮需求开始，且本轮锁定居民数为 160
- **THEN** 上一轮缺口作废，本轮基础口粮需求重新为 160 份

#### Scenario: Daily clothing demand replaces the previous gap
- **WHEN** 连续两个衣服需求小时城市都没有衣服库存，且两轮锁定居民数都是 160
- **THEN** 第一日未满足数量被第二日的新需求替换，两日数量都在 8 到 24 之间，且不相加

#### Scenario: Stock covers the day's clothing
- **WHEN** 衣服需求小时开始时，城市库存不少于当日需求
- **THEN** 发放数量等于当日需求，本轮缺口为 0，库存减少该数量

#### Scenario: Fractional remainder is not an unmet order
- **WHEN** 装饰品结转余量为 900 千分件，本小时增量为 160 千分件，且上一轮装饰品缺口尚未满足
- **THEN** 上一轮缺口作废，本轮需求为 1 件，余量变为 60 千分件

#### Scenario: Remainder below one item issues nothing
- **WHEN** 某浮动商品的结转余量为 0，且本小时增量不超过 999 千分件
- **THEN** 本轮该商品需求为 0，余量等于该增量

### Requirement: Locked population sets ration and clothing quantities
本轮基础口粮数量 MUST 等于锁定居民数。当日普通衣服数量 MUST 等于该小时在 160 名居民下的 8 到 24 基准值，乘以锁定居民数再除以 160，并按一半远离零取整。居民数为 0 时七种当日需求 MUST 为 0，已有结转余量 MUST 保持不变。160 名居民时普通衣服 MUST 仍是 8 到 24，期望 16。同一小时、同一商品和同一居民数 MUST 得到相同增量，且 MUST NOT 改变普通衣服数量。日均 MUST 使用长期值：160 名居民时为基础口粮 160、高级口粮 16、普通衣服 16、华丽衣服 1.6、首饰 1.6、装饰品 0.16、精致家具 0.16，MUST NOT 改成当日随机发放量。

#### Scenario: Scaled ration demand replaces the previous gap
- **WHEN** 下一轮口粮需求开始，且本轮锁定居民数为 82
- **THEN** 上一轮缺口作废，本轮基础口粮需求为 82 份

#### Scenario: Clothing scales with the locked population
- **WHEN** 某衣服需求小时的 160 人基准值是 16，且本轮锁定居民数为 80
- **THEN** 当日普通衣服需求为 8

#### Scenario: Staple ration does not vary by hour
- **WHEN** 锁定居民数保持 160，连续两个口粮需求小时
- **THEN** 两轮基础口粮都是 160

#### Scenario: Luxury draws stay inside the band
- **WHEN** 锁定居民数为 160，且到达一个口粮需求小时
- **THEN** 高级口粮的增量在 8000 到 24000 千分件之间，华丽衣服和首饰的增量都在 800 到 2400 千分件之间，装饰品和精致家具都在 80 到 240 千分件之间，普通衣服数量仍落在 8 到 24

### Requirement: Clothing cycle survives an upgrade
旧存档升级 MUST NOT 在 240 小时后按全体居民的衣服集中补发，也 MUST NOT 为新增的五种商品补发升级前的需求。下一轮七种需求 MUST 落在下一个口粮需求小时。升级 MUST NOT 额外发放或重置当前缺口、库存和累计发放量。没有结转余量的旧档 MUST 从 0 千分件开始。旧衣服采购单 MUST 撤销，并在下一个连续交易小时按新库存目标重挂。基础口粮采购 MUST NOT 因此被重置。尚未到达下一轮时 MUST 继续沿用存档中的居民数。旧档没有人口参数时，下一轮开始前居民数 MUST 按 160 解释。

#### Scenario: Upgrade does not refill clothing
- **WHEN** 已有城市存档由新版启动，且当前衣服缺口尚未满足
- **THEN** 该缺口和城市库存保持原值，直到下一个口粮需求小时才被按当时居民数算出的当日衣服需求替换

#### Scenario: Upgrade does not backfill the new goods
- **WHEN** 升级前的存档没有高级口粮、华丽衣服、首饰、装饰品和精致家具的城市需求
- **THEN** 启动当小时不生成这些需求，结转余量为 0，直到下一个口粮需求小时

### Requirement: City history records actual warehouse flows
每个游戏日结束时 MUST 记录该日使用的锁定居民数，以及七种城市需求商品的当日入库、当日出库和日末结余。入库 MUST 是实际买入量，出库 MUST 是实际发放量。买入后立即发放的数量 MUST 同时计入入库和出库。未成交订单、未满足需求和未结转的千分件 MUST NOT 计入流水。没有完整日流水的记录 MUST 保留日末数据，入库和出库显示 `—`，MUST NOT 回填。升级前已写入、且没有新商品流水的日期 MUST 保持这些字段为空。历史 MUST 随存档保留，只有显式清档才移除。日末居民数 MUST 是该日需求轮次的锁定值，MUST NOT 改成日末即时配比。

#### Scenario: Immediate distribution counts as both movements
- **WHEN** 城市在同一游戏日买入衣服并立即用于本轮发放
- **THEN** 该数量同时出现在当日入库和当日出库，日末结余只保留未发出的库存

#### Scenario: Same-day login does not rewrite the recorded population
- **WHEN** 一个游戏日的居民数已在需求小时锁定，当天稍后又有玩家登录
- **THEN** 日末记录的居民数仍是锁定值

#### Scenario: Old days do not gain fabricated luxury flows
- **WHEN** 升级前已经写好的城市日末记录被新版读出
- **THEN** 基础口粮和普通衣服的原记录保持不变，另外五种商品的入库和出库为空，而不是 0

### Requirement: Floating goods draw inside the daily band
高级口粮、华丽衣服、首饰、装饰品和精致家具的长期日均 MUST 等于锁定居民数乘每百人日需求再除以 100。每百人日需求分别为 10、1、1、0.1 和 0.1。千分件均值 MUST 为该日均乘 1000 后按一半远离零取整。单日增量 MUST 取该均值向零整除 2 到该均值乘 3 再向零整除 2 的闭区间上的均匀整数。基础口粮和普通衣服 MUST NOT 使用这套千分件抽签。

#### Scenario: Published bands at one hundred sixty residents
- **WHEN** 锁定居民数为 160
- **THEN** 高级口粮的千分件均值是 16000、增量在 8000 到 24000，华丽衣服和首饰的千分件均值是 1600、增量在 800 到 2400，装饰品和精致家具的千分件均值是 160、增量在 80 到 240