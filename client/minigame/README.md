# MarketEra minigame (Cocos Creator 3.x)

[Project README](../../README.md) | [简体中文项目说明](../../readme.cn.md)

For the full walkthrough—from installing Dashboard and creating a project to scene setup, browser preview, and WeChat builds—see [Frontend: import and run in Cocos Creator](../../README.md#frontend-import-and-run-in-cocos-creator).

## Create a project and import scripts

If you already have the Creator project at `../../cocos/`, you can hard-link the five source scripts into its `assets/scripts/` directory. Back up existing destination scripts before replacing them and keep their `.meta` files. The links are local to the filesystem and must be recreated after a fresh Git checkout if you want linked editing.

This directory contains **TypeScript sources, not a complete Creator project**. Create a basic **2D project** with Cocos Dashboard using **Cocos Creator 3.x**, or open your existing 3.x project. The repository does not pin a particular 3.x patch version. Do not open this folder as a ready-made Creator project; `npm install` does not launch the game.

From this directory, copy all five scripts (`PlayScreen.ts`, `api.ts`, `market-screen.ts`, `market-stream.ts`, and `view.ts`) into the Creator project as regular files:

```sh
rsync -rc --exclude='*.meta' assets/scripts/ /path/to/creator-project/assets/scripts/
```

Do not symlink the scripts. Keep the `.meta` files for the current scripts so existing component references stay valid. If you imported the old shop client, back up your changes and remove the obsolete `menu.ts` and `locale/` from the Creator project; the copy command does not delete them.

### Optional hard-link import

For the in-repository `cocos/` project, follow the [rebuild commands in the project README](../../README.md#alternative-import-with-hard-links) or the [中文重建步骤](../../readme.cn.md#可选方案使用硬链接导入). They back up the old scripts and verify all five links.

For an external project, file **hard links** are an alternative to copying, not the same as symlinks. Close Creator and run these macOS/Linux commands from this directory, replacing the destination with your actual project path:

```sh
mkdir -p "/path/to/creator-project/assets/scripts"
ln assets/scripts/PlayScreen.ts assets/scripts/api.ts assets/scripts/market-screen.ts assets/scripts/market-stream.ts assets/scripts/view.ts "/path/to/creator-project/assets/scripts/"
```

Both projects must be on the same filesystem/volume with hard-link support. The commands refuse to overwrite existing files: back up and deliberately remove only matching destination `.ts` files if needed, keeping all `.meta` files. Link files, not directories or metadata. Reopen Creator and wait for import.

In-place edits affect both paths. Atomic saves, Git operations, and copy tools may replace files and break the links; new files also need new links. Before switching back to copies, remove only the linked destination scripts after backing up edits, so writes do not change the repository through a shared file. For verification commands and Windows notes, see [Alternative: import with hard links](../../README.md#alternative-import-with-hard-links) or the [中文硬链接说明](../../readme.cn.md#可选方案使用硬链接导入).

**PlayScreen missing in “添加组件” or preview reports a missing module?** Check the **控制台**. If the error persists after syncing, quit Cocos Creator and reopen the same project so it can rescan the scripts. Wait for import and compilation to finish, then launch a new preview from Creator. Refreshing the browser alone does not rescan the project.

## Scene setup and preview

1. Create or open a scene and save it in your Creator project, for example as `assets/scenes/Main.scene`.
2. Add **UI → Canvas** through the Hierarchy's create-node menu if needed. Keep the UI camera and enable Canvas.
3. Select Canvas or one of its child nodes and choose **Inspector → Add Component → PlayScreen**. The UI is centered on Canvas regardless of the child node's position. Add only one instance.
4. Set **Api Base Url** as described below. `PlayScreen` creates its own UI at runtime; there are no label or input fields to assign in the Inspector.
5. Configure a portrait design resolution, for example **390 × 780**, in Project Settings. `PlayScreen` fits its centered design surface to the available Canvas without cropping it. Menu labels may vary with Creator version and language.
6. Save the scene, [configure and start the trading API](../../README.md#quick-start-api), then use Creator's **Preview / Play** control to open browser preview. Storage mode and PostgreSQL credentials are configured on the API server, not in the Creator project. Local preview can still use file mode; the PostgreSQL upgrade does not import its JSON snapshot.

The scene editor does not show the layout before running. Preview starts on the orange-red `MarketEra` home screen, even when restoring a valid session. Guests see **登录** / **创建账号** and can open **浏览交易市场** without signing in. Import only the scripts under `assets/scripts/`, not the Node test files.

## API base URL

Set **Api Base Url** on `PlayScreen` explicitly for a separate local or WeChat API origin. For Docker Web deployment, packaging adds a marker to the image's `index.html` that makes `PlayScreen` use `location.origin` for HTTP and `/market/stream` regardless of the saved scene value. Local preview and WeChat do not receive this marker. Local Creator preview can set `http://127.0.0.1:5000`; WeChat builds must set their allowed HTTPS API domain. Check that `GET /market` succeeds. The browser uses `fetch` and `WebSocket`; WeChat uses `wx.request` and `wx.connectSocket`. The stream URL uses `ws://` for local HTTP or `wss://` for HTTPS and ends in `/market/stream`.

## Account and trading screen

- Enter **用户名** and **密码**, then choose **登录** or **创建账号**. Both browser and WeChat use the same username/password flow, not WeChat automatic login. When local storage is available, the client stores the bearer token by API URL and validates it on startup. If it expires or the server restarts, sign in again with the same credentials to recover the persisted balance and holdings. The PostgreSQL storage change does not require a client rebuild or preserve the old token across an API restart. **重试会话** appears if verification failed without rejecting the token.
- Open **浏览交易市场** or **进入交易市场** from home. The market shows the current phase (**休市**, **集合竞价**, or **连续交易**), last/reference price, and best bid and ask. `—` means no quote on that side.
- Tap **粮食**, **布匹**, or **铁料** on the market list to open its details. The list only shows quotes; the limit-order form and both charts are in the commodity details. Both price charts keep gold prices on the left and map those same prices to percentage changes from a reference close on the right.
  - **日K** shows daily candles: red for close above open, green for close below open, and neutral for unchanged. The latest candle is selected by default. Tap **前一天** / **后一天** to select another day with a candle. The right axis uses the selected day's previous close. Details show the game day, direction, open/high/low/close, market-wide turnover, and a signed two-decimal change from that day's previous close, calculated with the current close while the day is still trading. A new world uses the initial commodity reference before there is a previous close. If a historical reference is unavailable, prices and candles still display, the change reads `—`, and no percentage scale is guessed.
  - **当日分时** uses the server's hourly points on a 07:00–22:00 game-time axis (extended if the server supplies earlier or later points, such as the 06:00 auction). Gaps are left blank. The dashed `0%` line marks today's fixed previous close, not an extra hourly point, and stays at the same reference price after today's session closes.
  - Under the price chart, both tabs show stacked turnover bars sharing its time axis: one per hour in the intraday tab and one per candle in the daily tab. Red is aggressive buy, green is aggressive sell, and gray is auction turnover. Bar heights measure gold, not quantities. The labels above still show today's running totals or the selected candle's totals. Known zero has no bar; an unavailable period has a dash marker when other periods are known. Auction trades do not count as aggressive buys or sells. A known zero displays as `0.00`; unavailable amounts, including missing data from older saves or servers, display as `—`.
  - The tabs share one public `GET /market/chart?category=grain` response with `{category,day,previousClose,intraday:[{hour,price,turnover}],candles:[{day,open,high,low,close,previousClose,turnover}],turnover}`. The top-level `previousClose` remains today's fixed reference. The added candle `previousClose` is in fen and is `null` if a historical reference is missing and cannot be recovered from that day's saved 06:00 price. If an older server omits the candle field, use the top-level reference only for a candle from the same day; older candles show `—`. An explicit `null` always means unavailable. Each `turnover` is `{buy,sell,auction}` or `null`; days are zero-based and prices and money amounts are in fen. An empty series is shown separately from loading or a failed/unavailable endpoint.
- Tap **五档盘口** in the commodity details as a guest or while signed in. The page opens on the current commodity; its own **粮食** / **布匹** / **铁料** tabs do not change the order form's commodity. The latest/reference price stays above **买一–买五** and **卖一–卖五**. Each level shows its price in gold and the aggregate remaining quantity at that price. Missing levels display `--` for both values, including when an older API omits depth. **返回商品** takes you back to the same commodity details, and **返回市场** returns to the commodity list.
- To place an order, sign in, open the commodity details, select **买入** or **卖出**, and enter a positive whole-number **数量** and a **限价 (金币)** within the displayed band. Use up to two decimal places, for example `12.30` = `1230` fen. Select **核对订单** to review the exact side, commodity, price and quantity, then **确认下单** to send them. A missing bid or ask doesn't prevent a limit order. Resting orders can fill in parts, and orders placed during closed hours queue for the next auction. Review does not place an order, and price movements never silently reprice it.
- Use **活动订单** to see open, partially filled, and queued orders, including remaining quantity, and select **撤单** to cancel the remainder. Submit and cancel both send the latest displayed game day (`Math.floor(hour / 24)`) and an estimated server-time `sentAt` in Unix milliseconds. If the server returns `stale_request`, check the refreshed market and review or cancel again. If the result is unknown, check active orders and fills before repeating an action. The client never retries writes automatically.
- Open **我的持仓** from the market or **我的持仓 · 成交记录** from home. The portfolio shows available and total cash/quantity, weighted average cost, total cost, current bid, estimated value and unrealized P/L. When there's no bid, estimates use the last/reference price. Click **卖出** on a holding to open its limit-sell form directly, with the commodity fixed and the available quantity shown. The button is disabled when all units are reserved or holdings are unavailable. Enter your own limit price and quantity, then review and confirm; the shortcut never places an order on the first click. **返回持仓** returns to the holdings page, whose own back button still returns to the entry page. **成交记录** lists personal fills newest first, including fees and known realized P/L for sales. Unknown historical fees, costs, and P/L display as `—` rather than zero.
- The clock and market loading/error status are visible on all pages. **刷新** fetches data without advancing time. Guests poll about every 15 seconds. After sign-in, the client opens `/market/stream` and sends `{"token":"TOKEN"}` as its first text message. It switches to push after the first valid snapshot, and refreshes available balances, holdings, and active orders on push, including same-hour updates. Both push and `GET /market` use `{hour,quotes,serverTime,phase,revision}`; `serverTime` is in Unix milliseconds. The chart refreshes on game-hour or revision changes, including when a same-hour fill changes a candle without changing the displayed quote. Push bursts are coalesced and only one chart request is in flight at a time. Without a revision, the existing poll also refreshes the chart. Depth uses the same snapshots, with no additional request: each quote can include optional `bids` and `asks` arrays of up to five `{price,quantity}` levels per side, best first, with `price` in fen. If push is unavailable, the client polls the market and private data and tries to reconnect while signed in. There is no language switcher; UI strings live in `PlayScreen.ts` and `view.ts`.

The authenticated order endpoints are `POST /market/orders`, `GET /market/orders` (active orders), and `POST /market/orders/{id}/cancel`. The client no longer uses `POST /market/trades`; `GET /portfolio/trades` still lists executions.

## Build for Web deployment

For Docker or public browser deployment, use Cocos Creator's Web platform build rather than a separately hand-written HTML/JavaScript frontend. Docker forces same-origin without editing `PlayScreen.Api Base Url`; for non-Docker same-origin hosting, leave the field empty. In `Project → Build`, create a Web task for the configured start scene and export the platform output directory. For local Docker packaging, [use the Docker build script](../../README.md#docker) to run Creator CLI first, or copy the complete export into the repository's `web-build/` and use `--use-web-build`. Re-export older Web builds so they can read the Docker marker. The production server must support `/market/stream` WebSocket upgrades.

## Build for WeChat Mini Games

Save the scene with your allowed HTTPS API domain in `Api Base Url`. In Creator's **Project → Build** panel, create a **WeChat Mini Game** task, include the scene and select it as the start scene, then set the AppID and portrait orientation. Build and import the generated platform output directory shown by Creator into **WeChat Developer Tools**; do not import this source directory.

Configure both the HTTPS request domain and WSS socket domain in the WeChat Mini Game console. In Developer Tools, test username/password login, requests, push, and reconnect/fallback, then repeat on a real device. Use only one active API instance per trading world, including with PostgreSQL. For a backend upgrade, follow the [PostgreSQL upgrade and rollback steps](../../README.md#postgresql-upgrade-and-rollback). See [WeChat and public deployment](../../README.md#wechat-and-public-deployment) for proxy setup and other deployment checks.

## Script tests

From this directory, run `npm test` with Node.js 22.18.0 or later. No npm dependencies are required. For a strict check with TypeScript 5 or later installed, run:

```sh
tsc --strict --noEmit --target ES2022 --module ESNext --moduleResolution bundler \
  --allowImportingTsExtensions assets/scripts/api.ts assets/scripts/market-screen.ts \
  assets/scripts/market-stream.ts assets/scripts/view.ts
```

To also check `PlayScreen.ts`, include Creator's `cc.d.ts` and all five scripts, and add `--experimentalDecorators --skipLibCheck`.

The Node tests cover request shapes, order review and cancellation, navigation, stale requests, push/fallback synchronization, five-level depth (including absent levels and quantity-only snapshot updates), and chart validation, ranges, gaps, rollover, and same-hour revision refreshes. They do not render Creator or run WeChat. In Creator preview, check that home remains the default with a saved session, guest quotes and both chart tabs are reachable, and the portfolio returns to either entry page. From a holding with available units, verify that **卖出** opens the correct commodity, rejects quantities above the available amount, and returns to holdings. Verify that both price axes and the selected day's details fit in guest and signed-in layouts. Switch daily candles to check that the percentage axis and change use the selected day's previous close without changing candle colors. Check that the intraday dashed `0%` line still uses today's reference after closing, and that switching commodities never shows data from the previous one. Open **五档盘口** as a guest and while signed in, switch commodities, and check that live updates and **返回商品** leave the order form intact. Also check decimal price input, a closed-session queued order and cancellation, and Canvas fit after resizing.
