# Tasks

## 1. Serilog 默认输出

- [x] 1.1 给两个后端加上 `Serilog.AspNetCore`，在构建宿主前 `UseSerilog` 并 `ReadFrom.Configuration`。默认 `appsettings.json` 含 Console 和 File：`logs/game-api-.log`、`logs/admin-api-.log`，`rollingInterval` 为 `Day`，`retainedFileCountLimit` 为 180。验证：用临时内容根和默认配置启动两个宿主并各写一条日志，控制台和当天的日志文件都有该事件。
- [x] 1.2 在 `MarketEra.Services` 提供配置名 `Null` 的无操作 sink。验证：Serilog 配置只含 `Null` 时写一条日志，不创建日志文件，控制台也没有这条事件。
- [x] 1.3 File 格式把已配置的 PostgreSQL 连接串、`Admin:Password` 和 `Admin:PasswordHash` 换成 `[redacted]`。验证：启用文件输出时，包含连接串的事件在文件中是 `[redacted]`。
- [x] 1.4 用可控时钟或直接准备 180 个旧的按日文件，验证新的一天写入后只留下最新 180 个，更早的同前缀文件被删除，且当天事件不写入另一天的文件。
- [x] 1.5 把 `backend-logging` delta 同步到 `openspec/specs/backend-logging/spec.md`。验证：`openspec validate log-backend-console-to-files --strict --type change` 通过，主规格含默认双输出、180 天和 `Null`。

## 2. 测试宿主与哈希命令

- [x] 2.1 每个会启动游戏 API 或管理 API 宿主的测试工厂都把默认的两个 `Serilog:WriteTo` 名称设为 `Null`，并让配置能找到 `Null`。验证：现有 API 测试结束后，测试输出目录里没有 `game-api-*.log` 或 `admin-api-*.log`。
- [x] 2.2 保持 `--hash-admin-password` 在 `UseSerilog` 之前返回。验证：在临时内容根上调用该命令时不创建、不追加日志文件，哈希仍只经标准输出路径产生。
- [x] 2.3 在 `.gitignore` 忽略仓库根 `/logs/`。验证：`git status` 不把该目录下的日志文件列为未跟踪文件。

## 3. Compose 可写日志卷

- [x] 3.1 为游戏容器挂载 `../logs/game-api:/logs`，为管理容器挂载 `../logs/admin-api:/logs`，并把 File sink 的路径设为 `/logs/game-api-.log` 和 `/logs/admin-api-.log`。`artifacts/*:/app` 保持只读，端口映射不变。验证：对照 `deploy/compose.yaml`，两个服务都有可写 `/logs`，程序目录仍是 `:ro`。
- [x] 3.2 把 `deployment` delta 同步到 `openspec/specs/deployment/spec.md`。验证：主规格中的 Compose 要求包含可写日志目录和 Serilog 文件路径，且原有「5101 不映射」场景仍在。

## Workflow follow-up

- 实现完成并经确认后，再归档变更 `log-backend-console-to-files`。
