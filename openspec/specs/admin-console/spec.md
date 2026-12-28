# admin-console Specification

## Purpose

独立管理进程查看并逐条修改经济参数，展示可改库存的城市概况和只读的机器人现况。游戏 API 是唯一写入者，玩家凭据不能进入管理会话。

## Requirements

### Requirement: Admin process does not own the world
`MarketEra.Admin.Api` MUST 是独立 ASP.NET 进程，MUST NOT 注册数据库、`TradingHost` 或世界推进任务。游戏 API MUST 保持唯一的世界和数据库写入者。浏览器 MUST 通过同源 `/admin` 与 `/admin/api/v1` 访问管理端。公开游戏路径、`/market/stream` 和游戏网页 MUST 保持不变。反向代理 MUST 按路径分流。公开游戏 Bearer MUST 正常转到游戏 API。浏览器 MUST NOT 直达 `/internal/admin/*`，管理 Cookie MUST NOT 发给游戏上游。管理端 MUST NOT 提供游戏 SPA 回退。未知后台路径 MUST 返回 404。缺少管理员凭据时 MUST 隐藏管理入口。

#### Scenario: Player token cannot open admin
- **WHEN** 请求只携带游戏账号 Bearer，没有管理员会话
- **THEN** 管理 JSON 返回 401，且不暴露管理数据

### Requirement: Admin session is a separate cookie
只有管理员 MUST 能使用 HTTPS 专用 Cookie。Cookie MUST 为 `HttpOnly`、`Secure`、`SameSite=Strict`，路径限定 `/admin`，有效期两小时，密码哈希变化后 MUST 立即失效。普通玩家凭据 MUST NOT 登录管理端。本地 `npm run dev:all` MUST 从进程环境 `Admin__Password`、否则仓库根目录 `.env` 的 `Admin__Password`、否则 `.env` 的 `Admin_Password` 读取明文密码。密码 MUST 至少 12 个字符，只传给管理 API 子进程，并在该进程内哈希为 `Admin:PasswordHash`。已有 `Admin__PasswordHash` 时 MUST 保持该哈希，MUST NOT 被明文覆盖。该命令 MUST NOT 在终端提示或打印密码；密码缺失或过短时 MUST 在启动其他进程前失败。交互式 `--hash-admin-password` MUST 仍只在管理进程内生成哈希。无人值守部署 MUST 使用 `Admin__PasswordHash`，MUST NOT 把明文或生产哈希提交到仓库。`GET /admin/api/v1/csrf` MUST 允许取得 `{requestToken}`。登录、登出和写操作 MUST 校验防伪令牌，登录后写之前 MUST 刷新令牌。未认证 JSON MUST 返回 401；旧 HTML 未登录 MUST 跳转 `/admin/login`。所有管理响应 MUST 使用 `Cache-Control: no-store`。

#### Scenario: Write without a fresh token is rejected
- **WHEN** 管理员提交规则命令，但没有当前防伪令牌
- **THEN** 命令不生效

### Requirement: Rule edits are single typed commands
管理端 MUST 允许查看、调整并保存已开放商品目录、初始参考价、原料产量和工时、制造配方及耐久。本期 MUST NOT 启用住房或添加其他唯一实例商品。修改初始参考价 MUST NOT 改写已运行市场的最新价或历史成交。后台 MUST 使用蓝色主题，按商品、配方、耗材展示关系表格，MUST NOT 要求编辑整份 JSON。

#### Scenario: Reference price does not rewrite trades
- **WHEN** 管理员修改某商品的初始参考价
- **THEN** 该商品已有最新价和历史成交保持不变

### Requirement: Catalog edits stay within one recipe
管理员 MUST 可以逐条修改，并新增开放类别的商品和配方。每个商品最多一份生产配方。基础原料 MUST NOT 有耗材。奢侈品配方 MUST 至少保留一项耗材。不符合规则的变更 MUST NOT 生效。已发布商品的 ID、类别和等级 MUST 保持不变。

#### Scenario: Bad ingredient change does not save
- **WHEN** 管理员删除奢侈品配方的最后一项耗材
- **THEN** 该变更不生效，已保存配方仍保留至少一项耗材

