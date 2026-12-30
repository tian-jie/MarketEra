# production Specification

## Purpose

玩家和机器人用同一套工时、库存、资金和配方规则采集原料、制造成品。个人不消耗物品，新世界的默认目录如下，金额单位为分。

| 商品 | 初始参考价 | 每批产量 | 工时 | 工费 | 耗材 | 工具耐久 |
| --- | ---: | ---: | ---: | --- | --- | --- |
| 粮食 | 100 | 5 | 1 | 0 | — | — |
| 木料 | 125 | 4 | 1 | 0 | — | — |
| 布匹 | 125 | 4 | 1 | 0 | — | — |
| 铁料 | 250 | 2 | 1 | 0 | — | — |
| 农具 | 5,400 | 1 | 4 | 1,000 | 木 8、铁 4 | — |
| 工具 | 5,400 | 1 | 4 | 1,000 | 木 6、铁 5 | — |
| 基础口粮 | 3,100 | 1 | 2 | 500 | 粮 12 | 农具 2 |
| 高级口粮 | 33,050 | 1 | 6 | 5,000 | 口粮 6 | 农具 6 |
| 普通衣服 | 30,808 | 1 | 12 | 10,000 | 布 36、铁 10、口粮 2 | 工具 2 |
| 华丽衣服 | 116,116 | 1 | 24 | 50,000 | 木 10、布 70、铁 30、口粮 4 | 工具 4 |
| 首饰 | 148,100 | 1 | 24 | 50,000 | 木 30、布 10、铁 30、口粮 4、普通衣服 24 | 工具 4 |
| 装饰品 | 174,516 | 1 | 24 | 70,000 | 木 30、布 30、铁 40、口粮 4、普通衣服 24 | 工具 4 |
| 精致家具 | 401,048 | 1 | 72 | 100,000 | 木 120、布 100、铁 50、口粮 12、普通衣服 72、装饰品 2 | 工具 12 |

## Requirements

### Requirement: New worlds seed the default catalog
空存储的新世界 MUST 按本规格 Purpose 中的默认目录写入初始参考价、批产量、工时、工费、耗材和工具耐久。相对本次变更前的默认目录，首饰和装饰品的普通衣服耗材各为 24 耐久小时，精致家具的普通衣服耗材为 72 耐久小时、装饰品耗材为 2 件。这些数字对普通衣服 MUST 表示耐久小时，MUST NOT 表示件数。其余商品的初始参考价、产量、工时、工费、工具耐久和耗材 MUST 保持不变。初始参考价只是新世界基准，MUST NOT 覆盖已有世界，也 MUST NOT 改写已有行情或历史成交。原料成本、工费和每小时增值只用于核算参考价，MUST NOT 在运行时另收。基础口粮初始参考价 MUST 为 3,100 分（31 金币）。

#### Scenario: Fresh world uses the ration reference
- **WHEN** 空存储初始化新世界
- **THEN** 基础口粮初始参考价为 3,100 分，且四种原料可按上表产量和 1 游戏小时采集

#### Scenario: Fresh world adds the luxury inputs
- **WHEN** 空存储初始化新世界
- **THEN** 首饰和装饰品各要求 24 小时普通衣服耐久，精致家具要求 72 小时普通衣服耐久和 2 件装饰品，这三行的初始参考价仍分别是 148,100、174,516 和 401,048 分

#### Scenario: Saved recipes stay on the previous inputs
- **WHEN** 已有世界保存的首饰配方没有普通衣服耗材，且用本次默认目录启动
- **THEN** 该世界的首饰配方、行情和在制批次保持原样

### Requirement: Anyone can gather the four raw materials
任何账号 MUST 能花时间生产粮食、木料、布匹和铁料，不收工费，也不要求工具或其他投入。成品 MUST 按配方制造。管理端 MAY 调整已开放商品的产量、工时、配方和耐久；每批产量 MUST NOT 超过 100 件。已开工批次 MUST NOT 回算。默认值更新 MUST NOT 覆盖已有世界已保存的配方。

