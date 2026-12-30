# Tasks

## 1. 规格与 schema

- [ ] 1.1 扩展 `living_batches` 实体与 `CREATE TABLE`/`ALTER`（`Status`、`QueuePosition`、`OutputQuantity`、`PlannedEndHour` 等）并更新 `docs/database-schema.md`；通过 `WorldDatabase.EnsureSchemaAsync` 启动不报错的冒烟验证
- [x] 1.2 停止读写 `living_work_queue`；**不做**历史数据迁移（运营清档重启）；`docs/database-schema.md` 已标明废弃表与 `living_batches` 新列

## 2. 领域：下单与开工

- [ ] 2.1 实现 `TryStartBatch`（按 `OutputQuantity` 缩放 `JobRejection`、扣 holders/cash/assets、行→`running` 并写入时间）并替换 `EnqueueWork`/`StartLivingJob` 循环；`LivingEconomyTests` 覆盖「queued 不扣、running 一次扣齐、2 件口粮扣 10G/24 粮/4 农具耐久」
- [ ] 2.2 实现队头失败→`failed` 并尝试下一条排队批；`LivingEconomyTests` 覆盖「队头缺料、下一条成功开工」
- [ ] 2.3 `produce`/`craft` 每次只 INSERT 一条批；`quantity` 非 `recipe.Quantity` 整数倍时返回 `invalid_input`；`LivingApiTests` 覆盖「一次 action 一条批」

## 3. 整点与持久化

- [ ] 3.1 `AdvanceHour` 内 set-based 完工入库 + per-player 队头链调用 `TryStartBatch`；`LivingEconomyTests` 覆盖多玩家整点完工与链式开工
- [ ] 3.2 人类与机器人 `running` 批写入 `living_batches`；`TradingPersistenceTests` 覆盖机器人执行中批重启后仍 `running`
- [ ] 3.3 移除 `ActiveWork`/队列表的捕获与恢复；`LivingApiTests`「Active job follows running batch」与 persistence reload 通过

## 4. 机器人与 API/客户端

- [ ] 4.1 `StartBotBatch` 改为只创建/维护 `running` 行；`LivingEconomyTests` 或现有 bot 测试覆盖信号不中断 persisted running 批
- [ ] 4.2 `GET /living` 与 actions 响应改为生产批列表，去掉 `activeWork`/`remainingBatches` 队列表；更新 Web UI / minigame 映射与 `client/webui/tests`、`client/minigame/living.test.mjs`
- [ ] 4.3 `openspec validate --change db-driven-production-batches --strict` 与 `dotnet test MarketEra.sln`、`client/webui` 的 `npm test` 针对性用例通过

## Workflow follow-up

- 评审通过后运行 openspec archive 同步主规格。
- 可选：DROP `living_work_queue` 表（在迁移确认无回滚需求后）。