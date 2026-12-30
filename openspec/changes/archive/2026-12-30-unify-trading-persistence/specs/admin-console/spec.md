# Spec Delta

## REMOVED Requirements

### Requirement: Bot history uses recorded hours
**Reason**: 机器人每日工时不再写入 `trading_bot_work_days`，无法提供按日分页的持久化历史。  
**Migration**: 管理端移除「机器人历史」堆叠图与按日工时表，或改为说明「自本版本起不提供历史落库」。

### Requirement: Bot chart tooltip matches the bars
**Reason**: 与上条相同，图表数据源已删除。  
**Migration**: 同「机器人历史」页面一并移除或替换为现况只读说明。

## MODIFIED Requirements

### Requirement: Admin UI routes and packaging
管理站 MUST 位于 `client/adminui`，使用 Vue 3、TDesign 和 `/admin/` History 路由。至少 MUST 提供会话、防伪、登录登出、规则读取与单记录编辑、城市和机器人现况（不含基于数据库的机器人历史分页）。`npm run dev:all` MUST 同时启动游戏 API、管理 API、游戏 Vue 和管理 Vue。游戏页面默认是 `http://127.0.0.1:5173`，管理页面默认是 `http://127.0.0.1:5174/admin/`，管理 API 默认是 `http://127.0.0.1:5444`。管理 Vite MUST 只代理 `/admin/api`，并且 MUST 为该上游设置 `X-Forwarded-Proto: https`。仓库 MUST NOT 再提供单独的 `dev:admin` 命令。

#### Scenario: Dev-all opens the game and admin
- **WHEN** 从仓库根目录运行 `npm run dev:all`
- **THEN** `http://127.0.0.1:5173` 提供游戏站，`http://127.0.0.1:5174/admin/` 提供管理站，游戏 API 与管理 API 同时在运行

#### Scenario: Dev admin passes operator username
- **WHEN** 从仓库根目录运行 `npm run dev:all` 且进程环境未设置 `Admin__Username`
- **THEN** 管理 API 子进程 MUST 收到 `Admin__Username`，取值顺序为进程环境、仓库根目录 `.env` 同名字段，否则默认为 `local-operator`

#### Scenario: Dev admin reads the password from the env file
- **WHEN** 从仓库根目录运行 `npm run dev:all`，进程环境没有 `Admin__Password`，且 `.env` 中 `Admin__Password` 或 `Admin_Password` 至少有 12 个字符
- **THEN** 管理 API 只在本进程内使用该密码的哈希，终端不出现密码提示，也不打印明文