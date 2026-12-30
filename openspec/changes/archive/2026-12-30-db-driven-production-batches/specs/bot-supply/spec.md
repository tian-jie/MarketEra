# Spec Delta

## MODIFIED Requirements

### Requirement: One batch is reserved
机器人MUST为已选定目标的下一批展开还缺的直接和间接耗材，间接耗材只按缺口所需的批数相乘。仓库里已有的数量和正在产出的数量都算已备。普通衣服耗材的已备量 MUST 是未冻结的剩余耐久小时，MUST NOT 用持仓件数直接对比配方里的小时数。正在**执行中**的 `living_batches` 行所对应产出件数的材料 MUST 视为已投入，不得再次要求。预留以外的库存MUST可以出售，包括目标商品本身。耐久低于设计值的农具、工具、普通衣服和华丽衣服除外，机器人 MUST NOT 为它们挂卖单。没有选定目标时，不得为了可能的下游目标锁住整类库存。

#### Scenario: Clothes reserve grain for both rations
- **WHEN** 机器人的目标是一批普通衣服，且尚未持有所需口粮和粮食
- **THEN** 口粮按 2 份预留，粮食按 24 份预留

#### Scenario: Held rations release their grain
- **WHEN** 机器人的目标是一批普通衣服，且已经持有至少 2 份口粮
- **THEN** 不再为这批衣服预留粮食

#### Scenario: Finished surplus can be sold
- **WHEN** 机器人持有的口粮多于下一批目标所需，且市场上有外部买一
- **THEN** 机器人可以卖出多出的口粮

#### Scenario: Clothing hours cover a jewelry batch
- **WHEN** 机器人的目标是一批首饰，且未冻结的普通衣服剩余耐久至少 24 小时
- **THEN** 不再为这 24 小时去生产普通衣服

#### Scenario: Worn clothing is not offered for sale
- **WHEN** 机器人只有一件剩余耐久低于 240 小时的普通衣服，且市场上有外部买一
- **THEN** 机器人不为这件衣服挂卖单

#### Scenario: Worn tool is not offered for sale
- **WHEN** 机器人只有一件剩余耐久低于 100 小时的农具，且市场上有外部买一
- **THEN** 机器人不为这件农具挂卖单

### Requirement: Production follows bids and stock limits
重新选产时，高买一MUST提高该商品得分，低卖一MUST排除该商品。现金不得改变任何候选商品的得分。没有外部买一的商品不得被选为新目标。已选定目标所缺的原料在没有买一时仍MUST可以采集。高买一不得中断正在进行的批次，也不得替换已经选定的目标。成品达到 2 批产量、原料达到 24 批产量后，不得再新开同一商品。正在进行的批次以 `living_batches` 中状态为执行中的行为准，重启后 MUST 仍存在直至完工。

#### Scenario: Cash does not prefer a crafted good
- **WHEN** 机器人持有现金超过 150 金币，口粮和某奢侈品的信号相同，且两者都有外部买一
- **THEN** 现金不使该奢侈品优先于口粮

#### Scenario: No bid means no new target
- **WHEN** 机器人没有正在进行的目标，且任何可选商品都没有外部买一
- **THEN** 机器人不设置新的生产目标

#### Scenario: Committed target still gathers an unbid input
- **WHEN** 机器人已经选定普通衣服，且缺少粮食，粮食没有外部买一
- **THEN** 机器人仍可采集粮食

#### Scenario: High bid waits for the current batch
- **WHEN** 机器人正在生产其他商品，且口粮出现高买一
- **THEN** 当前批次继续完成，口粮不会在本小时被改成新目标

## ADDED Requirements

### Requirement: In-flight persisted batch reserves its inputs
当机器人有一条执行中的生产批时，该批所需材料 MUST 计入已备，重启后仍有效。

#### Scenario: In-flight batch reserves its inputs
- **WHEN** 机器人有一条执行中的口粮批且目标产出件数为 1，并正在计算普通衣服目标的预留
- **THEN** 该口粮批已占用的粮食与农具耐久不再重复计入缺口