### Requirement: Game host applies one command
编辑 MUST 先验证管理员会话，再经配置的游戏内部 HTTP 地址单向调用，MUST NOT 使用服务间令牌或管理端数据库连接。目录和配方命令 MUST 是封闭、强类型的单条 `AdminRuleCommand`。人口参数 MUST 使用另一条封闭、强类型的单条命令，一次提交机器人数量和居民比率。两种命令都 MUST NOT 发送整份规则或世界快照。游戏 `TradingHost` MUST 在现有锁内读取当前状态、校验、落库并生效。无效配置 MUST NOT 部分生效。现货交易历史、已开工作业和已有实例 MUST NOT 被静默重置。列表和编辑器的字段、表头、选项、锁定和可空状态 MUST 由后端 DTO 提供，选项为 `{value,label}`。Vue MUST NOT 复制领域校验。数字字段从输入到请求 MUST 保留精确字符串，MUST NOT 经过 JavaScript Number。

#### Scenario: Invalid command does not partially apply
- **WHEN** 一条规则命令含有无效字段
- **THEN** 当前规则、在制作业和已有实例都保持原状

#### Scenario: Invalid population command does not resize bots
- **WHEN** 人口命令的居民比率非法
- **THEN** 机器人数量、在岗状态、居民数和已有机器人实例都保持原状

### Requirement: Internal listener stays private
游戏内部端口默认 MUST 为 5101，本机绑定 `localhost`，Docker 内可以绑定所有接口但 MUST NOT 映射或公开代理该端口。管理端默认调用 `http://127.0.0.1:5101`，Compose MUST 使用 `http://game-api:5101`。公开监听 MUST 拒绝内部路径，内部监听 MUST 拒绝公开路径和 SPA 回退。调用 MUST NOT 携带浏览器 Cookie 或 Authorization。生产反向代理若终止 TLS，只 MAY 从明确配置的可信代理转发 `X-Forwarded-Proto`。

#### Scenario: Public port hides the internal API
- **WHEN** 客户端访问游戏公开端口上的 `/internal/admin/`
- **THEN** 响应为 404，内部命令没有执行

### Requirement: City page edits the population mix
「城市概况」MUST 展示本轮锁定居民数，并允许管理员填写机器人数量和居民比率后保存。居民数、日均需求、可维持天数、本轮未满足需求和 30 天储备目标 MUST 只读。当前库存的修改规则见「Logged-in admins can set city stock」。库存 MUST 只计已入库数量。概况 MUST 列出基础口粮、高级口粮、普通衣服、华丽衣服、首饰、装饰品和精致家具。日均需求 MUST 显示长期日均的精确值，160 名居民的装饰品 MUST 显示 0.16，不得显示为 0 或 1；可维持天数 MUST 用这个精确日均计算。没有城市状态时 MUST 显示明确空态，且 MUST NOT 提交人口参数。「城市历史」MUST 按游戏日从新到旧分页，每页最多 30 条，并列出这七种商品各自的入库、出库和结余。未知入库或出库 MUST 保持 JSON `null` 并显示为 `—`。机器人数量和居民比率从输入到请求 MUST 保留精确字符串。

#### Scenario: Missing city state is empty
- **WHEN** 当前世界没有城市状态
- **THEN** 城市概况显示明确空态，而不是零库存假数据

#### Scenario: Saving the mix leaves the current cycle unchanged
- **WHEN** 管理员把机器人数量改为 80、居民比率改为 1，且保存成功
- **THEN** 两个参数已保存，本轮居民数和本轮缺口保持保存前的值，七种需求商品的入库库存已按推算的下一轮居民数等比缩放

#### Scenario: Invalid mix shows the rejection
- **WHEN** 管理员提交超出允许范围的机器人数量或居民比率
- **THEN** 页面保留原参数，并显示保存失败

#### Scenario: Overview lists the seven demand goods
- **WHEN** 管理员打开有城市状态的概况，且锁定居民数为 160
- **THEN** 页面同时列出七种需求商品，装饰品日均需求为 0.16

