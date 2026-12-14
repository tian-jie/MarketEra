# MarketEra · 文档索引

**唯一需求来源：[用户需求](user-rq.md)**。需求范围和验收以该文件为准。[交易版参考](trading.md)说明重置后的规则解释、HTTP 接口和运行配置，不新增需求，也不代表验收通过。

- [项目说明（中文）](../readme.cn.md) / [Project README (English)](../README.md)：启动、配置与客户端指引。
- [网页客户端指南](../client/webui/README.md)：Vue 3 + TDesign 界面、演示数据、主题与 `npm test`。
- [小游戏接入指南](../client/minigame/README.md)：Cocos 场景、预览和微信构建（开发暂停，见 [0006](decisions/0006-web-client.md)）。
- [决策 0006：Web 客户端](decisions/0006-web-client.md)：暂停 Cocos 2d，`client/webui` 为活跃前端。
- [交易版后端架构](architecture/trading-backend.md)：关系表、交易引擎与存储边界。
- [Agent 协作规则](../agent.md)：已确认的聊天结论如何同步到文档和自动化测试。
- [新版实物经济](living.md)：启用、清档、管理后台、玩法及接口。
- [衣食住与流通：本期规则评审](product/living-economy-review.md)：当前优先方向的冲突、压力试算及待确认取舍。
- [双市场与循环经济：产品方案](product/dual-market-economy.md) / [可研报告](economy/dual-market-feasibility.md)：远期方案与上一轮可研基线；不作为本期实施顺序或预算。
- [前期调研：挣钱与消费](product/earn-and-spend-proposal.md)：早期单链方案，保留供对照；最新方向以双市场方案为准。

## 历史文档

下列文档保留用于查阅旧版虚拟商业街区；其中的阶段门禁、验收标准、接口和设计决策不再作为交易版需求。

| 文档 | 旧版内容 |
|---|---|
| [product/brief.md](product/brief.md) | 产品定位、阶段范围及验收 |
| [domain/mvp.md](domain/mvp.md) | 店铺、信誉、商会、分期、三个市场 |
| [economy/model.md](economy/model.md)、[economy/simulation.md](economy/simulation.md) | Phase 0 经济参数及模拟标准 |
| [architecture/backend.md](architecture/backend.md)、[architecture/api.md](architecture/api.md) | 旧后端、快照与 HTTP 接口 |
| [client/minigame.md](client/minigame.md) | 旧 Cocos 店铺界面及微信自动登录 |
| [compliance/wechat-minigame.md](compliance/wechat-minigame.md)、[ops/metrics.md](ops/metrics.md) | 旧版合规笔记和日结埋点 |
| [0001: 红线](decisions/0001-red-lines.md)、[0002: 技术栈](decisions/0002-stack.md)、[0003: 客户端](decisions/0003-client.md)、[0004: .NET 10](decisions/0004-dotnet-10.md)、[0005: 简单界面](decisions/0005-simple-ui.md) | 旧版决策记录；当前技术栈见交易版参考 |
