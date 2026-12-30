# Spec Delta

## MODIFIED Requirements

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