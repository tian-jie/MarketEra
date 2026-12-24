# MarketEra

English | [简体中文](readme.cn.md)

MarketEra is a commodity trading game with a server-run market and a portrait Cocos Creator client targeting WeChat Mini Games. [User requirements](docs/user-rq.md) is the sole requirements source. The former shop-management specs are [historical](docs/README.md#历史文档).

## Features

- View quotes, up to 30 game days of daily candlesticks, and today's hourly intraday chart for `grain`, `cloth`, and `iron` without signing in. Both charts keep gold prices on the left and show percentage changes from the applicable previous close on the right. Below each price chart, aligned stacked bars show market-wide turnover by hour or day, split into aggressive buys, aggressive sells, and auction trades.
- Create an account or sign in with a username and password to trade and view your cash and holdings. New player accounts start with `1000000` fen.
- Place limit orders on the central order book, cancel unfilled quantities, and view available cash, available holdings, and fills. Orders match by price then time, with commissions charged on fills. There are no direct NPC trades.
- The server advances game time automatically. Each game day has an opening auction at 07:00, continuous trading until 22:00, and overnight order entry for the next session. Prices and balances use integer fen in the API.
- The living world is the only supported game mode. A fresh world has 160 production bots (80 aggressive and 80 conservative) and 160 city residents. On startup, existing city worlds with fewer bots are topped up to 160 without resetting the save. The city buys only basic rations and ordinary clothing without a budget cap; the system covers any payment shortfall on fills. It stops restocking at 30 days of stock. Below that, it adjusts its bid from the previous close based on stock, damping further price cuts toward 30% of reference value and further increases toward 300%. Unmet demand does not carry over. Housing is deferred, and only farm tools and work tools use unique instances. The independent admin API owns the protected `/admin` dashboard and edits catalog items, recipes, and ingredients. See [operating the living world](docs/living.md).
- Players and bots have no personal consumption, attribute progression or skill requirements. Goods remain tradable and can be used as recipe inputs.
- In **经营**, append gathering or manufacturing tasks to a FIFO queue of up to 1,000 waiting batches per account, excluding the batch in progress. Type the batch count or adjust it by 1 or 10 with the recipe dialog buttons. The active button shows the estimated real-time countdown for all remaining batches in the current task, but not later queued tasks. Each batch completes separately on the server; unavailable tasks are skipped with a reason. Batch output (at most 100 items) and hours are configurable. Luxuries age from production. See the [Vue client guide](client/webui/README.md).
- [The updated catalog and recipes](docs/user-rq.md#新世界默认商品与配方) apply only to new worlds. A batch can use durability from multiple tools if all required hours are available at startup. Basic ration starts at 31 G.

New worlds use the [default production recipes](docs/living.md#游戏与管理); updates to those defaults do not overwrite existing worlds.

Ordinary and fine clothing have a design durability of 240 game hours. The city issues ordinary clothing every 240 game hours (10 game days). The API applies this rule to existing city saves on restart, without changing existing clothing batches or clearing stock.

The [administrator dashboard](src/MarketEra.Admin.Api/Admin/README.md) includes read-only city resident and warehouse information, current bot jobs, and daily bot-hours by output, with idle time and utilization. The city view shows stock coverage, current unmet demand, and 30-day reserve targets, and links to daily resident counts, purchases, distributions, and closing stock. History is retained across restarts; unavailable historical flows are not backfilled.

## Repository layout

```text
src/MarketEra.Economy/       Trading rules and legacy economy simulation
src/MarketEra.Api/           Public ASP.NET game API
src/MarketEra.Admin.Api/     Independent admin API
src/MarketEra.Services/      Trading host, worker, and business services
src/MarketEra.Data/          PostgreSQL mappings and schema

src/MarketEra.Sim/           Legacy command-line scenario runner
client/minigame/             Cocos Creator scripts and Node.js tests
scenarios/                   Legacy simulation scenarios and parameters
tests/                       .NET economy and API tests
docs/                        Product, architecture, economy, and compliance docs
MarketEra.sln                .NET solution
```

## Requirements

- **.NET 10 SDK** for the API, simulator, and backend tests.
- **Cocos Creator 3.x** for the game client.
- **Node.js 22.18.0 or later** for client script tests.
- **PostgreSQL** at `192.168.31.250:5432` for relational trading storage via repository-root `.env`; local development can explicitly select JSON file mode.
- For WeChat builds: WeChat Developer Tools, a Mini Game AppID, and an allowed HTTPS API domain.

The API requires database credentials by default outside Docker. Local file mode and the default test run do not require database or WeChat credentials.

## Quick start: Vue and .NET

The Web UI uses TDesign across all screens, with desktop sidebar navigation and mobile bottom navigation. The header cycles through Classic Orange (default), Deep Blue, and Neon Tech and remembers your choice. Neon Tech adds a page sweep and animated press feedback that respect the system’s reduced-motion preference.

After installing dependencies with `npm --prefix client/webui install`, start the Vue development server and .NET API together from the repository root:

```sh
npm run dev:all
```

Open `http://127.0.0.1:5173` for the Vue UI and `http://127.0.0.1:5000` for the API. The API requires valid PostgreSQL credentials in the repository-root `.env`. Press `Ctrl+C` once to stop both processes. Override the listeners with `MARKETERA_API_URL` and `MARKETERA_WEB_URL`; use `node scripts/dev-all.mjs --dry-run` to inspect the resolved commands. Vite proxies requests to the .NET API. Guests can browse live quotes, charts and five-level order book depth. Sign in to place or cancel limit orders, sell from holdings and view fills, or to manage inventory and production. See the [Vue client guide](client/webui/README.md).

The game and administration backends are two independently publishable processes. The game alone owns the world and database. For the Vue/TDesign admin UI and the `/admin/api/v1` contract, use:

```sh
Admin__Username=local-operator node scripts/dev-admin.mjs
```

This starts a same-origin development proxy at `http://127.0.0.1:5173`; only `/admin` goes to the independent admin process. Public game bearer authentication and `/api` HTTP/WebSocket traffic continue to reach the game API, while management cookies stay with the admin process. The game internal listener defaults to loopback port 5101 and is not proxied. No service token is needed. See the [admin guide](src/MarketEra.Admin.Api/Admin/README.md) for local and [two-container deployment](deploy/compose.yaml).

## Docker

### Local build and run

From the repository root, publish both backends and the active frontends first:

```sh
npm run publish:backends
```

This creates `artifacts/game-api/` and `artifacts/admin-api/`. Use `sh scripts/publish-backend.sh --api-only` for APIs only, `--cocos` for the Cocos export, or `--webui` explicitly for the Vue game and Vue admin frontends.

Build the two images:

```sh
npm run docker:game
npm run docker:admin
```

`npm run docker:game` requires a complete Cocos Web export at `web-build/index.html` and builds `marketera-api:local`. `npm run docker:admin` builds `marketera-admin:local` and includes `client/adminui/dist/`. You can also build them directly:

```sh
docker build -t marketera-api:local .
docker build -f Dockerfile.admin -t marketera-admin:local .
```

Before Compose deployment, set the required values in the repository-root `.env` or export them in the shell. `MARKETERA_GAME_POSTGRES` must be the game container's PostgreSQL connection string. Generate the admin password hash with the [admin setup](src/MarketEra.Admin.Api/Admin/README.md), then set `Admin__Username`, `Admin__PasswordHash`, and `Admin__TrustedProxy`.

Start, inspect, and stop the two-container deployment:

```sh
npm run deploy:compose
docker compose -f deploy/compose.yaml ps
npm run deploy:compose:stop
```

Compose publishes only loopback game API port `5000` and admin port `5444`; the game internal port `5101` remains container-only. It does not provide public HTTPS or certificates. In a same-host production deployment, run nginx with `deploy/nginx.marketera.conf`, replace the certificate paths/domain, and keep the game and admin containers bound to loopback. The nginx entrypoint routes `/admin` to `127.0.0.1:5444`, `/api/` and WebSocket traffic to `127.0.0.1:5000`, and never proxies `/internal/admin/` or port `5101`.

The existing container continues to publish the Cocos Creator Web build together with the game API; this release path is unchanged and retains its `http://+:8080` listener. `Dockerfile.admin` publishes the independent admin process. `scripts/publish-backend.sh` defaults to building the active Vue game and the independent `client/adminui` TDesign admin UI into separate `wwwroot` trees. Use `--cocos` to keep the existing Cocos game export while still publishing admin Vue, or `--api-only` to omit both frontends and retain the C# admin fallback. The same-host HTTPS nginx split is provided at `deploy/nginx.marketera.conf`; it proxies `/admin` to the admin process, game HTTP/WebSocket to the game process, and never exposes the game internal listener. The repository currently contains Cocos TypeScript sources but no complete Creator project or generated Web output. Add `client/creator-project/` or set `COCOS_PROJECT_PATH`, `COCOS_CREATOR_BIN`, and optionally `COCOS_BUILD_CONFIG` as Actions variables before browser deployment.

### Automatic release

Publishing a GitHub Release triggers `.github/workflows/release-docker.yml`:

1. A macOS self-hosted runner labeled `macOS, cocos` runs the Cocos Creator command-line build and uploads `web-build/`.
2. A Linux runner downloads the Web artifact and passes it into `docker build`.
3. The resulting image contains the ASP.NET API and Cocos Web files and is pushed to Docker Hub.

Required GitHub Secrets:

- `DOCKERHUB_USERNAME`
- `DOCKERHUB_TOKEN`

Optional GitHub Actions variables:

- `COCOS_PROJECT_PATH` (default `client/creator-project`)
- `COCOS_CREATOR_BIN` (optional executable path; otherwise the runner searches `/Applications/CocosCreator`)
- `COCOS_BUILD_CONFIG` (optional exported Cocos build JSON)

The macOS runner must have Cocos Creator 3.x and a complete project containing a configured start scene. GitHub-hosted macOS runners do not provide a preinstalled Cocos Creator executable, so this workflow intentionally uses a self-hosted runner for the GUI-dependent Cocos CLI build.

From the repository root, pass your complete Creator project path to build the Web export and then the image:

```sh
sh scripts/build-docker.sh "/path/to/creator-project"
```

For the `cocos/` project, first save a scene with `PlayScreen` under `cocos/assets/` and set it as the start scene in the Web Mobile build task. Without a saved scene, the CLI reports `startScene (undefined)` and does not produce `web-build/index.html`. If Creator is installed under `/Applications/Cocos/` rather than `/Applications/CocosCreator/`, set `COCOS_CREATOR_BIN` to the actual `Contents/MacOS/CocosCreator` executable.

If you already exported Web Mobile in Creator, copy the **entire contents** of the export into `web-build/` so `web-build/index.html` is at the top level. Then run `sh scripts/build-docker.sh --use-web-build`. Running `docker build -t marketera-api:local .` directly does not invoke Creator and requires that export to be in place.

The image listens on port `8080` and stores the world in PostgreSQL only. Provide `POSTGRES_HOST`, `POSTGRES_PORT`, `POSTGRES_DATABASE`, `POSTGRES_USER`, and `POSTGRES_PASSWORD`:

```sh
docker run --rm -p 8080:8080 \
  -e POSTGRES_HOST=postgres-host \
  -e POSTGRES_PORT=5432 \
  -e POSTGRES_DATABASE=marketera \
  -e POSTGRES_USER=marketera \
  -e POSTGRES_PASSWORD=replace-me \
  marketera-api:local
```

## Quick start: API

Create the `marketera` database on PostgreSQL and fill `POSTGRES_USER` and `POSTGRES_PASSWORD` in the repository-root `.env` (copy `.env.example` if needed). Then run these commands from the repository root:

```sh
dotnet restore MarketEra.sln
dotnet build MarketEra.sln --no-restore
dotnet run --project src/MarketEra.Api --no-launch-profile --urls http://127.0.0.1:5000
```

This HTTP-only command starts the game API only. To use the independent .NET admin, follow the [dual-process admin setup](src/MarketEra.Admin.Api/Admin/README.md) and open the development proxy's `/admin` route. Admin requires separate login credentials but no service token or Cocos Web export. The local admin command prompts for its password without copying or exporting a hash.

In the admin product catalog or recipe inputs, use “配置产量和工时” to edit the batch size and duration of collection and manufacturing recipes. Running batches keep their original settings.

The API runs in the foreground. Open another terminal to view public quotes and price history:

```sh
curl http://127.0.0.1:5000/market
curl 'http://127.0.0.1:5000/market/chart?category=grain'
```

The chart response keeps today's fixed `previousClose` at the top level and adds `previousClose` to each daily candle for that candle's game day. Both are in fen. A candle's reference is `null` when an older snapshot lacks it and the saved 06:00 price cannot recover it. In the Vue UI, hover a daily candle or its turnover bar to see OHLC, percentage change from that day's previous close, traded units, and turnover by trade type. Unknown change or volume is shown as `—`. See the [trading reference](docs/trading.md#http-接口).

### Create an account and trade

```sh
curl -X POST http://127.0.0.1:5000/accounts \
  -H 'Content-Type: application/json' \
  -d '{"username":"demo","password":"local-demo-password"}'
```

Use `POST /sessions` with the same username and password to log in again. Copy `token` from the `{username,token}` response and replace `TOKEN` below.

```sh
curl http://127.0.0.1:5000/session -H 'Authorization: Bearer TOKEN'
curl http://127.0.0.1:5000/portfolio -H 'Authorization: Bearer TOKEN'
curl http://127.0.0.1:5000/market
```

Fetch `/market` just before submitting. Use `hour` and `serverTime` from that snapshot, and choose a limit in fen within the `grain` quote's `lowerLimit`–`upperLimit` range. This example uses `lowerLimit` so it does not need an ask. Using the snapshot's `serverTime` as `sentAt` is a shortcut; send promptly. The game client estimates server time at the moment of sending.

```sh
market_hour=REPLACE_WITH_HOUR
limit_price=REPLACE_WITH_GRAIN_LOWER_LIMIT
sent_at=REPLACE_WITH_SERVER_TIME
curl -i -X POST http://127.0.0.1:5000/market/orders \
  -H 'Authorization: Bearer TOKEN' \
  -H 'Content-Type: application/json' \
  -d "{\"category\":\"grain\",\"side\":\"buy\",\"quantity\":1,\"limitPrice\":$limit_price,\"gameDay\":$((market_hour / 24)),\"sentAt\":$sent_at}"
```

The response includes the order `id`, `status`, and `remaining` quantity. It may rest without filling. List active orders and check executions separately:

```sh
curl http://127.0.0.1:5000/market/orders -H 'Authorization: Bearer TOKEN'
curl http://127.0.0.1:5000/portfolio/trades -H 'Authorization: Bearer TOKEN'
```

If the order is still active, replace `ORDER_ID` with its numeric `id` and refresh `market_hour` and `sent_at` from `/market` before cancelling:

```sh
curl -i -X POST http://127.0.0.1:5000/market/orders/ORDER_ID/cancel \
  -H 'Authorization: Bearer TOKEN' \
  -H 'Content-Type: application/json' \
  -d "{\"gameDay\":$((market_hour / 24)),\"sentAt\":$sent_at}"
```

HTTP 409 `stale_request` means the request was over 1000 ms old **and** from an earlier game day. HTTP 400 `price_out_of_band` means the limit is outside the current band. Refresh and review before resubmitting; if the outcome is unknown, check active orders and fills instead of retrying automatically. See the [trading reference](docs/trading.md#http-接口) for endpoint details.

## Frontend: import and run in Cocos Creator

The frontend is written in **TypeScript for Cocos Creator 3.x**. `client/minigame/` contains source scripts, **not a complete Creator project**: it has no ready-made scene or Creator project configuration. Do not open this directory as an existing Creator project. `npm install` does not build or launch the game.

### 1. Create a Creator project

1. Install **Cocos Dashboard**, then install a **Cocos Creator 3.x** editor through it. This repository does not pin a particular 3.x patch version.
2. In Dashboard, choose **New Project**, select a basic **2D** template, and create a project in a separate directory. If you already have a Creator 3.x project, open that instead.
3. Open the project in Creator. The project created by Creator supplies the scene, project settings, and asset metadata that this repository does not include.

Menu labels can vary slightly with the editor version and language.

### 2. Import the frontend scripts

Copy **everything inside** `client/minigame/assets/scripts/` into the Creator project's `assets/scripts/`. You can use Finder / File Explorer or run this command from the repository root:

```sh
rsync -rc --exclude='*.meta' client/minigame/assets/scripts/ /path/to/creator-project/assets/scripts/
```

Replace the destination with your actual Creator project path; create its `assets/scripts/` folder first if needed. On Windows without `rsync`, use File Explorer to merge the folders. The result should be:

```text
<creator-project>/assets/scripts/
├── PlayScreen.ts       UI entry component; creates the interface at runtime
├── api.ts              HTTP API requests via fetch or wx.request
├── market-screen.ts    Session, market, portfolio, and trade state
├── market-stream.ts    Browser and WeChat WebSocket transport
└── view.ts             Quote, chart, and message helpers
```

Import all five scripts as regular files, not symlinks, and leave the Node test files out of Creator. Keep existing `.meta` files for the current scripts so component references remain valid. If you imported the old shop client, back up your changes and remove its obsolete `menu.ts` and `locale/` from Creator; the copy command does not delete them. Wait for imports and compilation to finish; resolve any errors in the **Console** before proceeding.

#### Alternative: import with hard links

**Rebuild links for the in-repository `cocos/` project (macOS/Linux).** Close Creator and run this from the repository root. It moves any existing destination scripts with the five matching names into the printed temporary backup directory before linking them from `client/minigame/assets/scripts/`. It leaves `.meta` files, scenes, and other files untouched.

```sh
(
  set -eu
  src=client/minigame/assets/scripts
  dst=cocos/assets/scripts
  files='PlayScreen.ts api.ts market-screen.ts market-stream.ts view.ts'
  test -d "$dst"
  for file in $files; do
    test -f "$src/$file" && test ! -L "$src/$file" && test ! -d "$dst/$file" || exit 1
  done
  backup=$(mktemp -d)
  printf 'Backup: %s\n' "$backup"
  for file in $files; do
    if [ -e "$dst/$file" ] || [ -L "$dst/$file" ]; then
      mv "$dst/$file" "$backup/$file"
    fi
    ln "$src/$file" "$dst/$file"
    ls -li "$src/$file" "$dst/$file"
  done
)
```

The first column (inode) should match within each pair. Keep the backup until you have checked for local changes you want to retain, then reopen Creator and wait for import. Git does not preserve hard links: rerun this after cloning if you want linked editing. For a Creator project outside the repository, use the generic commands below.

For local development, you can **hard-link the script files** instead of copying them. Hard links are not symbolic links (`ln -s`): both paths refer to the same underlying file, while Creator sees a regular file. The repository and Creator project must be on the **same filesystem/volume**, with hard-link support. Directories themselves are not hard-linked.

Close Creator first. From the repository root, replace `/path/to/creator-project` with your actual project path and run:

```sh
mkdir -p "/path/to/creator-project/assets/scripts"
ln client/minigame/assets/scripts/PlayScreen.ts client/minigame/assets/scripts/api.ts client/minigame/assets/scripts/market-screen.ts client/minigame/assets/scripts/market-stream.ts client/minigame/assets/scripts/view.ts "/path/to/creator-project/assets/scripts/"
```

These macOS/Linux commands do **not overwrite existing files**. For an already imported project, back up its scripts and deliberately remove only the corresponding destination `.ts` files before linking; preserve every `.meta` file. Never use `ln -f` to overwrite work blindly. Reopen Creator and wait for asset import. On Windows, use file hard links such as `mklink /H` with the same constraints, or use the copy method above.

Important limitations:

- In-place edits through either path affect both projects. This is shared file storage, **not a one-way sync**.
- Editor atomic saves, Git operations, or copy tools can replace a file and break the link. After such operations, verify and recreate links as needed; do not assume permanent synchronization.
- Link only source `.ts` files. Creator owns its `.meta` files; keep them local to the Creator project.
- New source files need new hard links. Saving a copy of the Creator project does not automatically preserve this relationship.
- To return to ordinary copies, back up any edits, remove only the linked destination script files, then run the copy command above. Copying directly over a still-linked file may modify the repository source.

On macOS/Linux, verify a pair with `ls -li`:

```sh
ls -li client/minigame/assets/scripts/PlayScreen.ts "/path/to/creator-project/assets/scripts/PlayScreen.ts"
```

On the same filesystem, both paths should show the same inode number and a link count of at least two. This verifies the filesystem link, not Creator compatibility; check imports and preview in your editor.

### 3. Create the scene and attach `PlayScreen`

1. Create or open a scene in Creator, then save it—for example as `assets/scenes/Main.scene` in your Creator project.
2. In the **Hierarchy**, use the create-node menu to add a **UI → Canvas** if the scene does not already contain one. Keep its UI camera and make sure the Canvas is active.
3. Select **Canvas**. In the **Inspector**, choose **Add Component**, search for `PlayScreen`, and add it. The component can also live on a child node under Canvas; the UI still centers on Canvas. Add only one instance.
4. For local browser preview, set **Api Base Url** to `http://127.0.0.1:5000`. Docker packaging marks only the image's Web page to use the browser's current origin for HTTP and WebSocket, overriding the saved URL without editing the scene. Re-export older Web builds before packaging so the client can read the marker.
5. The component generates its own interface. You do not need to assign labels or inputs in the Inspector or manually create buttons or prefabs.
6. Configure a portrait design resolution in the project's **Project Settings** (for example **390 × 780**, the UI design size), and use a portrait preview window.
7. Save the scene. The interface is generated in `start()`, so it appears when running the scene, not as a prebuilt layout in the scene editor.

### 4. Connect to the API and preview

1. Start `MarketEra.Api` using the API quick-start command above and leave it running.
2. With your scene open, use Creator's **Preview / Play** control to launch browser preview.
3. Preview starts on the `MarketEra` home screen. Open **浏览交易市场** (browse market) or **进入交易市场** (enter market) to see the quote list. Tap **粮食** (grain), **布匹** (cloth), or **铁料** (iron) to open its details, where daily candlesticks, hourly intraday charts, and five-level depth are available even without signing in.
4. Enter **用户名** (username) and **密码** (password), then click **创建账号** (create account) or **登录** (sign in). The client remembers the token for that API URL when local storage is available and validates it on startup.
5. After signing in, open the commodity details from the market list and choose buy or sell. You can also click **卖出** (sell) on a commodity in **我的持仓** (my holdings) to open its sell-only form. Enter a limit price in gold and a quantity, click **核对订单** (review order), then **确认下单** (place order). The holdings shortcut requires available, unreserved units and does not submit an order until you confirm. Check your active orders, holdings, and fills; use **撤单** (cancel) to cancel an unfilled remainder. **刷新** (refresh) fetches data but does not advance time.

In the daily tab, use **前一天** / **后一天** to select another candle. The right axis uses the selected day's previous close, and the detail shows that day's turnover and signed percentage change to two decimal places, using the latest traded price before the close. OHLC still shows prices, and candle color still compares close with open. The intraday tab uses today's fixed previous close, marked by a dashed `0%` line, and pairs today's running totals with per-hour turnover bars. A new world uses the commodity's initial reference before its first close; if a historical reference can't be recovered, the daily detail shows `—` instead of guessing the change.

The UI uses Simplified Chinese with no language switcher. Guests poll about every 15 seconds. Signed-in clients connect to `/market/stream` using browser `WebSocket` or WeChat `wx.connectSocket`. The first text message is `{"token":"TOKEN"}`. The server sends an initial snapshot and publishes updates on each game hour and on successful order placement or cancellation. Snapshots have the same `{hour,quotes,serverTime,phase,revision}` shape as `GET /market`. `serverTime` is Unix milliseconds; `revision` is process-local and resets on restart. If push is unavailable, the client polls and attempts to reconnect while signed in.

For device testing, use an API address reachable from the device—`127.0.0.1` refers to the device itself. A LAN API must listen on a reachable interface and be allowed through the host firewall. For WeChat release, use HTTPS instead of a local HTTP URL.

### 5. Build for WeChat Mini Games

1. Install **WeChat Developer Tools** and obtain your Mini Game AppID.
2. Change `PlayScreen`'s **Api Base Url** to your allowed HTTPS API domain and save the scene.
3. Open Creator's **Project → Build** panel, create a build task for **WeChat Mini Game**, include your scene, and select it as the start scene. Set the AppID and portrait orientation in the platform settings.
4. Build, then import the generated platform output directory into WeChat Developer Tools—not this repository's `client/minigame/` source directory. Use the output location shown by Creator rather than assuming a fixed path.
5. Configure the HTTPS request domain and WSS socket domain in the WeChat Mini Game console. Test username/password sign-in, API requests, and push/reconnect in Developer Tools, then verify on a real device. The client uses `wx.request` for HTTP; it does not use `wx.login()`.

See [WeChat and public deployment](#wechat-and-public-deployment) for persistence and security prerequisites; a successful build does not make the development API safe to expose.

### Troubleshooting

| Symptom | What to check |
| --- | --- |
| Dashboard cannot open `client/minigame/` | Create a separate Creator project and copy the scripts into it; this is a source-only directory |
| `PlayScreen` missing from Add Component or module-not-found errors | Copy all five scripts, including `market-stream.ts`; check the Console, restart Creator, wait for reimport, and launch a new preview. Browser refresh alone does not rescan scripts |
| Blank scene / no buttons | Open the correct scene; ensure one enabled `PlayScreen` is on an active Canvas with a UI camera; run preview because UI is generated at runtime |
| Requests fail | Check `/market`, the component's API URL, server logs, and browser network errors; check HTTPS request-domain settings for WeChat |
| Quotes poll but do not update by push after sign-in | Check the WebSocket connection to `/market/stream`, proxy upgrade forwarding, and the WeChat WSS socket domain |
| Device cannot reach `127.0.0.1` | Use a device-reachable server address, not the phone's loopback address |
| Asked to sign in again after an API restart | Tokens are in-memory. Sign in with the same credentials; if the account is missing, check the database connection and world state |

See the [client setup guide](client/minigame/README.md) for client-specific notes.

## Configuration and persistence

ASP.NET Core environment variables use `__` in place of `:`:

| Setting | Environment variable | Default / purpose |
| --- | --- | --- |
| `Trading:TimeZone` | `Trading__TimeZone` | `Asia/Shanghai`; server clock zone |
| `ConnectionStrings:Postgres` | `ConnectionStrings__Postgres` | PostgreSQL relational storage for the world |
| PostgreSQL fields | `POSTGRES_HOST`, `POSTGRES_PORT`, `POSTGRES_DATABASE`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | `.env` settings; the repository uses `192.168.31.250:5432` and database `marketera` by default |

The server advances one game hour per real minute throughout the day and night. There is no public manual advance. The world does not advance while the process is offline; it resumes at the next scheduled slot without catching up.

For PostgreSQL mode, configure the database credentials in the repository-root `.env`; `.env` is ignored by Git:

```dotenv
POSTGRES_HOST=192.168.31.250
POSTGRES_PORT=5432
POSTGRES_DATABASE=marketera
POSTGRES_USER=YOUR_USERNAME
POSTGRES_PASSWORD=YOUR_PASSWORD
```

Then start the API normally:

```sh
dotnet run --project src/MarketEra.Api --no-launch-profile --urls http://127.0.0.1:5000
```

Do not commit real credentials. Process environment variables override `.env` fields; a full `ConnectionStrings__Postgres` overrides both. Use a dedicated database and role with the DDL privileges required to create the schema and the data privileges to read and write the relational tables.

### PostgreSQL initialization and rollback

At startup the API creates the schema from the EF Core model and keeps no migration history. It seeds the living world in an empty schema or restores an existing living world. It does not import old snapshots or JSON files. A legacy trading world or migration-based schema prevents startup without being overwritten, as do missing credentials or connection errors.

1. Use a dedicated database and role; the role needs DDL privileges to create the schema and data privileges to read and write the relational tables.
2. Trading data is saved incrementally and atomically in relational tables. Passwords are stored only as hashes. Session tokens and market `revision` stay in process memory; sign in again after restart or token expiry.
3. There is no in-place upgrade for the retired migration-based schema. Use a separate empty schema and leave the old data intact.

See the [backend architecture](docs/architecture/trading-backend.md) for the relational tables and restore behavior.

### WeChat and public deployment

- Run only **one active API instance per trading world**, even with PostgreSQL. Do not have multiple replicas serve the same world.
- Use HTTPS for requests and WSS for push in public deployments. Configure the reverse proxy to forward WebSocket upgrades for `/market/stream`. For WeChat, allowlist both the request and socket domains and test on a real device.
- The AppID is for the platform build. The trading client uses username/password with the API, not WeChat identity credentials.
- A successful build is not a production-readiness check. Before exposing the API, review authentication, rate limiting, CORS, and storage access and backups. Do not expose the legacy development routes.

## Simulations and tests

To run the current city economy for 140 game days with no player actions, API, or database:

```sh
dotnet build src/MarketEra.Sim
dotnet run --no-build --project src/MarketEra.Sim -- --city-rations > city-rations-140-days.csv
```

The CSV has one row per completed day with basic ration prices, market volume, and city inventory and demand. See the [report column definitions](docs/trading.md#140-天自主运行报告).

To run a legacy shop-economy scenario without starting the API:

```sh
dotnet run --project src/MarketEra.Sim -- scenarios/baseline.json
```

Other validation scenarios include `cold-start.json`, `hoard.json`, `risk.json`, and `distress.json`. The runner prints daily mint/burn flows, market and distress metrics, faucet/sink ratios, and conservation differences. A zero exit code means the runner completed, not that every economic acceptance criterion passed; see the [historical simulation criteria](docs/economy/simulation.md), which do not apply to the trading reset.

```sh
# Backend and economic tests
dotnet test MarketEra.sln

# Client script tests (no npm dependencies required)
npm --prefix client/minigame test
```

To opt in to real PostgreSQL integration tests, set `MARKETERA_TEST_POSTGRES` to a non-production database connection string before running `dotnet test MarketEra.sln`. The test role must be able to create and drop isolated schemas.

Node tests cover client logic, not live Creator or WeChat behavior. Verify those platforms against your deployment separately.

## Further reading

- [User requirements](docs/user-rq.md) (sole requirements source)
- [Trading reference](docs/trading.md): market rules, HTTP API, WebSocket push, clock, and storage
- [Documentation index](docs/README.md): current references and historical specifications
