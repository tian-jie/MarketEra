# Spec Delta

## REMOVED Requirements

### Requirement: City views are read only
**Reason**: 城市页需要提交机器人数量和居民比率，同时继续只读展示居民数和仓库。
**Migration**: 使用「城市页编辑人口参数」。仓库、历史和居民数仍不可手改。

## ADDED Requirements

### Requirement: City page edits the population mix
「城市概况」MUST 展示本轮锁定居民数，并允许管理员填写机器人数量和居民比率后保存。居民数、仓库库存、日均需求、可维持天数、本轮未满足需求和 30 天储备目标 MUST 只读。库存 MUST 只计已入库数量。没有城市状态时 MUST 显示明确空态，且 MUST NOT 提交人口参数。「城市历史」MUST 按游戏日从新到旧分页，每页最多 30 条；未知入库或出库 MUST 保持 JSON `null` 并显示为 `—`。机器人数量和居民比率从输入到请求 MUST 保留精确字符串。

#### Scenario: Missing city state is empty
- **WHEN** 当前世界没有城市状态
- **THEN** 城市概况显示明确空态，而不是零库存假数据

#### Scenario: Saving the mix leaves the current cycle unchanged
- **WHEN** 管理员把机器人数量改为 80、居民比率改为 1，且保存成功
- **THEN** 两个参数已保存，本轮居民数和本轮缺口保持保存前的值

#### Scenario: Invalid mix shows the rejection
- **WHEN** 管理员提交超出允许范围的机器人数量或居民比率
- **THEN** 页面保留原参数，并显示保存失败

## MODIFIED Requirements

### Requirement: Game host applies one command
编辑 MUST 先验证管理员会话，再经配置的游戏内部 HTTP 地址单向调用，MUST NOT 使用服务间令牌或管理端数据库连接。目录和配方命令 MUST 是封闭、强类型的单条 `AdminRuleCommand`。人口参数 MUST 使用另一条封闭、强类型的单条命令，一次提交机器人数量和居民比率。两种命令都 MUST NOT 发送整份规则或世界快照。游戏 `TradingHost` MUST 在现有锁内读取当前状态、校验、落库并生效。无效配置 MUST NOT 部分生效。现货交易历史、已开工作业和已有实例 MUST NOT 被静默重置。列表和编辑器的字段、表头、选项、锁定和可空状态 MUST 由后端 DTO 提供，选项为 `{value,label}`。Vue MUST NOT 复制领域校验。数字字段从输入到请求 MUST 保留精确字符串，MUST NOT 经过 JavaScript Number。

#### Scenario: Invalid command does not partially apply
- **WHEN** 一条规则命令含有无效字段
- **THEN** 当前规则、在制作业和已有实例都保持原状

#### Scenario: Invalid population command does not resize bots
- **WHEN** 人口命令的居民比率非法
- **THEN** 机器人数量、在岗状态、居民数和已有机器人实例都保持原状

### Requirement: Bot history uses recorded hours
「机器人现况」MUST 只读展示每台机器人的编号、在岗或休眠、当前工单、目标、筹款状态和剩余工时，以及在岗和休眠台数。「机器人历史」MUST 按游戏日分页，展示各商品工时、忙碌率和空闲工时。堆叠柱状图 MUST 比较采粮、做口粮、做衣服、其他生产和空闲的工时占比，纵轴固定 0%–100%。分母 MUST 是该日已记录时段的平均在岗机器人数量乘 24 小时，MUST NOT 使用固定台数、当前总台数或把休眠机器人计入分母。未记录满 24 小时的日期 MUST 用星号标注，未记录时段 MUST 留白，MUST NOT 计为空闲。休眠小时 MUST NOT 记为空闲。

#### Scenario: Partial day is not treated as idle
- **WHEN** 某游戏日只记录了部分小时
- **THEN** 未记录时段在图上留白，不计入空闲工时，该日带有未满 24 小时标记

#### Scenario: Dormant hours stay out of the capacity
- **WHEN** 某游戏小时有机器人处于休眠
- **THEN** 这些机器人不进入该小时的工时容量，也不计为空闲

### Requirement: Bot chart tooltip matches the bars
明细表忙碌率 MUST 以已记录的全部在岗机器人工时为分母。一台在岗机器人执行工单或空闲满一游戏小时各计一个工时。休眠机器人 MUST NOT 计入该分母。统计 MUST 从新版启动后的首个推进小时起算，MUST NOT 回填旧档。图表按钮 MUST 可用键盘聚焦；悬停或聚焦时 MUST 显示该日五类占比、含零的原始工时、已记录小时数和全天容量，并与柱状图使用同一分母。

#### Scenario: Tooltip uses the chart denominator
- **WHEN** 管理员聚焦某一游戏日的工时柱
- **THEN** 提示中的占比与柱状图使用同一个分母，并包含零工时类别
