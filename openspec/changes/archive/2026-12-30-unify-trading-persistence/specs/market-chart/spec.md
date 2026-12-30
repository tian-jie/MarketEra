# Spec Delta

## ADDED Requirements

### Requirement: Intraday history uses one row per hour
持久化到 `trading_intraday_points` 的分时数据 MUST 每个 `(市场, 商品, 游戏日, 游戏小时)` 键只有一行。同一键在单游戏小时内多次更新时 MUST 合并为最后一次价与累计 turnover，行为 MUST 与内存在该小时内记录分时一致。读取图表数据时 MUST NOT 依赖 `Occurrence` 列。

#### Scenario: Two updates in one hour collapse
- **WHEN** 某商品在同一游戏日 10:00–11:00 游戏小时内先有成交更新价，又有第二笔成交增加 turnover
- **THEN** 存档中该日该小时只有一条分时记录，价与 turnover 为合并后的值