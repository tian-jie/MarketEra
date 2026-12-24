# MarketEra 管理 API

`MarketEra.Admin.Api` 是独立进程，负责 `client/adminui` 的 Vue 3 + TDesign 静态站、未打包时的 C# 兼容页面，以及版本化 JSON `/admin/api/v1`。它不注册 `WorldDbContext`、`TradingHost` 或 `TradingWorker`，不会初始化、推进或直接写数据库。所有读写单向调用游戏 API 的内部接口，无需服务间令牌；游戏 API 是唯一写入者。

## 本机双进程开发

先准备隔离的 PostgreSQL（不连接生产库测试）并安装管理前端依赖：

```sh
npm --cache .npm-cache --prefix client/adminui ci
export Admin__Username='local-operator'
node scripts/dev-admin.mjs
```

脚本启动游戏 API、仅回环内部 listener、管理 API 和 `client/adminui` Vite，并在 `127.0.0.1:5173` 提供同源开发代理：`/admin` 先到管理 Vite，Vite 只代理 `/admin/api` 到管理 API；其他请求转给游戏进程。游戏 Authorization bearer 正常转发，`/api/*` 去掉前缀；WebSocket Upgrade（包括 `/api/market/stream`）也会转发。管理 API 只处理 `/admin`，代理不公开 `/internal/admin/*`。管理 Cookie 仅送往管理上游；浏览器 Cookie/Authorization 不允许跨到游戏内部 listener。管理密码在终端隐藏输入，至少 12 字符。打开 `http://127.0.0.1:5173/admin`；管理请求由可信本机代理标记 HTTPS。

非交互部署设置管理员密码哈希：

```sh
Admin__Username=operator dotnet run --project src/MarketEra.Admin.Api -- --hash-admin-password
```

将输出保存到受保护的 `Admin__PasswordHash`，不要提交明文或生产哈希。管理端默认用 `InternalApi__BaseUrl=http://127.0.0.1:5101` 访问游戏内部接口，不需要复制令牌。本机游戏端默认 `InternalApi__Port=5101`，监听 `localhost`；公开游戏端口访问内部路径返回 404。

## JSON 契约

前缀均为 `/admin/api/v1`：

- `GET /csrf`：允许匿名，仅在本管理页面取得 `{requestToken}`。
- `POST /login`：`{username,password}`；使用 `RequestVerificationToken` 请求头。
- `GET /session`、`POST /logout`。
- `GET /rules`；`POST /rules/command` 提交封闭单记录 `AdminRuleCommand`。
- `GET /rules/tables`、`GET /rules/table/{table}` 和 `GET /rules/editor/{table}?key=&parent=` 返回列表与编辑器 DTO；选项显式使用 `{value,label}`，不依赖 C# ValueTuple JSON。
- `GET /city`；`GET /city/history?page=1`。
- `GET /bots`；`GET /bots/history?page=1`。

登录后重新读取 CSRF 令牌再写。JSON 未认证返回 401；旧 HTML 页面保留 `/admin/login` 跳转。历史每页 30 条，旧城市记录未知入库/出库保持 JSON `null`。所有响应 `Cache-Control: no-store`。

## 安全与页面

管理站按需注册 TDesign 组件，并使用 `tdesign-icons-vue-next` 的本地 `DashboardIcon`/`Edit1Icon` SVG 组件，不使用运行时远程 icon font/script。生产构建脚本会拒绝含 `tdesign.gtimg.com` 的发布资源。数字规则字段用 `type=text + inputmode=numeric` 的精确字符串输入，避免超安全整数 Number 精度损失。

管理 Cookie 名称独立、`HttpOnly`、`Secure`、`SameSite=Strict`，路径限定 `/admin`；有效期两小时且密码哈希变化立即失效。登录、登出和修改均校验 antiforgery。生产反向代理必须只接受 HTTPS，并只转发 `/admin` 给管理 API。若终止 TLS，只把 `X-Forwarded-Proto` 从明确配置的可信代理发送给管理 API。公开游戏 API 的 `Authorization: Bearer` 必须继续原样转发；不得把管理 Cookie 或任意浏览器凭据转到游戏内部 listener，且 `/internal/admin/*` 绝不由公开 nginx location 转发。

Vue 管理站提供商品目录、配方、耗材、城市/机器人现况与历史；API-only 模式仍保留等价 C# 兼容页面。管理提交只发送一条类型化命令；游戏端在 `TradingHost` 的现有锁中读取最新规则、验证并持久化，不传整份规则快照。运行中的批次不回算。

## 游戏静态产物与独立发布

```sh
sh scripts/publish-backend.sh
docker build -f Dockerfile.admin -t marketera-admin:local .
```

`publish-backend.sh` 默认构建当前活跃的 `client/webui` Vue 应用，把 `dist/` 放进 `artifacts/game-api/wwwroot/`，因此运行该游戏发布的 `/` 返回现有 Vue 游戏页面，而不是管理 Vue 页面。Vue 保持 `/api` 同源 API 前缀，nginx `/api/` 去前缀并转发 HTTP/WS。没有前端需要时用 `--api-only`；原 Cocos 导出可用 `--cocos`（要求 `web-build/index.html`）。默认和 `--cocos` 同时发布管理 Vue；`--api-only` 不打包管理静态资产，保留原 C# 页面作为兼容。`Dockerfile.admin` 包含 Node 构建阶段并发布管理 Vue。

原 `Dockerfile` 继续发布游戏 API 与 Cocos Web，自动 release 不受影响。两个 Vue 站点可通过 [Compose 配置](../../../deploy/compose.yaml) 和默认发布产物启动：

1. 在部署主机运行 `sh scripts/publish-backend.sh`。
2. 设置 `MARKETERA_GAME_POSTGRES` 为游戏容器可达的 PostgreSQL 连接串，设置 `Admin__Username` 和 `Admin__PasswordHash`，并将 `Admin__TrustedProxy` 设为管理容器实际看到的反向代理来源 IP（Docker 端口转发时可能是网桥网关，而不是 `127.0.0.1`）。
3. 运行 `docker compose -f deploy/compose.yaml up -d`。游戏容器绑定内部 `5101`，管理容器由 Compose 服务名调用 `http://game-api:5101`。只有游戏端有数据库配置；`5101` 不映射到宿主机。任何能访问该内部端口的容器都能调用它，勿把无关容器加入此网络。

生产同机方案可直接使用 [`deploy/nginx.marketera.conf`](../../../deploy/nginx.marketera.conf)：nginx 是唯一公开 HTTPS listener，`/admin` 转到管理的 `127.0.0.1:5444`，其余路径及 WebSocket 转到游戏公开 `127.0.0.1:5000`，内部 `5101` 不暴露。部署前替换证书路径和域名；将 `Admin__TrustedProxy=127.0.0.1`，游戏公开端口必须与 nginx 上游一致。该文件不替代证书、进程监督、限流或 PostgreSQL 运维；生产不得将管理容器的 8081 或游戏内部 5101 映射到公网。

生产可使用 `Admin__TrustedProxy` 传入唯一代理 IP。不要把游戏公开地址配置为内部 BaseUrl；管理不可用时游戏仍独立运行。
