# web-client Specification

## Purpose

活跃界面是 `client/webui` 的 Vue 3 + TDesign 单页应用。它只展示游戏 API 的真实数据。Cocos 开发暂停见 paused-cocos-client。

## Requirements

### Requirement: Web UI is the active client
新界面工作 MUST 在 `client/webui` 进行。界面 MUST 以朴素为主，并利用空间、图片和适度动效。游戏整体采用橙红色主题。首页 MUST 是一级界面，交易市场 MUST 是二级界面，首页 MUST 能在以后增加其他入口。数据 MUST 来自游戏 API。加载失败 MUST 提示失败；无数据 MUST 用空状态或 `—`，MUST NOT 回退到原型演示数据。会话令牌 MUST 只放在当前标签页的 `sessionStorage`，MUST NOT 保存密码或读取 `marketera-webui-v01` 演示存档。

#### Scenario: Missing snapshot does not invent rows
- **WHEN** 经营或持仓请求失败且没有可用快照
- **THEN** 页面显示失败或空状态，不展示演示持仓或演示行情

### Requirement: Market and holding routes
交易市场 MUST 展示商品行情列表，MUST NOT 在列表页显示下单表单或图表。点击商品 MUST 进入详情，查看日 K、当日分时、成交额和五档盘口。游客 MUST 可以浏览行情、图表和盘口；只有登录后才能在详情页提交限价单。独立的活动订单页 MUST 允许登录用户撤销未成交余量。核对前 MUST NOT 发送写请求；确认时 MUST 按当前涨跌停和最新可卖数量再次校验。提交或撤单后 MUST 刷新行情、持仓、活动订单和最近成交。

#### Scenario: Guest cannot submit an order
- **WHEN** 未登录用户打开商品详情
- **THEN** 可以看到图表和五档盘口，但不能提交限价单

### Requirement: Home and secondary routes
路由 MUST 包括：`/#/` 小镇首页，`/#/production` 生产中心，`/#/market` 行情列表，`/#/market/item/:category` 商品详情，`/#/market/orders` 活动订单，`/#/life` 城市需求说明，`/#/assets` 资产与仓库，`/#/assets/sell/:category` 持仓卖出。首页 MUST 用装饰性小镇插画和公告板呈现世界时间，并以「去工坊」「逛集市」进入现有页面。首页 MUST NOT 新增任务或奖励，其他页面 MUST NOT 采用这套小镇视觉。首页目标卡 MUST 只保留未开放说明。生活页 MUST NOT 提供个人属性、技能或消费操作。生产中心本期 MUST NOT 提供住房入口。

#### Scenario: Workshop entry leaves the town home
- **WHEN** 玩家在首页选择「去工坊」
- **THEN** 进入现有生产中心，且不创建新的任务或奖励

### Requirement: Theme, type, and navigation
全站 MUST 遵循 TDesign Web 规范，共享主题令牌、标题层级和操作优先级。按钮、状态反馈和空状态 MUST 优先使用官方组件。页头 MUST 显示当前主题，并依次切换橘红经典（默认）、深蓝科技、霓虹科技，选择 MUST 记在 `localStorage` 键 `marketera-webui-theme`。霓虹科技 MUST 使用深色青光网格；切入主题和切换页面时 MUST 有短暂扫光，按下可用按钮和导航项时 MUST 有缩放及发光反馈，且 MUST NOT 阻断操作或重建可复用页面。系统开启「减少动态效果」时 MUST 保留配色并关闭这些新增动效。霓虹样式 MUST 只在根元素 `data-app-theme="neon"` 下生效。

#### Scenario: Reduced motion keeps the neon colors
- **WHEN** 用户选择霓虹科技，且系统开启减少动态效果
- **THEN** 深色青光配色仍在，扫光和按压动效不播放

### Requirement: Type and layout stay readable
默认浏览器设置下，正文和输入栏 MUST 为 16px，常用操作和表格文字 MUST NOT 小于 14px，辅助标注 MUST NOT 小于 12px。页面标题在桌面为 32px、手机为 24px，区块标题为 20px。移动端 MUST 主要缩小大标题。宽屏 MUST 使用侧栏；680px 及以下 MUST 使用「首页、经营、市场、生活」底部导航，「生活」进入生产中心的生活页签。卖出页在宽屏 MUST 并列委托与报价，手机 MUST 按报价、委托的顺序单列。限价、数量和批数 MUST 保留原生输入语义。

#### Scenario: Narrow viewport uses the bottom navigation
- **WHEN** 视口宽度为 680px 或更小
- **THEN** 主导航改为底部的首页、经营、市场和生活，而不是侧栏

