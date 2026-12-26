# Design

## Context

见 `proposal.md`。城市逻辑在 `src/MarketEra.Economy/Trading/TradingCity.cs` 的 `AdvanceCity` 和 `CityBidPrice`。机器人逻辑在 `src/MarketEra.Economy/Trading/TradingLivingSimulation.cs` 的 `ActLivingBot`、`ObserveBotQuotes`、`TrySellBotInventory` 和 `TryProcureBotInput`。`AdvanceHour` 先处理集合竞价或收盘撤单，再调用 `AdvanceLiving`。经营快照经 `TradingLiving.CaptureLiving` / `RestoreLiving` 放进 `trading_worlds.LivingState`。

## Goals / Non-Goals

**Goals:**

- 把城市挂单量、机器人预留和报价改到规格所写的行为，并让旧快照缺计时字段时仍能恢复。
- 测试直接覆盖挂单量、集合竞价留单、昨收报价、衣服的 24 份粮食预留，以及筹款 6 小时退出。

**Non-Goals:**

- 不改撮合、佣金、涨跌停、玩家接口和城市付款。
- 不按在线人数切换参数，也不新增玩家人数探测。
- 不在本次重写 `docs/trading.md` 的 140 日数字；行为落地后再重跑。

## Decisions

### 城市只多挂一天储备

在 `TradingCity.cs` 新增 `CityBidQuantity(bool food, int stock)`。日需求沿用 `population * 24 / interval`，储备目标仍是 `ceil(30 * daily)`。返回 `unmet + min(max(0, target - stock), daily)`；库存已达目标时由现有 `CityBidPrice` 返回 `null`，不另挂一笔 0 数量单。

`AdvanceCity` 里 `Phase != "continuous"` 改为 `Phase is not ("auction" or "continuous")`。数量改取 `CityBidQuantity`。限价仍只调用 `CityBidPrice`。`remaining <= needed && limit unchanged` 时保留原单的逻辑不动，因此同价的部分成交不会在同一小时被放大。

`TradingWorld.AdvanceHour` 的阶段顺序不改。06:00 的 `StartSession` 之后才进入 `AdvanceLiving`，所以集合竞价单用的是收盘后已经公布的下一交易日涨跌停。07:00 先 `Uncross`，再由 `AdvanceCity` 决定是否替换；价格没变则留下竞价余量。22:00 现有的整簿撤销仍覆盖城市单。

不采用“保留一次挂满 30 天、只限制成交速度”。规格要求订单簿上的数量本身就是一天切片。

### 估值和信号

在 `TradingLivingSimulation.cs` 新增 `BotReferencePrice(Market market)`，返回 `market.PreviousClose`。新世界的昨收已由初始参考价填入；只有昨收缺失时才读 `InitialPrice`。

`ObserveBotQuotes` 把现在与 `InitialPrice` 比较的那一段改为与 `BotReferencePrice` 比较。`BotResponse` 和“买一优先于卖一”的分支保持不变。

### 预留按一批展开

用 `BotBatchNeeds(Account bot, string target)` 替换 `BotInputQuantity`。它从目标的 1 批产出往下算缺口：某一层的缺口等于该层需要的单位，减去 `AvailableUnits` 和 `PendingOutput`。只有缺口大于 0 才记入预留，并按 `ceil(缺口 / 子配方每批产量)` 继续展开。已经持有 2 份口粮时，普通衣服不再预留粮食；一份都没有时，口粮预留 2、粮食预留 24。

工具不自动展开。只有 `HasRecipeTool` 判断当前没有足够耐久时，才把该工具作为 1 批加入需求。已经持有工具时，不锁住造工具的木料和铁料。

可卖数量是 `AvailableUnits - BotBatchNeeds(...)[item]`。筹款和非筹款都使用这个余量，不再因为商品属于原料或配方链就整类跳过。`CollectBotInputs` 不再充当禁售名单。

### 报价改为意愿单，再决定是否撤

新增私有记录 `BotOrderIntent(string Category, bool Buy, int Quantity, long Price)`，以及 `DesiredBotSell`、`DesiredBotBuy`、`ReconcileBotOrders`。

`ActLivingBot` 删除开头的“撤销全部订单”。闭市直接返回，不撤单；22:00 已由 `AdvanceHour` 清簿。未闭市时：

