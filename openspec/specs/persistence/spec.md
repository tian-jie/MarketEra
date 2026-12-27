# persistence Specification

## Purpose

游戏 API 用 PostgreSQL 关系表保存唯一世界。清档只能来自显式维护命令，普通启动不得清空存档。

## Requirements

### Requirement: PostgreSQL is the only store
本地运行和 Docker MUST 只使用 PostgreSQL，MUST NOT 使用文件模式。启动 MUST 按 EF Core 模型建表，MUST NOT 使用迁移机制或写迁移历史。空存储 MUST 写入默认行情、160 个经营机器人、零余额城市买家、默认商品目录和配方。交易引擎可以在内存运行，持久化 MUST 按变更行增量写入并原子提交。恢复时 MUST 按活动订单的未成交数量和累计成交额重建冻结资金与冻结商品。账号 MUST 保存密码哈希。有成功认证时 MUST 保存该次墙钟时间，没有认证记录时该时间 MUST 为空。账号 MUST NOT 保存明文密码。每个交易世界 MUST 只由一个活跃 API 实例管理。

#### Scenario: Two API instances are not a supported world
- **WHEN** 两个游戏 API 进程使用同一个交易世界数据库
- **THEN** 这种部署不符合规格，世界不保证可同时写入

### Requirement: Configuration resolves to one database
配置优先级 MUST 为：进程环境变量覆盖 `.env` 同名字段，完整的 `ConnectionStrings__Postgres` 再优先于分散的 `POSTGRES_HOST`、`POSTGRES_PORT`、`POSTGRES_DATABASE`、`POSTGRES_USER`、`POSTGRES_PASSWORD`。仓库示例主机为 `192.168.31.250:5432`，数据库名 `marketera`。真实凭据 MUST NOT 提交。数据库角色 MUST 拥有建表 DDL 和读写数据权限。

#### Scenario: Full connection string wins
- **WHEN** 进程同时设置 `ConnectionStrings__Postgres` 和 `POSTGRES_HOST`
- **THEN** 游戏 API 使用完整连接串，而不是分散字段

### Requirement: Trading rows use the named tables
世界状态 MUST 在 `trading_worlds`，经营运行状态在同一行的 `LivingState`。账号、玩家、机器人和双方持仓 MUST 分别使用 `trading_accounts`、`trading_players`、`trading_bots`、`trading_player_holdings`、`trading_bot_holdings`。成交和订单 MUST 使用 `trading_fills`、`trading_orders`。市场与价格历史 MUST 使用 `trading_markets`、`trading_price_history`、`trading_intraday_points`、`trading_daily_candles`。

#### Scenario: Fills and orders stay on their tables
- **WHEN** 一笔成交被持久化
- **THEN** 成交写入 `trading_fills`，对应订单写入 `trading_orders`

### Requirement: Living rules stay out of the snapshot
机器人每日工时 MUST 使用 `trading_bot_work_days`。城市日末流水 MUST 使用 `trading_city_warehouse_days`。目录和配方 MUST 使用 `living_settings`、`living_catalog`、`living_recipes`、`living_recipe_inputs`。`living_recipes.ToolHours` MUST 是可空的每批工具耐久小时；已有库只新增可空列，MUST NOT 重写旧配方。住房相关表只为兼容保留，新世界 MUST NOT 写入房源。

#### Scenario: New world has no housing stock
- **WHEN** 空存储完成初始化
- **THEN** 世界没有房源记录，住房兼容表不被当作可交易库存

### Requirement: History rows follow a successful commit
成功推进世界时 MUST 把刚结束的一小时工单和空闲计入 `trading_bot_work_days`，并在进入 00:00 后把刚结束游戏日的城市日末记录写入 `trading_city_warehouse_days`。失败回滚、未推进或普通重启 MUST NOT 追加这些记录。旧库 MUST 创建空历史表或可空流水列，MUST NOT 回填。

#### Scenario: Failed tick leaves history unchanged
- **WHEN** 一次世界推进在提交前回滚
- **THEN** 该小时没有新增机器人历史或城市日末流水

### Requirement: Reset is an explicit maintenance command
清档 MUST 只通过显式一次性维护操作执行，且必须先停止使用该存储的服务。普通启动或重启 MUST NOT 清档。命令 MUST 要求 `Living__ResetConfirmation=DELETE-MARKETERA-DATA`，并执行 `dotnet run --project src/MarketEra.Api --no-launch-profile -- --reset-living-world`。命令 MUST 只清档、不启动 API。PostgreSQL 清档 MUST 在事务内清空本项目 21 张表，并删除旧 `world_snapshots` 中 `Id=1` 和 `Id=2`，MUST NOT 使用 `CASCADE`，也 MUST NOT 清除其他应用的表或行。外部表依赖导致失败时 MUST 保持失败。带旧 EF 迁移历史的 schema MUST NOT 支持清档。成功后 MUST 移除确认变量；之后的正常启动只建立或恢复经营世界。

#### Scenario: Startup does not delete the save
- **WHEN** 操作者重启 API，且没有执行带确认变量的清档命令
- **THEN** 已有经营存档被恢复，表数据没有被清空

### Requirement: Tests opt into a real database
`dotnet test MarketEra.sln` MUST 覆盖撮合、生产、资产、API 恢复、后台权限和文件清档路径。真实 PostgreSQL 集成测试 MUST 只在设置 `MARKETERA_TEST_POSTGRES` 后运行，并 MUST 使用能创建和删除隔离 schema 的非生产库。未设置时这些集成测试 MUST 跳过。活跃网页客户端测试 MUST 在 `client/webui` 运行 `npm test`。暂停的 Cocos 脚本回归 MUST 在 `client/minigame` 运行 `npm test`，且不需要数据库或微信凭据。

#### Scenario: Unset test database skips Postgres
- **WHEN** 环境中没有 `MARKETERA_TEST_POSTGRES` 并运行解决方案测试
- **THEN** 真实 PostgreSQL 集成测试被跳过，不连接生产库

### Requirement: Population mix survives a restart
机器人目标数量、居民比率、本轮锁定居民数和每台机器人是否休眠 MUST 随世界保存。重启后 MUST 恢复这些值，MUST NOT 删除休眠机器人或重新发放启动资金。旧档没有这些字段时，机器人目标数量 MUST 视为 160，居民比率 MUST 视为 1，已有机器人 MUST 视为在岗，本轮居民数 MUST 沿用存档中的居民数；存档也没有居民数时视为 160。账号没有认证时间时 MUST 视为没有登录记录。已有库 MUST 只新增可空的认证时间列，MUST NOT 重写账号或清空世界。

#### Scenario: Restart keeps a dormant bot
- **WHEN** 管理员把机器人数量降到 80 并保存，然后 API 重启
- **THEN** 目标仍是 80，编号 80 及以上继续休眠，资金和库存与重启前相同

#### Scenario: An old account has no login time
- **WHEN** 升级前已存在的账号没有认证时间，且 API 启动
- **THEN** 该账号不计入活跃玩家，密码哈希保持不变

### Requirement: City stock adjustments commit with the world
成功的城市库存命令 MUST 把每件商品的留痕插入 `trading_city_stock_adjustments`，并与该次世界保存使用同一次提交。失败、回滚和普通重启 MUST NOT 追加留痕。已有库 MUST 只创建空的留痕表，MUST NOT 回填旧的库存修改。

#### Scenario: A rejected save writes no adjustment
- **WHEN** 一次带留痕的世界保存在提交前回滚
- **THEN** 库存修改记录没有新增，已提交的世界状态保持不变
