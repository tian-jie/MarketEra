# MarketEra

[English](README.md) | 简体中文

MarketEra 是一款商品交易游戏，由服务端运行主市场，使用面向微信小游戏的 Cocos Creator 竖屏客户端。[用户需求](docs/user-rq.md)是唯一需求来源。旧版店铺经营规格见[历史文档](docs/README.md#历史文档)。

## 项目功能

- 无需登录即可查看 `grain`（粮食）、`cloth`（布匹）、`iron`（铁料）的报价、最近 30 个游戏日的日 K 线及当日小时分时图。两张价格图均保留左侧金币价格轴，右轴显示相对对应昨收的涨跌幅。图表下方显示全市场成交额柱：分时按小时，日 K 按游戏日，区分主动买入、主动卖出和集合竞价。
- 使用用户名和密码创建账号或登录，登录后可交易并查看余额和持仓。真人新账号默认有 `1000000` 分（10,000 金币）。
- 在主市场提交限价单、撤销未成交余量，查看可用资金、可卖数量和成交记录。订单按价格、时间优先撮合，成交收取佣金；不直接与 NPC 交易。
- 服务端自动推进时间。游戏时间 07:00 完成开盘集合竞价，随后连续交易至 22:00，闭市后可预约次日订单。新世界有 10,000 个遵循相同交易规则的机器人，每个初始持有每种商品各 1,000 件。API 中的价格和余额以整数分（fen）表示。

## 目录结构

```text
src/MarketEra.Economy/       交易规则与旧版经济模拟
src/MarketEra.Api/           ASP.NET Core HTTP API 与世界时钟任务
src/MarketEra.Sim/           旧版命令行场景模拟器
client/minigame/             Cocos Creator 脚本和 Node.js 测试
scenarios/                   旧版模拟场景与参数
tests/                       .NET 经济与 API 测试
docs/                        产品、架构、经济和合规文档
MarketEra.sln                .NET 解决方案
```

## 环境要求

- **.NET 10 SDK**：运行 API、模拟器和后端测试。
- **Cocos Creator 3.x**：运行游戏客户端。
- **Node.js 22.18.0 或更高版本**：运行客户端脚本测试。
- **PostgreSQL**：默认使用 `192.168.31.250:5432` 上的关系表保存交易世界，本地开发可显式启用 JSON 文件模式。
- 微信构建还需要微信开发者工具、小游戏 AppID 和已配置的 HTTPS API 合法域名。

Docker 之外 API 默认需要数据库凭据；本地文件模式和默认测试不需要数据库或微信凭据。

## Docker

容器发布时会同时发布 Cocos Creator 的 Web 前端和 API。当前仓库只有 Cocos TypeScript 源码，没有完整的 Creator 工程或已生成的 Web 构建产物。请在 `client/creator-project/` 放入完整工程，或在 Actions Variables 中设置 `COCOS_PROJECT_PATH`、`COCOS_CREATOR_BIN` 和可选的 `COCOS_BUILD_CONFIG`。

### 自动发布

发布 GitHub Release 后会触发 `.github/workflows/release-docker.yml`：

1. 带有 `macOS, cocos` 标签的 macOS 自托管 Runner 调用 Cocos Creator 命令行构建，并上传 `web-build/`。
2. Linux Runner 下载 Web 构建产物，将其传入 `docker build`。
3. 镜像同时包含 ASP.NET API 和 Cocos Web 文件，并推送到 Docker Hub。

必须配置的 GitHub Secrets：

- `DOCKERHUB_USERNAME`
- `DOCKERHUB_TOKEN`

可选的 GitHub Actions Variables：

- `COCOS_PROJECT_PATH`（默认 `client/creator-project`）
- `COCOS_CREATOR_BIN`（可选可执行文件路径；未设置时搜索 `/Applications/CocosCreator`）
- `COCOS_BUILD_CONFIG`（可选，从 Creator 导出的构建 JSON）

macOS Runner 需要安装 Cocos Creator 3.x，并具备包含已配置启动场景的完整工程。GitHub 托管 macOS Runner 默认未预装 Cocos Creator，因此这里使用需要桌面环境的自托管 macOS Runner 执行 Cocos CLI 构建。

在仓库根目录运行以下命令，把路径替换为完整的 Creator 工程目录。脚本先运行 Cocos CLI，确认有 `web-build/index.html` 后再构建镜像：

```sh
sh scripts/build-docker.sh "/path/to/creator-project"
```

如果使用仓库中的 `cocos/` 工程，请先在 Creator 将挂有 `PlayScreen` 的场景保存到 `cocos/assets/` 下，并在 Web Mobile 构建任务中将它设为启动场景。没有已保存场景时，Creator CLI 会报 `startScene (undefined)`，此时不会生成 `web-build/index.html`。如果 Creator 装在 `/Applications/Cocos/` 而非 `/Applications/CocosCreator/`，请设置 `COCOS_CREATOR_BIN` 为实际的 `Contents/MacOS/CocosCreator` 可执行文件路径。

如果已在 Creator 中导出 Web Mobile，把产物目录里的**全部内容**放到仓库根目录的 `web-build/`（不要多套一层 `web-mobile/`），然后执行 `sh scripts/build-docker.sh --use-web-build`。直接运行 `docker build -t marketera-api:local .` 不会调用 Cocos CLI，也要求该目录已就绪。

镜像监听端口 `8080`，默认使用文件快照。可挂载数据卷持久化快照：

```sh
docker run --rm -p 8080:8080 -v marketera-data:/app/App_Data marketera-api:local
```

使用 PostgreSQL 时，将 `Trading__UseFileSnapshots=false` 并提供 `POSTGRES_HOST`、`POSTGRES_PORT`、`POSTGRES_DATABASE`、`POSTGRES_USER` 和 `POSTGRES_PASSWORD`。只设置 `POSTGRES_*` 不会切换存储。如容器名为 `marketera`，可用 `docker exec marketera printenv Trading__UseFileSnapshots` 核对实际模式。切换前请先备份文件快照，再重建容器；单纯重启不会应用新的环境变量：

```sh
docker run --rm -p 8080:8080 \
  -e Trading__UseFileSnapshots=false \
  -e POSTGRES_HOST=postgres-host \
  -e POSTGRES_PORT=5432 \
  -e POSTGRES_DATABASE=marketera \
  -e POSTGRES_USER=marketera \
  -e POSTGRES_PASSWORD=replace-me \
  marketera-api:local
```

## 快速启动 API

先在 PostgreSQL 中创建 `marketera` 数据库，再填写仓库根目录 `.env` 中的 `POSTGRES_USER` 和 `POSTGRES_PASSWORD`（没有 `.env` 时可复制 `.env.example`）。然后在仓库根目录执行：

```sh
dotnet restore MarketEra.sln
dotnet build MarketEra.sln --no-restore
dotnet run --project src/MarketEra.Api --no-launch-profile --urls http://127.0.0.1:5000
```

API 在当前终端前台运行。另开终端查看公开报价与历史行情：

```sh
curl http://127.0.0.1:5000/market
curl 'http://127.0.0.1:5000/market/chart?category=grain'
```

图表响应顶层的 `previousClose` 仍是当前游戏日的固定参考价；每根日 K 新增 `previousClose`，表示该 K 线所属游戏日的参考昨收。两者均以分为单位。旧快照未记录某日的参考且无法用该日已保存的 06:00 价格还原时，该 K 线的参考为 `null`。详见[交易版参考](docs/trading.md#http-接口)。

### 创建账号并交易

```sh
curl -X POST http://127.0.0.1:5000/accounts \
  -H 'Content-Type: application/json' \
  -d '{"username":"demo","password":"local-demo-password"}'
```

重新登录时，向 `POST /sessions` 发送相同的用户名和密码。从 `{username,token}` 响应中复制 `token` 并替换下方的 `TOKEN`。

```sh
curl http://127.0.0.1:5000/session -H 'Authorization: Bearer TOKEN'
curl http://127.0.0.1:5000/portfolio -H 'Authorization: Bearer TOKEN'
curl http://127.0.0.1:5000/market
```

提交前请求一次 `/market`，从同一份最新响应中复制 `hour` 和 `serverTime`，并在 `grain` 的 `lowerLimit` 到 `upperLimit` 之间选一个限价（分）。示例使用 `lowerLimit`，即使没有卖一也能挂单。示例用 `serverTime` 近似 `sentAt`，请尽快发出；客户端会估算实际发送时的服务端时间。

```sh
market_hour=REPLACE_WITH_HOUR
limit_price=REPLACE_WITH_GRAIN_LOWER_LIMIT
sent_at=REPLACE_WITH_SERVER_TIME
curl -i -X POST http://127.0.0.1:5000/market/orders \
  -H 'Authorization: Bearer TOKEN' \
  -H 'Content-Type: application/json' \
  -d "{\"category\":\"grain\",\"side\":\"buy\",\"quantity\":1,\"limitPrice\":$limit_price,\"gameDay\":$((market_hour / 24)),\"sentAt\":$sent_at}"
```

响应包含订单 `id`、状态 `status` 和余量 `remaining`。挂单不保证立即成交，可分别查询活动订单与成交记录：

```sh
curl http://127.0.0.1:5000/market/orders -H 'Authorization: Bearer TOKEN'
curl http://127.0.0.1:5000/portfolio/trades -H 'Authorization: Bearer TOKEN'
```

若订单仍然活动，将 `ORDER_ID` 替换为订单的数字 `id`，再从 `/market` 刷新 `market_hour` 和 `sent_at` 后撤单：

```sh
curl -i -X POST http://127.0.0.1:5000/market/orders/ORDER_ID/cancel \
  -H 'Authorization: Bearer TOKEN' \
  -H 'Content-Type: application/json' \
  -d "{\"gameDay\":$((market_hour / 24)),\"sentAt\":$sent_at}"
```

HTTP 409 `stale_request` 表示请求已超过 1000 毫秒，**且**来自更早的游戏日。HTTP 400 `price_out_of_band` 表示限价超出当前区间。重新提交前先刷新行情并确认；若结果不明，先核对活动订单和成交记录，不要自动重试。完整接口见[交易版参考](docs/trading.md#http-接口)。

## 前端：导入 Cocos Creator 并运行

前端使用 **Cocos Creator 3.x + TypeScript** 开发。`client/minigame/` 提供的是源码脚本，**不是完整的 Creator 工程**，没有现成的场景和 Creator 工程配置。不要把这个目录作为已有工程直接打开，执行 `npm install` 也不会构建或启动游戏。

### 1. 新建 Creator 工程

1. 安装 **Cocos Dashboard**，通过 Dashboard 安装 **Cocos Creator 3.x** 编辑器。仓库目前未锁定具体的 3.x 补丁版本。
2. 在 Dashboard 中选择**新建项目（New Project）**，使用基础 **2D** 模板，在单独的目录创建工程。已有 Creator 3.x 工程也可直接使用。
3. 在 Creator 中打开该工程。场景、工程设置和资源元数据由 Creator 工程提供，本仓库只提供游戏脚本。

编辑器不同版本和语言下，菜单名称可能略有差异。

### 2. 导入前端脚本

将 `client/minigame/assets/scripts/` **里面的全部内容**复制到 Creator 工程的 `assets/scripts/`。可以使用 Finder / 文件资源管理器，或在仓库根目录执行：

```sh
rsync -rc --exclude='*.meta' client/minigame/assets/scripts/ /path/to/creator-project/assets/scripts/
```

将目标路径替换为真实的 Creator 工程路径；目标工程没有 `assets/scripts/` 时先创建该目录。Windows 没有 `rsync` 时，可用文件资源管理器合并目录。导入后的结构应为：

```text
<creator-project>/assets/scripts/
├── PlayScreen.ts       界面入口组件，运行时创建 UI
├── api.ts              通过 fetch 或 wx.request 发起 API 请求
├── market-screen.ts    会话、行情、持仓和交易状态
├── market-stream.ts    浏览器和微信 WebSocket 连接
└── view.ts             报价、图表与提示文案辅助函数
```

请以普通文件导入全部五个脚本，不要使用符号链接，也不要把 Node 测试文件导入 Creator。保留现用脚本已有的 `.meta` 文件，避免组件引用失效。如果已导入旧版店铺客户端，请先备份修改，再从 Creator 工程移除旧的 `menu.ts` 和 `locale/`；复制命令不会删除它们。等待资源导入和编译完成，先处理**控制台（Console）**中的错误，再进行下一步。

#### 可选方案：使用硬链接导入

**重建仓库内 `cocos/` 工程的硬链接（macOS/Linux）**：先关闭 Creator，在仓库根目录执行下列命令。它会把目标目录中已有的五个同名脚本移到终端显示的临时备份目录，再从 `client/minigame/assets/scripts/` 创建硬链接。不会移动 `.meta`、场景或其他文件。

```sh
(
  set -eu
  src=client/minigame/assets/scripts
  dst=cocos/assets/scripts
  files='PlayScreen.ts api.ts market-screen.ts market-stream.ts view.ts'
  test -d "$dst"
  for file in $files; do
    test -f "$src/$file" && test ! -L "$src/$file" && test ! -d "$dst/$file" || exit 1
  done
  backup=$(mktemp -d)
  printf 'Backup: %s\n' "$backup"
  for file in $files; do
    if [ -e "$dst/$file" ] || [ -L "$dst/$file" ]; then
      mv "$dst/$file" "$backup/$file"
    fi
    ln "$src/$file" "$dst/$file"
    ls -li "$src/$file" "$dst/$file"
  done
)
```

每组输出的第一列（inode）应相同。确认旧脚本没有需要保留的修改，再清理备份，并重新打开 Creator 等待导入。Git 不保留硬链接；克隆后若要联动编辑，请重新执行。若 Creator 工程在仓库外，使用下面的通用命令。

本地开发也可以**给脚本文件创建硬链接**，代替普通复制。硬链接不是符号链接（`ln -s`）：两个路径指向同一个底层文件，Creator 看到的仍是普通文件。仓库与 Creator 工程必须位于**同一个文件系统 / 卷**，且文件系统支持硬链接。目录本身不做硬链接。

先关闭 Creator。在仓库根目录执行下列命令，并将 `/path/to/creator-project` 替换为实际工程路径：

```sh
mkdir -p "/path/to/creator-project/assets/scripts"
ln client/minigame/assets/scripts/PlayScreen.ts client/minigame/assets/scripts/api.ts client/minigame/assets/scripts/market-screen.ts client/minigame/assets/scripts/market-stream.ts client/minigame/assets/scripts/view.ts "/path/to/creator-project/assets/scripts/"
```

以上 macOS/Linux 命令**不会覆盖已有文件**。如果工程中已经导入过脚本，先备份，确认后只移除目标工程中对应的 `.ts` 文件，再创建链接；保留所有 `.meta` 文件。不要用 `ln -f` 直接覆盖已有工作。完成后重新打开 Creator，等待资源导入。Windows 可使用 `mklink /H` 创建文件硬链接，限制相同；也可以继续采用上面的复制方案。

注意事项：

- 从任一路径原地修改文件，另一侧也会改变。这是共享文件存储，**不是单向同步**。
- 编辑器的原子保存、Git 操作或复制工具可能替换文件，从而断开硬链接。此类操作后应检查并按需重建链接，不要认为它会永久自动同步。
- 只链接源码 `.ts` 文件。`.meta` 由 Creator 管理，应独立保留在 Creator 工程中。
- 新增源码文件后需要为新文件建立链接；复制整个 Creator 工程也不保证保留这种关系。
- 如果要恢复为普通复制，先备份修改，只移除目标工程中的硬链接脚本文件，再执行上面的复制命令。直接向仍有硬链接的文件写入内容，可能同时修改仓库源码。

macOS/Linux 可用 `ls -li` 检查一组文件：

```sh
ls -li client/minigame/assets/scripts/PlayScreen.ts "/path/to/creator-project/assets/scripts/PlayScreen.ts"
```

在同一文件系统上，两个路径应显示相同的 inode 编号，且链接计数至少为 2。这个检查只验证文件系统硬链接，不代表 Creator 兼容性已验证；仍需在编辑器中检查导入和预览。

### 3. 创建场景并挂载 `PlayScreen`

1. 在 Creator 中创建或打开一个场景并保存，例如保存为 Creator 工程中的 `assets/scenes/Main.scene`。
2. 在**层级管理器（Hierarchy）**的创建节点菜单中添加 **UI → Canvas**；如果场景已有 Canvas，则直接使用。保留其 UI 相机，并确保 Canvas 处于启用状态。
3. 选中 **Canvas**，在**属性检查器（Inspector）**点击**添加组件（Add Component）**，搜索并添加 `PlayScreen`。也可以把组件挂在 Canvas 下的子节点上；界面仍以 Canvas 为基准居中，不受该子节点位置影响。只挂载一个实例。
4. 本地浏览器预览时，将 **Api Base Url** 设置为 `http://127.0.0.1:5000`。Docker 构建只给镜像内的网页加同源标记，HTTP 和 WebSocket 都使用页面当前源站，不修改场景里保存的地址。已有旧版 Web 产物需重新导出，才能识别标记。
5. 组件会生成自己的界面，无需在属性检查器里绑定文本或输入框，也无需手动创建按钮或预制体。
6. 在**项目设置（Project Settings）**中配置竖屏设计分辨率，例如界面的设计尺寸 **390 × 780**，并使用竖屏预览窗口。
7. 保存场景。UI 在 `start()` 中生成，因此运行场景后才出现，场景编辑器里没有预先摆好的完整界面是正常的。

### 4. 连接 API 并预览

1. 按上文 API 快速启动命令运行 `MarketEra.Api`，保持后端终端运行。
2. 打开刚保存的场景，通过 Creator 顶部的**预览 / 运行（Preview / Play）**启动浏览器预览。
3. 预览从 `MarketEra` 首页开始。点击**浏览交易市场**或**进入交易市场**查看商品行情列表；再点击**粮食**、**布匹**或**铁料**进入详情，未登录也可查看日 K、当日分时和五档盘口。
4. 输入**用户名**和**密码**，点击**创建账号**或**登录**。本地存储可用时，客户端会按 API 地址保存会话令牌，并在启动时验证。
5. 登录后从市场列表打开商品详情，选择买入或卖出；也可在**我的持仓**的商品卡片点**卖出**，直接填写该商品的限价卖单。输入限价（金币）和数量，点击**核对订单**，再点**确认下单**。持仓入口只允许卖出未冻结的可用数量，不会在点击**卖出**时提交。查看活动订单、持仓和成交记录，或点击**撤单**取消未成交余量。**刷新**只请求数据，不推进时间。

日 K 可用**前一天** / **后一天**切换到其他有 K 线的日期。右轴使用所选日的昨收，详情显示该日成交额及相对昨收的涨跌幅，带正负号并保留两位小数，未收盘时按最新成交价计算。开、高、低、收仍显示价格，K 线颜色仍按收价与开盘价的比较决定。分时右轴使用当天固定昨收，以虚线标出 `0%`；分时图同时显示当天累计及每小时成交额柱。新世界尚无昨收时用商品初始参考价；无法还原历史昨收时，涨跌幅显示 `—`，不估算。

界面使用简体中文，无语言切换。访客约每 15 秒轮询一次。登录后，浏览器用 `WebSocket`、微信端用 `wx.connectSocket` 连接 `/market/stream`，首条文本消息发送 `{"token":"TOKEN"}`。服务端先发送初始快照，此后在每次游戏小时推进或成功下单、撤单后推送。快照与 `GET /market` 同为 `{hour,quotes,serverTime,phase,revision}`；`serverTime` 为 Unix 毫秒，`revision` 是进程内版本号，重启后重置。推送不可用时回退到轮询，并在登录状态下尝试重连。

真机调试需要使用设备能访问的 API 地址；`127.0.0.1` 在手机上指向手机本身。局域网 API 还需要监听可访问的网卡地址，并放行主机防火墙。微信发布应使用 HTTPS，而不是本地 HTTP 地址。

### 5. 构建微信小游戏

1. 安装**微信开发者工具**，准备微信小游戏 AppID。
2. 将 `PlayScreen` 的 **Api Base Url** 改为已配置的 HTTPS API 合法域名并保存场景。
3. 打开 Creator 的**项目 → 构建发布（Project → Build）**面板，新建 **WeChat Mini Game / 微信小游戏**构建任务，将刚才的场景加入构建并设为启动场景；在平台设置中配置 AppID 和竖屏方向。
4. 执行构建，然后在微信开发者工具中导入**生成的平台产物目录**，不是仓库的 `client/minigame/` 源码目录。以 Creator 显示的输出路径为准，不假定固定目录。
5. 在微信小游戏后台配置 HTTPS request 和 WSS socket 合法域名，先在开发者工具中验证用户名密码登录、接口请求、行情推送和重连，再做真机验证。客户端通过 `wx.request` 发送 HTTP 请求，不调用 `wx.login()`。

持久化和安全前提见下方“微信接入与公开部署”。构建成功并不意味着开发 API 可以直接对外开放。

### 常见问题

| 现象 | 检查方法 |
| --- | --- |
| Dashboard 无法打开 `client/minigame/` | 这是纯源码目录；先创建独立 Creator 工程，再复制脚本 |
| 添加组件中找不到 `PlayScreen`，或提示模块缺失 | 复制全部五个脚本，包括 `market-stream.ts`；查看控制台，重启 Creator，等待重新导入后开启新预览。仅刷新浏览器不会重新扫描脚本 |
| 场景空白 / 没有按钮 | 确认打开正确场景、启用的 Canvas 带有 UI 相机，并只挂一个启用的 `PlayScreen`；需要运行预览，UI 才会生成 |
| 接口请求失败 | 检查 `/market`、组件中的 API 地址、服务端日志和浏览器网络错误；微信环境还需检查 HTTPS request 合法域名 |
| 登录后仍走轮询，没有行情推送 | 检查 `/market/stream` 连接、反向代理是否转发 WebSocket 升级，以及微信 WSS socket 合法域名 |
| 手机无法访问 `127.0.0.1` | 使用手机能够访问的服务端地址，而不是手机自身的回环地址 |
| API 重启后提示登录 | 令牌只保存在服务端内存中，请用原账号重新登录；如果账号仍找不到，请检查快照路径和权限 |

更多客户端说明见 [客户端接入指南](client/minigame/README.md)。

## 配置与持久化

ASP.NET Core 环境变量使用 `__` 替代配置路径中的 `:`：

| 配置项 | 环境变量 | 默认值 / 用途 |
| --- | --- | --- |
| `Trading:TimeZone` | `Trading__TimeZone` | `Asia/Shanghai`；服务端推进时区 |
| `Trading:UseFileSnapshots` | `Trading__UseFileSnapshots` | 默认 `false`；无 PostgreSQL 的本地开发可显式设为 `true` |
| `Trading:SnapshotPath` | `Trading__SnapshotPath` | 仅文件模式使用：API 内容根目录下的 `App_Data/trading-world.json` |
| `ConnectionStrings:Postgres` | `ConnectionStrings__Postgres` | 用 PostgreSQL 关系表替代本地快照文件；直接配置时优先于 `.env` |
| PostgreSQL 字段 | `POSTGRES_HOST`、`POSTGRES_PORT`、`POSTGRES_DATABASE`、`POSTGRES_USER`、`POSTGRES_PASSWORD` | 仓库根目录 `.env`；主机默认 `192.168.31.250:5432`，数据库默认为 `marketera` |

在配置的时区内，服务端从 08:01 到 22:00 每分钟推进一个游戏小时，从 22:25 到次日 08:00 每 25 分钟推进一个游戏小时。没有公开的手动推进接口。进程离线期间世界不推进，重启后从下一个计划时刻继续，不补跑。

使用 PostgreSQL 模式时，在仓库根目录的 `.env` 中填入数据库用户名和密码；该文件已被 Git 忽略：

```dotenv
POSTGRES_HOST=192.168.31.250
POSTGRES_PORT=5432
POSTGRES_DATABASE=marketera
POSTGRES_USER=你的用户名
POSTGRES_PASSWORD=你的密码
```

然后正常启动 API：

```sh
dotnet run --project src/MarketEra.Api --no-launch-profile --urls http://127.0.0.1:5000
```

不要提交真实凭据。进程环境变量优先于 `.env` 字段，完整的 `ConnectionStrings__Postgres` 优先于两者。请使用专用数据库和数据库角色，授予 EF Core 迁移所需的 DDL 权限，以及读取旧交易行和读写关系表所需的数据权限。本地 JSON 文件模式不变，仍是 Docker 镜像默认模式。切换存储模式前请备份本地快照；不会自动导入 PostgreSQL。

### PostgreSQL 升级与回滚

关系表升级后，API 启动时先应用 EF Core 迁移。仅当关系表中没有交易世界时，才将旧 `world_snapshots` 的交易行（`Id=2`，如果存在）一次性、原子地导入；已有关系世界时不重复导入。全新数据库直接使用关系表，不创建旧表。已退役的店铺行（`Id=1`）和旧交易行（`Id=2`）保持原样。缺少凭据、连接或迁移失败、待导入的旧数据无效时，API 启动失败，不回退到文件模式，也不用新世界替代无效数据。

1. 升级前停止旧 API 实例，再备份 PostgreSQL 数据库。
2. 对该数据库只启动一个升级后的实例。交易数据按变更行增量写入，并原子提交。密码只保存哈希。会话令牌和行情 `revision` 仍只在进程内存中；API 重启或令牌过期后，请重新登录。
3. 回滚时停止新版实例，恢复升级前的数据库备份，再启动旧版。保留的 `Id=2` 仅供只读查阅，关系表写入后就不再反映当前状态；不会反向同步。

表清单和恢复行为见[后端架构](docs/architecture/trading-backend.md)。

首次加载尚未迁移的旧交易快照时，将每个已有机器人的每种商品持仓设为恰好 1,000 件；余额、真人持仓和活动订单保持不变。迁移标记随交易世界保存，之后恢复时保留交易后的实际数量。为补足数量新建的机器人也持有每种商品各 1,000 件。

### 微信接入与公开部署

- **每个交易世界只运行一个活跃的 API 实例**；即使使用 PostgreSQL，也不要让多个实例服务同一世界。
- 公开部署使用 HTTPS 请求和 WSS 推送，反向代理需转发 `/market/stream` 的 WebSocket 升级。微信端配置 request 和 socket 合法域名，并做真机验证。
- AppID 用于平台构建。交易客户端以用户名和密码登录 API，不使用微信身份凭据。
- 构建成功不代表可以公开部署。对外开放前，检查身份验证、限流、CORS、存储访问权限和备份；不要对外暴露旧版开发路由。

## 运行模拟与测试

无需启动 API，即可运行旧版店铺经济模拟：

```sh
dotnet run --project src/MarketEra.Sim -- scenarios/baseline.json
```

其他验证场景包括 `cold-start.json`、`hoard.json`、`risk.json` 和 `distress.json`。模拟器输出每日铸币与销毁、市场和困境指标、铸币/销毁比值，以及货币守恒差额。退出码为 0 只表示模拟正常完成，不代表所有经济验收条件均通过；旧版标准见[历史模拟验收](docs/economy/simulation.md)，不适用于交易版。

```sh
# 后端与经济测试
dotnet test MarketEra.sln

# 客户端脚本测试，无需安装 npm 依赖
npm --prefix client/minigame test
```

如需运行真实 PostgreSQL 集成测试，先将 `MARKETERA_TEST_POSTGRES` 设为非生产测试库的连接串，再执行 `dotnet test MarketEra.sln`。测试角色必须能创建和删除隔离的 schema。

Node 测试覆盖客户端逻辑，不验证 Creator 或微信的实际运行；这些平台需在部署环境中另行验证。

## 更多文档

- [用户需求](docs/user-rq.md)：唯一需求来源
- [交易版参考](docs/trading.md)：市场规则、HTTP 接口、WebSocket 推送、时钟和持久化
- [文档索引](docs/README.md)：当前参考和历史规格
