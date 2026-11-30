# 0002 · 技术栈

- 状态：生效。运行时版本以 [0004](0004-dotnet-10.md) 为准
- 日期：2026-11-28

## 背景

Phase 0 要验证 faucet / sink、价格和三类风险。Phase 1 是 API 驱动的异步经营，权威结算在服务端。可行性报告里的 Python 方案不采用；后端定为 .NET。

## 决策

| 层级 | 选择 |
|---|---|
| 运行时 | .NET 8，已由 [0004](0004-dotnet-10.md) 改为 .NET 10 |
| HTTP API | ASP.NET Core |
| 领域与模拟 | C# 类库。Phase 0 控制台模拟与 Phase 1 服务器引用同一套整数公式 |
| 持久化 | PostgreSQL，访问用 EF Core（Npgsql） |
| 缓存与行情热读 | Redis |
| 结算进程 | 独立 Worker，`BackgroundService` 按 tick 批处理 |
| 测试 | xUnit |
| 货币 | `long`，单位为分。1 金币 = 100 分。乘除溢出使用 `Int128` 中间值 |

Phase 1 之前不引入消息队列。到期的租金、利息、风险和市场漂移以 PostgreSQL 中的世界时钟为准，由 Worker 领取并结算。Redis 不作为账本。

## 后果

- 主货币禁止使用 `float` 和 `double`。
- 撮合、税、风险和贷款利息只有一份实现，模拟器先行，服务器复用。
- 行情可以缓存，玩家余额、库存和订单成交以 PostgreSQL 事务为准。
- 需要可观测的重试队列或运营看板时，另写决策记录再引入任务框架。
