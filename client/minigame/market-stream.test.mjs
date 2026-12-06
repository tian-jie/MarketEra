import assert from "node:assert/strict";
import test from "node:test";
import { createMarketStream } from "./assets/scripts/market-stream.ts";

const snapshot = { hour: 24, serverTime: 123000, phase: "closed", quotes: [{ category: "grain", price: 99, bid: null, ask: null, previousClose: 99, lowerLimit: 90, upperLimit: 110, open: 101, close: 99 }] };

test("browser stream authenticates on open and only accepts valid snapshots", (t) => {
  const OriginalSocket = globalThis.WebSocket;
  let socket;
  globalThis.WebSocket = class {
    sent = [];
    closes = 0;
    constructor(url) { this.url = url; socket = this; }
    send(data) { this.sent.push(data); }
    close() { this.closes++; }
  };
  t.after(() => { globalThis.WebSocket = OriginalSocket; });

  const messages = [];
  let disconnects = 0;
  const stop = createMarketStream("https://market.example/api///")("secret", (market) => messages.push(market), () => disconnects++);
  assert.equal(socket.url, "wss://market.example/api/market/stream");
  assert.deepEqual(socket.sent, []);
  socket.onmessage({ data: JSON.stringify(snapshot) });
  socket.onopen();
  assert.deepEqual(socket.sent.map(JSON.parse), [{ token: "secret" }]);
  for (const data of ["{", "{}", JSON.stringify({ ...snapshot, hour: "24" }), JSON.stringify({ ...snapshot, serverTime: null }), JSON.stringify({ ...snapshot, quotes: [{ category: "grain", bid: 99 }] }), new ArrayBuffer(16)]) {
    socket.onmessage({ data });
  }
  socket.onmessage({ data: JSON.stringify(snapshot) });
  const withDepth = { ...snapshot, phase: "continuous", quotes: [{ ...snapshot.quotes[0], bid: 98, bids: [{ price: 98, quantity: 3 }], asks: [] }] };
  socket.onmessage({ data: JSON.stringify(withDepth) });
  assert.deepEqual(messages, [snapshot, withDepth]);
  const lateClose = socket.onclose;
  socket.onerror();
  lateClose();
  stop();
  assert.equal(disconnects, 1);
  assert.equal(socket.closes, 1);
});

test("browser stream resolves relative same-origin URLs", (t) => {
  const OriginalLocation = globalThis.location;
  globalThis.location = { href: "https://market.example/game/index.html" };
  t.after(() => { globalThis.location = OriginalLocation; });

  const OriginalSocket = globalThis.WebSocket;
  let socket;
  globalThis.WebSocket = class {
    sent = [];
    constructor(url) { this.url = url; socket = this; }
    send(data) { this.sent.push(data); }
    close() {}
  };
  t.after(() => { globalThis.WebSocket = OriginalSocket; });

  createMarketStream("")("secret", () => {}, () => {});
  assert.equal(socket.url, "wss://market.example/market/stream");
});

test("WeChat socket task sends auth and intentional shutdown suppresses disconnect callbacks", (t) => {
  const events = {};
  let sent;
  let closed;
  globalThis.wx = { connectSocket: ({ url }) => {
    assert.equal(url, "ws://localhost:5000/market/stream");
    return {
      onOpen: (handler) => { events.open = handler; },
      onMessage: (handler) => { events.message = handler; },
      onClose: (handler) => { events.close = handler; },
      onError: (handler) => { events.error = handler; },
      send: ({ data }) => { sent = data; },
      close: ({ code }) => { closed = code; events.close(); },
    };
  } };
  t.after(() => { delete globalThis.wx; });
  const messages = [];
  const stop = createMarketStream("http://localhost:5000")("wx-token", (market) => messages.push(market), () => assert.fail("intentional shutdown"));
  events.open();
  assert.deepEqual(JSON.parse(sent), { token: "wx-token" });
  events.message({ data: JSON.stringify(snapshot) });
  stop();
  events.message({ data: JSON.stringify(snapshot) });
  assert.equal(closed, 1000);
  assert.deepEqual(messages, [snapshot]);
});
