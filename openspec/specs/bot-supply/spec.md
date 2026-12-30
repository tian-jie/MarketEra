# bot-supply Specification

## Purpose

经营机器人按昨收和外部盘口决定生产与报价，只预留下一批目标所需的材料，从而把多余库存卖给城市或其他交易者。

## Requirements

### Requirement: Previous close is the quote reference
机器人判断高低价和自己挂单时，MUST使用该商品昨收。该商品还没有昨收时，MUST改用初始参考价。初始参考价不得再作为拒绝外部买一的最低售价。

#### Scenario: Market has a previous close
- **WHEN** 商品已有昨收，且外部买一低于初始参考价但不低于跌停
- **THEN** 持有可卖库存的机器人可以按该买一卖出

#### Scenario: No trade has formed a previous close
- **WHEN** 商品还没有昨收
- **THEN** 机器人用该商品的初始参考价作为本次估值

### Requirement: Quote signals keep their thresholds
激进型机器人MUST在非自身买一高于估值 8% 且连续 2 个游戏小时，或非自身卖一低于估值 8% 且连续 2 个游戏小时后，才采用对应信号。保守型的阈值MUST是 15% 和连续 4 个游戏小时。信号消失或方向改变时，原累计MUST中断。两侧同时满足时MUST采用高买一。无外部报价不得产生信号。

#### Scenario: Aggressive bid needs two hours
- **WHEN** 激进型机器人连续两个游戏小时看到非自身买一高于估值 8%
- **THEN** 该商品的信号为高买一

#### Scenario: Both sides prefer the bid
- **WHEN** 同一小时非自身买一和非自身卖一都达到该机器人的偏离阈值
- **THEN** 该机器人采用高买一，而不是低卖一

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

### Requirement: Orders follow the market
有多笔可卖库存时，MUST先卖有外部买一的商品，并按买一价格乘以本笔可卖数量从高到低选择。卖出限价MUST等于该买一。没有任何外部买一时，MUST按昨收挂余量最大的一种，限价夹在当日涨跌停内。已承诺目标所缺的材料，MUST可以吃掉不高于可接受买价的外部卖单；可接受买价是昨收，已承诺目标的缺口可以上浮到该机器人自己的信号百分比。没有外部卖单时，买单限价MUST是夹在涨跌停内的昨收。单个机器人在每个未闭市小时最多保留一笔买单和一笔卖单。限价、方向、商品和数量仍然符合当前意愿时，不得撤销重挂。闭市小时不得新挂机器人订单。

#### Scenario: Highest bid notional is sold first
- **WHEN** 机器人同时有可卖口粮和可卖粮食，两者都有外部买一，且口粮买一金额更高
- **THEN** 本小时的卖单卖出口粮

#### Scenario: Largest surplus is listed when nothing is bid
- **WHEN** 机器人有多种可卖库存，且这些商品都没有外部买一
- **THEN** 卖单挂在余量最大的商品上，限价为该商品昨收

#### Scenario: Existing ask is lifted for a committed shortage
- **WHEN** 机器人已选定目标且缺少粮食，外部粮食卖价不高于昨收
- **THEN** 机器人买入不超过缺口和对方剩余数量的粮食

#### Scenario: Unchanged quote stays on the book
- **WHEN** 机器人已有卖单，且商品、方向、限价和数量仍是当前要挂的那一笔
- **THEN** 该卖单保留原有队列位置，不被撤销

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

### Requirement: Player count does not change bot rules
机器人的估值、预留、报价、选产和筹款规则 MUST NOT 因当前玩家人数多少而使用另一套参数。玩家订单只作为普通外部订单参与同一比较。

#### Scenario: A player bid is just another external bid
- **WHEN** 最好的非自身买一来自玩家
- **THEN** 机器人按该买一判断信号和出售，不因为买方是玩家而改变阈值或数量上限

### Requirement: Dormant bots do not trade or start work
休眠机器人 MUST NOT 选产、观察报价、筹款、新开工单或新挂订单。进入休眠时 MUST 撤销该机器人自己的未成交订单。身份、资金、库存和已经开始的生产批次 MUST 保留。已经开始的批次 MUST 可以做完，做完后 MUST NOT 再排队。本要求优先于在岗机器人的报价、选产和筹款要求。玩家人数 MUST NOT 单独决定谁休眠。

#### Scenario: A dormant bot keeps its inventory and drops its order
- **WHEN** 一个持有库存和未成交订单的机器人进入休眠
- **THEN** 库存仍在，该未成交订单被撤销，本小时不产生新订单

#### Scenario: The current batch finishes and does not queue another
- **WHEN** 机器人进入休眠时已有进行中的生产批次
- **THEN** 该批次仍可完成，完成后没有新的工单

### Requirement: Bot strategy state is memory-only
机器人的报价连续小时、生产目标、筹款计时和当前工单展示所需的内存状态 MUST NOT 写入 PostgreSQL。API 重启后这些状态 MUST 丢失；机器人 MUST 仅依据恢复后的 `trading_holders`、订单簿和规则重新选产与报价。MUST NOT 要求 `living_quote_streaks` 或 `trading_bot_work_days`。

#### Scenario: Restart clears funding hours
- **WHEN** 某机器人在重启前处于筹款状态且已连续 3 个交易小时未卖出商品，随后 API 重启并成功加载世界
- **THEN** 该机器人的筹款计时从 0 开始，不继承重启前的 3 小时

#### Scenario: Quote streak restarts after reboot
- **WHEN** 激进型机器人在重启前已连续 1 个游戏小时满足高买一阈值，随后 API 重启
- **THEN** 重启后 MUST 再满足连续 2 小时规则才产生高买一信号，不继承重启前的 1 小时

### Requirement: In-flight persisted batch reserves its inputs
当机器人有一条执行中的生产批时，该批所需材料 MUST 计入已备，重启后仍有效。

#### Scenario: In-flight batch reserves its inputs
- **WHEN** 机器人有一条执行中的口粮批且目标产出件数为 1，并正在计算普通衣服目标的预留
- **THEN** 该口粮批已占用的粮食与农具耐久不再重复计入缺口
