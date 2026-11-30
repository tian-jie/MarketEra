import assert from "node:assert/strict";
import test from "node:test";
import { CATEGORY_ACTIONS, ROOT_MENU_KEYS } from "./scripts/menu.mjs";

test("root menu lists six categories", () => {
  assert.deepEqual(ROOT_MENU_KEYS, ["shop", "trade", "produce", "finance", "guild", "world"]);
});

test("trade category includes BtnBuyNpc", () => {
  const names = CATEGORY_ACTIONS.trade.map((b) => b.name);
  assert.ok(names.includes("BtnBuyNpc"));
  assert.ok(names.includes("BtnMarket"));
});