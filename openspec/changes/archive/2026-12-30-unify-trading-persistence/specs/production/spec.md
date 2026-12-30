# Spec Delta

## ADDED Requirements

### Requirement: In-progress work is not a separate persisted job
在产状态 MUST 只由未完工 `living_batches`（及排队中的后续批次引用）表示。MUST NOT 在参与者表或 living 运行表持久化 `JobGood`、`JobTarget`、`JobStartedHour` 等 Job 快照字段。读取世界或 `GET /living` 时 MUST 由未完工批次与 `living_recipes` 推导当前工单与剩余工时。

#### Scenario: Open batch implies the active job
- **WHEN** 人类玩家有一批 `StartedHour` 已填且 `FinishedHour` 为空的工具制造批次，并冷启动后读取世界
- **THEN** 内存中当前工单为工具制造，且没有单独的 Job 列从数据库加载

## MODIFIED Requirements

### Requirement: Work is a capped FIFO queue
采集和制造 MUST 可以设置批数，并在工作进行中追加同种或其他任务。任务 MUST 按加入顺序执行，工时依次叠加。每个 **人类** 账号最多等待 1000 个尚未开始的批次，正在执行的一批不计入；空闲时可以一次提交 1001 批。网页端 MUST 允许直接输入批数，并用按钮每次增减 1 批或 10 批；有名额时按钮 MUST 把批数限制在 1 到当前可追加批数之间。多批任务每完成一批 MUST 交付产出。轮到每批时才检查并消耗材料、工费和工具，可以使用前面任务的产出。无法开工时 MUST 跳过该任务剩余批次、告知原因并继续后续任务。空闲时第一批无法开工 MUST 直接返回错误。尚未开始的任务 MUST 可以取消，正在执行的任务 MUST NOT 取消。跳过记录最多保留最近 100 条，并显示被省略的条数。人类玩家的队列与失败记录 MUST 随世界存档保存。机器人队列 MUST NOT 落库，重启后 MUST 为空。

#### Scenario: Later batch can use earlier output
- **WHEN** 队列中前一批产出了下一批所需的原料，且下一批开工时其他条件也满足
- **THEN** 下一批消耗该产出并继续，而不是在排队时预先失败

#### Scenario: Waiting task can be cancelled
- **WHEN** 玩家取消一个尚未开始的排队任务
- **THEN** 该任务不再执行，正在执行的一批不受影响