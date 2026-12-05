import { isMarket, type Market } from "./api.ts";

export type ConnectMarketStream = (
  token: string,
  onSnapshot: (market: Market) => void,
  onDisconnect: () => void,
) => () => void;

type SocketTask = {
  onOpen(handler: () => void): void;
  onMessage(handler: (event: { data: unknown }) => void): void;
  onClose(handler: () => void): void;
  onError(handler: () => void): void;
  send(options: { data: string; fail: () => void }): void;
  close(options: { code: number }): void;
};

function streamUrl(baseUrl: string) {
  const base = baseUrl.trim().replace(/\/+$/, "");
  const url = `${base}/market/stream`;
  if (/^https?:\/\//i.test(url)) return url.replace(/^https?/i, (scheme) => scheme.toLowerCase() === "https" ? "wss" : "ws");
  if (typeof location !== "undefined") {
    const resolved = new URL(url, location.href);
    if (resolved.protocol === "http:" || resolved.protocol === "https:") {
      resolved.protocol = resolved.protocol === "https:" ? "wss:" : "ws:";
      return resolved.href;
    }
  }
  throw new Error("Market stream requires an HTTP(S) API URL");
}

export function createMarketStream(baseUrl: string): ConnectMarketStream {
  return (token, onSnapshot, onDisconnect) => {
    const url = streamUrl(baseUrl);
    const wx = (globalThis as typeof globalThis & { wx?: { connectSocket?: (options: { url: string }) => SocketTask } }).wx;
    let closeSocket: () => void;
    let stopped = false;
    let authenticated = false;
    const stop = () => {
      if (stopped) return;
      stopped = true;
      try { closeSocket(); } catch { /* The transport may already be closed. */ }
    };
    const disconnect = () => {
      if (stopped) return;
      stop();
      onDisconnect();
    };
    const open = (send: (data: string) => void) => {
      if (stopped || authenticated) return;
      try {
        authenticated = true;
        send(JSON.stringify({ token }));
      } catch { disconnect(); }
    };
    const message = ({ data }: { data: unknown }) => {
      if (stopped || !authenticated || typeof data !== "string") return;
      let snapshot: unknown;
      try { snapshot = JSON.parse(data); } catch { return; }
      if (isMarket(snapshot)) onSnapshot(snapshot);
    };

    if (wx?.connectSocket) {
      const task = wx.connectSocket({ url });
      closeSocket = () => task.close({ code: 1000 });
      task.onClose(disconnect);
      task.onError(disconnect);
      task.onMessage(message);
      task.onOpen(() => open((data) => task.send({ data, fail: disconnect })));
    } else {
      const socket = new WebSocket(url);
      closeSocket = () => {
        socket.onopen = socket.onmessage = socket.onclose = socket.onerror = null;
        socket.close();
      };
      socket.onopen = () => open((data) => socket.send(data));
      socket.onmessage = message;
      socket.onclose = disconnect;
      socket.onerror = disconnect;
    }
    return stop;
  };
}
