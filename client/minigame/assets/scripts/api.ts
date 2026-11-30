/** Plain TypeScript — no `cc` import. Mirrors client/minigame/scripts/api.mjs paths. */

function joinUrl(baseUrl: string, path: string): string {
  const base = baseUrl.replace(/\/$/, "");
  return `${base}${path.startsWith("/") ? path : `/${path}`}`;
}

type Session = { token: string; playerId: string };

type WeChat = {
  login(options: { success(result: { code?: string }): void; fail(error: unknown): void }): void;
  request(options: {
    url: string;
    method: string;
    header?: Record<string, string>;
    data?: string;
    success(result: { statusCode: number; data: unknown }): void;
    fail(error: unknown): void;
  }): void;
};

function wechatPlatform() {
  return (globalThis as typeof globalThis & { wx?: WeChat }).wx;
}

export function isWeChatGame() {
  return typeof wechatPlatform()?.login === "function";
}

function fetch(url: string, options: { method?: string; headers?: Record<string, string>; body?: string } = {}) {
  const platform = wechatPlatform();
  if (!platform?.request) return globalThis.fetch(url, options);
  return new Promise<{ ok: boolean; status: number; json(): Promise<unknown> }>((resolve, reject) => {
    platform.request({
      url,
      method: options.method ?? "GET",
      header: options.headers,
      data: options.body,
      success: ({ statusCode, data }) => resolve({
        ok: statusCode >= 200 && statusCode < 300,
        status: statusCode,
        json: async () => data,
      }),
      fail: reject,
    });
  });
}

function authHeaders(token: string, playerId?: string): Record<string, string> {
  const h: Record<string, string> = {
    "Content-Type": "application/json",
    Authorization: `Bearer ${token}`,
  };
  if (playerId) h["X-Player-Id"] = playerId;
  return h;
}

export async function signInWithWeChat(baseUrl: string): Promise<Session> {
  const platform = wechatPlatform();
  if (!platform || !isWeChatGame()) throw new Error("WeChat login unavailable");
  const code = await new Promise<string>((resolve, reject) => {
    platform.login({
      success: ({ code }) => code ? resolve(code) : reject(new Error("Missing WeChat login code")),
      fail: reject,
    });
  });
  const response = await fetch(joinUrl(baseUrl, "/sessions/wechat"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ code }),
  });
  if (!response.ok) throw new Error(`wechat session ${response.status}`);
  const session = (await response.json()) as Partial<Session> | null;
  if (!session?.playerId || !session.token) throw new Error("Invalid WeChat session");
  return { playerId: session.playerId, token: session.token };
}

export function devPlayerStorageKey(baseUrl: string) {
  return `marketera-dev-player:${baseUrl.replace(/\/+$/, "")}`;
}

export async function createDevSession(baseUrl: string, playerId: string): Promise<string> {
  const res = await fetch(joinUrl(baseUrl, "/sessions/dev"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ playerId }),
  });
  if (!res.ok) throw new Error(`dev session ${res.status}`);
  const data = (await res.json()) as { token: string };
  return data.token;
}

export async function getPlayer(baseUrl: string, token: string, playerId: string) {
  const res = await fetch(joinUrl(baseUrl, `/players/${playerId}`), {
    headers: authHeaders(token, playerId),
  });
  if (!res.ok) throw new Error(`getPlayer ${res.status}`);
  return res.json();
}

export async function getLedger(baseUrl: string, token: string, playerId: string) {
  const res = await fetch(joinUrl(baseUrl, `/players/${playerId}/ledger`), {
    headers: authHeaders(token, playerId),
  });
  if (!res.ok) throw new Error(`ledger ${res.status}`);
  return res.json();
}

export async function postAction(baseUrl: string, token: string, playerId: string, body: object) {
  const res = await fetch(joinUrl(baseUrl, `/players/${playerId}/actions`), {
    method: "POST",
    headers: authHeaders(token, playerId),
    body: JSON.stringify(body),
  });
  return res.json();
}

export async function getMarket(baseUrl: string, token: string, region: string) {
  const res = await fetch(joinUrl(baseUrl, `/markets/${region}`), {
    headers: authHeaders(token),
  });
  if (!res.ok) throw new Error(`market ${res.status}`);
  return res.json();
}

export async function getWorld(baseUrl: string, token: string) {
  const res = await fetch(joinUrl(baseUrl, "/world"), { headers: authHeaders(token) });
  if (!res.ok) throw new Error(`getWorld ${res.status}`);
  return res.json() as Promise<{ tick: number; day: number; conservationDifference: number }>;
}

export async function advanceWorld(baseUrl: string, token: string, ticks = 1) {
  const res = await fetch(joinUrl(baseUrl, "/world/advance"), {
    method: "POST",
    headers: authHeaders(token),
    body: JSON.stringify({ ticks }),
  });
  if (!res.ok) throw new Error(`advance ${res.status}`);
  return res.json();
}

export async function getLeaderboardAssets(baseUrl: string, token: string) {
  const res = await fetch(joinUrl(baseUrl, "/leaderboards/assets"), { headers: authHeaders(token) });
  return res.json();
}

export async function getLeaderboardReputation(baseUrl: string, token: string) {
  const res = await fetch(joinUrl(baseUrl, "/leaderboards/reputation"), { headers: authHeaders(token) });
  return res.json();
}

export async function createGuild(baseUrl: string, token: string, playerId: string, name: string) {
  const res = await fetch(joinUrl(baseUrl, "/guilds"), {
    method: "POST",
    headers: authHeaders(token, playerId),
    body: JSON.stringify({ name }),
  });
  return res.json();
}

export async function joinGuild(baseUrl: string, token: string, playerId: string, guildId: string) {
  const res = await fetch(joinUrl(baseUrl, `/guilds/${guildId}/join`), {
    method: "POST",
    headers: authHeaders(token, playerId),
    body: "{}",
  });
  return res.json();
}

export async function getGuild(baseUrl: string, token: string, guildId: string) {
  const res = await fetch(joinUrl(baseUrl, `/guilds/${guildId}`), { headers: authHeaders(token) });
  return res.json();
}

export async function postGuildMessage(baseUrl: string, token: string, playerId: string, guildId: string, text: string) {
  const res = await fetch(joinUrl(baseUrl, `/guilds/${guildId}/messages`), {
    method: "POST",
    headers: authHeaders(token, playerId),
    body: JSON.stringify({ text }),
  });
  return res.json();
}

export async function getOpsDaily(baseUrl: string, token: string) {
  const res = await fetch(joinUrl(baseUrl, "/ops/daily"), { headers: authHeaders(token) });
  return res.json();
}

export function buildAcceptNpcContractBody(category: string, quantity: number) {
  return { type: "acceptNpcContract", category, quantity };
}

export async function createPlayer(baseUrl: string, shopName: string, primaryCategory: string, sign = "") {
  const res = await fetch(joinUrl(baseUrl, "/players"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ shopName, sign, primaryCategory }),
  });
  if (!res.ok) throw new Error(`createPlayer ${res.status}`);
  return res.json();
}