### Requirement: Development proxy preserves game routes
网页开发和预览 MUST 默认通过 `/api` 访问 .NET，代理 MUST 转发 HTTP 与 WebSocket 并去掉该前缀，MUST NOT 改写后端路由。`npm run dev:all`、游戏与管理 Vite 配置、以及 `dev:all:stop` MUST 从仓库根目录 `.env` 读取 `MARKETERA_API_URL`、`MARKETERA_WEB_URL`、`MARKETERA_ADMIN_URL`、`MARKETERA_ADMIN_UI_URL` 和 `MARKETERA_INTERNAL_PORT`；进程环境变量 MUST 覆盖 `.env`，`.env` 未写的项 MUST 回退到 `.env.example` 中的同名项。MUST NOT 在启动脚本里硬编码端口或自动改用备用端口。端口已被占用时 MUST 在启动前失败，并提示修改 `.env` 或执行 `npm run dev:all:stop`。`npm run dev:all` MUST 同时启动游戏 API、管理 API、游戏 Vue 和管理 Vue；游戏 Vite 代理与 `dev:all` 传给子进程的 `MARKETERA_API_URL` MUST 相同。一次 Ctrl+C MUST 向这四个子进程发送停止信号，并在宽限期后以 SIGKILL 清理仍占用 `.env` 配置端口的监听进程，父进程 MUST 在子进程结束后退出，MUST NOT 在终端已回到提示符后继续向同一终端输出 API 日志。`npm run dev:all:stop` MUST 只结束 `.env`（含回退）所列端口上的监听。单独托管 `dist/` 时 MUST 配置相同代理，或在构建前用 `VITE_MARKETERA_API_URL` 指向可访问的 API；HTTPS 页面 MUST 使用 HTTPS API。数据库凭据 MUST NOT 交给前端。

#### Scenario: Dev-all reads listen URLs from dotenv
- **WHEN** `.env.example` 把 `MARKETERA_API_URL` 设为 `http://127.0.0.1:5050`，且开发者的 `.env` 未覆盖该项
- **THEN** `node scripts/dev-all.mjs --dry-run` 打印的游戏 API 地址是 `http://127.0.0.1:5050`，且 Vite 代理目标相同

#### Scenario: Busy configured port blocks start
- **WHEN** `.env` 中的 `MARKETERA_API_URL` 对应端口已被占用
- **THEN** `npm run dev:all` 在启动子进程前失败，并提示修改 `.env` 或运行 `npm run dev:all:stop`

#### Scenario: Dev-all interrupt does not orphan the API
- **WHEN** 开发者在 `npm run dev:all` 运行期间按下 Ctrl+C
- **THEN** 游戏 API、管理 API、游戏页面和管理页面均停止，终端不再继续打印来自这些进程的请求日志

#### Scenario: Dev-all stop clears listeners by port
- **WHEN** 开发者执行 `npm run dev:all:stop` 且默认端口上仍有 dev-all 留下的监听进程
- **THEN** 这些进程被结束，对应端口不再处于 LISTEN 状态

#### Scenario: Api prefix is removed
- **WHEN** 浏览器请求开发服务器的 `/api/market`
- **THEN** 游戏 API 收到的路径是 `/market`

### Requirement: Browser end-to-end verification
活跃网页客户端 MUST 在 `client/webui` 提供基于真实浏览器的端到端（E2E）自动化测试，覆盖游客浏览、注册登录、生产排队、资产页、限价单核对与活动订单、生活说明页，以及退出登录。E2E MUST 通过 Vite 开发服务器与游戏 API 联动（与本地开发相同的 `/api` 代理和目标 `MARKETERA_*` 地址），MUST NOT 使用 jsdom 或演示存档代替真实后端。运行仓库根目录 `npm run test:e2e`（`e2e-web` 包中的 Playwright 配置、Vite 入口与用例）时，若未已有监听进程，MUST 自动启动游戏 API 与游戏 Vite（经 `e2e-web/vite.game.config.ts` 代理 `client/webui`）；已手动运行 `npm run dev:all` 或等价服务时 MAY 复用现有进程。首次使用前 MUST 在 `e2e-web` 执行 `npm install` 与 `npx playwright install chromium`。E2E 需要可连接的 PostgreSQL（与 API 启动要求相同）；无数据库时 API 无法就绪，测试失败并视为环境未满足，而不是产品行为回归。

#### Scenario: E2E exercises the public market and a signed-in trade flow
- **WHEN** 开发者在配置好 `.env` 与 PostgreSQL 后执行 `npm run test:e2e`
- **THEN** Playwright 打开游戏站点，游客可进入交易市场与商品详情且不能下单，注册登录后可安排生产、查看资产、核对并提交限价单、在活动订单页看到委托，并可退出登录
