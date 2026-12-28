# Proposal

## Why

游戏 API 和管理 API 的宿主日志只出现在进程标准输出。容器重建、`npm run dev:all` 结束后，或终端缓冲被清掉时，启动信息和 `TradingWorker` 结算失败都无法回看。需要用 Serilog 按配置把这些日志写出去，默认同时写到控制台和按日滚动的文件。

## What Changes

- 两个常驻后端引入 Serilog，输出目标只由 Serilog 配置决定。
- 仓库默认配置同时写控制台和文件。文件按本地日期换新文件，保留 180 个按日文件。
- 提供名为 `Null` 的 Serilog 输出。测试把两个后端的 Serilog 输出配成 `Null`，宿主启动后不写日志文件，也不把这些事件打到控制台。
- Compose 仍把程序目录只读挂载，并另挂可写日志目录；Serilog 的文件路径指向该目录。
- 新增能力 `backend-logging`。`deployment` 只补充可写日志卷，不改变端口、镜像或 nginx 转发。

## Capabilities

### New Capabilities

- `backend-logging`: 两个常驻后端用 Serilog 配置决定日志输出。默认是控制台加按日文件并保留 180 天；配置为 `Null` 时不写日志。已配置的连接串、管理口令和口令哈希不进入日志文件。

### Modified Capabilities

- `deployment`: Compose 为游戏容器和管理容器提供可写日志目录，并让 Serilog 的文件路径指向该目录。程序目录仍然只读。

## Impact

- 游戏 API 与管理 API 引用 `Serilog.AspNetCore`，在 `appsettings.json` 写入默认 Serilog 配置。
- `MarketEra.Services` 提供 `Null` 输出，供配置按名称选用。
- 现有 API 测试宿主改为 `Null`。单独的日志测试把文件路径指到临时目录。
- `deploy/compose.yaml` 增加日志卷。`.gitignore` 忽略本地 `logs/`。
- 不改游戏或管理 API 的对外响应。

## 不在范围内

- `MarketEra.Sim`、Vite 前端，以及 `scripts/dev-all.mjs` 自己打印的 `[dev:all]` 行。
- `--hash-admin-password` 仍只把哈希打到标准输出，不经过 Serilog，也不写日志文件。
- 不新增集中式日志采集、远程上报或管理界面里的日志查看页。
- 不改默认日志级别。

## 待确认事项

无。输出方式、按日换文件和 180 天保留已确认。
