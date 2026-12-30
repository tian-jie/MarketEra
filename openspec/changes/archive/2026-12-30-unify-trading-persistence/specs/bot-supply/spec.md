# Spec Delta

## ADDED Requirements

### Requirement: Bot strategy state is memory-only
机器人的报价连续小时、生产目标、筹款计时和当前工单展示所需的内存状态 MUST NOT 写入 PostgreSQL。API 重启后这些状态 MUST 丢失；机器人 MUST 仅依据恢复后的 `trading_holders`、订单簿和规则重新选产与报价。MUST NOT 要求 `living_quote_streaks` 或 `trading_bot_work_days`。

#### Scenario: Restart clears funding hours
- **WHEN** 某机器人在重启前处于筹款状态且已连续 3 个交易小时未卖出商品，随后 API 重启并成功加载世界
- **THEN** 该机器人的筹款计时从 0 开始，不继承重启前的 3 小时

#### Scenario: Quote streak restarts after reboot
- **WHEN** 激进型机器人在重启前已连续 1 个游戏小时满足高买一阈值，随后 API 重启
- **THEN** 重启后 MUST 再满足连续 2 小时规则才产生高买一信号，不继承重启前的 1 小时

## MODIFIED Requirements

### Requirement: Funding expires without a sale
缺工费时，机器人MUST保留原目标，并出售任何预留以外的库存，不限原料。连续 6 个交易小时没有卖出任何商品后，MUST清除该目标和筹款状态，以便重新选产。进入筹款的当小时MUST先尝试出售，不得立即放弃。筹款计时只存在于内存，重启后 MUST 从 0 开始。

#### Scenario: Funding sells surplus rations to the city
- **WHEN** 机器人正在为原目标筹款，持有的口粮多于预留，且城市有口粮买一
- **THEN** 机器人按该买一卖出多余口粮

#### Scenario: Six quiet trading hours release the bot
- **WHEN** 机器人处于筹款状态，并已连续 6 个交易小时没有卖出任何商品
- **THEN** 它的生产目标和筹款状态都被清除

#### Scenario: A sale continues the original goal
- **WHEN** 筹款机器人在第 6 个交易小时前卖出任意商品，且卖出所得足够开工
- **THEN** 它继续原来的生产目标，筹款计时清零