# backend-logging Specification

## Purpose

游戏 API 和管理 API 用 Serilog 配置决定日志写到哪里。默认同时留下控制台和按日文件，测试则把输出配成 Null，从而不写日志。

## Requirements

### Requirement: Serilog configuration selects the outputs
游戏 API 和管理 API 在宿主运行期间 MUST 按 Serilog 配置写出日志。仓库默认配置 MUST 同时包含控制台输出和文件输出。模拟器和 `dev:all` 包装脚本 MUST NOT 使用这套配置。

#### Scenario: Default configuration writes both outputs
- **WHEN** 游戏 API 或管理 API 以仓库默认 Serilog 配置启动并写出一条日志
- **THEN** 该事件同时出现在控制台和该进程的日志文件中

### Requirement: Default files roll daily and keep 180 days
默认文件输出 MUST 按本地日期换新文件，并 MUST 保留 180 个按日文件。更早的同名滚动文件 MUST 被删除。游戏进程和管理进程 MUST 使用不同的文件名前缀。

#### Scenario: A new local day starts a new file
- **WHEN** 同一宿主在连续的两个本地日期各写至少一条日志，且使用默认文件配置
- **THEN** 这两个日期对应两个文件，当天的事件只在当天的文件中

#### Scenario: The 181st daily file drops the oldest
- **WHEN** 默认文件配置下，该进程已经留下 180 个按日文件，并且又到了新的本地日期写入
- **THEN** 最新的 180 个按日文件仍在，更早的那个文件被删除

### Requirement: Null output writes nothing
Serilog 配置的输出为 `Null` 时，宿主 MUST NOT 创建或追加日志文件，也 MUST NOT 把这些日志事件写到控制台。

#### Scenario: Test configuration stays silent
- **WHEN** 游戏 API 或管理 API 的 Serilog 输出被配置为 `Null` 并写出一条日志
- **THEN** 不创建日志文件，控制台也没有这条事件

### Requirement: Configured secrets are omitted from the file
日志文件 MUST NOT 包含已配置的 PostgreSQL 连接串、管理口令或管理口令哈希。这些值若出现在即将写入文件的文本中，文件中的对应文本 MUST 改为固定掩码 `[redacted]`。`--hash-admin-password` MUST 只把哈希写到标准输出，且 MUST NOT 为此创建或追加日志文件。

#### Scenario: Connection string is masked in the file
- **WHEN** 一条日志事件的文本包含已配置的 PostgreSQL 连接串，且文件输出已启用
- **THEN** 日志文件中的对应文本是 `[redacted]`

#### Scenario: Password hash command stays on stdout
- **WHEN** 管理进程以 `--hash-admin-password` 运行
- **THEN** 哈希只出现在标准输出，且该次运行不创建、不追加日志文件