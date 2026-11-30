# MarketEra minigame (Cocos Creator 3.x)

Open your **Cocos Creator 3.x** project (not this folder). From this directory, copy the entire script tree into the Creator project as regular files, including `locale/`, `menu.ts`, and `view.ts`:

```sh
rsync -rc --exclude='*.meta' assets/scripts/ /path/to/creator-project/assets/scripts/
```

Do not symlink the scripts or `locale/`. Keep the `.meta` files in the Creator project so existing component references stay valid.

**PlayScreen missing in “添加组件” or preview reports a missing module?** Check the **控制台**. If the error persists after syncing, quit Cocos Creator and reopen the same project so it can rescan the scripts. Wait for import and compilation to finish, then launch a new preview from Creator. Refreshing the browser alone does not rescan the project.

Attach `PlayScreen` to a **Canvas** node (or drag `PlayScreen.ts` from the asset manager onto Canvas). The component builds buttons at runtime.

## API base URL

Set `Api Base Url` on the `PlayScreen` component. For local development, point at your running `MarketEra.Api` host (for example `http://127.0.0.1:5000`). For a WeChat build, use an HTTPS API domain allowed by the mini game and configure `WeChat:AppId` and `WeChat:AppSecret` on the server.

In browser preview, open Shop and choose **Log in as player** to enter an existing player ID, or create a player once. The browser remembers the last successfully used player ID for this API URL and requests a fresh development token after reopening. Do not expose development login or player-ID header authentication on a public deployment.

In WeChat, the game signs in on startup with `wx.login()`. The same WeChat account returns to the same shop; only the first login creates one. The Shop menu also provides **WeChat login** to retry.

## Tick clock

In production, the server `BackgroundService` advances the world when `World:AutoAdvanceSeconds` is greater than zero. For local dev with auto-advance off (`0` in `appsettings.json`), use **Advance 1 tick** in `PlayScreen`, which calls `POST /world/advance`.

## Layout

Portrait play screen: status at the top, a scrollable shop board in the middle, and a two-column touch menu at the bottom. No map in Phase 1.

- Accepted player actions advance 1 tick, then refresh the shop board.
- The shop board shows cash, inventory, market, ledger, and contracts.
- **结算本日** / **Settle today** advances to day end and shows the ops daily summary when the day closes.

## 多语言 / i18n

默认语言为 **zh-CN**（简体中文）。界面顶部有 **中文** / **English** 按钮，点击即可切换 **en-US**；切换后会重建按钮文案与状态栏提示。

所选语言写入浏览器 `localStorage`，键名为 `marketera-locale`（`zh-CN` 或 `en-US`）。在 Cocos Creator 预览等无 `localStorage` 的环境下降级为 zh-CN。

文案定义在 `assets/scripts/locale/`，运行时通过 `getLocale()`、`setLocale()`、`t(key)` 读取。Node 测试使用镜像实现 `scripts/i18n.mjs`。