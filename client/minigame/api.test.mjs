import assert from "node:assert/strict";
import test from "node:test";
import {
  buildAcceptNpcContractBody,
  buildCompleteNpcContractBody,
  buildGuildDonateBody,
  devSessionPath,
  joinUrl,
  wechatSessionPath,
} from "./scripts/api.mjs";

test("guildDonate action body", () => {
  assert.deepEqual(buildGuildDonateBody(5000), { type: "guildDonate", amountFen: 5000 });
});

test("wechat session path", () => {
  assert.equal(wechatSessionPath(), "/sessions/wechat");
  assert.equal(joinUrl("http://localhost:5000/", wechatSessionPath()), "http://localhost:5000/sessions/wechat");
});

test("acceptNpcContract body", () => {
  const body = buildAcceptNpcContractBody("grain", 1);
  assert.equal(body.type, "acceptNpcContract");
  assert.equal(body.category, "grain");
  assert.equal(body.quantity, 1);
  assert.equal("payoutFen" in body, false);
  assert.equal("contractCostFen" in body, false);
});

test("completeNpcContract does not send payoutFen", () => {
  const body = buildCompleteNpcContractBody("grain", 4);
  assert.equal(body.type, "completeNpcContract");
  assert.equal(body.category, "grain");
  assert.equal(body.quantity, 4);
  assert.equal("payoutFen" in body, false);
});

test("dev session path", () => {
  assert.equal(devSessionPath(), "/sessions/dev");
});