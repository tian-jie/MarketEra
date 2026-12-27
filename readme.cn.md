# MarketEra

[English](README.md) | 简体中文

MarketEra 是由服务端驱动的商品交易游戏，并带有模拟的实物经营世界。当前活跃客户端为 `client/webui` 中的 Vue 3 + TDesign 网页应用。`client/minigame` 下的 Cocos 小游戏客户端已暂停维护，仍保留脚本与回归测试。

产品行为与验收口径以 [`openspec/specs/`](openspec/specs/) 为准。

## 功能概览

- **交易市场** — 行情、日 K 与分时、成交额、五档盘口；登录后可限价委托、撤单与持仓卖出。
- **账号与资产** — 用户名密码注册登录；资金、持仓与成交记录由游戏 API 提供。
- **实物世界** — 服务端推进游戏时间；经营机器人、城市需求与玩家生产队列（采集与制造）。
- **管理端** — 独立管理 API 与界面，用于运营配置（商品目录、配方等）及只读的世界监控，不挂在公开游戏端口上。
- **推送** — 行情与世界状态通过游戏 API 与 WebSocket 流更新。

## 目录结构

```text
src/MarketEra.Api/           公开游戏 API（ASP.NET）
src/MarketEra.Admin.Api/     独立管理 API
src/MarketEra.Services/      宿主、工作器与应用服务
src/MarketEra.Economy/       交易与经济规则
src/MarketEra.Data/          PostgreSQL 访问与 schema
src/MarketEra.Sim/           遗留命令行场景工具

client/webui/                现行 Vue 游戏界面
client/adminui/              Vue 管理界面
client/minigame/             暂停的 Cocos 脚本与 Node 测试

openspec/specs/              产品与部署规格
tests/                       .NET 测试
MarketEra.sln
```

## 环境要求

- **.NET 10 SDK** — API、模拟器与后端测试。
- **Node.js 22.18+** — 客户端脚本测试与前端工具链。
- **PostgreSQL** — 默认持久化（在仓库根目录 `.env` 配置，可参考 `.env.example`）。
- **Cocos Creator 3.x** — 仅在小游戏导出或维护时需要。

## 本地快速启动

首次安装网页和管理端依赖：

```sh
npm --prefix client/webui install
npm --prefix client/adminui install
```

在仓库根目录 `.env` 里配置数据库凭据、管理员用户名和至少 12 位的密码（用户名未配置时默认为 `local-operator`；也会读取 `Admin_Password`）：

```sh
Admin__Username=local-operator
Admin__Password=
```

在仓库根目录同时启动游戏 API、管理 API、游戏页面和管理页面：

```sh
npm run dev:all
```

浏览器访问 `http://127.0.0.1:5173`（游戏）和 `http://127.0.0.1:5174/admin/`（管理端）。游戏页面会把 `/api` 代理到游戏 API。管理 API 在进程内哈希 `Admin__Password`，不再在终端提示输入。若 5000 端口已被占用（macOS 隔空播放接收器经常占用该端口），启动日志会改用另一个空闲地址，并把游戏页面代理指到同一地址。

若要生成用于生产或 Compose 的密码哈希：

```sh
Admin__Username=local-operator dotnet run --project src/MarketEra.Admin.Api -- --hash-admin-password
```

可选环境变量：`MARKETERA_API_URL`、`MARKETERA_WEB_URL`、`MARKETERA_ADMIN_URL`、`MARKETERA_ADMIN_UI_URL`（可用 `node scripts/dev-all.mjs --dry-run` 查看默认值）。

仅启动游戏 API：

```sh
dotnet run --project src/MarketEra.Api --no-launch-profile --urls http://127.0.0.1:5000
```

## 构建与部署

- `npm run publish:backends` — 发布游戏与管理 API 产物。
- `npm run docker:game` / `npm run docker:admin` — 本地 Docker 镜像。
- `npm run deploy:compose` — 双容器 Compose（回环地址端口）。

路径、端口、nginx 与 Cocos 发布约束见 [`openspec/specs/deployment/spec.md`](openspec/specs/deployment/spec.md)。

## 测试

```sh
dotnet test MarketEra.sln
npm --prefix client/webui test
npm --prefix client/minigame test
```