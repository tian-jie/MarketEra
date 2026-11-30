import assert from "node:assert/strict";
import test from "node:test";
import { _setLocaleForTest, t } from "./scripts/i18n.mjs";
import {
  formatBoard,
  formatMoney,
  ticksUntilDayEnd,
  translateReason,
} from "./scripts/view.mjs";

test("300000 fen formats as 3000 gold and 00 fen", () => {
  _setLocaleForTest("zh-CN");
  const text = formatMoney(t, 300_000);
  assert.match(text, /3000/);
  assert.match(text, /00/);
});

test("player board shows grain name and 1000 gold cash", () => {
  _setLocaleForTest("zh-CN");
  const text = formatBoard(t, {
    loggedIn: true,
    world: { day: 0, tick: 1 },
    player: {
      cashFen: 100_000,
      netWorthFen: 100_000,
      inventory: [{ category: "grain", quantity: 2, costFen: 50_000 }],
      skills: { commerce: 0, negotiation: 0, craft: 0, finance: 0, management: 0 },
      reputation: 0,
      inDistress: false,
      loanPrincipalFen: 0,
      guildLoanPrincipalFen: 0,
      acceptedContracts: [],
    },
    marketCategories: [],
    ledger: [],
  });
  assert.match(text, /粮食/);
  assert.match(text, /1000/);
});

test("insufficientCash reason in Chinese", () => {
  _setLocaleForTest("zh-CN");
  assert.equal(translateReason(t, "insufficientCash"), "现金不足");
});

test("ticksUntilDayEnd", () => {
  assert.equal(ticksUntilDayEnd(0), 24);
  assert.equal(ticksUntilDayEnd(1), 23);
  assert.equal(ticksUntilDayEnd(24), 24);
});