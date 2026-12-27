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

## Quick start

Install the web and admin UI dependencies once:

```sh
npm --prefix client/webui install
npm --prefix client/adminui install
```

In repository-root `.env`, set database credentials plus an operator name and a password of at least 12 characters (the name defaults to `local-operator`; `Admin_Password` is also read):

```sh
Admin__Username=local-operator
Admin__Password=
```

From the repository root, start the game API, admin API, game UI, and admin UI together:

```sh
npm run dev:all
```

Open the URLs from `MARKETERA_WEB_URL` and `MARKETERA_ADMIN_UI_URL` in `.env` (see `.env.example`). The game UI proxies `/api` to `MARKETERA_API_URL`. The admin API hashes `Admin__Password` in memory and does not prompt. If a port is busy, change the `MARKETERA_*` URLs in `.env` or run `npm run dev:all:stop` first (the example uses port 5050 for the game API because macOS AirPlay often takes 5000).

To print a hash for production or Compose:

```sh
Admin__Username=local-operator dotnet run --project src/MarketEra.Admin.Api -- --hash-admin-password
```

Dev listen URLs: set `MARKETERA_API_URL`, `MARKETERA_WEB_URL`, `MARKETERA_ADMIN_URL`, `MARKETERA_ADMIN_UI_URL`, and `MARKETERA_INTERNAL_PORT` in `.env` (template in `.env.example`; run `node scripts/dev-all.mjs --dry-run` to see resolved values).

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