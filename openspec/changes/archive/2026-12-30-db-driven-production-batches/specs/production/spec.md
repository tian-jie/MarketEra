# Spec Delta

## MODIFIED Requirements

### Requirement: Anyone can gather the four raw materials
任何账号 MUST 能花时间生产粮食、木料、布匹和铁料，不收工费，也不要求工具或其他投入。成品 MUST 按配方制造。管理端 MAY 调整已开放商品的产量、工时、配方和耐久；单次提交的产出件数 MUST NOT 超过 100。已开工批 MUST NOT 回算。默认值更新 MUST NOT 覆盖已有世界已保存的配方。Purpose 表中「每批产量」表示配方基准下一工时的产出件数，玩家一次提交创建**一条**生产批并指定目标产出件数。

#### Scenario: Gathering has no tool cost
- **WHEN** 玩家提交一条粮食采集批（任意合法产出件数），且没有工具或工费
- **THEN** 该批在开工后按配方扣时并完成，完工入库件数等于该批目标产出件数

### Requirement: A batch starts only when every input is available
**批**在进入执行中之前 MUST NOT 扣除任何原料、工费或耐久。批变为执行中时，MUST 一次性备齐并扣除该批目标产出件数所需的全部未冻结原料数量、工费、工具总耐久与普通衣服耐久小时；数量耗材按件扣除，衣服按耐久小时扣除，工具按配方或全部工时规则扣除。任一条件不满足则 MUST NOT 将该批标为执行中，也 MUST NOT 扣除任何一项。已执行中的批 MUST NOT 因后续库存变化回算。MUST NOT 记录被扣原料或衣服来自哪一条历史批。

#### Scenario: Short durability does not consume inputs
- **WHEN** 一条排队批即将执行，但工具总耐久不满足该批目标产出件数
- **THEN** 该批不开工，库存与耐久不变，并按跳过规则处理

#### Scenario: Clothing input spends hours not garments
- **WHEN** 一条执行中的装饰品批按目标产出件数开工，共需 24 小时普通衣服耐久，且账号有一件剩余 240 小时的普通衣服
- **THEN** 该件衣服剩余 216 小时，可交易数量为 0，且不记录这 24 小时来自哪一条批

### Requirement: Work is a capped FIFO queue
采集和制造 MUST 通过一次提交创建一条生产批并携带目标产出件数。人类账号生产批 MUST 按加入顺序排队，最多 1000 条排队批；每账号至多一条执行中批，并在计划结束小时一次性交付全部产出件数。排队批 MUST NOT 预扣料；执行中批 MUST NOT 取消；排队批 MUST 可取消。失败记录最多 100 条。网页端 MUST 允许输入产出件数并受排队上限约束。机器人 MUST NOT 使用用户式 FIFO，但执行中批 MUST 落库。

#### Scenario: Later batch can use earlier output
- **WHEN** 一条批完工入库后，下一条排队批所需原料可由新库存满足
- **THEN** 下一条批可以开工并扣料，而不是在排队时预先失败

#### Scenario: Waiting task can be cancelled
- **WHEN** 玩家取消一条仍为排队状态的批
- **THEN** 该批不再执行，执行中批不受影响

### Requirement: The active control shows only the current submission
当前工作按钮 MUST 高亮，并按真实时间显示**当前执行中批**的倒计时和追加入口；排队中的其他批 MUST NOT 计入该倒计时。预计结束时间 MUST 来自该执行中批的计划结束游戏小时。预计时间 MUST 由服务端按全天每分钟一次的时钟计算，客户端按请求往返中点校准。倒计时到零时 MUST 显示等待服务端结算，MUST NOT 自行交付。超过 10,000 游戏小时、无法表示或旧服务端未提供预计时间时 MUST 显示 `—`。

#### Scenario: Countdown excludes later tasks
- **WHEN** 账号有一条执行中的批，且其后还有多条排队批
- **THEN** 按钮倒计时只覆盖当前执行中批，不含排队批工时

### Requirement: Output stays out of holdings until the batch finishes
执行中批的产出在计划完工前 MUST NOT 计入可交易或可再投入持仓。到达计划完工游戏小时时 MUST 一次性增加该批全部产出件数。生产批 MUST 记录标识、账号、商品、目标产出件数、创建游戏小时、开工游戏小时、计划结束游戏小时与完工游戏小时；排队时开工与计划结束为空，执行中完工游戏小时为空。MUST NOT 另存墙钟时间。

#### Scenario: In-progress output is not spendable
- **WHEN** 一条口粮批已执行中且尚未到达计划结束小时
- **THEN** 口粮持仓不含该批产出件数，且完工游戏小时仍为空

#### Scenario: Completion credits the full output
- **WHEN** 该口粮批到达计划结束游戏小时
- **THEN** 持仓增加该批全部产出件数，并写入完工游戏小时

### Requirement: In-progress work is not a separate persisted job
在产与排队 MUST 只由 `living_batches` 行表达（含状态与队列序）。MUST NOT 在参与者表持久化 Job 快照字段，MUST NOT 使用 `living_work_queue` 作为存档真相源。读取世界或 `GET /living` 时 MUST 由状态为执行中的批与 `living_recipes` 推导当前工单与剩余工时。

#### Scenario: Open batch implies the active job
- **WHEN** 人类玩家有一批 `StartedHour` 已填且尚未完工的工具制造批，并冷启动后读取世界
- **THEN** 内存中当前工单为工具制造，且没有单独的 Job 列从数据库加载

## ADDED Requirements

### Requirement: Queued production batches do not spend inputs
排队状态的生产批 MUST NOT 扣除原料、工费或耐久。

#### Scenario: Queued batch waits without spending
- **WHEN** 玩家已有一条执行中的批，并再提交一条排队批
- **THEN** 排队批不扣料，直到它成为队头且成功进入执行中

### Requirement: Failed head batch tries the next queued batch
当队头排队批因资源不足无法进入执行中时，MUST 将其标为失败/跳过并继续尝试该账号下一条排队批。

#### Scenario: Skip failed head and start the next queued batch
- **WHEN** 账号无执行中批，队头批因粮食不足无法开工，且下一条排队批原料充足
- **THEN** 队头批被标为跳过并记录原因，下一条批进入执行中并一次性扣料

### Requirement: Bot running batch survives restart
机器人的执行中生产批 MUST 持久化在 `living_batches`，重启后 MUST 保持执行中且计划结束小时不变。

#### Scenario: Bot running batch survives restart
- **WHEN** 某机器人在重启前有一条执行中的生产批
- **THEN** 重启后该批仍为执行中，计划结束小时与开工小时不变