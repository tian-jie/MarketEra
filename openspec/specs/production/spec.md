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
| 首饰 | 148,100 | 1 | 24 | 50,000 | 木 30、布 10、铁 30、口粮 4 | 工具 4 |
| 装饰品 | 174,516 | 1 | 24 | 70,000 | 木 30、布 30、铁 40、口粮 4 | 工具 4 |
| 精致家具 | 401,048 | 1 | 72 | 100,000 | 木 120、布 100、铁 50、口粮 12 | 工具 12 |

## Requirements

### Requirement: New worlds seed the default catalog
空存储的新世界 MUST 按本规格 Purpose 中的默认目录写入初始参考价、批产量、工时、工费、耗材和工具耐久。初始参考价只是新世界基准，MUST NOT 覆盖已有世界，也 MUST NOT 改写已有行情或历史成交。原料成本、工费和每小时增值只用于核算参考价，MUST NOT 在运行时另收。基础口粮初始参考价 MUST 为 3,100 分（31 金币）。

#### Scenario: Fresh world uses the ration reference
- **WHEN** 空存储初始化新世界
- **THEN** 基础口粮初始参考价为 3,100 分，且四种原料可按上表产量和 1 游戏小时采集

### Requirement: Anyone can gather the four raw materials
任何账号 MUST 能花时间生产粮食、木料、布匹和铁料，不收工费，也不要求工具或其他投入。成品 MUST 按配方制造。管理端 MAY 调整已开放商品的产量、工时、配方和耐久；每批产量 MUST NOT 超过 100 件。已开工批次 MUST NOT 回算。默认值更新 MUST NOT 覆盖已有世界已保存的配方。

#### Scenario: Gathering has no tool cost
- **WHEN** 玩家提交一批粮食采集，且没有工具或工费
- **THEN** 该批仍可开工，完成后获得当前配方规定的粮食数量

### Requirement: A batch starts only when every input is available
每批开工前 MUST 备齐未冻结的原料、工费和配方指定工具的总耐久。工具 MUST 按配方写明的耐久小时扣除，可以由多件工具接力，耐久归零即报废。配方未指定耐久用量时，MUST 改由单件工具承担全部工时。任一条件不满足则 MUST NOT 开工，也 MUST NOT 扣除其他投入。原料和口粮 MUST NOT 过期。

#### Scenario: Short durability does not consume inputs
- **WHEN** 一批制造需要工具耐久，而可用工具的总耐久不足
- **THEN** 该批不开工，原料、工费和工具耐久都不变

### Requirement: Work is a capped FIFO queue
采集和制造 MUST 可以设置批数，并在工作进行中追加同种或其他任务。任务 MUST 按加入顺序执行，工时依次叠加。每个账号最多等待 1000 个尚未开始的批次，正在执行的一批不计入；空闲时可以一次提交 1001 批。网页端 MUST 允许直接输入批数，并用按钮每次增减 1 批或 10 批；有名额时按钮 MUST 把批数限制在 1 到当前可追加批数之间。多批任务每完成一批 MUST 交付产出。轮到每批时才检查并消耗材料、工费和工具，可以使用前面任务的产出。无法开工时 MUST 跳过该任务剩余批次、告知原因并继续后续任务。空闲时第一批无法开工 MUST 直接返回错误。尚未开始的任务 MUST 可以取消，正在执行的任务 MUST NOT 取消。跳过记录最多保留最近 100 条，并显示被省略的条数。队列 MUST 随世界存档保存。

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
农具和工具的设计耐久 MUST 为 100 游戏小时，普通衣服和华丽衣服 MUST 为 240 游戏小时，且都不可维修。工具 MUST 随作业磨损。衣物 MUST NOT 因个人穿戴磨损。存档升级 MUST 只更新这两项商品配置，MUST NOT 改已有批次或在制工单的耐久。只有农具和工具 MUST 用唯一实例跟踪剩余耐久和二手流通。其他开放商品 MUST 按数量交易，并用批次记录生产来源和直接投料。首饰、装饰品和精致家具 MUST 从生产完成起随游戏时间折旧，默认 3,250 游戏日，且可在后台按商品配置；库存和出售中都折旧，归零时 MUST 移除商品并取消受影响的卖单。每次成交 MUST 只向实际卖方结算对应部分货款。

#### Scenario: Clothing does not wear from a person
- **WHEN** 普通衣服留在库存中经过游戏时间，且没有被配方指定为工具消耗
- **THEN** 它不因个人使用减少耐久

### Requirement: No personal consumption or attributes
玩家和机器人 MUST NOT 有定时饮食、换衣或居住需求，MUST NOT 为个人使用自动采购或扣除物品，也 MUST NOT 主动食用、穿戴或启用奢侈品。食物、衣物和奢侈品仍可生产、交易，并在作为配方耗材时投入。MUST NOT 存在心情、需求层次、技能成长或把技能当作配方条件。历史技能字段可以留在存储中，MUST NOT 参与游戏。住房建造、维修、租赁和交易 MUST NOT 在本期开放，新世界 MUST NOT 提供房源或住房入口。

#### Scenario: Ration remains inventory
- **WHEN** 玩家持有基础口粮且没有把它投入配方或卖出
- **THEN** 世界推进不会因为个人进餐扣除该口粮
