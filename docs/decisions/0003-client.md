# 0003 · 客户端

- 状态：部分生效。Phase 1 界面范围以 [0005](0005-simple-ui.md) 为准；引擎与发行形态已被 [0006](0006-web-client.md) 取代（Cocos 2d 暂停，改用 `client/webui` Web 前端）
- 日期：2026-11-28

## 背景

Phase 1 需要一个可触达的经营界面。产品是异步经营，展示层用轻量空间感，不依赖实时同屏。

## 决策

- Phase 0 没有客户端，只用经济模拟。
- Phase 1 客户端是微信小游戏，引擎为 Cocos Creator 3.x，脚本语言 TypeScript。
- 通信为 HTTPS 上的 JSON API。登录使用 `wx.login` 的 code，由 ASP.NET Core 换会话。
- 客户端提交经营意图并渲染服务端状态。价格、成交、收益、风险和能力判定只在服务端计算。
- Phase 1 的玩法同步不使用 WebSocket。
- 商业街地图、可点击店铺节点、招牌与主色装修，放到 Phase 1 留存通过之后再做。

## 后果

- Phase 1 第一版界面是店铺、账本、能力、仓库、市场和风险结果，不是地图。
- `docs/client/minigame.md` 在 Phase 0 通过后才写，内容是登录、会话、意图和包体边界。
- 微信虚拟支付、实名和防沉迷的接入规格在决定开付费时再写。此前遵守 [0001](0001-red-lines.md)。
