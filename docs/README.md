# 虚拟商业街区 · 文档索引

项目代号：虚拟商业街区。当前阶段：**Phase 1 已实现**。空间化要等留存数据。

文档随阶段生长。阶段未到的规格不建文件。数值先在模拟里站住，再冻结进规格，再进代码。

## 状态

| 文档 | 状态 | 作用 |
|---|---|---|
| [decisions/0001-red-lines.md](decisions/0001-red-lines.md) | 生效 | 三条不可妥协的设计红线 |
| [decisions/0002-stack.md](decisions/0002-stack.md) | 生效 | 后端、数据、货币、结算进程 |
| [decisions/0004-dotnet-10.md](decisions/0004-dotnet-10.md) | 生效 | 运行时改为 .NET 10 |
| [decisions/0003-client.md](decisions/0003-client.md) | 生效 | 微信小游戏与 Cocos Creator |
| [decisions/0005-simple-ui.md](decisions/0005-simple-ui.md) | 生效 | Phase 1 只做简单操作界面 |
| [product/brief.md](product/brief.md) | 生效 | 定位、阶段门禁、Phase 1 范围 |
| [economy/model.md](economy/model.md) | 参数已冻结 | 经济规则与 Phase 0 参数表 |
| [economy/simulation.md](economy/simulation.md) | 已冻结一轮 | 7 日模拟场景、度量与通过标准 |
| [domain/mvp.md](domain/mvp.md) | 已实现 | 店铺、信誉、商会、分期、三个市场 |
| [architecture/backend.md](architecture/backend.md) | 已实现 | API、快照、Worker、Redis 可选 |
| [architecture/api.md](architecture/api.md) | 已实现 | HTTP 接口 |
| [client/minigame.md](client/minigame.md) | 已实现 | Cocos 简单操作屏 |
| [compliance/wechat-minigame.md](compliance/wechat-minigame.md) | 生效 | 微信禁区，未接支付 |
| [ops/metrics.md](ops/metrics.md) | 已实现 | 日结埋点 |

## 阶段门禁

1. **Phase 0 → Phase 1**  
   [simulation.md](economy/simulation.md) 的通过标准全部满足，参数表从「待模拟」改为「已冻结」。然后才写领域、后端、API、简单界面的命令与版面、微信禁区、经济埋点。
2. **Phase 1 → 空间化**  
   留存与经济稳定性达到 [brief.md](product/brief.md) 的指标后，才写商业街地图、店铺节点和区域设施。
3. **开付费**  
   在此之前合规只维持红线。决定收费时，再写微信虚拟支付和实名防沉迷的接入规格。

留存过线后再建立地图、店铺节点、区域设施规格。赛季科技树、品牌、雇佣、店铺转让不预建文档。

## 如何修改

- 红线、技术选型和客户端形态：新增决策记录，不改已生效记录的结论。
- 经济规则：改 [economy/model.md](economy/model.md)，并在模拟记录里留下对应的一轮结果。
- 参数数值：只在模拟通过后写入参数表的「已冻结」列。代码引用冻结值。
