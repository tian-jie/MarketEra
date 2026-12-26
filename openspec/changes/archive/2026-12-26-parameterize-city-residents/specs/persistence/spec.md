# Spec Delta

## MODIFIED Requirements

### Requirement: PostgreSQL is the only store
本地运行和 Docker MUST 只使用 PostgreSQL，MUST NOT 使用文件模式。启动 MUST 按 EF Core 模型建表，MUST NOT 使用迁移机制或写迁移历史。空存储 MUST 写入默认行情、160 个经营机器人、零余额城市买家、默认商品目录和配方。交易引擎可以在内存运行，持久化 MUST 按变更行增量写入并原子提交。恢复时 MUST 按活动订单的未成交数量和累计成交额重建冻结资金与冻结商品。账号 MUST 保存密码哈希。有成功认证时 MUST 保存该次墙钟时间，没有认证记录时该时间 MUST 为空。账号 MUST NOT 保存明文密码。每个交易世界 MUST 只由一个活跃 API 实例管理。

#### Scenario: Two API instances are not a supported world
- **WHEN** 两个游戏 API 进程使用同一个交易世界数据库
- **THEN** 这种部署不符合规格，世界不保证可同时写入

## ADDED Requirements

### Requirement: Population mix survives a restart
机器人目标数量、居民比率、本轮锁定居民数和每台机器人是否休眠 MUST 随世界保存。重启后 MUST 恢复这些值，MUST NOT 删除休眠机器人或重新发放启动资金。旧档没有这些字段时，机器人目标数量 MUST 视为 160，居民比率 MUST 视为 1，已有机器人 MUST 视为在岗，本轮居民数 MUST 沿用存档中的居民数；存档也没有居民数时视为 160。账号没有认证时间时 MUST 视为没有登录记录。已有库 MUST 只新增可空的认证时间列，MUST NOT 重写账号或清空世界。

#### Scenario: Restart keeps a dormant bot
- **WHEN** 管理员把机器人数量降到 80 并保存，然后 API 重启
- **THEN** 目标仍是 80，编号 80 及以上继续休眠，资金和库存与重启前相同

#### Scenario: An old account has no login time
- **WHEN** 升级前已存在的账号没有认证时间，且 API 启动
- **THEN** 该账号不计入活跃玩家，密码哈希保持不变
