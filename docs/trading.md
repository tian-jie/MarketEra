# 交易版参考

[用户需求](user-rq.md)是唯一需求来源。本文说明经营世界的限价订单簿及交易 API。商品、机器人、`/living`、`/admin`、清档与部署见[实物经济](living.md)。

## 市场规则

- 只有一个主市场，使用[经营世界的商品目录](user-rq.md#新世界默认商品与配方)。价格和余额使用整数分（fen），客户端以金币显示（100 分 = 1 金币）。真人新账号默认有 `1000000` 分（10,000 金币）、无持仓。
- 玩家提交限价买单或卖单，不直接向 NPC 买卖。买单价高优先、卖单价低优先，同价先到先得。连续交易按订单簿中先挂的一方的限价成交，允许部分成交，未成交余量可撤销。不允许自成交：连续交易中若新单遇到自己的对手单，新单余量取消；闭市和集合竞价阶段拒绝与本人挂单交叉的新单。
- 玩家和机器人买单冻结剩余货款和预计佣金，卖单冻结剩余商品；若首笔卖出所得可能不足以支付最低佣金，也冻结相应差额。可用资金或库存不足时拒绝下单；撤单或到期解冻未成交余量占用的资金和库存。城市采购不冻结货款、不受预算限制；只在撮合成交时由系统补足货款和买方佣金。
- 买卖双方分别按各自订单的累计成交额收取万分之 5 的佣金，四舍五入到分，最低 50 分（0.5 金币）。每笔成交只收累计应付与已收的差额；未成交不收费。暂不引入 T+1、整手限制、印花税、贷款或存款利息。
- 行情以最后成交价为准，无新成交则不变；买一和卖一来自实际挂单，没有对应挂单时为 `null`。不使用固定价差或按成交量自动调价。每日限价区间为参考昨收的 ±10%，四舍五入到分且最低为 1 分，超出区间的限价单会被拒绝。新世界无昨收时使用商品目录的初始参考价。
- 行情图显示最近 30 个游戏日的日 K 与当日小时分时。日 K 用真实成交的开、高、低、收绘制，无成交日不生成 K 线；当日尚未收盘时使用最新成交价作为当前收价。当日分时记录 06:00–22:00 已经过的游戏小时，使用该小时最新成交价，无成交则沿用行情价；不补未来和夜间点。旧存档不回填无法还原的 K 线和分时数据。
- 日成交额以撮合发起方分类，参考 [Databento 逐笔成交的 `side` 字段](https://databento.com/docs/schemas-and-data-formats/trades)；连续撮合直接使用新单方向，不按价格涨跌推断。[港交所](https://www.hkex.com.hk/Services/Trading/Securities/Overview/Trading-Mechanism?sc_lang=en)将集合竞价标记为独立成交类型；游戏也将其成交额单列，不分摊给主动买卖。三个分类相加即该商品当日总成交额，不含佣金。
- 新经营世界有 160 个机器人（激进型、保守型各 80），以及一个代表 160 名居民、不可登录的市场买家。[城市需求](user-rq.md#城市居民)和机器人价格信号见[经营说明](living.md#游戏与管理)。城市采购计入主市场成交额，遵守实际撮合和佣金规则。

### 交易时段（游戏时间）

| 时间 | `phase` | 规则 |
|---|---|---|
| 22:00–次日 06:00 | `closed` | 22:00 撤销当日未成交余量；收盘价为当天最后成交价，无成交则沿用昨收。收盘后立即以该收盘价更新 `previousClose` 和次日限价区间，预约单按新区间校验，并进入次日集合竞价。闭市期间不撮合。 |
| 06:00–07:00 | `auction` | 可挂单或撤单，不立即撮合。进入此阶段时清空上一交易时段的 `open` 和 `close`。 |
| 07:00–22:00 | `continuous` | 07:00 先按最大成交量、最小未匹配量、最接近昨收的顺序选出统一竞价成交价，仍并列取较低价。竞价有成交时该价为开盘价；否则以连续交易第一笔成交为开盘价。此后按价格、时间优先连续撮合。 |

## 140 天自主运行报告

`MarketEra.Sim --city-rations` 使用与 API 空存储启动相同的默认城市世界和逐小时规则。它在内存中推进 3,360 个游戏小时，不加入玩家、不额外注入订单或资金，也不读写正在运行的世界。只观察基础口粮（`ration`，不是原粮 `grain`）；普通衣服采购仍照常运行。

- `day` 从 1 开始；每行在 `game_hour = day × 24` 取样，统计上一交易日已完成的成交和消费，下一轮居民需求尚未开始。
- `previous_close_fen` 和 `close_fen` 是前收与当日收盘价（100 分 = 1 G），第 1 天前收取初始参考价。`open_fen`、`high_fen`、`low_fen` 取实际成交；无成交时留空，`volume` 为 0，收盘价沿用前收。
- `city_stock` 是日末库存；`city_bought`、`city_consumed` 分别是当日买入和实际消费量（份）；`city_unmet` 是当轮未满足的需求，不是累计欠额。`city_cash_fen` 是日末账面余额；新世界为 0，不代表城市不能付款。

以下历史观测均早于衣服发放周期调整为 240 小时。旧预算版第 29 天起无口粮成交，140 天日末库存均为 0，共满足 2,182 / 22,400 份需求。取消预算但没有阻尼时，最高收盘价为 3,846,789.25 G，第 140 天存 2,224 份，累计满足 11,341 / 22,400 份。加入[城市报价阻尼](living.md#游戏与管理)后，最高收盘价降至 92.97 G（第 54 天首次出现），第 100 天首次有日末库存（17 份），第 140 天收于 89.29 G、库存 3,667 份，累计满足 10,338 / 22,400 份。这些是模拟观测，不是价格或库存的验收阈值。

## 客户端行情入口

首页 → 交易市场（商品行情列表）→ 商品详情（限价下单、日 K、当日分时和五档盘口入口）。游客可查看行情、图表和盘口；下单需要登录。五档盘口可返回原商品详情，详情页可返回市场列表。场景导入和预览步骤见[小游戏接入指南](../client/minigame/README.md#account-and-trading-screen)。

在 [Vue Web UI](../client/webui/README.md) 中，五档盘口直接显示在商品详情页；独立的「活动订单」页可撤销未成交余量，「资产与仓库」提供持仓卖出入口和分页成交记录。核对订单前不发送写请求，确认时按当前涨跌停及最新可卖数量再次校验。提交或撤单后刷新行情、持仓、活动订单及最近成交；网络错误或异常响应无法确认订单结果时，提示核对，不自动重试。

网页端使用 TDesign 的语义化主题令牌和操作、反馈组件；橘红经典定制品牌色阶，深蓝科技和霓虹科技基于 TDesign 深色模式。三种主题共用 `rem` 字号层级。主题存于 `localStorage` 的 `marketera-webui-theme`，保留 `warm` 和 `tech`，新增 `neon`；霓虹样式仅在根元素的 `data-app-theme="neon"` 下生效。页面扫光使用独立装饰层，不捕获点击或影响路由组件复用；新增动效仅在 `prefers-reduced-motion: no-preference` 时启用。

持仓卖单在宽屏把委托表单与报价并列，窄屏按报价、表单顺序显示；核对区域、错误和订单状态就地显示。限价、数量和批数保留原生输入语义与现有校验。买入委托提供「以涨停价买入」，卖出委托提供「以跌停价卖出」；按钮读取已填写的正整数数量，使用当前行情区间端点直接调用现有下单接口，不跳过客户端校验或服务端最终校验。

- 经营页的卡片列表延伸至页面底部的可用区域；仅在价格输入框或操作确认控件显示时预留对应空间，并尽量保留滚动位置。
- 采集与制造可指定批数并追加顺序工作队列，包括正在进行的同一工作；每个账号最多 1000 个等待批次，当前执行的一批不计入，超出时 `/living/actions` 返回 `work_queue_full`。工作入口位于队列列表之前，当前工单按钮高亮并逐秒显示当前提交任务全部剩余批次的预计真实时间和追加入口，不包含之后排队的其他任务。排队任务可取消，逐批完成与跳过原因以经营接口返回为准。
  网页配方弹窗的单批和十批加减按钮共用当前队列容量边界，不改变手动输入校验或生产提交协议。

经营响应的 `serverTime` 和 `workCompletesAt` 是服务端时间及按时区内的游戏时钟推进时刻推算的当前提交任务预计完成时间（Unix 毫秒）。它包含正在执行的一批和该任务尚未开始的批次，不包含其后排队的其他任务；配方工时变更只影响后续批次，因此会在刷新后调整。客户端使用请求往返中点估算时钟偏差，逐秒倒计时；到零后等待服务器确认而不自行结算，并尝试刷新。服务器停机、休眠、延迟或网络变化可能改变预计时间；刷新后重新校准。为了限制计算，超过 10,000 游戏小时或超出可表示日期的任务不提供预计完成时间，旧服务端未提供时也显示不可用。
- 两张价格主图均保留左侧金币价格轴，右轴将同一高度的价格换算为涨跌幅：`(价格 / 参考昨收 − 1) × 100%`。日 K 主图的右轴以所选 K 线的 `previousClose` 为基准，默认选择最新一根；切换日期时参考值随之切换。开、高、低、收仍是价格，颜色仍由收价与开盘价的比较决定，不按相对昨收的涨跌幅着色。所选日详情以该日 `close`（未收盘时为当前收价）相对其 `previousClose` 计算涨跌幅，带正负号并保留两位小数。所选日无可用昨收时保留价格图和原有明细，涨跌幅显示 `—`，右轴不显示推测的百分比刻度。
- Web 日 K 与下方成交额柱使用相同的游戏日悬停区域及同一张明细卡。明细包括开、高、低、收、相对悬停日昨收的涨跌幅、成交量（件）及分项成交额（金币）。涨跌幅计算与所选日详情一致，但使用悬停日期的数据；昨收未知时显示 `—`。悬停不改变已选日期或右轴基准，分时图行为不变。
- 当日分时用图表响应顶层 `previousClose` 作为右轴的固定基准，虚线标出同一价格对应的 `0%`；当天收盘后也不换成次日的参考价。新世界尚无昨收时使用商品初始参考价，不将该价格用于填补无法还原的历史昨收。
- 分时价格线和日 K 主图下方都有共用时间轴的成交额柱图。每根柱按同一时段的成交额堆叠红色（主动买入）、绿色（主动卖出）、灰色（集合竞价），纵轴单位为金币；已知零不画柱，部分时段缺统计时在该时段底部以短横线提示，全部缺失则提示数据不可用。

## 持仓与成交记录

- 「我的持仓」中每个已有持仓的商品有「卖出」按钮，进入只填写该商品限价卖单的页面，并显示可卖数量和行情参考。可卖数量取 `/portfolio` 的 `availableQuantity`；为零或持仓加载、刷新失败时入口不可用。核对与确认时均按客户端最新持仓检查，服务端仍执行最终库存与限价校验。确认使用现有 `POST /market/orders`（`side: "sell"`），不会按买一自动定价或保证成交；提交后沿用持仓、活动订单与成交记录的刷新流程。
- 持仓成本按加权平均计算：买入成交额及佣金计入成本，卖出按数量比例扣减成本，剩余持仓的平均成本不变。卖出已实现盈亏 = 成交额 − 卖出佣金 − 分摊成本。
- 当前市值 = 总持仓量 × 估值单价；有买一时使用买一，否则回退到最后行情价。持仓的 `bid` 字段始终是估值单价，不一定是市场买一，也不代表全部持仓能按此价格成交。`valuationUsesLastPrice` 为 `true` 表示使用了回退价格。未实现盈亏为市值减成本，盈亏率以成本为基数。
- 成交记录只列本账号的实际成交，不含未成交的订单或他人的成交；一张订单可有多笔成交。恢复存档时余额、真人持仓及其已有成本和成交记录保留，缺失的成交和成本不补算；成本未知的持仓清仓后，重新买入才开始累计成本。

## HTTP 接口

### 双进程管理边界

- 游戏 API 公开路径和 `/market/stream` 不变，也不映射 `/admin`。仅其进程持有 `TradingHost`、`TradingWorker`、数据库上下文以及世界初始化和 reset。
- 独立管理 API 只暴露 `/admin` HTML 与 `/admin/api/v1`。未认证 JSON 返回 401；CSRF、登录和写操作使用专用 HTTPS Cookie，旧 HTML 未登录仍跳转 `/admin/login`。
- 管理进程通过 `InternalApi:BaseUrl` 单向调用游戏进程的 `/internal/admin/v1/*`，不发送令牌或浏览器 Cookie/Authorization。地址必须指向 `InternalApi:Port` 对应的独立 HTTP listener。公开监听拒绝内部路径，内部监听拒绝公开路径及 SPA 回退。公开游戏接口需要的玩家 `Authorization: Bearer` 仍由 `/api/*` 同源代理正常转发。
- `/admin/api/v1/csrf` 返回 `{requestToken}`；登录后刷新令牌再写。读接口为 `session`、`rules`、`city`、`city/history?page=1`、`bots`、`bots/history?page=1`。编辑 `POST rules/command` 只接受封闭的 `AdminRuleCommand` 单记录字段，游戏在 `TradingHost` 锁内基于当前规则校验、持久化。
- Vue 列表与编辑器使用 `GET rules/tables`、`GET rules/table/{table}`、`GET rules/editor/{table}?key=&parent=`；响应显式提供字段、表头、行、选项、锁定和可空状态，选项为 `{value,label}`。Vue 不复刻 C# 领域规则。

需要认证时发送 `Authorization: Bearer TOKEN`。POST 请求体使用 JSON。

| 接口 | 认证 | 请求 / 成功响应 |
|---|---|---|
| `POST /accounts` | 无 | `{username,password}` → `{username,token}`；创建账号并登录 |
| `POST /sessions` | 无 | `{username,password}` → `{username,token}`；登录已有账号 |
| `GET /session` | Bearer | `{username}`；验证现有会话 |
| `GET /market` | 公开 | `{hour,quotes,serverTime,phase,revision}`；每条报价为 `{category,price,bid,ask,previousClose,lowerLimit,upperLimit,open,close,bids,asks}` |
| `GET /market/chart?category=grain` | 公开 | `{category,day,previousClose,intraday,candles,turnover}`；`intraday` 为 `{hour,price,turnover}`，`candles` 为 `{day,open,high,low,close,previousClose,turnover,volume}`；两者按时间升序 |
| `GET /market/history?category=grain` | 公开 | 兼容接口 `{category,points}`；最多 720 个 `{hour,price}` 点，`hour` 为累计小时 |
| `POST /market/orders` | Bearer | `{category,side,quantity,limitPrice,gameDay,sentAt}` → 订单对象 |
| `GET /market/orders` | Bearer | 本账号的活动订单数组，按 `id` 升序排列 |
| `POST /market/orders/{id}/cancel` | Bearer | `{gameDay,sentAt}` → 撤单后的订单对象 |
| `GET /portfolio` | Bearer | `{cash,availableCash,holdings}`；每项为 `{category,quantity,availableQuantity,totalCost,averageCost,bid,valuationUsesLastPrice,marketValue,unrealizedPnl,unrealizedPnlPercent}` |
| `GET /portfolio/trades?offset=0&limit=20` | Bearer | `{trades,nextOffset}`；从新到旧，每笔为 `{hour,category,side,quantity,price,total,cash,realizedPnl,fee}`，没有下一页时 `nextOffset` 为 `null` |
| `GET /living` | Bearer | 配方、可用资金、库存、耐久资产、生产队列与跳过原因；详见[经营 API](living.md#http-与存储) |
| `POST /living/actions` | Bearer | `{action:"produce"或"craft",item,quantity}` 提交生产，或 `{action:"cancel-work",reference}` 取消排队；成功返回操作后的经营快照 |

**图表。** 图表的 `day` 从 0 开始，`intraday.hour` 为当天游戏小时，价格以分为单位。响应顶层的 `previousClose` 仍是当前游戏日的固定参考价，收盘后不会提前切换到次日参考价。每根 K 线新增 `previousClose`（整数分或 `null`），表示该 K 线所属游戏日的参考昨收。旧存档未记录某根 K 线的昨收时，可使用同一天的 `DayPreviousClose`（仅存档当日）或该日保存的 06:00 价格还原；无法还原时返回 `null`，不以其他日期的价格替代。旧版 API 缺少 K 线 `previousClose` 时，仅同一天的 K 线可使用顶层参考，其他日期显示 `—`；显式 `null` 始终表示不可用。

**图表成交额。** `turnover` 为 `{buy,sell,auction}`，各字段为整数分；顶层对应当日累计，K 线内对应该线所属游戏日，分时点内仅对应当前小时（不是累计）。07:00 集合竞价金额记在 07:00 的 `auction`。统计随交易世界保存，当日累计在游戏日切换时归零。没有完整统计的历史 K 线或分时点，以及升级时已有成交但没有完整统计的当日，其 `turnover` 为 `null`，不使用部分金额或零代替；升级后新小时正常统计。旧版 API 缺少字段时客户端仍展示价格，金额用 `—` 表示；无法按分精确表示的金额同样显示 `—`。

**日 K 成交量。** `candles[].volume` 为该游戏日实际成交的商品总件数，连续撮合和集合竞价的每笔成交只计一次，未成交委托不计。数量随日 K 保存；已有数据库启动时补充可空列，不回填旧日 K，也不将当日升级后新增的成交量误作完整日累计。字段缺失、为 `null` 或浏览器无法精确表示时显示 `—`。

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

浏览器使用原生 `WebSocket`，微信端使用 `wx.connectSocket`。Vue 客户端每 5 秒更新经营、持仓、活动订单与首页分时数据；游客或推送未就绪时同频轮询行情，断线后下一轮重连。商品详情随行情快照更新图表；成交记录进入页面或手动刷新时读取。Cocos 客户端的行情轮询间隔约 15 秒，断线约 3 秒后重连。会话失效时需重新登录。

## 部署与 Web 前端

活跃的 [Vue Web UI](../client/webui/README.md) 开发和预览时默认通过 `/api` 代理访问 .NET，代理转发 HTTP 与 WebSocket 并去掉这一前缀，不更改后端路由。网页资产估值为 `/portfolio` 的总现金加商品持仓估值；它不将仓库中的独立耐久物品另行计价。

现有 Docker 发布仍使用 Cocos Creator 生成的 Web 产物。Docker 构建只在镜像内的 `index.html` 加入 `marketera-api=same-origin` 元数据，客户端因此忽略场景的 `PlayScreen.Api Base Url`，使用当前页面的协议、主机和端口访问 API 和 `/market/stream`。场景、原始导出目录和开发预览不受影响；独立部署时仍可配置完整 API Origin。完整 Creator 工程、场景、资源和构建配置应继续由 Cocos Creator 管理；仓库中的 `client/minigame/assets/scripts/` 是源码，不能直接作为构建产物或替代 Creator 工程。发布 GitHub Release 时，macOS Runner 使用 `scripts/build-cocos-web.sh` 调用 Cocos Creator CLI，将产物作为构建上下文传给 Docker；Docker 镜像在 API 进程内托管 Cocos Web 文件，使用户通过容器根地址访问相同的 Cocos 前端。本地 `scripts/build-docker.sh` 先构建或检查 `web-build/index.html`；直接执行 `docker build` 不会生成 Web 产物，缺少入口时不会生成镜像。发布前必须配置完整工程、启动场景和 API 地址，并记录实际构建配置及基础路径。

双进程生产发布保留上述单游戏/Cocos 镜像能力，另用 `Dockerfile.admin` 和 `scripts/publish-backend.sh` 发布独立管理进程。`publish-backend.sh` 默认构建活跃 Vue 游戏并复制到游戏发布目录 `wwwroot`；`--cocos` 复用 `web-build`，`--api-only` 不带静态文件。使用 [nginx 配置](../deploy/nginx.marketera.conf)在唯一公网 listener 按 `/admin` 分流；`/api/` 去前缀转发游戏 HTTP/WS，普通 `/` 访问游戏 API 托管的 SPA。[双容器配置](../deploy/compose.yaml)使用私有网络地址 `http://game-api:5101`，不映射或代理内部端口。默认发布会把 `client/adminui` Vue 管理端与独立管理 API 一同托管；仅 `--api-only` 回退到既有 C# 页面。管理已知深链接返回 SPA 入口，未知路由、缺失资产和 API 返回 404；API 未认证返回 401，CSP 不允许 inline script。游戏仍接受 Docker 默认的 `http://+:8080` 绑定并额外监听独立内部端口。

运行入口按用途分为三组：

1. 本地开发：`npm run dev:all` 同时启动活跃 Vue 游戏和游戏 API；`npm run dev:admin` 同时启动游戏、管理、管理 UI 和同源代理，访问 `/admin`。
2. 发布产物：`npm run publish:backends` 或 `sh scripts/publish-backend.sh [--webui|--cocos|--api-only]` 生成 `artifacts/game-api/` 和 `artifacts/admin-api/`。
3. Docker 部署：先准备 `.env`，再执行 `npm run docker:game`、`npm run docker:admin` 或直接运行对应的 `docker build`；最后执行 `npm run deploy:compose`。Compose 不生成 TLS，公开部署需另配置可信 HTTPS/nginx。

## 运行与持久化

后端使用 ASP.NET Core / .NET 10，客户端使用 Cocos Creator 3.x。Docker 内的浏览器产物强制使用同源游戏 API；本地 Creator 预览仍可在 `PlayScreen.Api Base Url` 指向 `http://127.0.0.1:5000`。部署数据库使用 `192.168.31.250:5432` 上的 PostgreSQL；凭据在仓库根目录 `.env` 配置。没有 Web 根目录时游戏 API 不注册静态文件中间件。独立管理进程不依赖 Cocos 产物；可用 `dotnet run --project src/MarketEra.Admin.Api -- --prompt-admin-password` 在交互终端隐藏输入密码，无人值守时配置 `Admin__PasswordHash`。后台的 HTTPS、凭据与双进程配置见[管理后台说明](../src/MarketEra.Admin.Api/Admin/README.md)。

| 配置项 | 环境变量 | 默认值 / 用途 |
|---|---|---|
| `Trading:TimeZone` | `Trading__TimeZone` | `Asia/Shanghai`；服务端推进时区 |
| `ConnectionStrings:Postgres` | `ConnectionStrings__Postgres` | 用 PostgreSQL 关系表保存交易世界；直接配置时优先于 `.env` |
| PostgreSQL 字段 | `POSTGRES_HOST`、`POSTGRES_PORT`、`POSTGRES_DATABASE`、`POSTGRES_USER`、`POSTGRES_PASSWORD` | 仓库根目录 `.env`；主机默认 `192.168.31.250:5432`，数据库默认为 `marketera` |
| `InternalApi:Port` | `InternalApi__Port` | 游戏内部 listener 默认 5101，不发布到公网 |
| `InternalApi:BindAddress` | `InternalApi__BindAddress` | 默认 `localhost`；可在 Docker 内绑定 `0.0.0.0`，但不映射内部端口 |
| `InternalApi:BaseUrl` | `InternalApi__BaseUrl` | 管理端调用的游戏内部地址，本机默认 `http://127.0.0.1:5101`，Compose 为 `http://game-api:5101` |

服务端全天每现实分钟推进一个游戏小时，夜间不减速。交易不推进时钟，也没有公开的手动推进接口。API 进程离线或机器休眠期间世界不推进；重启或从长时间休眠唤醒后，从下一个计划时刻继续，不补跑错过的时段。

本地运行和 Docker 镜像都只使用 PostgreSQL 保存世界，没有文件模式。

进程环境变量优先于 `.env` 的同名字段；完整的 `ConnectionStrings__Postgres` 优先于两者。启动不导入任何快照数据，世界只保存在关系表中。

### PostgreSQL 关系表与初始化

生活经济配置在 `living_settings`、`living_catalog`、`living_recipes`、`living_recipe_inputs` 中保存，建库时随种子数据写入初始商品目录和配方。配方用商品作为产出主键，工具和耗材引用目录；旧技能与生活字段不参与游戏，耗材用配方与商品组成主键。`/admin` 在宿主锁内从当前配置校验和提交；必须随商品一起存在的配方可在同一次保存中写入。生活运行状态仍在 `trading_worlds.LivingState`，不写入规则配置。

`/admin/city` 读取当前世界的居民与城市系统采购账号实际持仓，按口粮、普通衣服的日均需求计算库存可维持天数、储备目标和本轮缺口；`/admin/bots` 读取最后提交的机器人工单快照；`/admin/bots/history` 每页显示至多 30 个有记录的游戏日。城市概况不新增持久化字段，仍由现有世界状态和持仓派生。每次成功推进世界时，把推进前的工单和空闲状态计入刚结束的 `[hour, hour + 1)`，在同一次提交中增量更新 `trading_bot_work_days` 的该日记录。未推进、失败回滚或重启不追加工时。旧库启动时创建空历史表，不回填旧数据；显式清档同时清除此表。

`GET /admin/city/history?page=1` 仅限管理员，每页最多显示 30 个日末快照。推进至 00:00 后取样，归入刚结束的游戏日；居民数、日末库存及当日入库、出库与世界一起提交到 `trading_city_warehouse_days`，失败回滚不留记录。日初库存和累计发放量随世界状态保存；当日出库为累计发放量之差，当日入库为 `日末库存 − 日初库存 + 当日出库`。因此买入后立即发放也计入两者。普通保存及重启不生成历史行。旧库缺表时创建空表，已有表新增可空流水列；旧行及缺少日初数据的记录不回填流水，无城市状态不采样，显式清档会清除此表。

`living_recipes.ToolHours`（`/living` 中为 `toolHours`）是可空的每批工具耐久小时。设定时可合用多件未挂牌、未冻结的工具，在开工检查通过后一次扣除；最后一件部分损耗的工具锁定至完工。留空沿用单件工具覆盖全部工时的旧规则。启动时对已有关系库只新增可空列，不重写旧配方。

后台「配方耗材」按目录中的产出商品分组；有配方的商品可新增耗材、修改耗材商品或用量，并经确认删除；未配置配方时提示先新增。商品最多一份生产配方，基础原料不能有耗材，奢侈品必须至少保留一项，重复耗材及其他无效配置也会被拒绝。修改只影响后续开工的批次，已开工任务的投入不回算；新增、修改和删除均沿用现有配置校验与持久化。

商品目录和配方耗材分组均可直达该商品的生产配方，修改每批产量和游戏小时数，采集与制造共用该配置。新世界口粮链配方见[经营说明](living.md#游戏与管理)；初始化将产量和工时写入 `living_recipes`，耗材写入 `living_recipe_inputs`。每批最多 100 件。旧超限配方和队列允许恢复，但不能开启超限产量的新批次或追加超过上限的等待批次；管理员可逐条下调旧配方。已开工批次保留原投入和工时。

本期新世界不开放住房，不写入住房配置或房源；住房相关表仅为兼容保留。二手实例只用于农具和工具；新商品和衣服按数量交易。奢侈品从产出起按游戏时间折旧，默认 3,250 游戏日，到期移除并取消受影响的卖单。工具随作业损耗；衣服不因个人使用磨损，均不可维修。

API 启动时按 EF Core 模型建表，不使用迁移机制，也不写迁移历史。空存储只初始化经营世界，写入默认行情、160 个经营机器人、零余额城市买家、默认商品目录和配方。城市买家余额、库存数量和订单走交易关系表，库存批次、本轮未满足需求、累计实际消费和机器人报价累计走同一事务的 `trading_worlds.LivingState`。已有城市存档沿用原余额和库存，没有城市库存时按零库存恢复；无需迁移，恢复的城市买单不再冻结资金，后续按[库存天数策略](living.md#游戏与管理)计算采购限价。

旧城市存档首次由新版 API 启动时，普通和华丽衣服的商品设计耐久都更新为 240 游戏小时；已有批次和在制工单不回算。城市从上一次衣服需求刷新起按 240 小时计算下一轮，并保存周期基准；当前缺口、库存和累计发放量保留。旧衣服采购单撤销，在下一个连续交易小时按新库存目标重挂；口粮采购不受影响。

已移除 `Living__Enabled` 配置和旧交易模式。已有经营存档按原样恢复；不含经营状态的旧交易存档会使启动失败，不会自动转换、替换或清除。只有确认放弃旧档后，才可对当前数据库结构执行[显式清档](living.md#切换清档)，也可以改用隔离的空 schema。

交易引擎仍在内存运行，持久化时按变更行增量写入，并将一次更新原子提交。账号只保存密码哈希，不保存明文密码；余额、持仓、成交、活动订单和行情历史继续持久化。恢复时根据活动订单的未成交数量及累计成交额重建冻结资金和冻结商品数量。会话令牌和行情 `revision` 仍是进程内状态；令牌过期或 API 重启后需用原账号重新登录，`revision` 重置。表清单见[后端架构](architecture/trading-backend.md)。

检测到旧的 EF 迁移历史表时会拒绝启动，不自动重建，也不支持在该 schema 内清档；请使用隔离的空 schema。请使用专用数据库和数据库角色，授予建表所需的 DDL 权限以及读写关系数据所需的数据权限。只启动一个新实例。

API 恢复城市经营存档时，机器人少于 160 个则按原编号之后顺序补足并立即保存，保留已有账户、工单、订单和居民状态；达到或超过 160 个时不增删。该操作无需清档或改变数据库结构。

每个交易世界只能由一个活跃的 API 实例管理，即使使用 PostgreSQL 也不能多实例共享同一世界。对外部署使用 HTTPS 和 WSS；反向代理必须支持 `/market/stream` 的 WebSocket 升级，微信小游戏需配置对应的 request 和 socket 合法域名。

真实 PostgreSQL 集成测试通过 `MARKETERA_TEST_POSTGRES` 显式启用：设为测试数据库连接串后运行 `dotnet test MarketEra.sln`。测试角色须能创建和删除隔离的 schema；请使用非生产数据库。
