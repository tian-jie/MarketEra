# 交易版后端架构

本文记录交易版使用的 PostgreSQL 关系表架构。运行配置、升级和回滚步骤见[交易版参考](../trading.md#postgresql-关系表与升级)。

## 进程与持久化边界

`MarketEra.Api` 提供 HTTP 和 WebSocket，运行内存中的交易引擎并推进世界时钟。PostgreSQL 是持久化存储，不负责撮合。每次持久化只增量写入有变更的行，同一次更新原子提交。恢复引擎时根据活动订单的未成交数量和累计成交额重建冻结资金与冻结商品数量。每个交易世界仍只允许一个活跃 API 实例；数据库不提供多实例协调。密码只保存哈希；会话令牌和行情 `revision` 不持久化。

## PostgreSQL 关系表

| 数据 | 表 |
|---|---|
| 世界状态 | `trading_worlds` |
| 账号、玩家、机器人 | `trading_accounts`、`trading_players`、`trading_bots` |
| 玩家和机器人持仓 | `trading_player_holdings`、`trading_bot_holdings` |
| 成交和订单 | `trading_fills`、`trading_orders` |
| 市场和价格历史 | `trading_markets`、`trading_price_history` |
| 分时点和日 K 线 | `trading_intraday_points`、`trading_daily_candles` |

PostgreSQL 模式先应用 EF Core 迁移，再在关系世界不存在时查找并原子导入旧 `world_snapshots` 表的 `Id=2` 交易行。已有关系世界时不再导入；全新库不创建旧表。`Id=1` 是已退役的店铺行，不读取、不修改；`Id=2` 保留原样，仅作只读历史备份，后续不更新。待导入的旧数据无效时启动失败，不回退到文件模式或新世界。

本地 JSON 文件模式不变，Docker 镜像仍默认使用文件模式，不会自动把文件导入 PostgreSQL。真实 PostgreSQL 集成测试通过 `MARKETERA_TEST_POSTGRES` 提供测试库连接串显式启用；测试角色须能创建和删除隔离的 schema。
