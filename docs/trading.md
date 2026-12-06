# 交易版参考

[用户需求](user-rq.md)是唯一需求来源。本文说明当前限价订单簿的规则、接口和配置。

## 市场规则

- 只有一个主市场，品类为 `grain`（粮食）、`cloth`（布匹）、`iron`（铁料）。价格和余额使用整数分（fen），客户端以金币显示（100 分 = 1 金币）。真人新账号默认有 `1000000` 分（10,000 金币）、无持仓。
- 玩家提交限价买单或卖单，不直接向 NPC 买卖。买单价高优先、卖单价低优先，同价先到先得。连续交易按订单簿中先挂的一方的限价成交，允许部分成交，未成交余量可撤销。不允许自成交：连续交易中若新单遇到自己的对手单，新单余量取消；闭市和集合竞价阶段拒绝与本人挂单交叉的新单。
- 买单冻结剩余货款和预计佣金，卖单冻结剩余商品；若首笔卖出所得可能不足以支付最低佣金，也冻结相应差额。可用资金或库存不足时拒绝下单；撤单或到期解冻未成交余量占用的资金和库存。
- 买卖双方分别按各自订单的累计成交额收取万分之 5 的佣金，四舍五入到分，最低 50 分（0.5 金币）。每笔成交只收累计应付与已收的差额；未成交不收费。暂不引入 T+1、整手限制、印花税、贷款或存款利息。
- 行情以最后成交价为准，无新成交则不变；买一和卖一来自实际挂单，没有对应挂单时为 `null`。不使用固定价差或按成交量自动调价。每日限价区间为参考昨收的 ±10%，四舍五入到分且最低为 1 分，超出区间的限价单会被拒绝。新世界无昨收时使用初始参考价：`grain` 10,000 分、`cloth` 15,000 分、`iron` 20,000 分；迁移旧交易快照时，没有昨收字段则以存档的最后行情价为参考。
- 行情图显示最近 30 个游戏日的日 K 与当日小时分时。日 K 用真实成交的开、高、低、收绘制，无成交日不生成 K 线；当日尚未收盘时使用最新成交价作为当前收价。当日分时记录 06:00–22:00 已经过的游戏小时，使用该小时最新成交价，无成交则沿用行情价；不补未来和夜间点。旧存档不回填无法还原的 K 线和分时数据。
- 日成交额以撮合发起方分类，参考 [Databento 逐笔成交的 `side` 字段](https://databento.com/docs/schemas-and-data-formats/trades)；连续撮合直接使用新单方向，不按价格涨跌推断。[港交所](https://www.hkex.com.hk/Services/Trading/Securities/Overview/Trading-Mechanism?sc_lang=en)将集合竞价标记为独立成交类型；游戏也将其成交额单列，不分摊给主动买卖。三个分类相加即该商品当日总成交额，不含佣金。
- 新世界有 10,000 个机器人，每个初始资金为 9,999,999 金币，并持有每种商品各 1,000 件。每个游戏小时，机器人撤掉自己的剩余单，再随机选择买、卖或不操作，与玩家遵循相同的资金、库存、撮合和佣金规则。恢复存档时保留全部已有机器人；不足 10,000 个时补足，新建的机器人使用相同的初始资金和库存。已有机器人的持仓仅在首次迁移旧交易快照时初始化，见[运行与持久化](#运行与持久化)。

### 交易时段（游戏时间）

| 时间 | `phase` | 规则 |
|---|---|---|
| 22:00–次日 06:00 | `closed` | 22:00 撤销当日未成交余量；收盘价为当天最后成交价，无成交则沿用昨收。收盘后立即以该收盘价更新 `previousClose` 和次日限价区间，预约单按新区间校验，并进入次日集合竞价。闭市期间不撮合。 |
| 06:00–07:00 | `auction` | 可挂单或撤单，不立即撮合。进入此阶段时清空上一交易时段的 `open` 和 `close`。 |
| 07:00–22:00 | `continuous` | 07:00 先按最大成交量、最小未匹配量、最接近昨收的顺序选出统一竞价成交价，仍并列取较低价。竞价有成交时该价为开盘价；否则以连续交易第一笔成交为开盘价。此后按价格、时间优先连续撮合。 |

## 客户端行情入口

首页 → 交易市场（商品行情列表）→ 商品详情（限价下单、日 K、当日分时和五档盘口入口）。游客可查看行情、图表和盘口；下单需要登录。五档盘口可返回原商品详情，详情页可返回市场列表。场景导入和预览步骤见[小游戏接入指南](../client/minigame/README.md#account-and-trading-screen)。

- 两张价格主图均保留左侧金币价格轴，右轴将同一高度的价格换算为涨跌幅：`(价格 / 参考昨收 − 1) × 100%`。日 K 主图的右轴以所选 K 线的 `previousClose` 为基准，默认选择最新一根；切换日期时参考值随之切换。开、高、低、收仍是价格，颜色仍由收价与开盘价的比较决定，不按相对昨收的涨跌幅着色。所选日详情以该日 `close`（未收盘时为当前收价）相对其 `previousClose` 计算涨跌幅，带正负号并保留两位小数。所选日无可用昨收时保留价格图和原有明细，涨跌幅显示 `—`，右轴不显示推测的百分比刻度。
- 当日分时用图表响应顶层 `previousClose` 作为右轴的固定基准，虚线标出同一价格对应的 `0%`；当天收盘后也不换成次日的参考价。新世界尚无昨收时使用商品初始参考价，不将该价格用于填补无法还原的历史昨收。
- 分时价格线和日 K 主图下方都有共用时间轴的成交额柱图。每根柱按同一时段的成交额堆叠红色（主动买入）、绿色（主动卖出）、灰色（集合竞价），纵轴单位为金币；已知零不画柱，部分时段缺统计时在该时段底部以短横线提示，全部缺失则提示数据不可用。

## 持仓与成交记录

- 「我的持仓」中每个已有持仓的商品有「卖出」按钮，进入只填写该商品限价卖单的页面，并显示可卖数量和行情参考。可卖数量取 `/portfolio` 的 `availableQuantity`；为零或持仓加载、刷新失败时入口不可用。核对与确认时均按客户端最新持仓检查，服务端仍执行最终库存与限价校验。确认使用现有 `POST /market/orders`（`side: "sell"`），不会按买一自动定价或保证成交；提交后沿用持仓、活动订单与成交记录的刷新流程。
- 持仓成本按加权平均计算：买入成交额及佣金计入成本，卖出按数量比例扣减成本，剩余持仓的平均成本不变。卖出已实现盈亏 = 成交额 − 卖出佣金 − 分摊成本。
- 当前市值 = 总持仓量 × 估值单价；有买一时使用买一，否则回退到最后行情价。持仓的 `bid` 字段始终是估值单价，不一定是市场买一，也不代表全部持仓能按此价格成交。`valuationUsesLastPrice` 为 `true` 表示使用了回退价格。未实现盈亏为市值减成本，盈亏率以成本为基数。
- 成交记录只列本账号的实际成交，不含未成交的订单或他人的成交；一张订单可有多笔成交。旧存档的余额、真人持仓及其已有成本和成交记录保留，缺失的成交和成本不补算；成本未知的持仓清仓后，重新买入才开始累计成本。机器人的持仓初始化见[运行与持久化](#运行与持久化)。

## HTTP 接口

需要认证时发送 `Authorization: Bearer TOKEN`。POST 请求体使用 JSON。

| 接口 | 认证 | 请求 / 成功响应 |
|---|---|---|
| `POST /accounts` | 无 | `{username,password}` → `{username,token}`；创建账号并登录 |
| `POST /sessions` | 无 | `{username,password}` → `{username,token}`；登录已有账号 |
| `GET /session` | Bearer | `{username}`；验证现有会话 |
| `GET /market` | 公开 | `{hour,quotes,serverTime,phase,revision}`；每条报价为 `{category,price,bid,ask,previousClose,lowerLimit,upperLimit,open,close,bids,asks}` |
| `GET /market/chart?category=grain` | 公开 | `{category,day,previousClose,intraday,candles,turnover}`；`intraday` 为 `{hour,price,turnover}`，`candles` 为 `{day,open,high,low,close,previousClose,turnover}`；两者按时间升序 |
| `GET /market/history?category=grain` | 公开 | 兼容接口 `{category,points}`；最多 720 个 `{hour,price}` 点，`hour` 为累计小时 |
| `POST /market/orders` | Bearer | `{category,side,quantity,limitPrice,gameDay,sentAt}` → 订单对象 |
| `GET /market/orders` | Bearer | 本账号的活动订单数组，按 `id` 升序排列 |
| `POST /market/orders/{id}/cancel` | Bearer | `{gameDay,sentAt}` → 撤单后的订单对象 |
| `GET /portfolio` | Bearer | `{cash,availableCash,holdings}`；每项为 `{category,quantity,availableQuantity,totalCost,averageCost,bid,valuationUsesLastPrice,marketValue,unrealizedPnl,unrealizedPnlPercent}` |
| `GET /portfolio/trades?offset=0&limit=20` | Bearer | `{trades,nextOffset}`；从新到旧，每笔为 `{hour,category,side,quantity,price,total,cash,realizedPnl,fee}`，没有下一页时 `nextOffset` 为 `null` |

**图表。** 图表的 `day` 从 0 开始，`intraday.hour` 为当天游戏小时，价格以分为单位。响应顶层的 `previousClose` 仍是当前游戏日的固定参考价，收盘后不会提前切换到次日参考价。每根 K 线新增 `previousClose`（整数分或 `null`），表示该 K 线所属游戏日的参考昨收。旧存档未记录某根 K 线的昨收时，可使用同一天的 `DayPreviousClose`（仅存档当日）或该日保存的 06:00 价格还原；无法还原时返回 `null`，不以其他日期的价格替代。旧版 API 缺少 K 线 `previousClose` 时，仅同一天的 K 线可使用顶层参考，其他日期显示 `—`；显式 `null` 始终表示不可用。

**图表成交额。** `turnover` 为 `{buy,sell,auction}`，各字段为整数分；顶层对应当日累计，K 线内对应该线所属游戏日，分时点内仅对应当前小时（不是累计）。07:00 集合竞价金额记在 07:00 的 `auction`。统计随交易世界保存，当日累计在游戏日切换时归零。没有完整统计的历史 K 线或分时点，以及升级时已有成交但没有完整统计的当日，其 `turnover` 为 `null`，不使用部分金额或零代替；升级后新小时正常统计。旧版 API 缺少字段时客户端仍展示价格，金额用 `—` 表示；无法按分精确表示的金额同样显示 `—`。

**行情。** `hour` 是累计游戏小时，`hour % 24` 为当前游戏时刻的小时数。`serverTime` 是服务端 Unix 毫秒时间戳。`revision` 在同一 API 进程内随每次小时推进、成功下单和成功撤单递增，重启后重置，不是持久化序号。`open` 和 `close` 在尚无对应价格时为 `null`。闭市期间的 `previousClose` 和上下限对应即将开盘的交易时段。`bids` 和 `asks` 各最多五档，分别按价格从高到低、从低到高排列，每档 `{price,quantity}` 是同价活动订单的未成交数量合计，没有挂单时返回空数组。闭市和集合竞价期间展示等待开盘的挂单。

**订单。** 订单对象为 `{id,category,side,quantity,limitPrice,remaining,status,hour}`。`id` 为数字，`hour` 为提交时的累计游戏小时，`quantity` 是原始数量，`remaining` 是未成交数量；撤单响应仍保留该数量，但订单已不再活动。活动状态包括 `queued`（闭市预约）、`open`（待成交）、`partial`（部分成交）；操作响应也可返回 `filled`（全部成交）或 `cancelled`（已取消）。撤单只取消余量，不撤销已有成交。旧的即时报价成交端点已移除；成交记录仍从 `GET /portfolio/trades` 获取。

**资金、持仓与成交。** `cash` 和 `quantity` 是总额和总持仓量，`availableCash` 和 `availableQuantity` 扣除了冻结部分。价格和金额使用分；`averageCost` 可以是小数，`unrealizedPnlPercent` 以百分数返回（例如 `2.5` 表示 `2.5%`）。成交 `total` 不含佣金，`cash` 是该笔成交后的总余额。`fee` 是该笔新增佣金，可为 0，旧记录未保存佣金时为 `null`。成本或盈亏未知时为 `null`，买入成交的 `realizedPnl` 也为 `null`。

**提交与撤单。** `side` 为 `buy` 或 `sell`，`quantity` 和 `limitPrice` 均为正整数，限价以分为单位。两种操作都需要 `gameDay`（最近显示的行情 `hour` 除以 24 后向下取整）和 `sentAt`（发送时按服务端时钟估算的 Unix 毫秒时间戳）。预约次日订单时仍提交当前行情的 `gameDay`，不是次日。客户端用 HTTP 往返时间的中点和 `serverTime` 估算时钟偏差；没有 HTTP 测量时，可先用推送快照的 `serverTime` 和本地接收时间估算。

- **HTTP 409 `stale_request`**：`sentAt` 比服务端当前时间早 **超过 1000 毫秒**，且 `gameDay` 早于当前游戏日；两个条件必须同时成立。
- **HTTP 400 `price_out_of_band`**：限价超出当前公布的上下限；**HTTP 400 `insufficient_cash` / `insufficient_inventory`**：可用资金或库存不足。
- **HTTP 404 `order_not_found`**：撤单时该 ID 已不是本账号的活动订单，例如已全部成交或到期。

跨日超时或超出价格区间时，刷新行情并由用户重新确认，不要自动重试。如果操作结果不明，先核对活动订单、成交记录和持仓，再决定是否重新提交。

## WebSocket 行情推送

登录后，连接 `/market/stream`，并在打开后发出的第一条**文本**消息中发送 JSON `{"token":"TOKEN"}`（不是 URL 查询参数）。服务端验证会话后立即发送行情快照，此后在每次游戏小时推进或成功下单、撤单后推送新快照。每条都是完整的 `{hour,quotes,serverTime,phase,revision}` JSON 文本消息，与 `GET /market` 结构相同，不包含个人订单或持仓。独立读取的 `serverTime` 可以不同；较慢的连接可能跳过中间快照，因此推送不是逐笔事件日志。

浏览器使用原生 `WebSocket`，微信端使用 `wx.connectSocket`。访客和推送不可用时约每 15 秒轮询；登录后收到首份快照即切换到推送。断线后客户端约 3 秒后尝试重连，等待期间回退到轮询；会话失效时需重新登录。手动刷新仍可通过 HTTP 取行情。

## 部署与 Web 前端

浏览器部署使用 Cocos Creator 生成的 Web 平台构建产物，不另行实现一套前后端分离的网页。Docker 构建只在镜像内的 `index.html` 加入 `marketera-api=same-origin` 元数据，客户端因此忽略场景的 `PlayScreen.Api Base Url`，使用当前页面的协议、主机和端口访问 API 和 `/market/stream`。场景、原始导出目录和开发预览不受影响；独立部署时仍可配置完整 API Origin。完整 Creator 工程、场景、资源和构建配置应继续由 Cocos Creator 管理；仓库中的 `client/minigame/assets/scripts/` 是源码，不能直接作为构建产物或替代 Creator 工程。发布 GitHub Release 时，macOS Runner 使用 `scripts/build-cocos-web.sh` 调用 Cocos Creator CLI，将产物作为构建上下文传给 Docker；Docker 镜像在 API 进程内托管 Cocos Web 文件，使用户通过容器根地址访问相同的 Cocos 前端。本地 `scripts/build-docker.sh` 先构建或检查 `web-build/index.html`；直接执行 `docker build` 不会生成 Web 产物，缺少入口时不会生成镜像。发布前必须配置完整工程、启动场景和 API 地址，并记录实际构建配置及基础路径。

## 运行与持久化

后端使用 ASP.NET Core / .NET 10，客户端使用 Cocos Creator 3.x。Docker 内的浏览器产物强制使用同源 API；本地 Creator 预览仍可在 `PlayScreen.Api Base Url` 指向 `http://127.0.0.1:5000`。部署数据库使用 `192.168.31.250:5432` 上的 PostgreSQL；凭据在仓库根目录 `.env` 配置。本地测试仍可使用文件快照。

| 配置项 | 环境变量 | 默认值 / 用途 |
|---|---|---|
| `Trading:TimeZone` | `Trading__TimeZone` | `Asia/Shanghai`；服务端推进时区 |
| `Trading:UseFileSnapshots` | `Trading__UseFileSnapshots` | 默认 `false`（PostgreSQL）；设为 `true` 可在本地开发和测试中使用文件 |
| `Trading:SnapshotPath` | `Trading__SnapshotPath` | 仅文件模式使用；默认 `App_Data/trading-world.json`，相对路径从 API 内容根目录解析 |
| `ConnectionStrings:Postgres` | `ConnectionStrings__Postgres` | 用 PostgreSQL 关系表保存交易世界；直接配置时优先于 `.env` |
| PostgreSQL 字段 | `POSTGRES_HOST`、`POSTGRES_PORT`、`POSTGRES_DATABASE`、`POSTGRES_USER`、`POSTGRES_PASSWORD` | 仓库根目录 `.env`；主机默认 `192.168.31.250:5432`，数据库默认为 `marketera` |

服务端本地时间从 08:01 到 22:00 每分钟推进一个游戏小时，从 22:25 到次日 08:00 每 25 分钟推进一个游戏小时。交易不推进时钟，也没有公开的手动推进接口。API 进程离线或机器休眠期间世界不推进；重启或从长时间休眠唤醒后，从下一个计划时刻继续，不补跑错过的时段。

Docker 镜像默认 `Trading__UseFileSnapshots=true`。即使已传入 `POSTGRES_*`，只要该值为 `true`，API 仍只使用文件快照。可用 `docker exec marketera printenv Trading__UseFileSnapshots` 核对运行中容器的实际值，不会输出数据库密码。要改为 PostgreSQL，需要以 `Trading__UseFileSnapshots=false` 重建容器，单纯重启不会更新环境变量。重建前请备份容器内的快照，尤其是没有挂载数据卷时。

进程环境变量优先于 `.env` 的同名字段；完整的 `ConnectionStrings__Postgres` 优先于两者。文件模式行为不变；切换到 PostgreSQL 时不会自动导入本地 JSON 快照。

### PostgreSQL 关系表与升级

API 在 PostgreSQL 模式启动时先应用 EF Core 迁移。只有关系表中尚无交易世界时，才检查旧 `world_snapshots` 表的 `Id=2` 交易快照。如果该行存在，则一次性、原子地导入；之后启动以关系表为准，不重复导入。`Id=1` 是已退役的店铺世界，不读取也不修改；`Id=2` 也保持原样，仅供只读查阅，关系表发生写入后便不再反映当前状态。全新数据库直接使用关系表，不创建旧表。缺少数据库凭据、连接或迁移失败、待导入的旧数据无效时，API 启动失败，不回退到文件模式，也不以新世界掩盖无效旧数据。

交易引擎仍在内存运行，持久化时按变更行增量写入，并将一次更新原子提交。账号只保存密码哈希，不保存明文密码；余额、持仓、成交、活动订单和行情历史继续持久化。恢复时根据活动订单的未成交数量及累计成交额重建冻结资金和冻结商品数量。会话令牌和行情 `revision` 仍是进程内状态；令牌过期或 API 重启后需用原账号重新登录，`revision` 重置。表清单见[后端架构](architecture/trading-backend.md)。

沿用旧 PostgreSQL 数据库升级前，先停掉旧 API 实例，再备份数据库。使用专用数据库和数据库角色，授予运行 EF 迁移所需的 DDL 权限，以及读取旧交易行和读写关系数据所需的数据权限。只启动一个新实例。需要回滚时，停止新实例并恢复升级前的备份，再运行旧版；保留的旧交易行只能用于查看过时数据，不会反向同步关系表中的新交易。

首次加载没有机器人库存迁移标记的旧交易快照时，将每个已有机器人的每种商品总持仓设为恰好 1,000 件（覆盖旧数量，不是增发 1,000 件）。余额、真人持仓和活动订单保持不变。迁移完成标记 `BotStartingInventoryApplied` 随交易世界持久化；之后恢复时保留已有机器人交易后的实际数量，不再重置。恢复时补建的机器人也以每种商品各 1,000 件起步。

每个交易世界只能由一个活跃的 API 实例管理，即使使用 PostgreSQL 也不能多实例共享同一世界。对外部署使用 HTTPS 和 WSS；反向代理必须支持 `/market/stream` 的 WebSocket 升级，微信小游戏需配置对应的 request 和 socket 合法域名。

真实 PostgreSQL 集成测试通过 `MARKETERA_TEST_POSTGRES` 显式启用：设为测试数据库连接串后运行 `dotnet test MarketEra.sln`。测试角色须能创建和删除隔离的 schema；请使用非生产数据库。