- `DesiredBotSell`：候选是所有可卖余量大于 0 的商品，筹款时同样不限原料。先取有外部买一的，按买一价格乘以本笔数量从高到低；都没有买一时，取余量最大的商品，限价为夹在涨跌停内的 `BotReferencePrice`。数量为 `min(余量, 该配方一批产量, 外部剩余或一批产量)`。有外部买一时限价等于买一。不再要求买一高于初始参考价。
- `DesiredBotBuy`：只补已选定目标的缺口。可接受价格为昨收；目标已承诺时上浮到 `BotResponse` 的百分比，再夹进涨跌停。外部卖价不高于可接受价格就吃单，数量不超过缺口和对方剩余。没有卖单时按昨收挂买单。
- `ReconcileBotOrders` 让这个机器人最多留下上述一买一卖。商品、方向、限价相同且剩余数量不超过意愿数量的原单保留；其余自己的单撤销后再提交缺失的一笔。

`TrySellBotInventory` 和 `TryProcureBotInput` 的调用从 `ActLivingBot` 去掉，改由上面两个 Desired 函数承接。原函数可以删除，避免两套报价并存。

### 选产去掉现金偏好

`ActLivingBot` 的选产循环删除 `wealthy` 和任何按现金加减的分数。没有外部买一的配方直接跳过，不得成为新目标。得分只保留微小随机数作平手打散，以及已触发的 `BotSignal`。低信号继续跳过。没有任何可选买一时不设置新目标。`NextBotBatch` 仍可为已经选定的目标采集没有买一的原料。持仓上限改为成品 `2 * recipe.Quantity`、原料 `24 * recipe.Quantity`，删除口粮 8、其他成品 3 和 `BotRawInventoryLimit = 999`。`StartFundingBatch` 的原料上限使用同一个 24 批。

高买一只影响这个循环，不改变已有 `Job` 和 `BotProductionTarget`。这段保持在现有的“有目标先续做”之前。

### 筹款计时随经营快照

`LivingSnapshot.cs` 的 `LivingAccountSnapshot` 末尾增加 `int BotFundingIdleHours = 0` 和 `int? BotFundingStockMark = null`。`TradingLiving.cs` 的 `LivingAccount` 增加同名字段。`CaptureLivingAccount` 写出它们，`RestoreLivingAccount` 读回；缺字段由记录默认值变成 0 和 `null`。不新增数据库列。

`AdvanceFundingIdle(Account bot)` 在卖单撮合之后调用，且只在未闭市、`BotFunding` 为真时运行。它比较全部商品持仓总量和 `BotFundingStockMark`。总量下降表示卖出了任意商品，把 `BotFundingIdleHours` 清零；否则加一。计数达到 6 时清空 `BotProductionTarget`、`BotFunding`、计数和标记，本小时重新选产。函数结尾把标记更新为当前全部持仓总量。进入筹款的当小时先卖，第一次调用只写入标记、不加计数。开工消耗发生在这次比较之前时不得算作卖出：比较前先把本小时生产投入的数量加回基准。

不把计时放进 `trading_bot_work_days`。那张表是日工时汇总，不能表示单个机器人还差几小时放弃目标。

## Risks / Trade-offs

- [上线后的第一小时，旧机器人报价与新意愿不同，会被撤掉并重新排队] → 只替换不一致的单；其后未变化的单保持队列位置。
- [工具耗材不参与每批预留，机器人可能卖掉随后才需要的铁料] → 没有工具时仍预留 1 批工具材料。已有工具的耐久足够当前目标，卖掉多余铁料是规格要求的可卖余量。
- [一天只补一天需求，30 天储备会变慢] → 这是规格选择。限价阻尼仍会在低库存时把价格推向涨停。
- [160 个机器人仍可能在同一小时选择同一有买一的商品] → 保留微小随机数只用于平手。没有买一的商品不进入候选。

## Migration Plan

旧世界下一小时按新规则挂城市单和机器人单，不清档、不回填历史成交。恢复缺少新字段的 `LivingState` 时，筹款小时为 0、持仓标记为空。回滚时恢复旧二进制；多出来的 JSON 字段会被旧程序忽略，但旧程序会重新把整条配方链锁住。

文档在实现同一批更新：`docs/user-rq.md` 的机器人第 4、5 条和城市居民第 2 条，`docs/living.md` 的机器人报价、预留和城市挂单量。`docs/trading.md` 的 140 日段落只注明观察已过期，等重跑后再写入新数字。
