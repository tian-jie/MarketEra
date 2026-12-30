# market-chart Specification

## Purpose

行情和图表只反映实际成交与实际挂单，并按游戏日展示价格、涨跌幅和分类成交额。无法还原的历史不得用零或推测值填补。

## Requirements

### Requirement: Quote comes from trades and the book
行情价 MUST 使用最后成交价；没有新成交时 MUST 保留上次价格。买一和卖一 MUST 来自实际挂单，没有对应挂单时 MUST 为空。MUST NOT 使用固定差价或按成交量自动改价。`bids` 和 `asks` MUST 各最多五档，分别按价格从高到低、从低到高排列，每档数量 MUST 是同价活动订单的未成交合计。闭市和集合竞价期间 MUST 展示等待开盘的挂单。

#### Scenario: Empty book has no bid or ask
- **WHEN** 某商品没有任何活动买单和卖单
- **THEN** 买一和卖一为空，五档买卖数组为空

### Requirement: Daily candles and intraday share a percent axis
主市场 MUST 展示最近 30 个游戏日的日 K 和当日分时。无成交日 MUST NOT 生成 K 线。当日未收盘时，当前收价 MUST 使用最新成交价。分时 MUST 记录 06:00–22:00 已经过的游戏小时，使用该小时最新成交价；该小时无成交则沿用行情价，且 MUST NOT 补未来或夜间点。左轴 MUST 为金币价格，右轴 MUST 为相对参考昨收的涨跌幅 `(价格 / 参考昨收 − 1) × 100%`。日 K 右轴和所选日涨跌幅 MUST 以该游戏日昨收为基准；分时右轴 MUST 以当天固定昨收为基准，并用虚线标出 `0%`，收盘后当天基准也 MUST NOT 切换。K 线颜色 MUST 由收价与开盘价比较决定。新世界尚无昨收时 MUST 使用商品初始参考价，且 MUST NOT 用它填补无法还原的历史昨收。历史昨收无法还原时 MUST 仍显示已有价格，涨跌幅显示 `—`，右轴 MUST NOT 绘制推测百分比。旧存档 MUST NOT 回填无法还原的 K 线或分时。

#### Scenario: Missing historical previous close
- **WHEN** 某根日 K 的昨收无法从存档还原
- **THEN** 开高低收仍可显示，涨跌幅为 `—`，右轴没有推测刻度

### Requirement: Turnover is classified once per fill
连续交易 MUST 按发起成交的新订单方向归类：新买单吃掉挂卖单为主动买入，新卖单吃掉挂买单为主动卖出。集合竞价 MUST 单独归类，不得分摊给主动买卖。每笔实际成交 MUST 只按成交价乘数量计一次，不含佣金，未成交挂单 MUST NOT 计入。三个分类相加 MUST 等于该商品该时段总成交额。已知无成交 MUST 显示为零；无法还原的数据 MUST 显示 `—`，不得冒充零。零成交 MUST NOT 画柱。日 K 成交量 MUST 为该游戏日实际成交件数，每笔只计一次。

#### Scenario: Auction fill is not an aggressive buy
- **WHEN** 一笔成交产生于 07:00 集合竞价
- **THEN** 其金额计入集合竞价，不计入主动买入或主动卖出

### Requirement: Chart hover does not change the selection
网页端悬停日 K 或其成交额柱时，MUST 共用一张明细卡，显示该游戏日开高低收、较该日昨收的涨跌幅（带正负号、两位小数）、成交量（件）以及主动买入、主动卖出和集合竞价成交额。未知项 MUST 显示 `—`。移开鼠标 MUST 关闭明细，且 MUST NOT 改变已选日期或右轴基准。

#### Scenario: Hover leaves the selected day
- **WHEN** 用户悬停一根非当前选中的日 K 后移开鼠标
- **THEN** 明细关闭，按钮选中的日期和右轴基准保持不变

### Requirement: Intraday history uses one row per hour
持久化到 `trading_intraday_points` 的分时数据 MUST 每个 `(市场, 商品, 游戏日, 游戏小时)` 键只有一行。同一键在单游戏小时内多次更新时 MUST 合并为最后一次价与累计 turnover，行为 MUST 与内存在该小时内记录分时一致。读取图表数据时 MUST NOT 依赖 `Occurrence` 列。

#### Scenario: Two updates in one hour collapse
- **WHEN** 某商品在同一游戏日 10:00–11:00 游戏小时内先有成交更新价，又有第二笔成交增加 turnover
- **THEN** 存档中该日该小时只有一条分时记录，价与 turnover 为合并后的值