#### Scenario: Historical gap stays blank
- **WHEN** 某日历史没有装饰品入库和出库
- **THEN** 这两个字段显示为 `—`，基础口粮和普通衣服的原记录仍在

### Requirement: Logged-in admins can set city stock
已登录管理员 MUST 能用 `POST /admin/api/v1/city/stock` 把这座城市目录里的一批已有商品写成 0 到 2147483647 的绝对可用数量。成功后 `GET /admin/api/v1/city` MUST 立即返回新数量；数量为 0 时该商品 MUST 仍留在七种目录中。`GET /admin/api/v1/city/stock-adjustments` MUST 能读到操作者、城市、商品、改前数量、改后数量和服务器时间。城市不存在、商品不在该城市目录、数量非法、列表为空或商品重复时，整次请求 MUST 失败，库存和留痕都保持原值。

Vue 城市概况（`/admin/city`）在城市已启用时，仓库表已列出商品的当前库存 MUST 可改为 `0`…`2147483647` 的整数并保存。保存 MUST 调用 `POST /admin/api/v1/city/stock`，`cityId` 来自概况，`items` MUST 只包含相对上次成功值发生变化的商品，`quantity` MUST 是 JSON 数字。无改动时 MUST NOT 发送该请求。空白、负数、小数和其它本地可判定的非法数量 MUST NOT 发送请求，页面 MUST 显示错误，草稿 MUST 恢复为上次成功值。接口拒绝时页面 MUST 显示错误，已保存库存 MUST 保持原值，草稿 MUST 恢复为该值。成功后 MUST 用该响应刷新当前库存和可维持天数。数量为 `0` 时该商品 MUST 仍在表中。

有城市时 `GET /admin/api/v1/city` 与成功的库存保存响应 MUST 都包含 `cityId` `00000000-0000-0000-0000-000000000001`。无城市时响应 MUST NOT 带 `cityId`，页面 MUST 仍显示「当前世界未启用城市」。无 Vue 资源时的服务端渲染城市页库存 MUST 仍然只读，MUST NOT 增加编辑控件。人口参数保存语义、只读列、空态，以及 `GET /admin/api/v1/city/stock-adjustments` 只读且本页不展示留痕，都保持原要求。

#### Scenario: Absolute quantity is visible on the next read
- **WHEN** 已登录管理员把基础口粮写成一个非负整数，并把普通衣服写成 0
- **THEN** 随后的城市概况里基础口粮是这个整数，普通衣服仍在目录中且数量为 0，留痕记下操作者、城市、商品、改前数量、改后数量和时间

#### Scenario: Invalid stock command writes nothing
- **WHEN** 请求里的城市不存在、商品不在目录、数量非法、列表为空或同一商品重复
- **THEN** 七种库存和已有留痕都保持失败前的值

#### Scenario: Only changed goods are submitted
- **WHEN** 管理员把仓库表里部分商品的当前库存改成合法整数并保存，其余商品保持上次成功值
- **THEN** `POST /admin/api/v1/city/stock` 的 `items` 只包含改过的商品，`quantity` 是改完后的 JSON 数字，页面用响应刷新这些库存和可维持天数

#### Scenario: Illegal draft is not written
- **WHEN** 当前库存草稿为空白、负数、小数或其它本地可判定的非法文本并保存
- **THEN** 页面不发送库存请求，显示数量错误，草稿恢复为上次成功值，已保存库存不变

#### Scenario: Rejected save keeps the last quantity
- **WHEN** 库存接口拒绝本次保存
- **THEN** 页面显示接口错误，表格中的已保存库存保持上次成功值，草稿恢复为该值

#### Scenario: Disabled city has no stock editor
- **WHEN** 当前世界未启用城市
- **THEN** 页面显示「当前世界未启用城市」，没有库存输入，也没有保存库存

