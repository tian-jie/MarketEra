/** Plain JS mirror of assets/scripts/menu.ts for Node tests. */

export const ROOT_CATEGORIES = [
  { name: "BtnCatShop", key: "menu.shop", category: "shop" },
  { name: "BtnCatTrade", key: "menu.trade", category: "trade" },
  { name: "BtnCatProduce", key: "menu.produce", category: "produce" },
  { name: "BtnCatFinance", key: "menu.finance", category: "finance" },
  { name: "BtnCatGuild", key: "menu.guild", category: "guild" },
  { name: "BtnCatWorld", key: "menu.world", category: "world" },
];

export const CATEGORY_ACTIONS = {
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