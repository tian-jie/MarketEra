# MarketEra 管理站

独立 Vue 3 + TDesign 管理站，生产 base 为 `/admin/`，通过同源 `/admin/api/v1` 使用独立管理 API。它不是游戏 Vue 客户端，也不直接访问数据库或游戏内部 listener。

## 开发

从仓库根目录运行：

```sh
export Admin__Username='local-operator'
node scripts/dev-admin.mjs
```

该命令同时启动游戏 API、管理 API、此处的 Vite（5174）和同源代理（5173）。打开 `http://127.0.0.1:5173/admin`。Vite 只将 `/admin/api` 转给管理 API；公开游戏 bearer 与 `/api` HTTP/WS 继续转给游戏 API。管理 Cookie 不进入游戏 API，公开代理不转发 `/internal/admin/*`。管理进程默认调用游戏内部地址 `http://127.0.0.1:5101`，无需令牌；浏览器仍须登录。

也可单独验证：

```sh
npm --cache .npm-cache --prefix client/adminui ci
npm --prefix client/adminui run typecheck
npm --prefix client/adminui test
npm --prefix client/adminui run build
node .agents/skills/tdesign-design-spec/scripts/check-quality.mjs client/adminui/src
```

## 页面与契约

- `/admin/login`：管理员登录；API 401 时重新登录。
- `/admin/rules/catalog|recipes|inputs`：读取后端 `tables` DTO，新增/编辑；耗材删除使用 Popconfirm。
- `/admin/rules/:section/new|edit`：字段、选项、锁定和可空状态由后端 editor DTO 提供，不在前端复制业务校验。
- `/admin/city`、`/admin/city/history`：仓库现况、旧流水 `null` 显示为 `—`，30 条分页。
- `/admin/bots`、`/admin/bots/history`：当前工单、每日工时表及实际数据堆叠图。

写请求刷新 CSRF 后带 `RequestVerificationToken`；成功以游戏锁内命令落库为准，失败保留编辑页并展示错误。已登录 cookie 为 HTTPS、HttpOnly、SameSite=Strict、路径 `/admin`。

默认 `publish-backend.sh` 将 `dist/` 放入独立管理发布 `wwwroot`。只有 `--api-only` 不打包该站并回退原 C# HTML。未知路由、缺失资产和 API 由 ASP.NET 管理进程返回 404/401，不回退到游戏 SPA。
