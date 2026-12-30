# deployment Specification

## Purpose

游戏进程和管理进程可以分开构建和容器化，并由同一公网入口按路径转发。内部管理端口不得对公网开放，静态前端由发布参数选择。

## Requirements

### Requirement: Publish selects the static frontend
`npm run publish:backends` 或 `sh scripts/publish-backend.sh` MUST 生成 `artifacts/game-api/` 和 `artifacts/admin-api/`。默认和 `--webui` MUST 构建活跃 Vue 游戏并放入游戏 `wwwroot`，同时发布 Vue 管理站。`--cocos` MUST 复用已有 `web-build`。`--api-only` MUST NOT 打包静态前端，管理端因此保留 C# 兼容页。没有 Web 根目录时游戏 API MUST NOT 注册静态文件中间件。直接 `docker build` MUST NOT 代替 Cocos CLI 生成 Web 产物；缺少 `web-build/index.html` 时游戏镜像 MUST NOT 生成。

#### Scenario: Api-only publish has no Vue assets
- **WHEN** 发布命令使用 `--api-only`
- **THEN** 游戏和管理产物都不包含 Vue 静态资源，管理端使用 C# 兼容页

### Requirement: Compose keeps the internal port private
`npm run docker:game` 与 `npm run docker:admin` MUST 分别构建游戏镜像和管理镜像。`MARKETERA_GAME_POSTGRES` MUST 是游戏容器可访问的 PostgreSQL 连接串。管理容器 MUST 配置 `Admin__Username`、`Admin__PasswordHash` 和 `Admin__TrustedProxy`。`npm run deploy:compose` MUST 启动双容器。Compose MUST 只把游戏端口 5000 和管理端口 5444 映射到宿主机回环地址，游戏内部 5101 MUST 留在容器网络。Compose MUST NOT 生成 TLS 证书。Compose MUST 为游戏容器和管理容器各挂载一个可写日志目录，并把 Serilog 文件路径指到该目录。应用程序目录 MUST 仍然只读。

#### Scenario: Internal admin port is not published
- **WHEN** 使用仓库 Compose 部署
- **THEN** 宿主机没有游戏内部 5101 的公网或宿主机端口映射

#### Scenario: Log directory is writable
- **WHEN** 使用仓库 Compose 部署
- **THEN** 游戏容器和管理容器都能在各自的日志目录中创建日志文件，且挂载的应用程序目录保持只读

### Requirement: Public nginx splits by path
生产同机 nginx MUST 使用 `deploy/nginx.marketera.conf` 作为唯一公开 HTTPS 入口。`/admin` MUST 转到 `127.0.0.1:5444`。`/api/` MUST 去前缀转发游戏 HTTP 和 WebSocket，其余游戏路径 MUST 转到 `127.0.0.1:5000`。该配置 MUST NOT 代理 `/internal/admin/` 或 5101。生产 MUST NOT 把管理容器的 8081 或游戏内部 5101 映射到公网。

#### Scenario: Admin path stays on the admin upstream
- **WHEN** 公网请求访问 `/admin`
- **THEN** nginx 把它转到本机 5444，而不转发到游戏内部 5101

### Requirement: Cocos release image remains available
原游戏 Dockerfile MUST 继续能在镜像内托管 Cocos Web，并监听 `http://+:8080`。镜像内 `index.html` MUST 加入 `marketera-api=same-origin`，使该浏览器产物忽略场景里的 API 地址，改用当前页面源站访问 API 和 `/market/stream`。场景、原始导出目录和开发预览 MUST NOT 被这个标记改写。GitHub Release MUST 由带 `macOS, cocos` 标签的自托管 macOS Runner 调用 `scripts/build-cocos-web.sh` 生成 `web-build/`，再由 Linux Runner 构建并推送同时包含 API 和 Cocos Web 的镜像。必须配置 `DOCKERHUB_USERNAME` 和 `DOCKERHUB_TOKEN`。完整 Creator 工程、启动场景和 API 地址 MUST 在发布前配置；仓库中的 `client/minigame/assets/scripts/` MUST NOT 被当作构建产物。

#### Scenario: Same-origin marker ignores the scene URL
- **WHEN** 浏览器打开带有 `marketera-api=same-origin` 的容器页面
- **THEN** 客户端使用页面自身的协议、主机和端口，而不是场景中保存的 API 地址

### Requirement: Local game API starts from the repository
只启动游戏 API 时 MUST 能在仓库根目录执行 `dotnet run --project src/MarketEra.Api --no-launch-profile --urls http://127.0.0.1:5000`。没有 `.env` 时 MUST 能从 `.env.example` 复制后再填入凭据。后端、模拟器和测试 MUST 使用 .NET 10，MUST NOT 维护另一套 .NET 8 工程。客户端脚本测试需要 Node.js 22.18.0 或更高版本。

#### Scenario: Game API is reachable without the admin process
- **WHEN** 只运行上述游戏 API 命令且数据库凭据有效
- **THEN** `GET /market` 可用，且不依赖管理进程已经启动

### Requirement: Local PostgreSQL city long-run harness
开发者 MUST 能在本机用 Docker Postgres 重置并快速推进城市世界，而 MUST NOT 依赖 `TradingWorker` 的整点墙钟等待。`npm run city-long-run:docker` MUST 启动或复用 `marketera-test-pg`（默认端口 `54330`），设置 `MARKETERA_TEST_POSTGRES`，运行 `TenThousandBotsFastForwardFiveThousandDays`（可用 `MARKETERA_LONGRUN_DAYS` 覆盖天数）。默认 MUST 为 `10000` 机器人、`1.3` 城镇居民比、`5000` 游戏日；每一步 MUST 调用 `TradingHost.AdvanceHourAsync` 并落盘，与线上一致，且 MUST 使用隔离 schema（与 `PostgresSchema` 相同）。`npm run city-long-run:docker:cli` MAY 通过 `dotnet run -- --city-long-run` 打印按游戏日进度日志。

#### Scenario: Fast-forward without wall-clock hourly ticks
- **WHEN** 在仓库根目录执行 `npm run city-long-run:docker` 且 Docker 可用
- **THEN** 进程连续 `AdvanceHourAsync` 直至达到目标游戏小时，且 MUST NOT 启动 Kestrel 或 `TradingWorker`
