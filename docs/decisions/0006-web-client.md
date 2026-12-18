# 0006 · Web 客户端替代 Cocos 2d

- 状态：生效
- 日期：2026-12-12
- 取代：[0003](0003-client.md)、[0005](0005-simple-ui.md) 中关于 Cocos Creator 引擎、微信小游戏发行形态和界面控件范围的条款

## 背景

Phase 1 界面已在 Cocos 2d 上以程序化 UI 实现（`cocos/` + `client/minigame`）。继续在 Cocos 上迭代界面成本高，用户决定暂停 Cocos 2d 开发，改用 Web 承载前端：「设计规范里先把 cocos 2d 的开发暂停，用 web 代替」。

## 决策

- **暂停 Cocos 2d 开发**：`cocos/` 与 `client/minigame` 保留在仓库并可回归，但不再作为活跃开发目标。
- **新前端**：`client/webui` 下的 Vue 3 + TDesign 单页应用（Vite + TypeScript + vue-router + vitest）。
- **视觉规格**：参考网页原型（暖色纸面：酒红侧栏、砖红强调、米色背景）。网页端统一页面与弹窗的字号层级，现行规格见[网页客户端指南](../../client/webui/README.md)及[界面需求](../user-rq.md#界面需求)。
- **主题**：橘红经典（默认）与深蓝科技两套配色，页头「主题」按钮切换并在本机记住（界面需求 8）。
- **数据来源**：Web UI 使用 [MarketEra 游戏 API](../trading.md#http-接口)，不再读取原型演示存档。

## 后果

- 客户端指南与测试以 webui 为准：[网页客户端指南](../../client/webui/README.md)、`client/webui` 运行 `npm test`。
- 0003/0005 里「微信小游戏 / Cocos Creator 3.x」的引擎与发行形态条款不再约束新开发；产品行为仍以 `docs/user-rq.md` 为准。
- 旧 Cocos Web 构建与 Docker 托管链路（`scripts/build-cocos-web.sh`、`web-build/`）暂保留不删，是否由 webui 取代镜像内前端待定。
- webui 首页、生产中心、市场行情列表和资产仓库已接入 API；城市生活仍是说明页，详细行情和下单尚未在 webui 开放。
