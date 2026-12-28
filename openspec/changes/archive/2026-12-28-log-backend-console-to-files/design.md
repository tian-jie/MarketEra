# Design

## Context

游戏 API 和管理 API 现在用 ASP.NET Core 默认控制台日志。`deploy/compose.yaml` 把发布目录只读挂到 `/app`，相对路径 `logs/` 写不进去。两个项目都引用 `MarketEra.Services`。行为要求见 `specs/backend-logging/spec.md` 和 `specs/deployment/spec.md`。

## Goals / Non-Goals

**Goals:**

- 用 Serilog 从配置读取输出。默认配置是控制台加文件，文件按日本地日期滚动，`retainedFileCountLimit` 为 180。
- 增加配置名 `Null` 的输出。现有测试宿主把默认的两个输出都改成 `Null`，这样不会在 `bin/` 里留下日志。
- 文件文本里掩掉已配置的连接串、管理口令和口令哈希。哈希命令在 Serilog 启动前返回。

**Non-Goals:**

- 不重定向 `Console.Out`。`--hash-admin-password` 仍用 `Console.WriteLine`。
- 不改 `MinimumLevel`。Serilog 默认沿用现在的 Information，并把 `Microsoft.AspNetCore` 保持在 Warning。
- 不给模拟器或 `dev:all` 包装脚本加 Serilog。

## Decisions

1. **用 `Serilog.AspNetCore`，由配置选择 sink。** 两个 `Program` 在 `Build()` 前调用 `UseSerilog((context, configuration) => configuration.ReadFrom.Configuration(context.Configuration))`，并关闭写回框架自带提供者，避免控制台打两遍。输出以 `appsettings.json` 的 `Serilog:WriteTo` 为准。

2. **默认配置。** 游戏 API：
   - Console
   - File，`path` 为 `logs/game-api-.log`，`rollingInterval` 为 `Day`，`retainedFileCountLimit` 为 180
   管理 API 使用 `logs/admin-api-.log`，其余相同。`Day` 配合带 `-` 的路径会生成 `game-api-yyyyMMdd.log` 这种按日文件，份数上限 180 就是保留 180 天。

3. **`Null` 是一个无操作 sink。** 在 `MarketEra.Services` 增加 `LoggerSinkConfiguration.Null`。Serilog 配置里的 `"Name": "Null"` 会选到它。它不打开文件，也不写控制台。测试不使用单独的“关闭日志”代码分支。

4. **测试覆盖默认的两个 sink。** `AddInMemoryCollection` 不能删掉 `appsettings.json` 里已有的数组项。每个启动宿主的测试工厂把 `Serilog:WriteTo:0:Name` 和 `Serilog:WriteTo:1:Name` 都设为 `Null`，并让 `Serilog:Using` 能扫到 `MarketEra.Services`。专门验证落盘的测试改用临时目录里的 File 配置，不用这组 `Null`。

5. **只在文件格式里掩码。** File sink 使用一个只替换已配置连接串、`Admin:Password` 和 `Admin:PasswordHash` 的 formatter，替换结果是 `[redacted]`。Console sink 不经过它。连接串取 `ConnectionStrings:Postgres` 和 `PostgresConfiguration.GetConnectionString` 的结果。

6. **Compose 把文件写到 `/app` 之外。** 只读程序目录保持不变。另挂 `../logs/game-api:/logs` 和 `../logs/admin-api:/logs`。用环境变量把 File 那一项的 `path` 改成 `/logs/game-api-.log` 和 `/logs/admin-api-.log`，也就是 `Serilog__WriteTo__1__Args__path`。默认配置里 File 必须保持在 `WriteTo` 的第二项。仓库根 `.gitignore` 增加 `/logs/`。Dockerfile 不改；镜像里没有只读挂载时仍写内容根下的 `logs/`。

## Risks / Trade-offs

- [Compose 用 `WriteTo` 下标 1 覆盖文件路径] → 默认配置把 File 固定为第二项；调整顺序时要同时改 Compose。
- [测试只覆盖前两个 sink] → 默认配置只有这两项。再增加 sink 时，测试工厂要多盖一项，否则会按默认文件路径写到输出目录。
- [异常文本里出现未列入配置的秘密] → 只掩码上述已配置的值。

## Migration Plan

部署时先建 `logs/game-api` 和 `logs/admin-api`，再更新 Compose 并重启两个容器。回滚时去掉日志卷和 `Serilog__WriteTo__1__Args__path`。不需要数据迁移。

## Open Questions

无。