#### Scenario: Gathering has no tool cost
- **WHEN** 玩家提交一批粮食采集，且没有工具或工费
- **THEN** 该批仍可开工，完成后获得当前配方规定的粮食数量

### Requirement: A batch starts only when every input is available
每批开工前 MUST 备齐未冻结的原料数量、工费、配方指定工具的总耐久，以及配方里普通衣服耗材所需的未冻结耐久小时。数量耗材 MUST 按件数扣除。普通衣服耗材 MUST 按配方数字扣除耐久小时，与农具相同可以由多件接力，单件归零即移除。扣除后低于设计耐久的那一件 MUST 离开可交易数量。工具 MUST 按配方写明的耐久小时扣除，可以由多件工具接力，耐久归零即报废。配方未指定工具耐久用量时，MUST 改由单件工具承担全部工时。任一条件不满足则 MUST NOT 开工，也 MUST NOT 扣除其他投入。原料和口粮 MUST NOT 过期。MUST NOT 记录被扣原料或衣服来自哪一批。

#### Scenario: Short durability does not consume inputs
- **WHEN** 一批制造需要工具耐久，而可用工具的总耐久不足
- **THEN** 该批不开工，原料、工费、衣服耐久和工具耐久都不变

#### Scenario: Clothing input spends hours not garments
- **WHEN** 一批装饰品开工，配方要求 24 小时普通衣服耐久，且账号有一件剩余 240 小时的普通衣服
- **THEN** 该件衣服剩余 216 小时，可交易数量为 0，且不记录这 24 小时来自哪一批

### Requirement: Work is a capped FIFO queue
采集和制造 MUST 可以设置批数，并在工作进行中追加同种或其他任务。任务 MUST 按加入顺序执行，工时依次叠加。每个 **人类** 账号最多等待 1000 个尚未开始的批次，正在执行的一批不计入；空闲时可以一次提交 1001 批。网页端 MUST 允许直接输入批数，并用按钮每次增减 1 批或 10 批；有名额时按钮 MUST 把批数限制在 1 到当前可追加批数之间。多批任务每完成一批 MUST 交付产出。轮到每批时才检查并消耗材料、工费和工具，可以使用前面任务的产出。无法开工时 MUST 跳过该任务剩余批次、告知原因并继续后续任务。空闲时第一批无法开工 MUST 直接返回错误。尚未开始的任务 MUST 可以取消，正在执行的任务 MUST NOT 取消。跳过记录最多保留最近 100 条，并显示被省略的条数。人类玩家的队列与失败记录 MUST 随世界存档保存。机器人队列 MUST NOT 落库，重启后 MUST 为空。

#### Scenario: Later batch can use earlier output
- **WHEN** 队列中前一批产出了下一批所需的原料，且下一批开工时其他条件也满足
- **THEN** 下一批消耗该产出并继续，而不是在排队时预先失败

#### Scenario: Waiting task can be cancelled
- **WHEN** 玩家取消一个尚未开始的排队任务
- **THEN** 该任务不再执行，正在执行的一批不受影响

### Requirement: The active control shows only the current submission
当前工作按钮 MUST 高亮，并按真实时间逐秒显示该次提交全部剩余批次的倒计时和追加入口，MUST NOT 把之后排队的其他任务算进这个倒计时。预计时间 MUST 由服务端按全天每分钟一次的时钟计算，客户端按请求往返中点校准。倒计时到零时 MUST 显示等待服务端结算，MUST NOT 自行交付。超过 10,000 游戏小时、无法表示或旧服务端未提供预计时间时 MUST 显示 `—`。工作入口 MUST NOT 被排队列表遮挡。经营卡片列表 MUST 使用底部可用空间；只在挂牌价格或确认控件显示时为它们留位，并尽量保留滚动位置。

