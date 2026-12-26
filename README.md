# MarketEra

English | [简体中文](readme.cn.md)

MarketEra is a server-authoritative commodity trading game with a simulated living world. The active client is the Vue 3 + TDesign web app in `client/webui`. The Cocos Creator minigame client in `client/minigame` is paused but kept for regression tests.

Detailed product behavior lives in [`openspec/specs/`](openspec/specs/).

## Features

- **Market** — Browse live quotes, daily and intraday charts, turnover, and order-book depth. Sign in to place and cancel limit orders and to sell from holdings.
- **Accounts** — Username and password registration and session; portfolio, cash, and fills from the game API.
- **Living world** — Server-driven game time, production bots, city demand, and player production queues (gathering and manufacturing).
- **Admin** — Separate admin API and UI for operators (catalog, recipes, and read-only world monitoring). Not exposed on the public game port.
- **Streaming** — Market and world updates via the game API and WebSocket stream.

## Repository layout

```text
src/MarketEra.Api/           Public game API (ASP.NET)
src/MarketEra.Admin.Api/     Independent admin API
src/MarketEra.Services/      Host, workers, and application services
src/MarketEra.Economy/       Trading and economy rules
src/MarketEra.Data/          PostgreSQL access and schema
src/MarketEra.Sim/           Legacy CLI scenario runner

client/webui/                Active Vue game UI
client/adminui/              Vue admin UI
client/minigame/             Paused Cocos scripts and Node tests

openspec/specs/              Product and deployment specifications
tests/                       .NET tests
MarketEra.sln
```

## Requirements

- **.NET 10 SDK** — API, simulator, and backend tests.
- **Node.js 22.18+** — Client script tests and frontend tooling.
- **PostgreSQL** — Default persistence (configure via repository-root `.env`; see `.env.example`).
- **Cocos Creator 3.x** — Only if you work on or export the minigame client.

## Quick start (web + game API)

Install web UI dependencies once:

```sh
npm --prefix client/webui install
```

From the repository root, start the Vue dev server and game API together:

```sh
npm run dev:all
```

Open `http://127.0.0.1:5173` for the web UI and `http://127.0.0.1:5000` for the API. Vite proxies API requests to .NET. Valid database credentials in `.env` are required for a full local run.

### Local admin (management UI)

One command starts the **game API**, **admin API**, **admin Vite dev server**, and a same-origin proxy on port **5173**. Open the console in the browser at:

**`http://127.0.0.1:5173/admin`**

(`/admin` goes to the admin UI; `/api` and other paths go to the game API. Do not run this together with `npm run dev:all` on the same machine—they share the game API port.)

1. Install admin UI dependencies once:

   ```sh
   npm --prefix client/adminui install
   ```

2. In repository-root `.env`, set the operator name (password is prompted when the admin API starts):

   ```sh
   Admin__Username=local-operator
   ```

3. From the repository root:

   ```sh
   npm run dev:admin
   ```

   The admin process is started with `--prompt-admin-password`; enter the password in the terminal when asked. To print a hash for production or Compose instead:

   ```sh
   Admin__Username=local-operator dotnet run --project src/MarketEra.Admin.Api -- --hash-admin-password
   ```

   Optional overrides: `MARKETERA_API_URL`, `MARKETERA_ADMIN_URL`, `MARKETERA_ADMIN_UI_URL`, `MARKETERA_PROXY_URL` (see `node scripts/dev-admin.mjs --dry-run`).

Game API only:

```sh
dotnet run --project src/MarketEra.Api --no-launch-profile --urls http://127.0.0.1:5000
```

## Build and deploy

- `npm run publish:backends` — Publish game and admin API artifacts.
- `npm run docker:game` / `npm run docker:admin` — Local Docker images.
- `npm run deploy:compose` — Two-container Compose on loopback ports.

See [`openspec/specs/deployment/spec.md`](openspec/specs/deployment/spec.md) for paths, ports, nginx, and Cocos release constraints.

## Tests

```sh
dotnet test MarketEra.sln
npm --prefix client/webui test
npm --prefix client/minigame test
```