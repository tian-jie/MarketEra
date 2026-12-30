# Tasks

## 1. Schema 与数据模型

- [x] 1.1 在 `WorldDbContext` / row 类型中合并 `trading_players`（`IsBot`、类型、休眠）与 `trading_holders`，移除 `trading_bots`、双持仓表、`living_actors`、`living_quote_streaks`、`trading_bot_work_days`；行情表去掉 `Occurrence` 并调整分时主键——验证：`dotnet build MarketEra.sln` 通过
- [x] 1.2 更新 `WorldDatabase.EnsureSchemaAsync` 与 `LivingWorldReset` 表清单；旧 schema 启动给出清档提示——验证：`PostgresSchema` 或集成测试反映新表名
- [x] 1.3 删除或弃用 `--migrate-living-runtime` / `--migrate-living-batches` 入口——验证：帮助文本与测试中不再要求旧迁移命令

## 2. 加载与世界种子

- [x] 2.1 `TradingPersistence.LoadAsync` 从 `trading_players` + `trading_holders` 构建机器人与人类账户；订单仅 `PlayerId`——验证：`TradingPersistenceTests` 更新并通过
- [x] 2.2 空库种子写入 160 个 `IsBot` 参与者行及持仓——验证：`TradingWorldTests` 或 API 测试冷启动机器人数为 160

## 3. 经济与保存路径

- [x] 3.1 机器人成交跳过 `living_batches` 写入；人类仍双批次——验证：`LivingEconomyTests` / `TradingWorldTests` 覆盖人机成交
- [x] 3.2 `SaveAsync` 跳过 bot living 同步；人类 living 仅脏账号增量；去掉 `BotWorkDays.RecordHourAsync`——验证：带 Postgres 的保存测试或基准测试语句数显著下降
- [x] 3.3 从 `living_batches` + 配方推导 `CurrentJob`（加载与 `GET /living`）——验证：`LivingApiTests` 新场景「Active job follows the open batch」
- [x] 3.4 行情保存同键合并 turnover/价——验证：`TradingPersistenceTests` 或 Economy 测试同一小时两次更新一行

## 4. API 与管理端

- [x] 4.1 调整管理 API：移除依赖 `trading_bot_work_days` 的历史接口；现况可读内存或简化字段——验证：`AdminApiTests` 更新
- [x] 4.2 Admin UI 移除或替换「机器人历史」页——验证：手动或前端测试路由列表不再依赖历史 API

## 5. 规格与文档同步

- [ ] 5.1 实现完成后将本 change 的 delta 归档进 `openspec/specs/*`——验证：`openspec validate --change unify-trading-persistence` 与 archive 流程
- [x] 5.2 更新 `docs/database-schema.md` 与统一表结构一致——验证：文档列出的表与 `WorldDbContext` 一致
- [x] 5.3 运行 `dotnet test MarketEra.sln`（及 `MARKETERA_TEST_POSTGRES` 集成）——验证：全绿或既有 skip 策略不变

## Workflow follow-up

- 交付前对生产库执行清档说明（`DELETE-MARKETERA-DATA`），不与旧 32 表布局并存。