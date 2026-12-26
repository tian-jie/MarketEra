# Spec Delta

## ADDED Requirements

### Requirement: Dormant bots do not trade or start work
休眠机器人 MUST NOT 选产、观察报价、筹款、新开工单或新挂订单。进入休眠时 MUST 撤销该机器人自己的未成交订单。身份、资金、库存和已经开始的生产批次 MUST 保留。已经开始的批次 MUST 可以做完，做完后 MUST NOT 再排队。本要求优先于在岗机器人的报价、选产和筹款要求。玩家人数 MUST NOT 单独决定谁休眠。

#### Scenario: A dormant bot keeps its inventory and drops its order
- **WHEN** 一个持有库存和未成交订单的机器人进入休眠
- **THEN** 库存仍在，该未成交订单被撤销，本小时不产生新订单

#### Scenario: The current batch finishes and does not queue another
- **WHEN** 机器人进入休眠时已有进行中的生产批次
- **THEN** 该批次仍可完成，完成后没有新的工单
