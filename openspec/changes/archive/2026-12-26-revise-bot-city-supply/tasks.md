# Tasks

实施由 Composer 2.5 完成。规划代理不修改产品代码。每个任务的验证命令也由 Composer 2.5 执行。

## 1. 城市挂单量与集合竞价

- [x] 1.1 在 `TradingCity.cs` 增加 `CityBidQuantity`，并让 `AdvanceCity` 在 `auction` 与 `continuous` 使用它。验证：空仓口粮单为 320 份，满 30 天储备不挂单，不足一天的储备缺口按缺口挂单。
- [x] 1.2 更新 `LivingEconomyTests` 里锁定旧城市数量的断言，并增加 06:00 挂单、07:00 未成交余量仍在、22:00 撤销的用例。验证：`dotnet test tests/MarketEra.Economy.Tests --filter City` 通过。
- [x] 1.3 把 `docs/user-rq.md` 城市居民第 2 条和 `docs/living.md` 的城市采购数量改成一天储备切片，并写明集合竞价入簿。验证：两处都不再要求一次挂满 30 天缺口。

## 2. 机器人预留、报价与筹款

- [x] 2.1 给 `LivingAccountSnapshot` 和 `LivingAccount` 增加 `BotFundingIdleHours` 与 `BotFundingStockMark`，并在 `CaptureLivingAccount`、`RestoreLivingAccount` 中读写。验证：`NewRulesFieldsAreAdditiveForOlderLivingSnapshots` 对缺少这两个字段的旧 JSON 恢复为 0 和空标记。
- [x] 2.2 用 `BotReferencePrice`、`BotBatchNeeds`、`DesiredBotSell`、`DesiredBotBuy`、`ReconcileBotOrders` 和 `AdvanceFundingIdle` 替换 `ActLivingBot` 中的整单撤销、初始参考价拒单和整链禁售。验证：没有口粮时一件普通衣服预留 24 份粮食；已有 2 份口粮时不再预留粮食；多个买一中卖出金额最高的商品；报价不变的卖单保持原 ID。
- [x] 2.3 删除选产中的全部现金加分和口粮 8、成品 3、原料 999 上限，改为成品 2 批、原料 24 批。没有外部买一的商品不得成为新目标。验证：没有任何买一时不设置新目标；已选定衣服时仍可采集没有买一的粮食；现金超过 150 金币不改变口粮与奢侈品的相对得分；已有工单在高买一时不被替换。
- [x] 2.4 改写 `BotFundsTheSameGoalByGatheringAndWaitsForAnActualSale`、`RationBotGathersInsteadOfBuyingAnExistingGrainAskWithoutASustainedDiscount` 和 `HighCityRationBidDoesNotInterruptJobsOrReleaseRationsReservedForClothes`，使它们符合新规格。补上筹款卖出多余口粮，以及连续 6 个交易小时没有任何卖出则清除目标的用例。验证：`dotnet test tests/MarketEra.Economy.Tests --filter Bot` 通过。
- [x] 2.5 更新 `docs/user-rq.md` 机器人第 4、5 条和 `docs/living.md` 的机器人信号、预留、报价与筹款退出。验证：文档写明昨收估值、按缺口预留、有买一才新开目标、筹款可卖任何余量，以及 6 小时无成交退出。

## 3. 整合核对

- [x] 3.1 在 `docs/trading.md` 的 140 日观察段注明该段数字属于旧报价规则，不把旧收盘价和满足率当作新验收阈值。验证：该段能看出数字尚未按新规则重跑。
- [x] 3.2 运行 `dotnet test MarketEra.sln`。验证：整套测试通过；若失败，只修复本次规则引起的断言或实现。
