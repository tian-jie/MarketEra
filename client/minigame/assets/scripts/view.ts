/** Pure formatters — no `cc` imports. Mirror in scripts/view.mjs for Node tests. */

export type TranslateFn = (key: string, params?: Record<string, string | number>) => string;

export function ticksUntilDayEnd(tick: number): number {
  const mod = tick % 24;
  return mod === 0 ? 24 : 24 - mod;
}

export function splitFen(totalFen: number): { gold: number; fenPart: number } {
  const abs = Math.abs(totalFen);
  const gold = Math.floor(abs / 100);
  const fenPart = abs % 100;
  return { gold: totalFen < 0 ? -gold : gold, fenPart };
}

export function formatMoney(t: TranslateFn, fen: number): string {
  const { gold, fenPart } = splitFen(fen);
  const fenStr = String(fenPart).padStart(2, "0");
  return t("money.goldFen", { gold, fen: fenStr });
}

export function translateReason(t: TranslateFn, code: string | null | undefined): string {
  if (!code) return "";
  const key = `reason.${code}`;
  const text = t(key);
  return text === key ? code : text;
}

export function translateCategory(t: TranslateFn, category: string): string {
  const key = `category.${category}`;
  const text = t(key);
  return text === key ? category : text;
}

export function translateLedgerKind(t: TranslateFn, kind: string): string {
  const key = `ledger.${kind}`;
  const text = t(key);
  return text === key ? kind : text;
}

export type BoardPlayer = {
  cashFen: number;
  netWorthFen: number;
  inventory: { category: string; quantity: number; costFen: number }[];
  skills: {
    commerce: number;
    negotiation: number;
    craft: number;
    finance: number;
    management: number;
  };
  reputation: number;
  inDistress: boolean;
  loanPrincipalFen: number;
  unpaidInterestFen?: number;
  guildLoanPrincipalFen: number;
  unpaidGuildInterestFen?: number;
  acceptedContracts: { category: string; quantity: number; dueTick: number }[];
};

export type BoardMarketCategory = { category: string; bidFen: number; askFen: number };

export type BoardLedgerLine = { tick: number; kind: string; amountFen: number };

export type BoardInput = {
  loggedIn: boolean;
  world?: { tick: number; day: number };
  player?: BoardPlayer;
  marketCategories?: BoardMarketCategory[];
  ledger?: BoardLedgerLine[];
};

const MAIN_CATEGORIES = ["grain", "cloth", "iron"] as const;

export function formatActionStatus(
  t: TranslateFn,
  accepted: boolean,
  reason: string | null | undefined,
  cashFen: number,
): string {
  const cash = formatMoney(t, cashFen);
  if (accepted) return t("status.actionAccepted", { cash });
  const reasonText = translateReason(t, reason ?? "invalid");
  return t("status.actionRejected", { reason: reasonText, cash });
}

export function formatOpsDailyAppend(t: TranslateFn, ops: {
  closed: boolean;
  day?: number;
  mintByFlow?: Record<string, number>;
  burnByFlow?: Record<string, number>;
  distressRateBps?: number;
}): string {
  if (!ops.closed) return t("status.dayNotClosed");
  const mintTotal = Object.values(ops.mintByFlow ?? {}).reduce((a, b) => a + b, 0);
  const burnTotal = Object.values(ops.burnByFlow ?? {}).reduce((a, b) => a + b, 0);
  return t("status.dailySummary", {
    day: ops.day ?? 0,
    mint: formatMoney(t, mintTotal),
    burn: formatMoney(t, burnTotal),
    distress: ops.distressRateBps ?? 0,
  });
}

export function formatBoard(t: TranslateFn, input: BoardInput): string {
  if (!input.loggedIn) return t("app.title");

  const lines: string[] = [];
  const world = input.world;
  if (world) {
    lines.push(t("board.dayTick", { day: world.day, tick: world.tick }));
  }

  const player = input.player;
  if (player) {
    lines.push(t("board.cash", { amount: formatMoney(t, player.cashFen) }));
    lines.push(t("board.netWorth", { amount: formatMoney(t, player.netWorthFen) }));

    if (player.inventory.length === 0) {
      lines.push(t("board.inventoryEmpty"));
    } else {
      for (const row of player.inventory) {
        lines.push(
          t("board.inventoryLine", {
            name: translateCategory(t, row.category),
            qty: row.quantity,
            cost: formatMoney(t, row.costFen),
          }),
        );
      }
    }

    const s = player.skills;
    lines.push(
      t("board.skills", {
        commerce: s.commerce,
        negotiation: s.negotiation,
        craft: s.craft,
        finance: s.finance,
        management: s.management,
      }),
    );
    lines.push(t("board.reputation", { value: player.reputation }));
    lines.push(
      t("board.distress", {
        value: player.inDistress ? t("board.distressYes") : t("board.distressNo"),
      }),
    );
    lines.push(
      t("board.bankLoan", {
        principal: formatMoney(t, player.loanPrincipalFen),
        interest: formatMoney(t, player.unpaidInterestFen ?? 0),
      }),
    );
    lines.push(
      t("board.guildLoan", {
        principal: formatMoney(t, player.guildLoanPrincipalFen),
        interest: formatMoney(t, player.unpaidGuildInterestFen ?? 0),
      }),
    );

    if (player.acceptedContracts.length === 0) {
      lines.push(t("board.contractsEmpty"));
    } else {
      lines.push(t("board.contractsHeader"));
      for (const c of player.acceptedContracts) {
        lines.push(
          t("board.contractLine", {
            name: translateCategory(t, c.category),
            qty: c.quantity,
            due: c.dueTick,
          }),
        );
      }
    }
  }

  const cats = input.marketCategories ?? [];
  lines.push(t("board.marketHeader"));
  for (const id of MAIN_CATEGORIES) {
    const q = cats.find((c) => c.category === id);
    if (q) {
      lines.push(
        t("board.marketLine", {
          name: translateCategory(t, id),
          bid: formatMoney(t, q.bidFen),
          ask: formatMoney(t, q.askFen),
        }),
      );
    }
  }

  const ledger = input.ledger ?? [];
  const latest = ledger.length > 6 ? ledger.slice(-6) : ledger;
  lines.push(t("board.ledgerHeader"));
  if (latest.length === 0) {
    lines.push(t("board.ledgerEmpty"));
  } else {
    for (const row of latest) {
      lines.push(
        t("board.ledgerLine", {
          tick: row.tick,
          kind: translateLedgerKind(t, row.kind),
          amount: formatMoney(t, row.amountFen),
        }),
      );
    }
  }

  return lines.join("\n");
}