export type MenuButton = { name: string; key: string };

export type MenuCategory = "shop" | "trade" | "produce" | "finance" | "guild" | "world";

export const LANG_BUTTONS: MenuButton[] = [
  { name: "BtnLangZh", key: "btn.langZh" },
  { name: "BtnLangEn", key: "btn.langEn" },
];

export const ROOT_CATEGORIES: { name: string; key: string; category: MenuCategory }[] = [
  { name: "BtnCatShop", key: "menu.shop", category: "shop" },
  { name: "BtnCatTrade", key: "menu.trade", category: "trade" },
  { name: "BtnCatProduce", key: "menu.produce", category: "produce" },
  { name: "BtnCatFinance", key: "menu.finance", category: "finance" },
  { name: "BtnCatGuild", key: "menu.guild", category: "guild" },
  { name: "BtnCatWorld", key: "menu.world", category: "world" },
];

export const BACK_BUTTON: MenuButton = { name: "BtnBack", key: "menu.back" };

export const CATEGORY_ACTIONS: Record<MenuCategory, MenuButton[]> = {
  shop: [
    { name: "BtnNewPlayer", key: "btn.newPlayer" },
    { name: "BtnDevLogin", key: "btn.devLogin" },
    { name: "BtnRefreshPlayer", key: "btn.refreshPlayer" },
    { name: "BtnLedger", key: "btn.ledger" },
  ],
  trade: [
    { name: "BtnBuyNpc", key: "btn.buyNpc" },
    { name: "BtnSellNpc", key: "btn.sellNpc" },
    { name: "BtnPlaceBuy", key: "btn.placeBuy" },
    { name: "BtnPlaceSell", key: "btn.placeSell" },
    { name: "BtnAcceptContract", key: "btn.acceptContract" },
    { name: "BtnCompleteContract", key: "btn.completeContract" },
    { name: "BtnMarket", key: "btn.market" },
  ],
  produce: [
    { name: "BtnCraft", key: "btn.craft" },
    { name: "BtnTrain", key: "btn.train" },
  ],
  finance: [
    { name: "BtnDrawLoan", key: "btn.drawLoan" },
    { name: "BtnRepayLoan", key: "btn.repayLoan" },
    { name: "BtnInstallment", key: "btn.installment" },
    { name: "BtnInsurance", key: "btn.insurance" },
    { name: "BtnInvest", key: "btn.invest" },
  ],
  guild: [
    { name: "BtnCreateGuild", key: "btn.createGuild" },
    { name: "BtnJoinGuild", key: "btn.joinGuild" },
    { name: "BtnGuildMsg", key: "btn.guildMsg" },
    { name: "BtnGuildDonate", key: "btn.guildDonate" },
    { name: "BtnGuildBorrow", key: "btn.guildBorrow" },
    { name: "BtnGuildRepay", key: "btn.guildRepay" },
  ],
  world: [
    { name: "BtnAdvanceTick", key: "btn.advanceTick" },
    { name: "BtnSettleDay", key: "btn.settleDay" },
    { name: "BtnOpsDaily", key: "btn.opsDaily" },
    { name: "BtnAssetsBoard", key: "btn.assetsBoard" },
    { name: "BtnRepBoard", key: "btn.repBoard" },
  ],
};

export const ROOT_MENU_KEYS = ROOT_CATEGORIES.map((c) => c.category);

export const ALL_ACTION_BUTTON_NAMES = Object.values(CATEGORY_ACTIONS)
  .flat()
  .map((b) => b.name);

export const ALL_DESTROYABLE_UI_NAMES = [
  "UiPanelBg",
  "StatusLabel",
  "BoardLabel",
  ...LANG_BUTTONS.map((b) => b.name),
  ...ROOT_CATEGORIES.map((b) => b.name),
  BACK_BUTTON.name,
  ...ALL_ACTION_BUTTON_NAMES,
];

export function buttonsForLevel(level: MenuCategory | "root"): MenuButton[] {
  if (level === "root") {
    return [...LANG_BUTTONS, ...ROOT_CATEGORIES.map(({ name, key }) => ({ name, key }))];
  }
  return [BACK_BUTTON, ...CATEGORY_ACTIONS[level]];
}