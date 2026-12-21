# 交易版后端架构

本文记录交易版使用的 PostgreSQL 关系表架构。运行配置、升级和回滚步骤见[交易版参考](../trading.md#postgresql-关系表与升级)。

## 进程与持久化边界

`MarketEra.Api` 提供 HTTP 和 WebSocket，运行内存中的交易引擎并推进世界时钟。PostgreSQL 是持久化存储，不负责撮合。每次持久化只增量写入有变更的行，同一次更新原子提交。恢复引擎时根据活动订单的未成交数量和累计成交额重建冻结资金与冻结商品数量。每个交易世界仍只允许一个活跃 API 实例；数据库不提供多实例协调。密码只保存哈希；会话令牌和行情 `revision` 不持久化。

## PostgreSQL 关系表

| 数据 | 表 |
|---|---|
| 世界状态 | `trading_worlds`；新版经营配置、工单、批次和房产快照保存在同一行的 `LivingState`，与其余交易变化同事务提交 |
| 账号、玩家、机器人 | `trading_accounts`、`trading_players`、`trading_bots` |
| 机器人每日工时 | `trading_bot_work_days`（已记录游戏小时、空闲机器人工时、按商品汇总的机器人工时） |
| 玩家和机器人持仓 | `trading_player_holdings`、`trading_bot_holdings` |
| 成交和订单 | `trading_fills`、`trading_orders` |
| 市场和价格历史 | `trading_markets`、`trading_price_history` |
| 分时点和日 K 线 | `trading_intraday_points`、`trading_daily_candles` |

启动时按 EF Core 模型一次性建表，不使用迁移机制，也不写迁移历史。数据库中尚无交易世界时只初始化经营世界：默认行情、经营机器人、城市买家、商品目录与配方。不读取、不导入 `world_snapshots` 旧表；带 `__EFMigrationsHistory` 的旧 schema 或不含经营状态的交易存档会使启动失败，不会被自动重建或转换。

世界只保存在 PostgreSQL 关系表中，本地 JSON 文件模式与 `--import-living-file` 已删除。[新版切换和清档](../living.md#切换清档)是单独维护操作。真实 PostgreSQL 集成测试通过 `MARKETERA_TEST_POSTGRES` 提供测试库连接串显式启用；测试角色须能创建和删除隔离的 schema。
