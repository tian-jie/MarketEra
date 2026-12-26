# Spec Delta

## MODIFIED Requirements

### Requirement: City page edits the population mix
「城市概况」MUST 展示本轮锁定居民数，并允许管理员填写机器人数量和居民比率后保存。居民数、仓库库存、日均需求、可维持天数、本轮未满足需求和 30 天储备目标 MUST 只读。库存 MUST 只计已入库数量。概况 MUST 列出基础口粮、高级口粮、普通衣服、华丽衣服、首饰、装饰品和精致家具。日均需求 MUST 显示长期日均的精确值，160 名居民的装饰品 MUST 显示 0.16，不得显示为 0 或 1；可维持天数 MUST 用这个精确日均计算。没有城市状态时 MUST 显示明确空态，且 MUST NOT 提交人口参数。「城市历史」MUST 按游戏日从新到旧分页，每页最多 30 条，并列出这七种商品各自的入库、出库和结余。未知入库或出库 MUST 保持 JSON `null` 并显示为 `—`。机器人数量和居民比率从输入到请求 MUST 保留精确字符串。

#### Scenario: Missing city state is empty
- **WHEN** 当前世界没有城市状态
- **THEN** 城市概况显示明确空态，而不是零库存假数据

#### Scenario: Saving the mix leaves the current cycle unchanged
- **WHEN** 管理员把机器人数量改为 80、居民比率改为 1，且保存成功
- **THEN** 两个参数已保存，本轮居民数和本轮缺口保持保存前的值

#### Scenario: Invalid mix shows the rejection
- **WHEN** 管理员提交超出允许范围的机器人数量或居民比率
- **THEN** 页面保留原参数，并显示保存失败

#### Scenario: Overview lists the seven demand goods
- **WHEN** 管理员打开有城市状态的概况，且锁定居民数为 160
- **THEN** 页面同时列出七种需求商品，装饰品日均需求为 0.16

#### Scenario: Historical gap stays blank
- **WHEN** 某日历史没有装饰品入库和出库
- **THEN** 这两个字段显示为 `—`，基础口粮和普通衣服的原记录仍在