#### Scenario: Countdown excludes later tasks
- **WHEN** 当前提交还有剩余批次，且后面另排了一个其他任务
- **THEN** 按钮倒计时只覆盖当前提交的剩余批次

### Requirement: Durability follows the item kind
农具和工具的设计耐久 MUST 为 100 游戏小时，普通衣服和华丽衣服 MUST 为 240 游戏小时，且都不可维修。工具 MUST 随作业磨损。衣物 MUST NOT 因个人穿戴或仅因游戏时间流逝减少耐久；只有作为配方耗材时才扣普通衣服耐久。农具、工具，以及耐久被扣除后的普通衣服和华丽衣服，MUST 用唯一实例跟踪剩余小时。剩余小时低于该商品设计耐久的实例 MUST NOT 买卖或挂牌。满耐久的这些商品仍按数量交易。其他开放商品 MUST 按数量交易。批次 MUST NOT 记录生产来源或直接投料。首饰、装饰品和精致家具 MUST NOT 因游戏时间折旧，库存和出售中都永久有效，MUST NOT 因耐久归零移除或取消卖单。每次成交 MUST 只向实际卖方结算对应部分货款。

#### Scenario: Clothing does not wear from a person
- **WHEN** 普通衣服留在库存中经过游戏时间，且没有被配方当作耗材扣除
- **THEN** 它不因个人使用或时间流逝减少耐久

#### Scenario: Luxury stock does not expire
- **WHEN** 装饰品完成生产后经过超过 3,250 个游戏日，且没有被卖出或当作耗材
- **THEN** 持仓数量不变，相关卖单仍在

### Requirement: Output stays out of holdings until the batch finishes
已开工批次的产出在完工前 MUST NOT 计入该账号可交易或可再投入的持仓数量。完工时 MUST 按该批产量一次加入持仓。批次 MUST 记录标识、账号、创建游戏小时、开工游戏小时、商品、数量和完工游戏小时，完工前完工游戏小时为空。MUST NOT 另存墙钟时间。

#### Scenario: In-progress output is not spendable
- **WHEN** 一批口粮已经开工且尚未到达完工时间
- **THEN** 该账号口粮持仓不包含这批产量，批次记录没有完工时间

#### Scenario: Completion credits the full output
- **WHEN** 该批口粮到达完工时间
- **THEN** 持仓增加该批产量，批次记录写入完工时间

### Requirement: No personal consumption or attributes
玩家和机器人 MUST NOT 有定时饮食、换衣或居住需求，MUST NOT 为个人使用自动采购或扣除物品，也 MUST NOT 主动食用、穿戴或启用奢侈品。食物、衣物和奢侈品仍可生产、交易，并在作为配方耗材时投入。MUST NOT 存在心情、需求层次、技能成长或把技能当作配方条件。历史技能字段可以留在存储中，MUST NOT 参与游戏。住房建造、维修、租赁和交易 MUST NOT 在本期开放，新世界 MUST NOT 提供房源或住房入口。

#### Scenario: Ration remains inventory
- **WHEN** 玩家持有基础口粮且没有把它投入配方或卖出
- **THEN** 世界推进不会因为个人进餐扣除该口粮

### Requirement: In-progress work is not a separate persisted job
在产状态 MUST 只由未完工 `living_batches`（及排队中的后续批次引用）表示。MUST NOT 在参与者表或 living 运行表持久化 `JobGood`、`JobTarget`、`JobStartedHour` 等 Job 快照字段。读取世界或 `GET /living` 时 MUST 由未完工批次与 `living_recipes` 推导当前工单与剩余工时。

#### Scenario: Open batch implies the active job
- **WHEN** 人类玩家有一批 `StartedHour` 已填且 `FinishedHour` 为空的工具制造批次，并冷启动后读取世界
- **THEN** 内存中当前工单为工具制造，且没有单独的 Job 列从数据库加载
