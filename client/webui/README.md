# MarketEra 网页客户端（client/webui）

[Project README](../../README.md) | [简体中文项目说明](../../readme.cn.md) | [决策 0006](../../docs/decisions/0006-web-client.md)

Vue 3 + TDesign 单页应用（Vite + TypeScript + vue-router + vitest）。**活跃前端**：Cocos 2d 开发暂停，界面工作在这里进行（[用户需求 · 界面需求](../../docs/user-rq.md#界面需求)）。

## 快速开始

```sh
cd client/webui
npm install
npm run dev        # http://localhost:5173
npm test           # vitest（API 回归、设计令牌、页面渲染）
npm run build      # 产物到 dist/
npm run typecheck  # vue-tsc
```

从仓库根目录可以一键同时启动 Vue 和 .NET API：

```sh
npm run dev:all
```

UI 访问 `http://127.0.0.1:5173`，API 访问 `http://127.0.0.1:5000`。API 需要仓库根目录 `.env` 中可用的 PostgreSQL 凭据；按 `Ctrl+C` 会同时停止两个进程。需要改端口或监听地址时设置 `MARKETERA_API_URL`、`MARKETERA_WEB_URL`；`node scripts/dev-all.mjs --dry-run` 可预览实际命令。

本地与部署使用同一个经营世界版本。API 使用空 PostgreSQL schema 初始化，或恢复已有经营存档；不兼容的旧交易库不会被自动覆盖，处理见[经营部署说明](../../docs/living.md#切换清档)。

Vite 开发和预览会把 `/api/` 下的 HTTP 和 WebSocket 请求转发到 `MARKETERA_API_URL`（默认 `http://127.0.0.1:5000`）并去掉 `/api`。单独运行 Vite 时也需要运行 API。独立托管 `dist/` 时，在站点配置相同代理，或在构建前设置 `VITE_MARKETERA_API_URL` 为可访问的 API 基础地址；HTTPS 页面使用 HTTPS API。无需把数据库凭据交给前端。

管理端由独立的 `client/adminui` Vue/TDesign 项目和 `MarketEra.Admin.Api` 提供。可运行 `scripts/dev-admin.mjs` 由同源代理分流 `/admin`，但不要和 `npm run dev:all` 同时启动同一个游戏 API。公开游戏 bearer 与 `/api` HTTP/WebSocket 正常转发，管理 Cookie 不跨到游戏 API，公开代理不连接游戏内部 listener。只有管理进程按 `InternalApi__BaseUrl` 调用游戏内部接口，不需要令牌。

## 页面

| 路由 | 内容 |
|---|---|
| `/#/` | 世界首页：小镇公告板与世界时间、「去工坊」「逛集市」入口、可用金币与资产估值、工坊近况、集市行情和未开放的小镇远景 |
| `/#/production` | 生产中心：服务端配方、批量采集与制造、生产队列与取消排队、常用库存；本期没有住房入口，二手页签暂无交易操作 |
| `/#/market` | 公开的商品行情列表，点击商品进入详情 |
| `/#/market/item/:category` | 交易阶段、报价与涨跌停、日 K、当日分时、成交额与五档盘口；悬停日 K 或下方成交额柱查看对应日期的开高低收、较昨收涨跌幅、成交量及分项成交额；登录后核对并提交限价买卖单 |
| `/#/market/orders` | 活动订单及未成交数量，登录后可撤单 |
| `/#/life` | 城市需求说明，没有个人属性、技能或消费操作 |
| `/#/assets` | 账号金币、资产估值、商品库存及独立耐久物品；持仓、可卖数量与分页成交记录 |
| `/#/assets/sell/:category` | 从「我的持仓」进入；商品和卖出方向固定，填写限价及数量后核对、确认 |

## 视觉规格

- **TDesign Web**：全站复用官方按钮、面包屑、标签、分段单选、警示、空状态及弹窗；颜色、边框、间距和圆角引用 TDesign 语义令牌。表格、图表与需要原生键盘提示和必填校验的输入保留 HTML/SVG 语义。
- **字号**：各页及配方弹窗共享 `tokens.css` 中的 `rem` 字号。按默认根字号计算：页面标题桌面 32px、手机 24px，区块标题 20px，正文与输入栏 16px，表格与操作至少 14px，辅助文字至少 12px。两种主题共用此层级，由 `tests/design-tokens.test.ts` 回归验证。
- **主题**：点击页头显示当前主题名称的按钮，依次切换「橘红经典」（默认）、「深蓝科技」和「霓虹科技」。刷新后沿用上次选择。霓虹科技提供青色网格、页面切换扫光和按钮按压反馈；系统开启「减少动态效果」时保留外观，不播放新增动画。
- **响应式**：宽屏使用侧栏；680px 及以下改用「首页、经营、市场、生活」底部导航，「生活」进入生产中心的生活页签。持仓卖单在宽屏并列显示委托和报价，在手机上先显示报价，再显示委托。参见[界面需求](../../docs/user-rq.md#界面需求)。

## API 与账号

- 未登录即可查看游戏内行情、世界时间、图表和五档盘口。登录或注册游戏账号后，可下限价单、撤销剩余订单并查看个人成交记录，也可看到服务端账本与生产数据。闭市委托为预约单；提交不代表成交。若操作结果不明，先核对活动订单、持仓和成交记录，不要重复提交。会话令牌保存在当前标签页的 `sessionStorage`，不保存密码，也不读取旧的 `marketera-webui-v01` 演示存档。
- 生产提交和取消以 API 响应为准，客户端不自行扣费、扣料或入库。最多可等待 1000 批，正在开工的一批不占等待名额；可直接输入批数，也可用「−」「＋」每次增减 1 批，或用「−10」「＋10」每次增减 10 批，按钮调整不会越过 1 批和当前可追加批数的边界。遇到请求失败会提示；没有可用快照时显示空状态，不补造数据；已有快照可保留并标记更新失败。
- 参见 [API 协议](../../docs/trading.md#http-接口)。首页目标卡只保留未开放说明，不展示假进度。

## 目录结构

```text
src/styles/tokens.css   设计令牌（配色、字号、主题）
src/styles/app.css      响应式布局与业务视图样式
src/store/world.ts      API 会话、行情订阅和经营快照
src/pages/              首页、经营、市场、商品详情、订单、生活与资产
src/components/         配方卡、批量安排弹层、行情图表与限价单表单
tests/                  vitest 用例
```
