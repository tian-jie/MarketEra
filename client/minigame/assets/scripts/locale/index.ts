import { messages as zhCN } from "./zh-CN.ts";
import { messages as enUS } from "./en-US.ts";

export type LocaleId = "zh-CN" | "en-US";

export const STORAGE_KEY = "marketera-locale";

const catalogs: Record<LocaleId, Record<string, string>> = {
  "zh-CN": zhCN,
  "en-US": enUS,
};

const DEFAULT_LOCALE: LocaleId = "zh-CN";

function canUseLocalStorage(): boolean {
  try {
    if (typeof window === "undefined") return false;
    const ls = window.localStorage;
    return typeof ls !== "undefined" && typeof ls.getItem === "function";
  } catch {
    return false;
  }
}

function readStoredLocale(): LocaleId | null {
  if (!canUseLocalStorage()) return null;
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY);
    if (stored === "zh-CN" || stored === "en-US") return stored;
  } catch {
    /* Creator preview or restricted context */
  }
  return null;
}

function writeStoredLocale(id: LocaleId): void {
  if (!canUseLocalStorage()) return;
  try {
    window.localStorage.setItem(STORAGE_KEY, id);
  } catch {
    /* ignore */
  }
}

let currentLocale: LocaleId = readStoredLocale() ?? DEFAULT_LOCALE;

export function getLocale(): LocaleId {
  return currentLocale;
}

export function setLocale(id: LocaleId): void {
  currentLocale = id;
  writeStoredLocale(id);
}

export function t(key: string, params?: Record<string, string | number>): string {
  const catalog = catalogs[currentLocale];
  let text = catalog[key] ?? key;
  if (params) {
    for (const [k, v] of Object.entries(params)) {
      text = text.replace(new RegExp(`\\{${k}\\}`, "g"), String(v));
    }
  }
  return text;
}