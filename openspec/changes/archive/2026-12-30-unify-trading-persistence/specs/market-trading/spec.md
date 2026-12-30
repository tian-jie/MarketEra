# Spec Delta

## MODIFIED Requirements

### Requirement: Cash and inventory are reserved
参与者（人类与 `IsBot` 机器人）的买单 MUST 冻结剩余货款和预计佣金，卖单 MUST 冻结剩余商品。若首笔卖出所得可能不足以支付最低佣金，MUST 再冻结相应差额。可用资金或库存不足时 MUST 拒绝下单。撤单或到期 MUST 解冻未成交余量占用的资金和库存。活动订单 MUST 只引用 `PlayerId`。城市采购不在本要求内冻结货款。

#### Scenario: Buy order locks funds
- **WHEN** 玩家提交一笔尚未成交的买单
- **THEN** 可用现金减少该单剩余货款和预计佣金，总现金仍包含被冻结部分

### Requirement: Each fill records two completed batches
每一笔撮合成交 MUST 为买方和卖方各写入一条已完工批次，但 **仅当** 该方是人类玩家（`IsBot = false`）。两条批次的商品 MUST 是该笔品类，数量 MUST 是该笔成交数量，开工游戏小时与完工游戏小时 MUST 都是成交当时的游戏小时。MUST NOT 另存墙钟时间。买方持仓 MUST 立即增加该数量，卖方持仓 MUST 立即减少该数量。MUST NOT 把成交数量留在未完工批次里，也 MUST NOT 复制投料或来源。部分成交 MUST 只按该笔实际数量各记一条，MUST NOT 按件数拆成多对批次。若买方或卖方为机器人，则该方 MUST NOT 新增 `living_batches` 行，但仍 MUST 更新 `trading_holders` 与 `trading_fills`。

#### Scenario: One partial fill writes two batches
- **WHEN** 两名人类玩家之间一笔卖单与买单成交 5 件口粮
- **THEN** 卖方和买方各有一条数量为 5 的已完工口粮批次，双方持仓立即按 5 件交割，且两条批次都没有投料

#### Scenario: Bot side of a trade has no batch row
- **WHEN** 机器人卖给人类玩家 3 件粮食并成交
- **THEN** 人类买方有一条成交批次，`living_batches` 中没有该机器人的批次行，双方持仓与 `trading_fills` 仍正确