### Requirement: Bot history uses recorded hours
「机器人现况」MUST 只读展示每台机器人的编号、在岗或休眠、当前工单、目标、筹款状态和剩余工时，以及在岗和休眠台数。「机器人历史」MUST 按游戏日分页，展示各商品工时、忙碌率和空闲工时。堆叠柱状图 MUST 比较采粮、做口粮、做衣服、其他生产和空闲的工时占比，纵轴固定 0%–100%。分母 MUST 是该日已记录时段的平均在岗机器人数量乘 24 小时，MUST NOT 使用固定台数、当前总台数或把休眠机器人计入分母。未记录满 24 小时的日期 MUST 用星号标注，未记录时段 MUST 留白，MUST NOT 计为空闲。休眠小时 MUST NOT 记为空闲。

#### Scenario: Partial day is not treated as idle
- **WHEN** 某游戏日只记录了部分小时
- **THEN** 未记录时段在图上留白，不计入空闲工时，该日带有未满 24 小时标记

#### Scenario: Dormant hours stay out of the capacity
- **WHEN** 某游戏小时有机器人处于休眠
- **THEN** 这些机器人不进入该小时的工时容量，也不计为空闲

### Requirement: Bot chart tooltip matches the bars
明细表忙碌率 MUST 以已记录的全部在岗机器人工时为分母。一台在岗机器人执行工单或空闲满一游戏小时各计一个工时。休眠机器人 MUST NOT 计入该分母。统计 MUST 从新版启动后的首个推进小时起算，MUST NOT 回填旧档。图表按钮 MUST 可用键盘聚焦；悬停或聚焦时 MUST 显示该日五类占比、含零的原始工时、已记录小时数和全天容量，并与柱状图使用同一分母。

#### Scenario: Tooltip uses the chart denominator
- **WHEN** 管理员聚焦某一游戏日的工时柱
- **THEN** 提示中的占比与柱状图使用同一个分母，并包含零工时类别

### Requirement: Admin UI routes and packaging
管理站 MUST 位于 `client/adminui`，使用 Vue 3、TDesign 和 `/admin/` History 路由。至少 MUST 提供会话、防伪、登录登出、规则读取与单记录编辑、城市和机器人现况及历史。`npm run dev:all` MUST 同时启动游戏 API、管理 API、游戏 Vue 和管理 Vue。游戏页面默认是 `http://127.0.0.1:5173`，管理页面默认是 `http://127.0.0.1:5174/admin/`，管理 API 默认是 `http://127.0.0.1:5444`。管理 Vite MUST 只代理 `/admin/api`，并且 MUST 为该上游设置 `X-Forwarded-Proto: https`。仓库 MUST NOT 再提供单独的 `dev:admin` 命令。

#### Scenario: Dev-all opens the game and admin
- **WHEN** 从仓库根目录运行 `npm run dev:all`
- **THEN** `http://127.0.0.1:5173` 提供游戏站，`http://127.0.0.1:5174/admin/` 提供管理站，游戏 API 与管理 API 同时在运行

#### Scenario: Dev admin passes operator username
- **WHEN** 从仓库根目录运行 `npm run dev:all` 且进程环境未设置 `Admin__Username`
- **THEN** 管理 API 子进程 MUST 收到 `Admin__Username`，取值顺序为进程环境、仓库根目录 `.env` 同名字段，否则默认为 `local-operator`

#### Scenario: Dev admin reads the password from the env file
- **WHEN** 从仓库根目录运行 `npm run dev:all`，进程环境没有 `Admin__Password`，且 `.env` 中 `Admin__Password` 或 `Admin_Password` 至少有 12 个字符
- **THEN** 管理 API 只在本进程内使用该密码的哈希，终端不出现密码提示，也不打印明文

### Requirement: Admin packaging hides missing routes
默认打包 MUST 使用 Vue。`--api-only` 没有静态资产时 MUST 保留原 C# HTML 兼容页。已知深链接 MUST 返回管理 SPA 入口；未知 `/admin` 路由、API 和资产 MUST 返回 404。图标 MUST 使用本地 SVG 组件，生产构建 MUST 拒绝含 `tdesign.gtimg.com` 的发布资源。

#### Scenario: Unknown admin route is not the game
- **WHEN** 浏览器访问一个不存在的 `/admin` 路径
- **THEN** 管理进程返回 404，而不是游戏首页
