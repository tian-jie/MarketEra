export function joinUrl(baseUrl, path) {
  const base = baseUrl.replace(/\/$/, "");
  return `${base}${path.startsWith("/") ? path : `/${path}`}`;
}

export function devSessionPath() {
  return "/sessions/dev";
}

export function wechatSessionPath() {
  return "/sessions/wechat";
}

export function buildGuildDonateBody(amountFen) {
  return { type: "guildDonate", amountFen };
}

export function buildCompleteNpcContractBody(category, quantity) {
  return { type: "completeNpcContract", category, quantity };
}

export function buildAcceptNpcContractBody(category, quantity) {
  return { type: "acceptNpcContract", category, quantity };
}

export async function fetchDevSession(baseUrl, playerId) {
  const res = await fetch(joinUrl(baseUrl, devSessionPath()), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ playerId }),
  });
  if (!res.ok) throw new Error(`dev session ${res.status}`);
  return res.json();
}

export function getWorldPath() {
  return "/world";
}

export async function fetchWorld(baseUrl, token) {
  const res = await fetch(joinUrl(baseUrl, getWorldPath()), {
    headers: {
      Authorization: `Bearer ${token}`,
    },
  });
  if (!res.ok) throw new Error(`getWorld ${res.status}`);
  return res.json();
}

export async function postPlayerAction(baseUrl, token, playerId, body) {
  const res = await fetch(joinUrl(baseUrl, `/players/${playerId}/actions`), {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      Authorization: `Bearer ${token}`,
      "X-Player-Id": playerId,
    },
    body: JSON.stringify(body),
  });
  return res.json();
}