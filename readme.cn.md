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

## 本地快速启动（网页 + 游戏 API）

首次安装网页依赖：

```sh
npm --prefix client/webui install
```

在仓库根目录同时启动 Vue 开发服务器与游戏 API：

```sh
npm run dev:all
```

浏览器访问 `http://127.0.0.1:5173`（网页）与 `http://127.0.0.1:5000`（API）。Vite 会将 API 请求代理到 .NET。完整本地运行需在 `.env` 中配置有效的数据库凭据。

### 本地管理端

下面这一条命令会同时拉起 **游戏 API**、**管理 API**、**管理端 Vite**，以及在 **5173** 上的同源代理。在浏览器打开：

**`http://127.0.0.1:5173/admin`**

（`/admin` 走管理界面，其余路径如 `/api` 走游戏 API。不要与 `npm run dev:all` 同时在同一台机器上跑，两者会争用游戏 API 端口。）

1. 首次安装管理端前端依赖：

   ```sh
   npm --prefix client/adminui install
   ```

2. 在仓库根目录 `.env` 里配置管理员用户名（密码在启动管理 API 时在终端交互输入）：

   ```sh
   Admin__Username=local-operator
   ```

3. 在仓库根目录执行：

   ```sh
   npm run dev:admin
   ```

   管理 API 会以 `--prompt-admin-password` 启动，按提示在终端输入密码。若要生成用于生产或 Compose 的密码哈希：

   ```sh
   Admin__Username=local-operator dotnet run --project src/MarketEra.Admin.Api -- --hash-admin-password
   ```

   可选环境变量：`MARKETERA_API_URL`、`MARKETERA_ADMIN_URL`、`MARKETERA_ADMIN_UI_URL`、`MARKETERA_PROXY_URL`（可用 `node scripts/dev-admin.mjs --dry-run` 查看默认值）。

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