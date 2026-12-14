# MarketEra 网页客户端（client/webui）

[Project README](../../README.md) | [简体中文项目说明](../../readme.cn.md) | [决策 0006](../../docs/decisions/0006-web-client.md)

Vue 3 + TDesign 单页应用（Vite + TypeScript + vue-router + vitest）。**活跃前端**：Cocos 2d 开发暂停，界面工作在这里进行（[用户需求 · 界面需求](../../docs/user-rq.md#界面需求)）。

## 快速开始

```sh
cd client/webui
npm install
npm run dev        # http://localhost:5173
npm test           # vitest（存储、设计令牌、页面渲染）
npm run build      # 产物到 dist/
npm run typecheck  # vue-tsc
```

## 页面

| 路由 | 内容 |
|---|---|
| `/#/` | 世界首页：问候与英雄卡、可用金币/资产估值/生活品质/成长等级、生产动态卡、市场行情卡、生活品质卡、近期目标 |
| `/#/production` | 生产中心：汇总条、采集/制造/生活/二手/住房页签、配方卡（制造含全部/食品/工具/服饰筛选）、批量安排弹层、生产队列、常用库存 |
| `/#/market` `/#/life` `/#/assets` | 占位页（原型同款），市场详情、图表与下单待接入 API 后实现 |

## 视觉规格

- 配色沿用网页原型的暖色纸面：酒红侧栏（`--wine`）、砖红强调（`--brick`）、米色背景（`--cream`），见 `src/styles/tokens.css`。
- **字号**：原型字号偏小，本项目字号整体放大 1–2 号（原型 8px→10px、14px→16px 等，映射注释在 `tokens.css`）；正文字号明显大于装饰性标注，最小装饰字号 10px。对照由 `tests/design-tokens.test.ts` 锁定。
- **主题**：页头「◑」按钮在「橘红经典」与「深蓝科技」之间切换，选择存 `localStorage`（键 `marketera-webui-theme`），刷新后保持。
- 布局与断点跟随原型：244px 侧栏、1280px 以上宽屏、900px 图标栏、680px 以下移动底部导航。底部导航按 [user-rq 界面需求 7](../../docs/user-rq.md#界面需求) 为「首页、经营、市场、生活」，「生活」进入生产中心的生活页签（原型把「生活」指向占位页，此处以需求为准）。

## 演示数据（接入 API 前）

状态存浏览器 `localStorage`（键 `marketera-webui-v01`），种子取自原型 README，**不是真实经济账本**：

- 初始金币 4519.49 G；库存 粮食 1540 / 木料 156 / 布匹 53 / 铁料 66 / 口粮 24 / 农具 6 / 衣服 8；农具耐久 520。
- 配方：口粮（2 粮食 + 5 G + 1 农具耐久，1 游戏小时）、农具（1 铁料 + 1 木料 + 10 G，2 游戏小时）、衣服（2 布匹 + 10 G，2 游戏小时）；采集每游戏小时 粮食 8 / 木料 6 / 布匹 4。
- 世界时钟按 1 现实秒 = 1 游戏分钟推进，从第 49 天 04:00 起；1 游戏小时 = 1 现实分钟。
- 演示队列上限 5 个任务位（原型口径），提交任务时一次性扣金币与材料，完成时一次性入库。**服务端规则**（每批开工时扣料、最多等待 100 批、跳过与取消等）以 [user-rq](../../docs/user-rq.md#经营与消费) 为准，接入 API 后替换本演示层。

## 目录结构

```text
src/styles/tokens.css   设计令牌（配色、字号、主题）
src/styles/app.css      全局视觉样式（原型类名 + 响应式）
src/store/world.ts      演示状态、生产队列、世界时钟、localStorage 持久化
src/data/seed.ts        配方、采集、生活条目与初始状态
src/pages/              五个路由页
src/components/         配方卡、批量安排弹层
tests/                  vitest 用例
```
