# Living economy administration

Browse to `/admin` over HTTPS. Set `Admin:Username` and `Admin:PasswordHash` using server-side configuration (for example, the `Admin__Username` and `Admin__PasswordHash` environment variables). Generate the hash with `Admin__Username=your-admin dotnet run --project src/MarketEra.Api --no-launch-profile -- --hash-admin-password` from the repository root. The command reads the password without echoing it, prints the hash, and exits without touching the world. Store the hash in protected server configuration; do not put plaintext or a production hash into source control. If either value is absent, the admin pages are unavailable. Changing either value invalidates existing admin sign-ins. Player accounts and bearer tokens cannot sign in here.

## Local: Cocos Preview and admin on one API process

From the repository root, run in an interactive terminal. The example uses the PostgreSQL connection configured for the project (or `ConnectionStrings__Postgres`) so configuration is stored in relational tables.

```sh
dotnet dev-certs https --trust
Admin__Username=local-operator \
  dotnet run --project src/MarketEra.Api --no-launch-profile -- \
  --urls 'http://127.0.0.1:5000;https://localhost:5443' --prompt-admin-password
```

At `Admin password (hidden):`, enter a password of at least 12 characters, then use that password and `local-operator` to sign in. The password is not echoed and the generated hash is only used by that process; nothing needs to be copied or exported. Enter a password again the next time you start with this flag. For unattended starts, use server-side hash configuration instead.

Stop any existing local MarketEra process using that port or database before starting this one. Open **https://localhost:5443/admin** in the browser, not the Creator Preview origin. Keep the Creator preview API URL on `http://127.0.0.1:5000`; if that port is occupied (e.g. by macOS Control Center), use `5080` in both `--urls` and the Creator API setting. HTTP admin requests deliberately return 404, as does HTTPS with missing credentials. The admin pages are server-rendered and do not need `wwwroot`. Without an exported Cocos Web build in the API web root, `/` does not show the game; use Creator Preview instead.

## Security and rules

The sign-in cookie lasts up to two hours and is scoped to `/admin`. Sign-in, sign-out, and economy saves require an antiforgery token. Protect the service with HTTPS, and if TLS terminates at a reverse proxy, set `Admin__TrustedProxy` to that proxy’s IP and have it set `X-Forwarded-Proto`. The API accepts that header only from the configured proxy. Apply deployment-level rate limiting to `/admin/login` if it is publicly reachable.

Use the blue dashboard tabs to browse living settings, catalog, recipes, recipe inputs, and housing settings. Click the edit link on a row to save just that record, or add a product, recipe, or ingredient relationship from its table. Housing products and their recipes can be added in the catalog; individual houses retain ownership and rental terms. To add a luxury product, enter a valid recipe and its first ingredient in the same form; you can add more ingredients from the inputs tab afterward. Published product IDs, kinds and tiers are fixed. Global settings are a single record.

The recipe inputs tab groups ingredients by output product. Add an ingredient within a product with a recipe, edit its product or quantity, or confirm deletion. Products without a recipe link to the recipe creation form. Each product has at most one recipe; raw materials cannot have inputs, and a luxury recipe must retain at least one. Invalid or duplicate inputs are rejected. Changes affect subsequent batches, not inputs already consumed by a running job.

Use “配置产量和工时” in the product catalog or recipe inputs group to edit batch quantity and game hours for collection or manufacturing. For example, grain can produce eight units in two game hours. A housing batch produces one house; other batches produce at most 100 units. Running batches retain their original settings. Legacy over-limit recipes can be restored and reduced individually, but cannot start new batches until corrected. Configure durability per housing or luxury product; luxury defaults to 3,250 game days. Houses below 50% durability can be repaired using their original construction materials and hours; tools and clothing cannot be repaired.

Saves validate references and game rules against the current configuration. A rejected change does not go live. PostgreSQL stores the configuration in six related tables, seeded at database initialization and editable from then on. With the living economy disabled the page shows an unavailable message. Unknown `/admin` URLs return 404, not the game client.

Register `AddEconomyAdmin()` before building the app and call `MapEconomyAdmin()` before the game fallback. If middleware is configured explicitly, use routing → CORS (if used) → `UseAuthentication()` → `UseAuthorization()` before endpoint execution. These endpoints validate antiforgery directly and do not require `UseAntiforgery()`. Keep `/admin` out of game static-file and fallback handling.
