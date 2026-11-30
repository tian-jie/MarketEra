# Phase 1 后端

- 状态：已实现。未配置数据库时世界在进程内存里。配置了 PostgreSQL 连接串后按快照保存。测试用 SQLite 内存库验证同一套模型。
- 日期：2026-11-28

经济结算仍只在 `MarketEra.Economy`。API 负责身份、店铺、商会留言和把世界快照存下去。

## 进程

- `MarketEra.Api`：HTTP。
- 世界时钟由 `BackgroundService` 推进。`World:AutoAdvanceSeconds` 为 0 时不自动推进，测试和本地按钮走 `POST /world/advance`。大于 0 时每个周期推进 1 tick，日结规则不变。
- 正式环境数据库连接串是 PostgreSQL（`ConnectionStrings:Postgres`）。没有连接串时进程内保存世界，方便现有测试。
- 有 PostgreSQL 时，每次成功的动作和每次 `Advance` 之后把世界快照写入一张表。启动时若表里有快照就恢复。
- 测试用 SQLite 内存库跑同一 `DbContext`，证明保存后能读回。不在测试里启动 PostgreSQL。
- Redis 连接串 `ConnectionStrings:Redis` 有值时，行情读缓存、写市场后失效。没有或连不上时用进程内缓存。Redis 不是账本。

## 快照里必须有的状态

玩家现金、库存、能力、银行贷款、商会贷款、分期额、困境、信誉、挂单、商会池、NPC 基准价、tick、账本期初与累计铸币销毁、店铺资料、商会成员和留言。

## 不做

消息队列、微信虚拟支付、地图同步。
