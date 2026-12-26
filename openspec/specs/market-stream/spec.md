# market-stream Specification

## Purpose

登录后的客户端通过服务器推送接收世界时间和公开行情。推送不包含个人订单或持仓，跨日的过期命令必须作废。

## Requirements

### Requirement: Authenticated stream pushes public snapshots
登录后客户端 MUST 连接 `/market/stream`，并在打开后的第一条文本消息发送 `{"token":"TOKEN"}`，不得把令牌放在 URL。验证成功后服务端 MUST 立即发送行情快照，并在每次游戏小时推进或成功下单、撤单后推送新快照。每条消息 MUST 是与 `GET /market` 相同结构的完整公开行情，MUST NOT 包含个人订单或持仓。较慢连接可以跳过中间快照。`revision` MUST 在同一 API 进程内随小时推进、成功下单和成功撤单递增，重启后 MUST 重置，且不是持久化序号。

#### Scenario: First message authenticates the socket
- **WHEN** 已登录客户端打开 `/market/stream` 并发送会话令牌
- **THEN** 服务端返回公开行情快照，其中没有该账号的订单或持仓

### Requirement: Stale cross-day commands are rejected
用户操作 MUST 与服务器通信。当 `sentAt` 比服务器当前时间早超过 1000 毫秒，且 `gameDay` 早于当前游戏日时，下单或撤单 MUST 返回 HTTP 409 `stale_request` 且不生效。两个条件必须同时成立。预约次日订单时提交的 `gameDay` MUST 仍是当前行情日。结果无法确认时，客户端 MUST 提示先核对活动订单、成交和持仓，MUST NOT 自动重试。

#### Scenario: Old clock on the same game day still applies
- **WHEN** 请求的 `sentAt` 早于服务器超过 1000 毫秒，但 `gameDay` 仍是当前游戏日
- **THEN** 该请求不因 `stale_request` 被拒绝

### Requirement: Clients refresh without inventing fills
网页端 MUST 约每 5 秒更新经营、持仓、活动订单和首页分时；游客或推送未就绪时同频轮询公开行情，断线后下一轮重连。Cocos 客户端行情轮询间隔约为 15 秒，断线约 3 秒后重连。会话失效时 MUST 重新登录。

#### Scenario: Guest polls the public book
- **WHEN** 网页端没有登录会话
- **THEN** 它仍能按轮询看到公开行情，但不能收到需要令牌的个人数据
