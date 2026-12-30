# living-world Specification

## Purpose

经营世界是唯一可运行的世界版本。服务器自行推进时钟，并在空存储或已有经营存档上保持机器人与居民规模。

## Requirements

### Requirement: The server advances time without catch-up
世界 MUST 自主运行，MUST NOT 提供公开的手动推进接口。全天每现实分钟 MUST 推进 1 个游戏小时，夜间 MUST NOT 减速。交易 MUST NOT 推进时钟。停机或休眠期间 MUST NOT 补跑；恢复后 MUST 从下一个计划时刻继续。时区默认 MUST 为 `Asia/Shanghai`。

#### Scenario: Downtime does not replay hours
- **WHEN** API 停止超过一个游戏小时后重新启动
- **THEN** 错过的游戏小时没有被补结算，世界从下一个计划时刻继续

### Requirement: A fresh world has the living population
空存储 MUST 只初始化经营世界：目标 160 个经营机器人，激进型和保守型各 80 个，按编号交替，每个 3,000 金币；以及默认参数下 160 名城市居民和零余额城市买家。机器人 MUST 作为 `trading_players` 中 `IsBot = true` 的行存在，MUST NOT 再单独使用 `trading_bots` 表。MUST NOT 提供旧模式开关。已有城市经营存档在启动时 MUST 把在岗机器人补足到当前目标数量，沿用新机器人的启动资金和库存规则，MUST NOT 清档、移除或重置已有机器人的余额、库存、订单或类型。已有台数多于目标时 MUST 让编号最大的超出部分在参与者行上标记休眠，MUST NOT 删除。补足或休眠结果 MUST 保存，后续重启 MUST NOT 重复发放启动资金。在岗台数已等于目标时 MUST NOT 增删。

#### Scenario: Existing save only adds missing bots
- **WHEN** 当前目标为 160，已有经营存档的机器人少于 160 个，且 API 启动
- **THEN** 只新增差额 `IsBot` 参与者并保存，已有机器人的余额和订单保持不变

#### Scenario: Extra bots sleep instead of being deleted
- **WHEN** 当前目标为 80，存档已有编号 0 到 159 的机器人参与者，且 API 启动
- **THEN** 编号 80 到 159 休眠，编号 0 到 79 在岗，休眠机器人的资金和 `trading_holders` 仍在

#### Scenario: Raising the target wakes retained bots first
- **WHEN** 目标从 80 改为 100，编号 80 到 159 处于休眠
- **THEN** 编号 80 到 99 被唤醒且不重新发放启动资金，编号 100 到 159 继续休眠，不新建机器人

### Requirement: Incompatible saves refuse to start
不含经营状态的旧交易存档，或带有旧 EF 迁移历史表的 schema，MUST 使启动失败。系统 MUST NOT 自动迁移、清除或覆盖这些数据。`Living__Enabled` MUST NOT 再作为开关。文件模式和 JSON 世界导入 MUST NOT 存在。

#### Scenario: Legacy trading save is left untouched
- **WHEN** 目标 schema 是不含经营状态的旧交易存档
- **THEN** API 拒绝启动，且该存档未被转换或清空

### Requirement: Grain supply responds after at least seven days
粮食链遇到显著且持续的需求上涨时，从需求变化到日交付量跟上新需求，MUST 至少经过 7 个游戏日。这不是单批工期。需求可以先变化，供给 MUST 等待原料、工时和交付。价格 MUST 由实际成交形成，MUST NOT 由系统直接改价。冲击订单的具体规模和验收阈值尚未确认，MUST NOT 把城市正常采购当作该冲击测试，也 MUST NOT 把旧粮食链试算写成验收。

#### Scenario: Normal city buying is not the shock test
- **WHEN** 城市按现行储备切片采购口粮
- **THEN** 该采购本身不构成七日供给响应的通过或失败结论
