import assert from "node:assert/strict";
import test from "node:test";
import { _setLocaleForTest, t } from "./scripts/i18n.mjs";

test("zh-CN returns Chinese for btn.devLogin", () => {
  _setLocaleForTest("zh-CN");
  assert.equal(t("btn.devLogin"), "开发登录");
});

test("en-US returns English for btn.devLogin", () => {
  _setLocaleForTest("en-US");
  assert.equal(t("btn.devLogin"), "Dev login");
});

test("missing key returns the key string", () => {
  _setLocaleForTest("zh-CN");
  assert.equal(t("nonexistent.key"), "nonexistent.key");
});