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
网页开发和预览 MUST 默认通过 `/api` 访问 .NET，代理 MUST 转发 HTTP 与 WebSocket 并去掉该前缀，MUST NOT 改写后端路由。默认 UI 地址为 `http://127.0.0.1:5173`，游戏 API 为 `http://127.0.0.1:5000`，并可用 `MARKETERA_WEB_URL` 与 `MARKETERA_API_URL` 覆盖。未设置 `MARKETERA_API_URL` 且 `127.0.0.1:5000` 已被占用时，`npm run dev:all` MUST 改用 `5050`、`5051`、`5080`、`5100` 中第一个空闲端口，游戏 API 与 Vite 代理 MUST 使用同一个地址，并在启动日志中说明原端口已被占用。`--dry-run` MUST 仍打印配置中的默认地址，MUST NOT 因端口占用而改写。`npm run dev:all` MUST 同时启动游戏 API、管理 API、游戏 Vue 和管理 Vue。管理页面默认地址为 `http://127.0.0.1:5174/admin/`，管理 API 默认为 `http://127.0.0.1:5444`，并可用 `MARKETERA_ADMIN_UI_URL` 与 `MARKETERA_ADMIN_URL` 覆盖。一次 Ctrl+C MUST 向这四个子进程发送停止信号，并在宽限期后以 SIGKILL 清理仍占用这些默认端口的监听进程，父进程 MUST 在子进程结束后退出，MUST NOT 在终端已回到提示符后继续向同一终端输出 API 日志。若仍有残留监听，MUST 可用 `npm run dev:all:stop` 按 `MARKETERA_API_URL`、`MARKETERA_WEB_URL`、`MARKETERA_ADMIN_URL` 和 `MARKETERA_ADMIN_UI_URL` 端口结束监听。单独托管 `dist/` 时 MUST 配置相同代理，或在构建前用 `VITE_MARKETERA_API_URL` 指向可访问的 API；HTTPS 页面 MUST 使用 HTTPS API。数据库凭据 MUST NOT 交给前端。

#### Scenario: Busy default API port
- **WHEN** 未设置 `MARKETERA_API_URL`，`127.0.0.1:5000` 已被占用，且 `5050` 空闲，开发者运行 `npm run dev:all`
- **THEN** 游戏 API 与 Vite 代理都使用 `http://127.0.0.1:5050`，启动日志说明 5000 已被占用

#### Scenario: Dev-all interrupt does not orphan the API
- **WHEN** 开发者在 `npm run dev:all` 运行期间按下 Ctrl+C
- **THEN** 游戏 API、管理 API、游戏页面和管理页面均停止，终端不再继续打印来自这些进程的请求日志

#### Scenario: Dev-all stop clears listeners by port
- **WHEN** 开发者执行 `npm run dev:all:stop` 且默认端口上仍有 dev-all 留下的监听进程
- **THEN** 这些进程被结束，对应端口不再处于 LISTEN 状态

#### Scenario: Api prefix is removed
- **WHEN** 浏览器请求开发服务器的 `/api/market`
- **THEN** 游戏 API 收到的路径是 `/market`
