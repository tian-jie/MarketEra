# Phase 1 API

- 状态：已实现
- 日期：2026-11-28

价格、成交、税、租金、风险和贷款只在 `MarketEra.Economy` 里计算。玩家进局现金是期初禀赋，不记入 faucet。没有玩家之间的转账接口。

世界参数来自 `scenarios/phase0-parameters.json`。进局现金 `JoinGrantFen` 为 300000 分。领域见 [mvp.md](../domain/mvp.md)，存储见 [backend.md](backend.md)。

## 时钟

世界从 tick 0 开始。动作排到下一个 tick，`POST /world/advance` 结算。拨过每天第 24 tick 时日结。`World:AutoAdvanceSeconds` 大于 0 时由后台任务每周期推进 1 tick。

## 身份

请求头 `X-Player-Id` 或 `Authorization: Bearer`。两者同时出现时必须指向同一个玩家。

`POST /sessions/dev` 给已有玩家签发令牌。`POST /sessions/wechat` 在配置了 AppId 和 AppSecret 时用 code 换开放身份，并创建或找回店铺，返回 `token` 和 `playerId`。没配置时返回 503，正文 `wechat_not_configured`。

## 接口

| 方法 | 路径 | 作用 |
|---|---|---|
| POST | `/players` | 创建玩家和店铺 |
| GET | `/players/{id}` | 现金、库存、能力、困境、银行贷款、商会贷款、分期、信誉、仓库上限、已接合同 |
| GET | `/players/{id}/ledger` | 现金流水 |
| POST | `/players/{id}/actions` | 经营动作 |
| GET | `/markets/{region}` | NPC 价、价格带、挂单 |
| POST | `/world/advance` | `{"ticks": n}`，n 为 1 到 24 |
| GET | `/world` | tick、日、守恒差额 |
| GET | `/leaderboards/assets` | 净资产 |
| GET | `/leaderboards/reputation` | 信誉 |
| POST | `/guilds` | 创建商会 |
| POST | `/guilds/{id}/join` | 加入 |
| GET | `/guilds/{id}` | 成员、池现金、留言 |
| POST | `/guilds/{id}/messages` | 留言，最长 200 字 |
| POST | `/sessions/dev` | 开发令牌 |
| POST | `/sessions/wechat` | 微信 code |
| GET | `/ops/daily` | 最近一个完整日的铸币、销毁、守恒、困境占比、成交件数 |

动作类型：`buyFromNpc`、`sellToNpc`、`placeOrder`、`acceptNpcContract`、`completeNpcContract`、`trainSkill`、`drawLoan`、`repayLoan`、`buyInsurance`、`invest`、`processCraft`、`setInstallment`、`guildDonate`、`guildBorrow`、`guildRepay`。

`placeOrder` 必填 `region`。`acceptNpcContract` 和 `completeNpcContract` 忽略客户端传来的金额。拒绝时 HTTP 200，`accepted:false` 和原因码。

## 不做

虚拟支付、地图、跨区成交、玩家之间直接转账。
