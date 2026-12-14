import { _decorator, Button, Canvas, Color, Component, EditBox, Graphics, Label, Layers, Mask, Node, screen, ScrollView, sys, UITransform, Vec2, view } from "cc";
import { createApi, resolveApiBaseUrl, type Category, type LivingAction, type MarketChart, type PortfolioTrade, type Quote, type Side, type Order, type TradePage } from "./api.ts";
import { MarketScreen } from "./market-screen.ts";
import { createMarketStream } from "./market-stream.ts";
import { dailyCards, homeProduction, homeQuality, housingCards, inventoryStrip, itemGlyph, livingLayout, livingName, maxNewBatches, pricedLivingAction, queuePanel, recipeCatalog, sizedWorkAction, usedAssetCards, workButtonLabel, workCountdown, type LivingCard, type RecipeCardModel, type RecipeFilter } from "./living.ts";
import { GameNavigation, dailyCandleChange, dailyCandleSelection, dailyChart, depthRows, errorMessage, estimateHolding, formatAverageCost, formatGameHour, formatHourOfDay, formatMoney, formatSignedMoney, formatSignedPercent, formatTurnoverScale, formatWorldClock, intradayChart, isThemeName, marketCategories, nextTheme, orderStatusName, percentScale, phaseName, quoteFor, sideName, themes, turnoverLabels, type ChartTab, type ThemeName } from "./view.ts";

const { ccclass, property } = _decorator;
const livingTabs = ["采集", "制造", "生活", "二手", "住房"] as const;
type LivingTab = typeof livingTabs[number];
const W = 390;
const H = 780;
const NAV_H = 68;
const hex = (value: string) => new Color(
  parseInt(value.slice(1, 3), 16), parseInt(value.slice(3, 5), 16), parseInt(value.slice(5, 7), 16),
);
let ink = new Color(56, 40, 32);
let muted = new Color(148, 124, 109);
let accent = new Color(157, 46, 22);
let workActive = new Color(179, 77, 44);
let pale = new Color(250, 231, 217);
let cream = new Color(255, 244, 233);
let paper = new Color(255, 253, 249);
let white = new Color(255, 255, 255);
let onAccent = new Color(255, 248, 242);
let bright = new Color(255, 255, 255);
let balance = new Color(104, 31, 22);
let header = new Color(104, 31, 22);
let headerSoft = new Color(242, 214, 197);
let line = new Color(240, 223, 210);
let track = new Color(241, 231, 222);
let inputBorder = new Color(156, 96, 75);
let warning = new Color(146, 30, 36);
let warningBg = new Color(146, 30, 36);
let positive = new Color(39, 99, 66);
let green = new Color(85, 124, 88);
let heroFrom = new Color(248, 217, 197);
let heroMid = new Color(255, 230, 214);
let heroTo = new Color(246, 212, 189);
let candleColor = { up: new Color(166, 43, 38), down: positive, flat: muted };
let turnoverColor = { buy: candleColor.up, sell: candleColor.down, auction: new Color(121, 116, 111) };
function applyTheme(name: ThemeName) {
  const t = themes[name];
  ink = hex(t.ink);
  muted = hex(t.muted);
  accent = hex(t.accent);
  onAccent = hex(t.onAccent);
  bright = hex(t.bright);
  balance = hex(t.balance);
  workActive = hex(t.workActive);
  pale = hex(t.tile);
  cream = hex(t.pageBg);
  paper = hex(t.panelBg);
  white = hex(t.panelAlt);
  header = hex(t.header);
  headerSoft = hex(t.headerSoft);
  line = hex(t.line);
  track = hex(t.track);
  inputBorder = hex(t.inputBorder);
  warning = hex(t.warning);
  warningBg = hex(t.warningBg);
  positive = hex(t.positive);
  green = hex(t.green);
  heroFrom = hex(t.heroFrom);
  heroMid = hex(t.heroMid);
  heroTo = hex(t.heroTo);
  candleColor = { up: hex(t.candleUp), down: positive, flat: muted };
  turnoverColor = { buy: candleColor.up, sell: candleColor.down, auction: hex(t.auction) };
}
const money = (fen: number | null | undefined) => fen == null ? "—" : formatMoney(fen);
const pnlColor = (value: number | null) => value == null || value === 0 ? muted : value > 0 ? positive : warning;

@ccclass("PlayScreen")
export class PlayScreen extends Component {
  // Docker Web hosting overrides this without changing the saved scene.
  @property apiBaseUrl = "";

  private screen!: MarketScreen;
  private canvas?: Canvas;
  private root!: Node;
  private signedIn = false;
  private livingTab: LivingTab = "采集";
  private livingFilter: RecipeFilter = "all";
  private themeName: ThemeName = "orange";
  private navigation = new GameNavigation();
  private portfolioSaleCategory: Category = "grain";
  private depthCategory: Category = "grain";
  private chartTab: ChartTab = "daily";
  private orderInputs?: { price: EditBox; quantity: EditBox };
  private priceDraft = "";
  private quantityDraft = "";
  private updateUi: () => void = () => {};
  private countdownRefreshDeadline?: number;

  private shownOrder: Order | null = null;
  private sheet: { card: RecipeCardModel; batches: number } | null = null;
  private queueOverlay = false;

  start() {
    for (let node: Node | null = this.node; node; node = node.parent) {
      const canvas = node.getComponent(Canvas);
      if (canvas) {
        this.canvas = canvas;
        break;
      }
    }
    if (!this.canvas) {
      console.error("[PlayScreen] Attach this component to a Canvas or one of its descendants.");
      return;
    }

    const apiBaseUrl = resolveApiBaseUrl(this.apiBaseUrl);

    this.screen = new MarketScreen(createApi(apiBaseUrl), {
      getItem: (key) => sys.localStorage.getItem(key),
      setItem: (key, value) => sys.localStorage.setItem(key, value),
      removeItem: (key) => sys.localStorage.removeItem(key),
    }, apiBaseUrl, () => {
      if (!this.isValid || !this.root?.isValid) return;
      if (this.signedIn !== !!this.screen.account) {
        this.build();
        if (this.screen.account && (this.navigation.page === "home" || this.navigation.page === "living"))
          void this.screen.refreshLiving();
      } else this.updateUi();
    }, createMarketStream(apiBaseUrl));
    const savedTheme = sys.localStorage.getItem("marketera-theme");
    if (isThemeName(savedTheme)) this.themeName = savedTheme;
    this.build();
    view.on("canvas-resize", this.fit, this);
    view.on("design-resolution-changed", this.fit, this);
    void this.screen.start();
    this.schedule(this.poll, 15);
    this.schedule(this.updateCountdown, 1);
  }

  onDestroy() {
    view.off("canvas-resize", this.fit, this);
    view.off("design-resolution-changed", this.fit, this);
    this.unschedule(this.poll);
    this.unschedule(this.updateCountdown);
    this.screen?.dispose();
    if (this.root?.isValid) this.root.destroy();
  }

  private poll() {
    void this.screen.poll();
    const page = this.navigation.page;
    if ((page === "living" || page === "home") && this.screen.account && this.screen.livingError !== "living_unavailable")
      void this.screen.refreshLiving();
  }

  private updateCountdown() {
    if (!this.root?.isValid) return;
    this.updateUi();
    const page = this.navigation.page;
    if ((page !== "living" && page !== "home") || !this.screen.account) return;
    const deadline = this.screen.living?.workDeadline;
    if (deadline !== undefined && deadline <= Date.now() && deadline !== this.countdownRefreshDeadline &&
        !this.screen.livingLoading && !this.screen.livingBusy && !this.screen.livingError) {
      this.countdownRefreshDeadline = deadline;
      void this.screen.refreshLiving();
    }
  }

  private itemName(item: Category) {
    return livingName(this.screen.living, item);
  }

  private scrollBox(name: string, x: number, y: number, w: number, h: number, horizontal = false) {
    const viewport = this.box(this.root, name, x, y, w, h);
    viewport.active = false;
    viewport.addComponent(Mask);
    const content = this.box(viewport, `${name} content`, 0, 0, w, h);
    const scroll = viewport.addComponent(ScrollView);
    scroll.horizontal = horizontal;
    scroll.vertical = !horizontal;
    scroll.elastic = false;
    scroll.content = content;
    viewport.active = true;
    return { content, setHeight: (height: number) => {
      h = height;
      viewport.getComponent(UITransform)!.setContentSize(w, h);
      viewport.setPosition(x + (w - W) / 2, (H - h) / 2 - y, 0);
    }, reset: (length: number) => {
      scroll.stopAutoScroll();
      for (const child of [...content.children]) {
        child.removeFromParent();
        child.destroy();
      }
      const width = horizontal ? Math.max(w, length) : w;
      const height = horizontal ? h : Math.max(h, length);
      content.getComponent(UITransform)!.setContentSize(width, height);
      content.setPosition((width - w) / 2, (h - height) / 2, 0);
      return scroll;
    } };
  }

  private fit() {
    if (!this.root?.isValid) return;
    const { width, height } = screen.windowSize;
    const units = view.getScaleY();
    if (width <= 0 || height <= 0 || units <= 0) return;
    // The screen-aligned Canvas camera measures its orthographic height in these units.
    const scale = Math.min(width / W, height / H) / units;
    this.root.setScale(scale, scale, 1);
  }

  // Coordinates use the top-left of the design surface (or the parent box).
  private box(parent: Node, name: string, x: number, y: number, w: number, h: number, color?: Color, radius = 8) {
    const size = parent.getComponent(UITransform)!.contentSize;
    const node = new Node(name);
    node.layer = Layers.Enum.UI_2D;
    node.addComponent(UITransform).setContentSize(w, h);
    node.setPosition(x + (w - size.width) / 2, (size.height - h) / 2 - y, 0);
    parent.addChild(node);
    if (color) {
      const g = node.addComponent(Graphics);
      g.fillColor = color;
      g.roundRect(-w / 2, -h / 2, w, h, radius);
      g.fill();
    }
    return node;
  }

  private panel(parent: Node, name: string, x: number, y: number, w: number, h: number, radius = 12) {
    const node = this.box(parent, name, x, y, w, h, paper, radius);
    const g = node.getComponent(Graphics)!;
    g.strokeColor = line;
    g.lineWidth = 1;
    g.roundRect(-w / 2 + 0.5, -h / 2 + 0.5, w - 1, h - 1, radius);
    g.stroke();
    return node;
  }

  private gradientBox(parent: Node, name: string, x: number, y: number, w: number, h: number, from: Color, to: Color, radius = 15, mid?: Color) {
    const node = this.box(parent, name, x, y, w, h);
    const g = node.addComponent(Graphics);
    const strips = 26;
    for (let i = 0; i < strips; i++) {
      const left = (w * i) / strips;
      const sw = w / strips + 1;
      const t = (i + 0.5) / strips;
      const stops = mid && t > 0.68 ? [mid, to, (t - 0.68) / 0.32] as const : mid ? [from, mid, t / 0.68] as const : [from, to, t] as const;
      const [start, end, k] = stops;
      const blend = (a: number, b: number) => Math.round(a + (b - a) * k);
      g.fillColor = new Color(blend(start.r, end.r), blend(start.g, end.g), blend(start.b, end.b));
      const curve = (d: number) => d >= radius ? 0 : radius - Math.sqrt(radius * radius - (radius - d) * (radius - d));
      const inset = Math.max(curve(left), curve(w - left - sw));
      g.rect(-w / 2 + left, -h / 2 + inset, sw, h - inset * 2);
      g.fill();
    }
    return node;
  }

  private tile(parent: Node, glyph: string, x: number, y: number, size: number, bg: Color, fg: Color, fontSize = 13, radius = 8) {
    const node = this.box(parent, `Icon ${glyph}`, x, y, size, size, bg, radius);
    const label = this.label(node, glyph, 0, 0, size, size, fontSize, fg);
    label.horizontalAlign = Label.HorizontalAlign.CENTER;
    return node;
  }

  private progress(parent: Node, x: number, y: number, w: number, h: number, ratio: number) {
    const node = this.box(parent, "Progress", x, y, w, h);
    const g = node.addComponent(Graphics);
    g.fillColor = track;
    g.roundRect(-w / 2, -h / 2, w, h, h / 2);
    g.fill();
    const fill = Math.max(0, Math.min(w, w * ratio));
    if (fill > 0) {
      g.fillColor = workActive;
      g.roundRect(-w / 2, -h / 2, fill, h, h / 2);
      g.fill();
    }
    return node;
  }

  private label(parent: Node, text: string, x: number, y: number, w: number, h: number, size = 15, color = ink) {
    const label = this.box(parent, "Label", x, y, w, h).addComponent(Label);
    label.string = text;
    // Layout coordinates follow the compact prototype; the text bump keeps it readable on phones.
    label.fontSize = size + 3;
    label.lineHeight = size + 5;
    label.color = color;
    label.overflow = Label.Overflow.CLAMP;
    label.horizontalAlign = Label.HorizontalAlign.LEFT;
    label.verticalAlign = Label.VerticalAlign.CENTER;
    label.enableWrapText = false;
    return label;
  }

  private button(text: string, x: number, y: number, w: number, h: number, action: () => void, primary = false, parent = this.root) {
    const node = this.box(parent, text, x, y, w, h, primary ? accent : paper, primary ? 9 : 9);
    if (!primary) {
      const g = node.getComponent(Graphics)!;
      g.strokeColor = line;
      g.lineWidth = 1;
      g.roundRect(-w / 2 + 0.5, -h / 2 + 0.5, w - 1, h - 1, 9);
      g.stroke();
    }
    const label = this.label(node, text, 2, 0, w - 4, h, 15, primary ? onAccent : accent);
    label.horizontalAlign = Label.HorizontalAlign.CENTER;
    const button = node.addComponent(Button);
    button.target = node;
    button.transition = Button.Transition.SCALE;
    button.zoomScale = 0.96;
    node.on(Button.EventType.CLICK, action, this);
    return { button, label };
  }

  private input(placeholder: string, x: number, y: number, w: number, mode: EditBox["inputMode"], secret = false) {
    const h = 44;
    const node = this.box(this.root, placeholder, x, y, w, h, white);
    const outline = node.getComponent(Graphics)!;
    outline.strokeColor = inputBorder;
    outline.lineWidth = 1.5;
    outline.roundRect(1 - w / 2, 1 - h / 2, w - 2, h - 2, 7);
    outline.stroke();
    const edit = node.addComponent(EditBox);
    edit.inputMode = mode;
    edit.maxLength = -1;
    if (secret) edit.inputFlag = EditBox.InputFlag.PASSWORD;
    edit.textLabel = this.label(node, "", 10, 0, w - 20, h, 16);
    edit.placeholderLabel = this.label(node, placeholder, 10, 0, w - 20, h, 16, muted);
    edit.placeholder = placeholder;
    return edit;
  }

  private openPortfolio() {
    if (!this.navigation.openPortfolio(!!this.screen.account)) return;
    this.build();
    void this.screen.refreshAccountData();
    void this.screen.refreshTradeHistory();
  }

  private openPortfolioSale(category: Category) {
    if (this.screen.orderBusy || (this.screen.portfolioSellAvailable(category) ?? 0) <= 0
      || !this.navigation.openPortfolioSale(!!this.screen.account)) return;
    this.portfolioSaleCategory = category;
    this.screen.editOrder();
    this.build();
  }

  private build() {
    applyTheme(this.themeName);
    if (!this.screen.account || !this.signedIn) {
      this.priceDraft = this.quantityDraft = "";
      this.shownOrder = null;
    } else if (this.orderInputs) {
      this.priceDraft = this.orderInputs.price.string;
      this.quantityDraft = this.orderInputs.quantity.string;
    }
    this.orderInputs = undefined;
    this.root?.removeFromParent();
    this.root?.destroy();

    this.signedIn = !!this.screen.account;
    this.navigation.syncAccount(this.signedIn);
    const { page } = this.navigation;
    const host = this.canvas!.node;
    const { width, height } = host.getComponent(UITransform)!;
    this.root = this.box(host, "MarketEra", (width - W) / 2, (height - H) / 2, W, H, cream);
    this.fit();
    this.box(this.root, "Header", 0, 0, W, 76, header);
    const title = page === "home" ? "MarketEra" : page === "market" ? "交易市场" : page === "depth" ? "五档盘口"
      : page === "commodity" ? `${this.itemName(this.screen.category)}详情` : page === "orders" ? "活动订单"
      : page === "living" ? "经营" : page === "portfolioSale" ? `卖出${this.itemName(this.portfolioSaleCategory)}` : "我的持仓";
    this.label(this.root, title, 16, 7, 172, 34, 22, bright).isBold = true;
    const clock = this.label(this.root, "", 16, 43, 220, 24, 11, headerSoft);
    clock.overflow = Label.Overflow.SHRINK;
    let backButton: Button | undefined;
    const rootPage = page === "home" || page === "market" || page === "living";
    if (page !== "home") {
      const back = this.navigation.backPage;
      const backLabel = rootPage ? "首页" : back === "commodity" ? "返回商品" : back === "market" ? "返回市场" : back === "portfolio" ? "返回持仓" : "返回首页";
      backButton = this.button(backLabel, 176, 16, 88, 32, () => {
        if (page === "portfolioSale" && this.screen.orderBusy) return;
        if (page === "commodity" || page === "portfolioSale") this.screen.editOrder();
        if (rootPage) this.navigation.goHome();
        else this.navigation.back();
        this.build();
      }).button;
    }
    this.button("主题", 268, 16, 44, 32, () => {
      this.themeName = nextTheme(this.themeName);
      sys.localStorage.setItem("marketera-theme", this.themeName);
      this.build();
    });
    this.button("刷新", 316, 16, 58, 32, () => {
      void this.screen.refresh(true);
      if (page === "portfolio") void this.screen.refreshTradeHistory();
      if (page === "living" || page === "home") void this.screen.refreshLiving();
    });

    const updates = page === "home" ? this.buildHome()
      : page === "portfolio" ? [this.buildPortfolioDetail(), this.buildTradeHistory()]
      : page === "portfolioSale" ? this.buildPortfolioSale(this.portfolioSaleCategory)
      : page === "living" ? [this.buildLiving()] : page === "orders" ? [this.buildOrders()]
      : page === "depth" ? [this.buildDepth()] : page === "commodity" ? this.buildCommodity() : this.buildMarket();
    if (rootPage) updates.push(this.buildBottomNav());
    if (page === "living") updates.push(this.buildLivingModals());
    this.updateUi = () => {
      const { market, marketError } = this.screen;
      clock.string = market ? `${formatWorldClock(market.hour, market.serverTime, Date.now())}${marketError ? " · 更新失败" : ""}`
        : marketError ? "行情加载失败 · 可刷新" : "正在加载行情…";
      if (page === "portfolioSale" && backButton) backButton.interactable = !this.screen.orderBusy;
      for (const update of updates) update();
    };
    this.updateUi();
  }

  private buildBottomNav() {
    const nav = this.box(this.root, "Bottom nav", 0, H - NAV_H, W, NAV_H, paper);
    const edge = nav.getComponent(Graphics)!;
    edge.strokeColor = line;
    edge.lineWidth = 1;
    edge.moveTo(-W / 2, NAV_H / 2 - 1);
    edge.lineTo(W / 2, NAV_H / 2 - 1);
    edge.stroke();
    const { page } = this.navigation;
    const active = page === "home" ? "home" : page === "market" ? "market" : this.livingTab === "生活" ? "life" : "living";
    const items = [
      { key: "home", glyph: "⌂", label: "首页" },
      { key: "living", glyph: "⚒", label: "经营" },
      { key: "market", glyph: "↗", label: "市场" },
      { key: "life", glyph: "♡", label: "生活" },
    ] as const;
    for (const [i, item] of items.entries()) {
      const cell = this.box(nav, `Nav ${item.label}`, 6 + i * 95, 4, 93, 60);
      this.tile(cell, item.glyph, 31, 6, 31, item.key === active ? pale : cream, item.key === active ? accent : muted, 15, 8);
      const label = this.label(cell, item.label, 0, 38, 93, 20, 10, item.key === active ? accent : muted);
      label.horizontalAlign = Label.HorizontalAlign.CENTER;
      label.isBold = item.key === active;
      const button = cell.addComponent(Button);
      button.target = cell;
      button.transition = Button.Transition.SCALE;
      button.zoomScale = 0.96;
      button.interactable = item.key === "home" || item.key === "market" || this.signedIn;
      cell.on(Button.EventType.CLICK, () => {
        if (item.key === "home") { this.navigation.goHome(); this.build(); }
        else if (item.key === "market") { this.navigation.openMarket(); this.build(); }
        else if (item.key === "living") this.openLiving("采集");
        else this.openLiving("生活");
      }, this);
    }
    return () => {};
  }

  private buildHome() {
    const updates: (() => void)[] = [];
    if (!this.signedIn) {
      const strip = this.panel(this.root, "Guest strip", 12, 86, 366, 66, 13);
      this.tile(strip, "游", 11, 14, 38, pale, accent, 16, 12);
      this.label(strip, "欢迎来到 MarketEra", 59, 10, 280, 24, 13, ink).isBold = true;
      this.label(strip, "登录或创建账号后同步资产与经营进度", 59, 34, 290, 20, 10, muted);
    } else {
      const strip = this.panel(this.root, "Account strip", 12, 86, 366, 66, 13);
      const name = this.label(strip, "", 59, 8, 150, 22, 11, ink);
      name.isBold = true;
      const pill = this.box(strip, "Level pill", 207, 10, 56, 17, pale, 6);
      const pillText = this.label(pill, "", 0, 0, 56, 17, 8, accent);
      pillText.horizontalAlign = Label.HorizontalAlign.CENTER;
      this.label(strip, "可用", 59, 32, 30, 24, 10, muted);
      const cash = this.label(strip, "", 88, 28, 150, 30, 20, balance);
      cash.isBold = true;
      this.label(strip, "G", 238, 36, 18, 18, 9, muted);
      const divider = this.box(strip, "Divider", 262, 14, 1, 38, line);
      divider.getComponent(Graphics)!.fill();
      this.label(strip, "总资产估值", 272, 8, 92, 16, 8, muted);
      const assets = this.label(strip, "", 272, 22, 92, 20, 11, ink);
      assets.isBold = true;
      const logout = this.label(strip, "退出登录", 272, 42, 92, 16, 9, muted);
      this.tile(strip, this.screen.account?.username.slice(0, 1).toUpperCase() || "A", 11, 14, 38, pale, accent, 16, 12);
      logout.node.on(Button.EventType.CLICK, () => this.screen.signOut(), this);
      this.addTap(logout.node);
      updates.push(() => {
        const { account, portfolio, living } = this.screen;
        name.string = account?.username ?? "";
        const estimate = portfolio?.holdings.reduce((sum, holding) => sum + estimateHolding(holding, this.screen.marketError ? null : this.screen.market).marketValue, portfolio.cash);
        assets.string = money(estimate);
        cash.string = money(portfolio?.availableCash);
        const status = living?.status;
        const level = status ? Number(status.socialStatus) : undefined;
        pillText.string = Number.isFinite(level) ? `地位 ${level}` : "—";
      });
    }

    const hero = this.gradientBox(this.root, "Market hero", 12, 162, 366, 150, heroFrom, heroTo, 15, heroMid);
    const dot = this.box(hero, "Eyebrow dot", 12, 14, 5, 5, accent);
    const dotG = dot.getComponent(Graphics)!;
    dotG.circle(0, 0, 2.5);
    dotG.fill();
    this.label(hero, "游戏首页 · MARKET", 23, 6, 190, 20, 8, muted).isBold = true;
    this.label(hero, "交易市场", 12, 26, 200, 34, 22, ink).isBold = true;
    this.label(hero, "实时行情 · 日 K 线 · 分时与五档盘口", 12, 62, 230, 18, 9, muted);
    const mark = this.box(hero, "Market mark", 274, 18, 76, 52).addComponent(Graphics);
    mark.strokeColor = accent;
    mark.lineWidth = 3;
    mark.moveTo(-30, -12);
    mark.lineTo(-12, 4);
    mark.lineTo(2, -4);
    mark.lineTo(28, 18);
    mark.stroke();
    const phase = this.label(hero, "", 238, 6, 100, 16, 8, accent);
    phase.horizontalAlign = Label.HorizontalAlign.RIGHT;
    phase.isBold = true;
    this.button(this.signedIn ? "进入交易市场 →" : "浏览交易市场 →", 12, 100, 342, 40, () => {
      this.navigation.openMarket();
      this.build();
    }, true, hero);

    if (!this.signedIn) {
      return [() => { phase.string = this.screen.market ? phaseName[this.screen.market.phase] : "休市中"; }, this.buildSignIn(376)];
    }

    const shortcuts = [
      { glyph: "▤", label: "我的持仓", action: () => this.openPortfolio() },
      { glyph: "⇄", label: "活动订单", action: () => {
        if (!this.navigation.openOrders(!!this.screen.account)) return;
        this.build();
        void this.screen.refreshAccountData();
      } },
      { glyph: "♡", label: "生活档案", action: () => this.openLiving("生活") },
    ];
    shortcuts.forEach(({ glyph, label: text, action }, i) => {
      const cell = this.panel(this.root, text, 12 + i * 124, 322, 117, 44, 10);
      this.tile(cell, glyph, 8, 10, 24, pale, accent, 12, 7);
      this.label(cell, text, 38, 0, 60, 44, 10, ink).isBold = true;
      const chevron = this.label(cell, "›", 94, 0, 18, 44, 15, muted);
      chevron.horizontalAlign = Label.HorizontalAlign.CENTER;
      this.addTap(cell, action);
    });

    const production = this.panel(this.root, "Home production", 12, 376, 366, 118, 12);
    this.tile(production, "⚒", 10, 10, 20, pale, accent, 11, 6);
    this.label(production, "生产动态", 36, 6, 72, 24, 11, ink).isBold = true;
    const live = this.label(production, "", 108, 6, 80, 24, 9, green);
    const center = this.label(production, "生产中心 ›", 268, 6, 88, 24, 9, accent);
    center.horizontalAlign = Label.HorizontalAlign.RIGHT;
    this.addTap(center.node, () => this.openLiving("采集"));
    const jobGlyph = this.tile(production, "•", 10, 38, 33, track, ink, 16, 9);
    const jobName = this.label(production, "", 51, 34, 170, 22, 10, ink);
    jobName.isBold = true;
    const jobBatch = this.label(production, "", 221, 34, 62, 22, 9, muted);
    jobBatch.horizontalAlign = Label.HorizontalAlign.RIGHT;
    const jobProgress = this.progress(production, 51, 58, 232, 5, 0);
    const jobFinish = this.label(production, "", 51, 66, 150, 18, 8, muted);
    const jobRemaining = this.label(production, "", 201, 66, 82, 18, 8, muted);
    jobRemaining.horizontalAlign = Label.HorizontalAlign.RIGHT;
    const queueLine = this.box(production, "Queue line", 10, 90, 346, 1, line);
    queueLine.getComponent(Graphics)!.fill();
    this.label(production, "生产队列", 10, 92, 52, 18, 8, muted);
    const queueValue = this.label(production, "", 62, 92, 52, 18, 9, ink);
    queueValue.isBold = true;
    const dots = Array.from({ length: 5 }, (_, i) => this.box(production, "Dot", 122 + i * 11, 97, 6, 6, track, 3));
    const queueState = this.label(production, "", 246, 92, 110, 18, 8, muted);
    queueState.horizontalAlign = Label.HorizontalAlign.RIGHT;

    const quality = this.panel(this.root, "Lifestyle panel", 12, 504, 366, 96, 12);
    this.tile(quality, "✦", 10, 8, 20, pale, accent, 11, 6);
    this.label(quality, "生活品质", 36, 4, 72, 24, 11, ink).isBold = true;
    const tag = this.box(quality, "Quality tag", 108, 8, 62, 18, track, 6);
    const tagText = this.label(tag, "", 0, 0, 62, 18, 8, accent);
    tagText.horizontalAlign = Label.HorizontalAlign.CENTER;
    const viewLife = this.label(quality, "查看 ›", 288, 4, 68, 24, 9, accent);
    viewLife.horizontalAlign = Label.HorizontalAlign.RIGHT;
    this.addTap(viewLife.node, () => this.openLiving("生活"));
    const metricLabels = ["居住", "饮食", "专业"];
    const metricGlyphs = ["⌂", "🥣", "✦"];
    const metricValues = metricLabels.map((label, i) => {
      this.tile(quality, metricGlyphs[i], 10 + i * 118, 38, 26, track, ink, 12, 8);
      this.label(quality, label, 42 + i * 118, 32, 70, 20, 9, ink).isBold = true;
      return this.label(quality, "—", 42 + i * 118, 50, 76, 18, 8, muted);
    });

    updates.push(() => { phase.string = this.screen.market ? phaseName[this.screen.market.phase] : "休市中"; });
    updates.push(() => {
      const model = this.screen.living ? homeProduction(this.screen.living, Date.now()) : undefined;
      const error = this.screen.livingError;
      live.string = model ? `● ${model.stateLabel}` : error ? "经营数据不可用" : "正在加载…";
      live.color = model && model.stateLabel === "队列运行中" ? green : muted;
      jobGlyph.getComponentInChildren(Label)!.string = model?.item ? itemGlyph(undefined, model.item) : "•";
      jobName.string = model?.jobName ?? (error ? errorMessage(error) : "正在加载生产动态…");
      jobBatch.string = model?.batchLabel ?? "";
      jobFinish.string = model?.finishText ?? "";
      jobRemaining.string = model?.remainingText ?? "";
      queueValue.string = model?.waitingLabel ?? "—";
      queueState.string = model?.stateLabel ?? "";
      const bar = jobProgress.getComponent(Graphics)!;
      bar.clear();
      bar.fillColor = track;
      bar.roundRect(-116, -2.5, 232, 5, 2.5);
      bar.fill();
      const fill = 232 * Math.max(0, Math.min(1, model?.progress ?? 0));
      if (fill > 0) {
        bar.fillColor = workActive;
        bar.roundRect(-116, -2.5, fill, 5, 2.5);
        bar.fill();
      }
      const count = model?.pendingCount ?? 0;
      dots.forEach((dotNode, i) => {
        const g = dotNode.getComponent(Graphics)!;
        g.clear();
        g.fillColor = i < Math.min(count, 5) ? workActive : track;
        g.roundRect(-3, -3, 6, 6, 3);
        g.fill();
      });
    });
    updates.push(() => {
      const model = homeQuality(this.screen.living);
      tagText.string = model.tag;
      model.metrics.forEach(({ value }, i) => { metricValues[i].string = value; });
    });
    return updates;
  }

  private addTap(node: Node, action?: () => void) {
    const button = node.addComponent(Button);
    button.target = node;
    button.transition = Button.Transition.SCALE;
    button.zoomScale = 0.96;
    if (action) node.on(Button.EventType.CLICK, action, this);
  }

  private openLiving(tab: LivingTab) {
    if (this.navigation.page === "living") {
      this.livingTab = tab;
      this.build();
      return;
    }
    if (!this.navigation.openLiving(!!this.screen.account)) return;
    this.livingTab = tab;
    this.build();
    void this.screen.refreshLiving();
  }

  private buildLiving() {
    const tab = this.livingTab;
    const summary = this.panel(this.root, "Production summary", 12, 86, 366, 54, 11);
    const summaryCells: Label[] = [];
    [["⚒", "生产队列"], ["◷", "任务完成"], ["◉", "可用金币"]].forEach(([glyph, label], i) => {
      const x = 10 + i * 118;
      this.tile(summary, glyph, x, 14, 25, i === 1 ? track : pale, i === 2 ? accent : accent, 12, 8);
      this.label(summary, label, x + 31, 8, 84, 16, 8, muted).overflow = Label.Overflow.SHRINK;
      const value = this.label(summary, "—", x + 31, 24, 84, 20, 11, ink);
      value.isBold = true;
      value.overflow = Label.Overflow.SHRINK;
      summaryCells.push(value);
      if (i < 2) {
        const divider = this.box(summary, "Divider", x + 112, 13, 1, 28, line);
        divider.getComponent(Graphics)!.fill();
      }
    });

    const tabGlyphs = ["🌿", "🛠", "🍲", "♻", "⌂"];
    livingTabs.forEach((entry, i) => {
      const active = entry === tab;
      const cell = this.box(this.root, `Tab ${entry}`, 12 + i * 74, 147, 68, 40, active ? accent : pale, 9);
      this.label(cell, tabGlyphs[i], 6, 0, 22, 40, 13, active ? onAccent : accent).horizontalAlign = Label.HorizontalAlign.CENTER;
      const text = this.label(cell, entry, 24, 0, 42, 40, 11, active ? onAccent : accent);
      text.isBold = active;
      const button = cell.addComponent(Button);
      button.target = cell;
      button.transition = Button.Transition.SCALE;
      button.zoomScale = 0.96;
      button.interactable = entry !== tab;
      cell.on(Button.EventType.CLICK, () => {
        this.livingTab = entry;
        this.sheet = null;
        this.build();
      }, this);
    });

    const queueStrip = this.panel(this.root, "Queue strip", 12, 194, 366, 56, 12);
    this.tile(queueStrip, "◷", 10, 15, 27, track, accent, 13, 8);
    this.label(queueStrip, "当前任务", 45, 5, 80, 20, 9, ink).isBold = true;
    const taskLabel = this.label(queueStrip, "", 45, 23, 205, 26, 8, muted);
    taskLabel.overflow = Label.Overflow.SHRINK;
    const queueProgress = this.progress(queueStrip, 258, 20, 58, 4, 0);
    const queuePercent = this.label(queueStrip, "", 258, 26, 58, 16, 8, muted);
    queuePercent.horizontalAlign = Label.HorizontalAlign.RIGHT;
    const queueMore = this.box(queueStrip, "Queue more", 330, 16, 26, 24, track, 7);
    const moreText = this.label(queueMore, "•••", 0, 0, 26, 24, 8, muted);
    moreText.horizontalAlign = Label.HorizontalAlign.CENTER;
    this.addTap(queueMore, () => {
      this.queueOverlay = true;
      this.build();
    });

    const headings: Record<LivingTab, [string, string]> = {
      "采集": ["采集资源", "基础资源 · 每游戏小时产出"],
      "制造": ["制造配方", "原料投入 · 时间 · 工具"],
      "生活": ["生活与维护", "消耗品、装备与奢侈品"],
      "二手": ["二手流通", "闲置工具与衣物重新进入市场"],
      "住房": ["住房经营", "建造、买卖与租赁房源"],
    };
    this.label(this.root, headings[tab][0], 12, 253, 160, 22, 13, ink).isBold = true;
    this.label(this.root, headings[tab][1], 12, 272, 200, 16, 8, muted);
    const filters: { key: RecipeFilter; label: string }[] = [
      { key: "all", label: "全部" }, { key: "food", label: "食品" }, { key: "tool", label: "工具" }, { key: "clothing", label: "服饰" },
    ];
    if (tab === "制造") {
      filters.forEach(({ key, label }, i) => {
        const active = key === this.livingFilter;
        const pill = this.box(this.root, `Filter ${label}`, 210 + i * 40, 257, 36, 20, active ? accent : track, 6);
        const text = this.label(pill, label, 0, 0, 36, 20, 8, active ? onAccent : accent);
        text.horizontalAlign = Label.HorizontalAlign.CENTER;
        this.addTap(pill, () => {
          this.livingFilter = key;
          this.build();
        });
      });
    }

    const initial = livingLayout(H, false, false);
    const list = this.scrollBox("Living cards", 12, initial.listTop, 366, initial.listHeight);
    const workTab = tab === "采集" || tab === "制造";
    const needsTradeReview = tab === "住房" || tab === "二手";
    const price = needsTradeReview ? this.input("设置挂牌价 (金币)", 24, 716, 342, EditBox.InputMode.DECIMAL) : undefined;
    let feedback = "";
    let review: { action: LivingAction; description: string } | undefined;
    const reviewLabel = this.label(this.root, "", 24, 620, 167, 48, 12, ink);
    reviewLabel.enableWrapText = true;
    const confirm = this.button("确认", 198, 622, 82, 44, () => {
      if (!review || !ready() || !reviewAvailable()) return;
      const { action } = review;
      review = undefined;
      void this.screen.performLiving(action);
    }, true);
    const cancel = this.button("取消", 286, 622, 80, 44, () => {
      review = undefined;
      this.updateUi();
    });
    price?.node.on(EditBox.EventType.TEXT_CHANGED, () => {
      feedback = "";
      review = undefined;
      this.updateUi();
    }, this);
    const ready = () => !!this.screen.living && !this.screen.livingLoading && !this.screen.livingBusy && !this.screen.livingError;
    let rendered = "";
    let currentView = this.screen.living;
    let scroll: ScrollView | undefined;
    let buttons: { button: Button; unavailable: boolean }[] = [];
    let workingLabels: Label[] = [];
    type ListCard = LivingCard;
    const cardHeight = (card: ListCard) => 40 + card.lines.length * 22 + (card.buttons?.length ? 49 : 0);
    const cardsFor = (): ListCard[] => !this.screen.living ? [] : tab === "住房" ? housingCards(this.screen.living)
      : tab === "二手" ? usedAssetCards(this.screen.living) : tab === "生活" ? dailyCards(this.screen.living) : [];
    let cards = cardsFor();
    const reviewAvailable = () => review?.action.action !== "use-luxury" || cards.some(({ buttons: entries }) =>
      entries?.some(({ action, unavailable }) => action.action === "use-luxury" && action.item === review?.action.item && !unavailable));

    const inventory = this.panel(this.root, "Inventory strip", 12, 680, 366, 62, 12);
    this.label(inventory, "常用库存", 10, 4, 90, 18, 9, ink).isBold = true;
    const inventoryAll = this.label(inventory, "全部 ›", 296, 4, 60, 18, 9, accent);
    inventoryAll.horizontalAlign = Label.HorizontalAlign.RIGHT;
    this.addTap(inventoryAll.node, () => {
      feedback = "上下滑动查看更多库存";
      this.updateUi();
    });
    const inventoryRow = this.box(inventory, "Inventory icons", 10, 23, 346, 36);
    const status = this.label(this.root, "", 16, 748, 358, 20, 10, muted);
    status.overflow = Label.Overflow.SHRINK;
    let inventoryKey = "";

    return () => {
      const { living, livingLoading, livingBusy, livingError, livingActionError, livingActionDone } = this.screen;
      const panel = living ? queuePanel(living, Date.now()) : undefined;
      summaryCells[0].string = panel?.waitingLabel ?? "—";
      summaryCells[1].string = living ? workCountdown(living, Date.now()) : "—";
      summaryCells[2].string = `${money(living?.availableCash)} G`;
      taskLabel.string = panel?.taskLabel ?? (livingError ? errorMessage(livingError) : livingLoading ? "正在更新经营数据…" : "暂无生产任务");
      queuePercent.string = panel?.percentText ?? "—";
      const bar = queueProgress.getComponent(Graphics)!;
      bar.clear();
      bar.fillColor = track;
      bar.roundRect(-29, -2, 58, 4, 2);
      bar.fill();
      const fill = 58 * Math.max(0, Math.min(1, panel?.progress ?? 0));
      if (fill > 0) {
        bar.fillColor = workActive;
        bar.roundRect(-29, -2, fill, 4, 2);
        bar.fill();
      }
      const stock = living ? inventoryStrip(living).slice(0, 7) : [];
      const stockKey = JSON.stringify(stock);
      if (stockKey !== inventoryKey) {
        inventoryKey = stockKey;
        for (const cell of [...inventoryRow.children]) {
          cell.removeFromParent();
          cell.destroy();
        }
        stock.forEach(({ glyph, name, count }, i) => {
          const slot = this.box(inventoryRow, name, i * 50, 0, 46, 36, cream, 7);
          const icon = this.label(slot, glyph, 0, 1, 46, 18, 11, ink);
          icon.horizontalAlign = Label.HorizontalAlign.CENTER;
          const number = this.label(slot, String(count), 0, 18, 46, 17, 8, ink);
          number.horizontalAlign = Label.HorizontalAlign.CENTER;
        });
      }
      status.color = feedback || livingActionError || livingError ? warning : muted;
      status.string = livingBusy ? "正在提交，请勿重复操作…" : feedback || (livingError ? errorMessage(livingError)
        : livingActionError ? errorMessage(livingActionError) : livingLoading ? "正在更新经营数据…"
          : livingActionDone ? "操作成功" : workTab ? "点按卡片安排批次 · 时间与结算以服务器为准" : "上下滑动查看更多 · 时间与结算以服务器为准");
      if (currentView !== living) {
        currentView = living;
        cards = cardsFor();
      }
      const showPrice = !!price && cards.some((card) => card.buttons?.some((entry) => entry.priceInput));
      const layout = livingLayout(H, showPrice, !!review);
      if (price) {
        price.node.active = showPrice;
        price.enabled = !livingBusy;
        if (layout.priceY !== undefined) price.node.setPosition(0, (H - 44) / 2 - layout.priceY, 0);
      }
      if (layout.reviewY !== undefined) {
        reviewLabel.node.setPosition(24 + (167 - W) / 2, (H - 48) / 2 - layout.reviewY, 0);
        confirm.button.node.setPosition(198 + (82 - W) / 2, (H - 44) / 2 - layout.reviewY - 2, 0);
        cancel.button.node.setPosition(286 + (80 - W) / 2, (H - 44) / 2 - layout.reviewY - 2, 0);
      }
      const workCatalog = workTab && living
        ? recipeCatalog(living, tab === "采集", tab === "制造" ? this.livingFilter : "all") : [];
      const contentHeight = workTab ? Math.ceil(workCatalog.length / 2) * 99
        : cards.reduce((sum, card) => sum + cardHeight(card) + 6, 0);
      const inventoryY = Math.min(initial.listTop + contentHeight + 8, 680);
      inventory.setPosition(0, (H - 62) / 2 - inventoryY, 0);
      const listHeight = inventoryY - 8 - initial.listTop;
      if (workTab) {
        const catalog = workCatalog;
        const key = JSON.stringify([catalog.map(({ item, sublabel, outputText, formulaText, costText, working }) =>
          [item, sublabel, outputText, formulaText, costText, working]), listHeight]);
        if (key !== rendered) {
          rendered = key;
          const offset = scroll?.getScrollOffset();
          const rows = Math.ceil(catalog.length / 2);
          list.setHeight(listHeight);
          scroll = list.reset(rows * 99);
          buttons = [];
          workingLabels = [];
          catalog.forEach((card, i) => {
            const x = (i % 2) * 186;
            const y = Math.floor(i / 2) * 99;
            const node = this.panel(list.content, card.name, x, y, 179, 92, 10);
            this.tile(node, card.glyph, 8, 7, 27, track, ink, 14, 8);
            const name = this.label(node, card.name, 41, 2, 104, 20, 11, ink);
            name.isBold = true;
            name.overflow = Label.Overflow.SHRINK;
            const sub = this.label(node, card.sublabel, 41, 20, 130, 16, 8, muted);
            sub.overflow = Label.Overflow.SHRINK;
            this.label(node, card.outputText, 8, 38, 163, 18, 11, ink).isBold = true;
            const formula = this.label(node, card.formulaText, 8, 55, 98, 15, 8, muted);
            formula.overflow = Label.Overflow.SHRINK;
            const cost = this.label(node, `成本 ${card.costText}`, 8, 70, 92, 18, 9, accent);
            const control = this.button(card.buttonLabel, 108, 62, 63, card.working ? 28 : 24, () => {
              if (!ready()) return;
              this.sheet = { card, batches: 1 };
              this.build();
            }, true, node);
            control.label.overflow = Label.Overflow.SHRINK;
            control.label.fontSize = card.working ? 11 : 14;
            control.label.lineHeight = card.working ? 13 : 16;
            if (card.working) {
              control.label.enableWrapText = true;
              control.button.node.getComponent(Graphics)!.fillColor = workActive;
              workingLabels.push(control.label);
            }
            buttons.push({ button: control.button, unavailable: false });
          });
          if (offset) scroll.scrollToOffset(new Vec2(0, Math.min(offset.y, scroll.getMaxScrollOffset().y)));
        }
        if (living) for (const label of workingLabels) label.string = workButtonLabel(living, Date.now());
      } else {
        const key = JSON.stringify([cards, listHeight]);
        if (key !== rendered) {
          rendered = key;
          const offset = scroll?.getScrollOffset();
          list.setHeight(listHeight);
          scroll = list.reset(cards.reduce((sum, card) => sum + cardHeight(card) + 6, 0));
          buttons = [];
          let y = 0;
          for (const card of cards) {
            const panel = this.panel(list.content, card.title, 0, y, 366, cardHeight(card), 10);
            this.label(panel, card.title, 12, 5, 342, 28, 15, ink).isBold = true;
            card.lines.forEach((line, i) => {
              this.label(panel, line, 12, 34 + i * 22, 342, 22, 12, muted).overflow = Label.Overflow.SHRINK;
            });
            card.buttons?.forEach(({ label, action, unavailable, priceInput, confirmation }, i) => {
              const control = this.button(label, 12 + 115 * i, 35 + 22 * card.lines.length, 107, 42, () => {
                if (!ready() || unavailable) return;
                feedback = "";
                const { action: name, ...fields } = action;
                const terms = priceInput ? pricedLivingAction(name, price?.string ?? "", fields) : action;
                if (!terms) {
                  review = undefined;
                  feedback = "请输入有效的金币金额（最多两位小数）。";
                } else if (needsTradeReview || confirmation) {
                  const priceLabel = terms.limitPrice == null ? "" : ` / ${name === "buy-used" ? "最高 " : ""}${money(terms.limitPrice)} 金币`;
                  review = { action: terms, description: `${label} ${card.title}${priceLabel}${confirmation ? `\n${confirmation}` : ""}` };
                } else void this.screen.performLiving(terms);
                this.updateUi();
              }, true, panel);
              control.label.overflow = Label.Overflow.SHRINK;
              buttons.push({ button: control.button, unavailable: unavailable === true });
            });
            y += cardHeight(card) + 6;
          }
          if (offset) scroll.scrollToOffset(new Vec2(0, Math.min(offset.y, scroll.getMaxScrollOffset().y)));
        }
      }
      for (const { button, unavailable } of buttons) button.interactable = ready() && !unavailable;
      const available = reviewAvailable();
      reviewLabel.string = available ? review?.description ?? "" : "当前无法使用，请核对加成和库存。";
      confirm.button.node.active = cancel.button.node.active = !!review;
      confirm.button.interactable = ready() && available;
    };
  }

  private buildLivingModals() {
    const updates: (() => void)[] = [];
    if (this.queueOverlay) updates.push(this.buildQueueOverlay());
    if (this.sheet) updates.push(this.buildWorkSheet());
    return () => { for (const update of updates) update(); };
  }

  private modalBackdrop(close: () => void) {
    const backdrop = this.box(this.root, "Backdrop", 0, 0, W, H, new Color(46, 24, 18, 110), 0);
    this.addTap(backdrop, close);
  }

  private buildQueueOverlay() {
    this.modalBackdrop(() => {
      this.queueOverlay = false;
      this.build();
    });
    this.panel(this.root, "Queue overlay", 12, 210, 366, 500, 14);
    this.label(this.root, "生产队列", 28, 222, 220, 30, 17, ink).isBold = true;
    const close = this.box(this.root, "Close", 336, 220, 30, 30, track, 15);
    const closeLabel = this.label(close, "×", 0, 0, 30, 30, 17, muted);
    closeLabel.horizontalAlign = Label.HorizontalAlign.CENTER;
    this.addTap(close, () => {
      this.queueOverlay = false;
      this.build();
    });
    const estimate = this.label(this.root, "", 28, 254, 334, 18, 9, muted);
    const list = this.scrollBox("Queue tasks", 28, 280, 334, 410);
    let rendered = "";
    return () => {
      const { living } = this.screen;
      const panel = living ? queuePanel(living, Date.now()) : undefined;
      estimate.string = panel?.estimateLabel ?? "";
      const key = JSON.stringify([panel?.tasks.map(({ name, batchLabel, current }) => [name, batchLabel, current]),
        panel?.failures.map(({ text }) => text)]);
      if (key === rendered) return;
      rendered = key;
      const tasks = panel?.tasks ?? [];
      const failures = panel?.failures ?? [];
      list.reset(tasks.length * 58 + (failures.length ? failures.length * 46 + 46 : 0));
      tasks.forEach(({ name, batchLabel, current, action }, i) => {
        const row = this.panel(list.content, name, 0, i * 58, 334, 52, 9);
        const title = this.label(row, name, 10, 3, 210, 22, 11, ink);
        title.isBold = true;
        title.overflow = Label.Overflow.SHRINK;
        const meta = this.label(row, batchLabel, 10, 25, 210, 20, 9, muted);
        meta.overflow = Label.Overflow.SHRINK;
        if (current) {
          const tag = this.box(row, "Running", 244, 13, 78, 26, pale, 7);
          const text = this.label(tag, "进行中", 0, 0, 78, 26, 9, accent);
          text.horizontalAlign = Label.HorizontalAlign.CENTER;
        } else if (action) {
          const cancel = this.button("取消排队", 238, 10, 86, 32, () => {
            void this.screen.performLiving(action);
          }, false, row);
          cancel.label.fontSize = 12;
        }
      });
      failures.forEach(({ text, action }, i) => {
        const y = tasks.length * 58 + i * 46;
        const row = this.box(list.content, "Failure", 0, y, 334, 42, warning, 9);
        const label = this.label(row, text, 10, 0, action ? 224 : 314, 42, 9, bright);
        label.enableWrapText = true;
        if (action) {
          const clear = this.button("清除记录", 238, 7, 86, 28, () => void this.screen.performLiving(action), false, row);
          clear.label.fontSize = 12;
        }
      });
    };
  }

  private buildWorkSheet() {
    const sheet = this.sheet!;
    const { card } = sheet;
    this.modalBackdrop(() => {
      this.sheet = null;
      this.build();
    });
    this.box(this.root, "Work sheet", 0, 348, W, 460, paper, 18);
    const handle = this.box(this.root, "Handle", 178, 356, 34, 4, line, 2);
    handle.getComponent(Graphics)!.fill();
    const close = this.box(this.root, "Close", 348, 366, 28, 28, track, 14);
    const closeLabel = this.label(close, "×", 0, 0, 28, 28, 16, muted);
    closeLabel.horizontalAlign = Label.HorizontalAlign.CENTER;
    this.addTap(close, () => {
      this.sheet = null;
      this.build();
    });
    this.tile(this.root, card.glyph, 20, 386, 47, track, ink, 22, 13);
    this.label(this.root, card.working ? "追加排队" : card.action.action === "produce" ? "资源采集" : "生产配方", 80, 384, 240, 16, 8, muted);
    const name = this.label(this.root, card.name, 80, 398, 250, 26, 17, ink);
    name.isBold = true;
    const sub = this.label(this.root, card.sublabel, 80, 424, 280, 18, 9, muted);
    sub.overflow = Label.Overflow.SHRINK;
    const chips = this.box(this.root, "Ingredients", 20, 452, 350, 28, track, 7);
    const chipText = this.label(chips, card.formulaText, 10, 0, 330, 28, 9, ink);
    chipText.overflow = Label.Overflow.SHRINK;
    const facts = this.box(this.root, "Facts", 20, 492, 350, 56, cream, 9);
    const factsData: [string, string][] = [["每批产出", `${card.output}`], ["耗时", `${card.hours} 游戏小时`], ["金币成本", card.costText]];
    factsData.forEach(([factLabel, factValue], i) => {
      const x = 8 + i * 112;
      this.label(facts, factLabel, x, 6, 104, 16, 8, muted).horizontalAlign = Label.HorizontalAlign.CENTER;
      const v = this.label(facts, factValue, x, 24, 104, 24, 11, ink);
      v.horizontalAlign = Label.HorizontalAlign.CENTER;
      v.isBold = true;
      if (i < 2) {
        const divider = this.box(facts, "Divider", x + 108, 12, 1, 32, line);
        divider.getComponent(Graphics)!.fill();
      }
    });
    this.label(this.root, "安排批数", 20, 560, 120, 22, 11, ink).isBold = true;
    this.label(this.root, "1 游戏小时 = 1 现实分钟", 20, 582, 220, 16, 8, muted);
    const minus = this.box(this.root, "Minus", 258, 558, 34, 34, track, 8);
    const minusText = this.label(minus, "−", 0, 0, 34, 34, 16, accent);
    minusText.horizontalAlign = Label.HorizontalAlign.CENTER;
    const count = this.label(this.root, String(sheet.batches), 298, 558, 40, 34, 15, ink);
    count.horizontalAlign = Label.HorizontalAlign.CENTER;
    count.isBold = true;
    const plus = this.box(this.root, "Plus", 344, 558, 34, 34, track, 8);
    const plusText = this.label(plus, "＋", 0, 0, 34, 34, 15, accent);
    plusText.horizontalAlign = Label.HorizontalAlign.CENTER;
    this.addTap(minus, () => {
      if (this.sheet && this.sheet.batches > 1) {
        this.sheet.batches--;
        this.build();
      }
    });
    this.addTap(plus, () => {
      const max = this.screen.living ? maxNewBatches(this.screen.living) : 0;
      if (this.sheet && max > 0 && this.sheet.batches < max) {
        this.sheet.batches++;
        this.build();
      }
    });
    this.label(this.root, "预计产出", 20, 612, 90, 26, 10, muted);
    const result = this.label(this.root, "", 108, 612, 120, 26, 12, ink);
    result.isBold = true;
    const total = this.label(this.root, "", 230, 612, 140, 26, 12, accent);
    total.horizontalAlign = Label.HorizontalAlign.RIGHT;
    total.isBold = true;
    const start = this.button("加入生产队列 →", 20, 652, 350, 42, () => {
      const terms = sizedWorkAction(card.action, String(this.sheet?.batches ?? ""));
      if (!terms) return;
      this.sheet = null;
      void this.screen.performLiving(terms);
      this.build();
    }, true);
    const cap = this.label(this.root, "", 20, 700, 350, 18, 9, muted);
    return () => {
      const { living, livingBusy, livingLoading, livingError } = this.screen;
      const max = living ? maxNewBatches(living) : 0;
      const batches = this.sheet?.batches ?? 1;
      count.string = String(batches);
      result.string = `${card.output * batches}`;
      total.string = card.fee ? `${formatMoney(card.fee * batches)} G` : "0.00 G";
      start.label.string = max <= 0 ? "队列已满" : livingBusy ? "处理中…" : "加入生产队列 →";
      start.button.interactable = !livingBusy && !livingLoading && !livingError && max > 0 && batches <= max;
      cap.string = max > 0 ? `队列还可追加 ${max} 批` : "等待中的批次已达上限，先完成或取消排队任务";
      minus.getComponent(Button)!.interactable = batches > 1;
      plus.getComponent(Button)!.interactable = max > 0 && batches < max;
    };
  }

  private buildMarket() {
    if (this.signedIn) return [this.buildPortfolioPreview(86), this.buildQuotes(183)];
    this.box(this.root, "Guest access", 12, 86, 366, 60, paper);
    this.label(this.root, "游客可浏览行情与图表", 24, 92, 342, 22, 16).isBold = true;
    const hint = this.label(this.root, "", 24, 116, 342, 22, 14, muted);
    return [() => {
      hint.string = this.screen.authError === "session_expired" ? "登录已失效，请返回首页重新登录。" : "如需交易，请返回首页登录或创建账号。";
    }, this.buildQuotes(155)];
  }

  private buildCommodity() {
    const summary = this.box(this.root, "Commodity quote", 12, 88, 366, 126, paper);
    this.label(summary, "最新 / 参考价 · 金币 / 件", 12, 5, 224, 24, 14, muted);
    const price = this.label(summary, "—", 12, 29, 210, 44, 29, accent);
    price.isBold = true;
    price.overflow = Label.Overflow.SHRINK;
    const book = this.label(summary, "", 12, 76, 342, 23, 15);
    const band = this.label(summary, "", 12, 99, 342, 21, 13, muted);
    book.overflow = band.overflow = Label.Overflow.SHRINK;
    this.button("五档盘口 ›", 254, 107, 112, 44, () => {
      if (!this.navigation.openDepth()) return;
      this.depthCategory = this.screen.category;
      this.build();
    });
    const updateQuote = () => {
      const { market, category } = this.screen;
      const quote = quoteFor(market, category);
      price.string = money(quote?.price);
      book.string = `买一 ${money(quote?.bid)}    卖一 ${money(quote?.ask)}`;
      band.string = `${market ? phaseName[market.phase] : "—"} · 涨跌停 ${money(quote?.lowerLimit)} – ${money(quote?.upperLimit)}`;
    };
    if (this.signedIn) return [updateQuote, this.buildOrderForm(224), this.buildChart(400)];
    const hint = this.label(this.root, "", 24, 220, 342, 32, 14, muted);
    return [updateQuote, () => {
      hint.string = this.screen.authError === "session_expired" ? "登录已失效，请返回首页重新登录。" : "登录后可以在这里下单。";
    }, this.buildChart(260)];
  }

  private buildSignIn(top = 376) {
    this.panel(this.root, "Sign in", 12, top, 366, 296, 12);
    this.label(this.root, "登录或创建账号", 24, top + 8, 342, 32, 18, ink).isBold = true;
    this.label(this.root, "用户名", 24, top + 46, 342, 18, 11, muted);
    const username = this.input("输入用户名", 24, top + 66, 342, EditBox.InputMode.SINGLE_LINE);
    this.label(this.root, "密码", 24, top + 118, 342, 18, 11, muted);
    const password = this.input("输入密码", 24, top + 138, 342, EditBox.InputMode.SINGLE_LINE, true);
    const submit = (kind: "login" | "register") => void this.screen.authenticate(kind, {
      username: username.string, password: password.string,
    });
    const login = this.button("登录", 24, top + 192, 100, 42, () => submit("login"), true);
    const register = this.button("创建账号", 132, top + 192, 100, 42, () => submit("register"));
    const retry = this.button("重试会话", 240, top + 192, 126, 42, () => void this.screen.restoreSession());
    const status = this.label(this.root, "", 24, top + 242, 342, 40, 11, muted);
    status.enableWrapText = true;
    return () => {
      const { authBusy, authError, canRetrySession } = this.screen;
      login.button.interactable = register.button.interactable = !authBusy;
      retry.button.node.active = canRetrySession;
      status.color = authError ? warning : muted;
      status.string = authBusy ? "正在验证账号…" : authError ? errorMessage(authError) : "登录后即可交易并查看持仓。";
    };
  }

  private buildPortfolioPreview(top: number) {
    this.panel(this.root, "Account overview", 12, top, 366, 88, 12);
    const name = this.label(this.root, "", 24, top + 5, 232, 22, 16, ink);
    name.isBold = true;
    this.button("我的持仓", 266, top + 7, 100, 38, () => this.openPortfolio());
    this.button("活动订单", 266, top + 47, 100, 36, () => {
      if (!this.navigation.openOrders(this.signedIn)) return;
      this.build();
      void this.screen.refreshAccountData();
    });
    const cash = this.label(this.root, "", 24, top + 29, 232, 24, 15, ink);
    const holdings = this.label(this.root, "", 24, top + 55, 232, 25, 14, muted);
    cash.overflow = holdings.overflow = Label.Overflow.SHRINK;
    return () => {
      const { account, portfolio, portfolioError } = this.screen;
      name.string = account?.username ?? "";
      cash.string = portfolio ? `可用 ${formatMoney(portfolio.availableCash)} / 余额 ${formatMoney(portfolio.cash)}` : "可用 — / 余额 —";
      holdings.string = portfolioError ? "未能刷新持仓，请重试。" : portfolio
        ? marketCategories(this.screen.market).slice(0, 3).map((category) => `${this.itemName(category)} ${portfolio.holdings.find((item) => item.category === category)?.quantity ?? 0}`).join("    ")
        : "正在加载持仓…";
    };
  }

  private buildPortfolioDetail() {
    this.label(this.root, "持仓概览", 16, 84, 105, 27, 21).isBold = true;
    const cash = this.label(this.root, "", 124, 84, 250, 27, 15);
    cash.horizontalAlign = Label.HorizontalAlign.RIGHT;
    cash.overflow = Label.Overflow.SHRINK;
    const note = this.label(this.root, "", 16, 114, 358, 26, 13, muted);
    const list = this.scrollBox("Holdings", 12, 150, 366, 267);
    let rendered = "";
    const makeCard = (i: number, category: Category) => {
      const card = this.box(list.content, "Holding", 0, 89 * i, 366, 84, paper);
      const name = this.label(card, "", 12, 2, 140, 21, 17);
      name.isBold = true;
      const quantity = this.label(card, "", 156, 2, 198, 21);
      const avg = this.label(card, "", 12, 23, 140, 19, 13);
      const bid = this.label(card, "", 156, 23, 116, 19, 13);
      const cost = this.label(card, "", 12, 42, 140, 19, 13);
      const value = this.label(card, "", 156, 42, 116, 19, 13);
      const pnl = this.label(card, "", 12, 61, 260, 21, 15);
      pnl.isBold = true;
      for (const label of [quantity, avg, bid, cost, value, pnl]) label.overflow = Label.Overflow.SHRINK;
      const sell = this.button("卖出", 278, 29, 76, 44, () => {
        this.openPortfolioSale(category);
      }, false, card);
      return { name, quantity, avg, bid, cost, value, pnl, sell };
    };
    let cards: ReturnType<typeof makeCard>[] = [];
    return () => {
      const { portfolio, portfolioError, market, marketError, orderBusy } = this.screen;
      cash.string = portfolio ? `可用 ${formatMoney(portfolio.availableCash)} / 余额 ${formatMoney(portfolio.cash)}` : "可用 — / 余额 —";
      const holdings = portfolio?.holdings.filter(({ quantity }) => quantity > 0) ?? [];
      const key = JSON.stringify(holdings.map(({ category }) => category));
      if (key !== rendered) {
        rendered = key;
        list.reset(holdings.length * 89);
        cards = holdings.map(({ category }, i) => makeCard(i, category));
      }
      note.color = portfolioError ? warning : muted;
      note.string = portfolioError ? (portfolio ? "持仓刷新失败，显示上次数据 · 可重试" : "持仓加载失败 · 点击刷新重试")
        : !portfolio ? "正在加载持仓…" : holdings.length ? "金币 · 上下滑动查看 · 无买价时按最新或参考价估值" : "当前没有持仓，可前往市场买入商品。";
      cards.forEach(({ name, quantity, avg, bid, cost, value, pnl, sell }, i) => {
        const holding = holdings[i];
        sell.button.interactable = !orderBusy && (this.screen.portfolioSellAvailable(holding.category) ?? 0) > 0;
        sell.label.color = sell.button.interactable ? accent : muted;
        const current = estimateHolding(holding, marketError ? null : market);
        name.string = this.itemName(current.category);
        quantity.string = `可用 ${current.availableQuantity} / 持仓 ${current.quantity} 件`;
        avg.string = `平均成本 ${formatAverageCost(current.averageCost)}`;
        bid.string = `当前买价 ${money(current.bid)}`;
        cost.string = `总成本 ${money(current.totalCost)}`;
        value.string = `估算市值 ${formatMoney(current.marketValue)}`;
        const { unrealizedPnl, unrealizedPnlPercent } = current;
        pnl.color = pnlColor(unrealizedPnl);
        pnl.string = `未实现盈亏 ${formatSignedMoney(unrealizedPnl)}` +
          (unrealizedPnlPercent == null ? "" : `  (${formatSignedPercent(unrealizedPnlPercent)})`);
      });
    };
  }

  private buildPortfolioSale(category: Category) {
    const summary = this.box(this.root, "Portfolio sale quote", 12, 88, 366, 102, paper);
    this.label(summary, "行情参考 · 金币 / 件", 12, 8, 342, 22, 15, muted);
    const prices = this.label(summary, "", 12, 35, 342, 26, 17);
    const band = this.label(summary, "", 12, 67, 342, 24, 14, muted);
    prices.overflow = band.overflow = Label.Overflow.SHRINK;
    return [() => {
      const { market, marketError } = this.screen;
      const quote = quoteFor(market, category);
      prices.string = `最新 / 参考价 ${money(quote?.price)}    买一 ${money(quote?.bid)}`;
      band.string = marketError || !market || !quote ? "行情未就绪 · 可点击刷新" :
        `${phaseName[market.phase]} · 涨跌停 ${money(quote.lowerLimit)} – ${money(quote.upperLimit)}`;
    }, this.buildOrderForm(202, category)];
  }

  private buildTradeHistory() {
    const width = 342;
    const height = 228;
    const rowHeight = 86;
    this.box(this.root, "Trade history", 12, 424, 366, 340, paper);
    this.label(this.root, "成交记录 · 最新在前", 24, 431, width, 25, 17).isBold = true;
    const status = this.label(this.root, "", 24, 457, width, 20, 13, muted);
    const viewport = this.box(this.root, "Trade history viewport", 24, 480, width, height);
    viewport.active = false;
    viewport.addComponent(Mask);
    const content = this.box(viewport, "Trade history content", 0, 0, width, height);
    const scroll = viewport.addComponent(ScrollView);
    scroll.horizontal = false;
    scroll.elastic = false;
    scroll.content = content;
    viewport.active = true;
    const previous = this.button("上一页", 24, 716, 88, 44, () => void this.screen.previousTradePage());
    const next = this.button("下一页", 278, 716, 88, 44, () => void this.screen.nextTradePage());
    const range = this.label(this.root, "", 118, 716, 154, 44, 13, muted);
    range.horizontalAlign = Label.HorizontalAlign.CENTER;
    let rendered: TradePage | null = null;
    return () => {
      const { tradeHistory, tradeHistoryBusy, tradeHistoryError, tradeHistoryOffset } = this.screen;
      const count = tradeHistory?.trades.length ?? 0;
      previous.button.interactable = !tradeHistoryBusy && tradeHistoryOffset > 0;
      next.button.interactable = !tradeHistoryBusy && tradeHistory?.nextOffset != null;
      range.string = count ? `第 ${tradeHistoryOffset + 1}–${tradeHistoryOffset + count} 笔` : "";
      status.color = tradeHistoryError ? warning : muted;
      status.string = tradeHistoryBusy ? "正在加载成交记录…" : tradeHistoryError
        ? "成交记录加载失败 · 可刷新或重试翻页" : !count ? "暂无成交记录"
        : count * rowHeight > height ? "上下滑动查看本页 · 金额单位：金币" : "金额单位：金币";
      if (tradeHistory === rendered) return;
      rendered = tradeHistory;
      scroll.stopAutoScroll();
      for (const row of [...content.children]) {
        row.removeFromParent();
        row.destroy();
      }
      content.getComponent(UITransform)!.setContentSize(width, Math.max(height, count * rowHeight));
      scroll.scrollToTop();
      tradeHistory?.trades.forEach((trade, i) => this.buildTradeRow(content, trade, i * rowHeight));
    };
  }

  private buildTradeRow(parent: Node, trade: PortfolioTrade, y: number) {
    const row = this.box(parent, "Trade", 0, y, 342, 82, white);
    this.label(row, `${sideName[trade.side]}${this.itemName(trade.category)}`, 8, 2, 99, 21, 15).isBold = true;
    const time = this.label(row, `${formatGameHour(trade.hour)} · 小时 ${trade.hour}`, 111, 2, 223, 21, 12, muted);
    time.horizontalAlign = Label.HorizontalAlign.RIGHT;
    const quantity = this.label(row, `数量 ${trade.quantity} 件`, 8, 23, 154, 19, 13);
    const price = this.label(row, `单价 ${formatMoney(trade.price)}`, 174, 23, 160, 19, 13);
    const total = this.label(row, `成交额 ${formatMoney(trade.total)}`, 8, 42, 154, 19, 13);
    const fee = this.label(row, `手续费 ${money(trade.fee)}`, 174, 42, 160, 19, 13);
    for (const label of [time, quantity, price, total, fee]) label.overflow = Label.Overflow.SHRINK;
    if (trade.side === "sell") {
      this.label(row, `已实现盈亏 ${formatSignedMoney(trade.realizedPnl)}`, 8, 61, 326, 19, 13, pnlColor(trade.realizedPnl))
        .overflow = Label.Overflow.SHRINK;
    }
  }

  private buildQuotes(top: number) {
    const bottom = H - NAV_H - 8;
    this.box(this.root, "Quotes", 12, top, 366, bottom - top, paper);
    const list = this.scrollBox("Quote rows", 24, top + 50, 342, bottom - top - 100);
    this.label(this.root, "主市场 · 金币 / 件", 24, top + 4, 210, 24, 17).isBold = true;
    const phase = this.label(this.root, "", 244, top + 4, 122, 24, 14, accent);
    phase.horizontalAlign = Label.HorizontalAlign.RIGHT;
    const columns = [112, 204, 289];
    ["最新 / 参考", "买一", "卖一"].forEach((title, i) => this.label(this.root, title, columns[i], top + 29, 77, 19, 12, muted));
    const makeRow = (category: Category, i: number) => {
      const y = i * 49;
      const tab = this.button(`${this.itemName(category)} ›`, 0, y, 80, 44, () => {
        if (this.screen.orderBusy || !this.navigation.openCommodity()) return;
        if (category !== this.screen.category) {
          this.priceDraft = this.quantityDraft = "";
          this.chartTab = "daily";
        }
        this.screen.selectCategory(category);
        this.build();
      }, false, list.content);
      tab.label.overflow = Label.Overflow.SHRINK;
      const prices = columns.map((x) => this.label(list.content, "—", x - 24, y, 77, 44, 14));
      for (const label of prices) label.overflow = Label.Overflow.SHRINK;
      prices[0].isBold = true;
      prices[0].color = accent;
      return { category, tab, prices };
    };
    let rendered = "";
    let quoteRows: ReturnType<typeof makeRow>[] = [];
    this.label(this.root, this.signedIn ? "滑动查看更多" : "上下滑动 · 点商品查看详情。", 24, bottom - 52, this.signedIn ? 114 : 342, 23, 12, muted);
    if (this.signedIn) {
      this.button("二手市场", 144, bottom - 59, 106, 36, () => this.openLiving("二手"));
      this.button("住房市场", 258, bottom - 59, 108, 36, () => this.openLiving("住房"));
    }
    return () => {
      const { market, orderBusy } = this.screen;
      phase.string = market ? phaseName[market.phase] : "—";
      const catalog = marketCategories(market);
      const key = JSON.stringify(catalog);
      if (key !== rendered) {
        rendered = key;
        list.reset(catalog.length * 49);
        quoteRows = catalog.map(makeRow);
      }
      for (const { category, tab, prices } of quoteRows) {
        tab.label.string = `${this.itemName(category)} ›`;
        const quote = quoteFor(market, category);
        tab.button.interactable = !orderBusy && !!quote;
        const values = [quote?.price, quote?.bid, quote?.ask];
        prices.forEach((label, i) => { label.string = money(values[i]); });
      }

    };
  }

  private buildDepth() {
    const list = this.scrollBox("Depth tabs", 12, 88, 366, 44, true);
    let rendered = "";
    const makeTab = (category: Category, i: number) => ({ category, ...this.button(this.itemName(category), i * 124, 0, 118, 44, () => {
      this.depthCategory = category;
      this.updateUi();
    }, false, list.content) });
    let tabs: ReturnType<typeof makeTab>[] = [];
    const summary = this.box(this.root, "Depth quote", 12, 146, 366, 110, paper);
    const title = this.label(summary, "", 12, 8, 342, 28, 17);
    const latest = this.label(summary, "", 12, 36, 342, 46, 31, accent);
    latest.isBold = true;
    latest.overflow = Label.Overflow.SHRINK;
    const phase = this.label(summary, "", 12, 82, 342, 20, 13, muted);
    const updateBids = this.buildDepthSide("buy", 12, positive);
    const updateAsks = this.buildDepthSide("sell", 199, accent);
    const note = this.label(this.root, "", 24, 604, 342, 28, 14, muted);
    return () => {
      const { market } = this.screen;
      const quote = quoteFor(market, this.depthCategory);
      const catalog = marketCategories(market);
      const key = JSON.stringify(catalog);
      if (key !== rendered) {
        rendered = key;
        const scroll = list.reset(catalog.length * 124 - 6);
        tabs = catalog.map(makeTab);
        const index = catalog.indexOf(this.depthCategory);
        if (index >= 3) scroll.scrollToOffset(new Vec2(index * 124, 0));
      }
      tabs.forEach(({ category, button, label }) => {
        label.overflow = Label.Overflow.SHRINK;
        const selected = category === this.depthCategory;
        label.string = selected ? `• ${this.itemName(category)}` : this.itemName(category);
        button.interactable = !selected && !!quoteFor(market, category);
      });
      title.string = `${this.itemName(this.depthCategory)} · 最新 / 参考价`;
      latest.string = quote ? `${formatMoney(quote.price)} 金币 / 件` : "--";
      phase.string = market ? phaseName[market.phase] : "";
      updateBids(quote);
      updateAsks(quote);
      note.string = !quote ? "暂无该商品盘口数据" : quote.bids === undefined && quote.asks === undefined
        ? "当前行情未提供五档盘口" : "数量为该价位的剩余委托总量。";
    };
  }

  private buildDepthSide(side: Side, left: number, color: Color) {
    const card = this.box(this.root, side === "buy" ? "Bids" : "Asks", left, 270, 179, 322, paper);
    this.label(card, side === "buy" ? "买盘" : "卖盘", 8, 7, 163, 28, 18, color).isBold = true;
    const columns = [[8, 34], [44, 68], [116, 55]];
    const cells = (y: number, h: number, size: number, color: Color) => columns.map(([x, w], i) => {
      const label = this.label(card, "", x, y, w, h, size, color);
      label.overflow = Label.Overflow.SHRINK;
      if (i > 0) label.horizontalAlign = Label.HorizontalAlign.RIGHT;
      return label;
    });
    const headings = ["档位", "价 (金币)", "量 (件)"];
    cells(38, 24, 12, muted).forEach((label, i) => { label.string = headings[i]; });
    const rows = depthRows(undefined, side).map((_, i) => cells(65 + i * 48, 44, 14, i === 0 ? color : ink));
    return (quote: Quote | undefined) => depthRows(quote, side).forEach(({ label, price, quantity }, i) => {
      const [rankCell, priceCell, quantityCell] = rows[i];
      rankCell.string = label;
      priceCell.string = price;
      quantityCell.string = quantity;
    });
  }

  private buildOrderForm(top: number, portfolioCategory?: Category) {
    this.box(this.root, "Limit order", 12, top, 366, 165, paper);
    const detail = this.label(this.root, "", 24, top + 4, 172, 36, 16);
    detail.isBold = true;
    const buy = portfolioCategory ? null : this.button("买入", 206, top + 4, 76, 36, () => this.screen.selectSide("buy"));
    const sell = portfolioCategory ? null : this.button("卖出", 290, top + 4, 76, 36, () => this.screen.selectSide("sell"));
    const inventory = portfolioCategory ? this.label(this.root, "", 206, top + 4, 160, 36, 15, muted) : null;
    if (inventory) {
      inventory.horizontalAlign = Label.HorizontalAlign.RIGHT;
      inventory.overflow = Label.Overflow.SHRINK;
    }
    const price = this.input("限价 (金币)", 24, top + 44, 132, EditBox.InputMode.DECIMAL);
    const quantity = this.input("数量", 164, top + 44, 76, EditBox.InputMode.NUMERIC);
    if (!portfolioCategory) {
      this.orderInputs = { price, quantity };
      price.string = this.priceDraft;
      quantity.string = this.quantityDraft;
    }
    for (const edit of [price, quantity]) edit.node.on(EditBox.EventType.TEXT_CHANGED, () => this.screen.editOrder(), this);
    const submit = this.button("核对订单", 248, top + 44, 118, 44, () => {
      if (this.screen.pendingOrder) void this.screen.confirmOrder();
      else if (portfolioCategory) this.screen.reviewPortfolioSale(portfolioCategory, price.string, quantity.string);
      else this.screen.reviewOrder(price.string, quantity.string);
    }, true);
    const status = this.label(this.root, "", 24, top + 93, 342, 62, 14);
    status.enableWrapText = true;
    return () => {
      const { market, marketError, orderSide, pendingOrder, orderBusy, orderError, lastOrder } = this.screen;
      const category = portfolioCategory ?? this.screen.category;
      const available = portfolioCategory ? this.screen.portfolioSellAvailable(category) : null;
      if (lastOrder && lastOrder !== this.shownOrder && lastOrder.status !== "cancelled") price.string = quantity.string = "";
      this.shownOrder = lastOrder;
      detail.string = `${this.itemName(category)}限价${portfolioCategory ? "卖单" : "单"}`;
      if (buy && sell) {
        buy.label.string = orderSide === "buy" ? "• 买入" : "买入";
        sell.label.string = orderSide === "sell" ? "• 卖出" : "卖出";
        buy.button.interactable = sell.button.interactable = !orderBusy;
      }
      if (inventory) inventory.string = `可卖 ${available ?? "—"} 件`;
      price.enabled = quantity.enabled = !orderBusy;
      submit.button.interactable = !orderBusy && !marketError && !!quoteFor(market, category)
        && (!portfolioCategory || (available ?? 0) > 0 || !!pendingOrder);
      submit.label.string = orderBusy ? "处理中…" : pendingOrder ? "确认下单" : "核对订单";
      status.color = orderError ? warning : muted;
      status.string = orderError ? errorMessage(orderError) : orderBusy ? "正在提交，请勿重复操作。" : lastOrder
        ? `提交结果：#${lastOrder.id} · ${orderStatusName[lastOrder.status]} · 剩余 ${lastOrder.remaining} / ${lastOrder.quantity} 件`
        : pendingOrder ? `确认${sideName[pendingOrder.side]}${this.itemName(pendingOrder.category)} ${pendingOrder.quantity} 件，限价 ${formatMoney(pendingOrder.limitPrice)} 金币 / 件。`
        : portfolioCategory && available === null ? errorMessage("portfolio_unavailable")
        : portfolioCategory && available === 0 ? errorMessage("insufficient_inventory")
        : market?.phase === "closed" ? "休市委托将排队进入下一次集合竞价。"
        : market?.phase === "auction" ? "集合竞价期间可挂单，竞价结束后撮合。"
        : "请输入限价与数量；没有买价或卖价也可以挂单。";
    };
  }

  private buildOrders() {
    const pageSize = 8;
    let page = 0;
    this.box(this.root, "Active orders", 12, 88, 366, 676, paper);
    const notice = this.label(this.root, "", 24, 95, 342, 55, 14, muted);
    notice.enableWrapText = true;
    const rows = Array.from({ length: pageSize }, (_, i) => {
      const y = 157 + i * 69;
      const row = this.box(this.root, "Order", 24, y, 342, 65, white);
      const title = this.label(row, "", 8, 4, 245, 23, 15);
      title.isBold = true;
      const detail = this.label(row, "", 8, 30, 245, 26, 13, muted);
      title.overflow = detail.overflow = Label.Overflow.SHRINK;
      let id: Order["id"] | undefined;
      const cancel = this.button("撤单", 283, y + 10, 74, 44, () => {
        if (id !== undefined) void this.screen.cancelOrder(id);
      });
      return (order: Order | undefined, busy: boolean) => {
        id = order?.id;
        row.active = cancel.button.node.active = !!order;
        if (!order) return;
        title.string = `${sideName[order.side]}${this.itemName(order.category)} · ${orderStatusName[order.status]} · #${order.id}`;
        detail.string = `限价 ${money(order.limitPrice)} · 剩余 ${order.remaining} / ${order.quantity} 件`;
        cancel.button.interactable = !busy;
      };
    });
    const previous = this.button("上一页", 24, 712, 88, 44, () => { page--; update(); });
    const next = this.button("下一页", 278, 712, 88, 44, () => { page++; update(); });
    const range = this.label(this.root, "", 118, 712, 154, 44, 13, muted);
    range.horizontalAlign = Label.HorizontalAlign.CENTER;
    const update = () => {
      const { orders, ordersError, orderBusy, orderError, lastOrder, marketError, market } = this.screen;
      const count = orders?.length ?? 0;
      const pages = Math.max(1, Math.ceil(count / pageSize));
      page = Math.max(0, Math.min(page, pages - 1));
      previous.button.interactable = page > 0;
      next.button.interactable = page + 1 < pages;
      range.string = count ? `第 ${page + 1} / ${pages} 页 · ${count} 笔` : "";
      notice.color = orderError || ordersError ? warning : muted;
      notice.string = orderBusy ? "正在处理订单…" : orderError ? errorMessage(orderError) : ordersError ? "活动订单刷新失败 · 可点击刷新重试"
        : lastOrder ? `上次操作：#${lastOrder.id} · ${orderStatusName[lastOrder.status]}`
        : !orders ? "正在加载活动订单…" : count ? "显示待成交、部分成交和排队中的订单。" : "暂无活动订单";
      rows.forEach((row, i) => row(orders?.[page * pageSize + i], orderBusy || !!ordersError || !!marketError || !market));
    };
    return update;
  }

  private buildChart(top: number) {
    const height = 764 - top;
    this.box(this.root, "Market chart", 12, top, 366, height, paper);
    const select = (tab: ChartTab) => {
      this.chartTab = tab;
      this.updateUi();
    };
    const daily = this.button("日K", 24, top + 5, 167, 38, () => select("daily"));
    const intraday = this.button("当日分时", 199, top + 5, 167, 38, () => select("intraday"));
    const status = this.label(this.root, "", 24, top + 45, 342, 21, 14);
    status.isBold = true;
    const details = this.label(this.root, "", 24, top + 64, 208, 25, 13);
    const values = this.label(this.root, "", 24, top + 88, 342, 19, 13, muted);
    details.overflow = values.overflow = Label.Overflow.SHRINK;

    let selectedDay: number | undefined;
    const step = (direction: "previousDay" | "nextDay") => {
      const candles = this.screen.chart?.candles ?? [];
      const day = dailyCandleSelection(candles, selectedDay)?.[direction];
      if (day === undefined) return;
      selectedDay = day === candles[candles.length - 1].day ? undefined : day;
      this.updateUi();
    };
    const earlier = this.button("前一天", 238, top + 64, 60, 25, () => step("previousDay"));
    const later = this.button("后一天", 306, top + 64, 60, 25, () => step("nextDay"));
    const buy = this.label(this.root, "", 24, top + 107, 167, 19, 13, turnoverColor.buy);
    const sell = this.label(this.root, "", 199, top + 107, 167, 19, 13, turnoverColor.sell);
    const auction = this.label(this.root, "", 24, top + 126, 342, 19, 13, turnoverColor.auction);
    buy.overflow = sell.overflow = auction.overflow = Label.Overflow.SHRINK;
    const showTurnover = (turnover: MarketChart["turnover"]) => {
      const labels = turnoverLabels(turnover);
      buy.string = labels.buy;
      sell.string = labels.sell;
      auction.string = `${labels.auction} · 金币`;
    };

    const width = 212;
    const plotTop = top + 152;
    const turnoverHeight = Math.round((height - 183) * 0.32);
    const turnoverTop = top + height - 31 - turnoverHeight;
    const plotHeight = turnoverTop - plotTop - 14;
    const left = 92;
    const plot = this.box(this.root, "Price plot", left, plotTop, width, plotHeight).addComponent(Graphics);
    const high = this.label(this.root, "", 24, plotTop - 9, 60, 18, 12, muted);
    const low = this.label(this.root, "", 24, plotTop + plotHeight - 9, 60, 18, 12, muted);
    high.horizontalAlign = low.horizontalAlign = Label.HorizontalAlign.RIGHT;
    high.overflow = low.overflow = Label.Overflow.SHRINK;
    const percentLeft = left + width + 6;
    const percentTicks = Array.from({ length: 3 }, () => {
      const label = this.label(this.root, "", percentLeft, plotTop - 9, 366 - percentLeft, 18, 12, muted);
      label.horizontalAlign = Label.HorizontalAlign.RIGHT;
      label.overflow = Label.Overflow.SHRINK;
      return label;
    });
    const turnoverPlot = this.box(this.root, "Turnover plot", left, turnoverTop, width, turnoverHeight).addComponent(Graphics);
    const turnoverTitle = this.label(this.root, "", 24, turnoverTop + turnoverHeight / 2 - 9, 60, 18, 12, muted);
    const turnoverHigh = this.label(this.root, "", 24, turnoverTop - 9, 60, 18, 12, muted);
    const turnoverZero = this.label(this.root, "", 24, turnoverTop + turnoverHeight - 9, 60, 18, 12, muted);
    turnoverTitle.horizontalAlign = turnoverHigh.horizontalAlign = turnoverZero.horizontalAlign = Label.HorizontalAlign.RIGHT;
    turnoverHigh.overflow = Label.Overflow.SHRINK;
    const turnoverEmpty = this.label(this.root, "", left, turnoverTop, width, turnoverHeight, 13, muted);
    turnoverEmpty.horizontalAlign = Label.HorizontalAlign.CENTER;
    const ticks = Array.from({ length: 4 }, () => {
      const tick = this.label(this.root, "", 0, 0, 92, 20, 12, muted);
      tick.horizontalAlign = Label.HorizontalAlign.CENTER;
      tick.overflow = Label.Overflow.SHRINK;
      return tick;
    });
    const tickAt = (index: number, x: number, text: string) => {
      const position = left + x * width;
      const center = Math.min(320, position);
      const tick = ticks[index];
      tick.node.setPosition(center - W / 2, H / 2 - (turnoverTop + turnoverHeight + 15), 0);
      tick.horizontalAlign = center < position ? Label.HorizontalAlign.RIGHT : Label.HorizontalAlign.CENTER;
      tick.string = text;
    };
    const px = (x: number) => (x - 0.5) * width;
    const py = (y: number) => (y - 0.5) * plotHeight;
    const drawScale = (min: number, max: number, previousClose: number | null) => {
      high.string = formatMoney(max);
      low.string = max === min ? "" : formatMoney(min);
      high.node.setPosition(54 - W / 2, H / 2 - plotTop - (max === min ? plotHeight / 2 : 0), 0);
      plot.strokeColor = inputBorder;
      plot.lineWidth = 1;
      percentScale(min, max, previousClose).forEach(({ y, label }, i) => {
        const tick = percentTicks[i];
        tick.node.setPosition((percentLeft + 366 - W) / 2, H / 2 - plotTop - (1 - y) * plotHeight, 0);
        tick.string = label;
        plot.moveTo(px(0), py(y));
        plot.lineTo(px(1), py(y));
      });
      plot.stroke();
    };

    const drawTurnover = (series: NonNullable<ReturnType<typeof dailyChart>>["turnover"], selected?: number) => {
      turnoverTitle.string = "成交额";
      turnoverHigh.string = series.max > 0 ? formatTurnoverScale(series.max) : "";
      turnoverZero.string = series.hasKnown ? "0" : "";
      turnoverEmpty.string = !series.hasKnown ? "成交额数据不可用"
        : series.max === 0 && series.bars.every(({ segments }) => segments !== null) ? "无成交" : "";
      const y = (value: number) => (value - 0.5) * turnoverHeight;
      const barWidth = Math.min(14, series.width * width);
      if (selected !== undefined) {
        turnoverPlot.fillColor = pale;
        const highlightWidth = Math.min(18, series.width / 0.68 * width);
        turnoverPlot.rect(px(series.bars[selected].x) - highlightWidth / 2, y(0), highlightWidth, turnoverHeight);
        turnoverPlot.fill();
      }
      turnoverPlot.strokeColor = inputBorder;
      turnoverPlot.lineWidth = 1;
      for (const line of series.max > 0 ? [0, 0.5, 1] : [0, 1]) {
        turnoverPlot.moveTo(px(0), y(line));
        turnoverPlot.lineTo(px(1), y(line));
      }
      turnoverPlot.stroke();
      if (!series.hasKnown) return;
      for (const { x, segments } of series.bars) {
        const left = px(x) - barWidth / 2;
        if (segments === null) {
          turnoverPlot.fillColor = turnoverColor.auction;
          turnoverPlot.rect(left, y(0) + 3, barWidth, 1);
          turnoverPlot.fill();
          continue;
        }
        for (const { kind, start, end } of segments) {
          turnoverPlot.fillColor = turnoverColor[kind];
          turnoverPlot.rect(left, y(start), barWidth, y(end) - y(start));
          turnoverPlot.fill();
        }
      }
    };

    let renderedChart: MarketChart | null | undefined;
    let renderedTab: ChartTab | undefined;
    let renderedDay: number | undefined;
    return () => {
      const { category, chart, chartError } = this.screen;
      const isDaily = this.chartTab === "daily";
      daily.label.string = isDaily ? "● 日K" : "日K";
      intraday.label.string = isDaily ? "当日分时" : "● 当日分时";
      daily.label.isBold = isDaily;
      intraday.label.isBold = !isDaily;
      const hasData = !!(isDaily ? chart?.candles.length : chart?.intraday.length);
      const state = chartError === "chart_unavailable" ? "图表接口不可用 · 可刷新"
        : chartError ? (chart ? "更新失败 · 显示上次数据" : "图表加载失败 · 可刷新")
        : !chart ? "正在加载图表…" : !hasData ? (isDaily ? "暂无日K数据" : "当日暂无分时数据") : "左轴：金币 · 右轴：较昨收 %";
      status.string = `${this.itemName(category)} · ${state}`;
      status.color = chartError ? warning : ink;
      if (chart === renderedChart && this.chartTab === renderedTab && selectedDay === renderedDay) return;
      renderedChart = chart;
      renderedTab = this.chartTab;
      if (!chart?.candles.some((candle) => candle.day === selectedDay)) selectedDay = undefined;
      renderedDay = selectedDay;
      plot.clear();
      turnoverPlot.clear();
      details.string = values.string = high.string = low.string = buy.string = sell.string = auction.string = "";
      turnoverTitle.string = turnoverHigh.string = turnoverZero.string = turnoverEmpty.string = "";
      earlier.button.node.active = later.button.node.active = isDaily && hasData;
      for (const tick of [...ticks, ...percentTicks]) tick.string = "";
      if (!chart) return;

      if (isDaily) {
        const series = dailyChart(chart.candles);
        const selection = dailyCandleSelection(chart.candles, selectedDay);
        if (!series || !selection) return;
        const { latest, first, bars, slots } = series;
        const { candle, index, previousDay, nextDay } = selection;
        earlier.button.interactable = previousDay !== undefined;
        later.button.interactable = nextDay !== undefined;
        earlier.label.color = earlier.button.interactable ? accent : muted;
        later.label.color = later.button.interactable ? accent : muted;
        const { previousClose, percent } = dailyCandleChange(candle, chart.day, chart.previousClose);
        details.string = `第 ${candle.day + 1} 天${candle === latest ? " · 最新" : ""} · 涨跌幅 ${formatSignedPercent(percent)}`;
        details.color = percent == null || percent === 0 ? muted : percent > 0 ? candleColor.up : candleColor.down;
        const direction = bars[index].direction;
        const candleDirection = direction === "up" ? "收高" : direction === "down" ? "收低" : "平收";
        values.string = `开 ${money(candle.open)}   高 ${money(candle.high)}   低 ${money(candle.low)}   收 ${money(candle.close)} · K线${candleDirection}`;
        showTurnover(candle.turnover);
        const highlightWidth = Math.min(18, width / slots);
        plot.fillColor = pale;
        plot.rect(px(bars[index].x) - highlightWidth / 2, py(0), highlightWidth, plotHeight);
        plot.fill();
        drawScale(series.min, series.max, previousClose);
        drawTurnover(series.turnover, index);
        tickAt(0, bars[0].x, `第 ${first.day + 1} 天`);
        if (slots > 1) tickAt(1, bars[bars.length - 1].x, `第 ${latest.day + 1} 天`);
        const bodyWidth = Math.max(1, Math.min(12, width / slots * 0.65));
        for (const bar of bars) {
          const x = px(bar.x);
          const bottom = py(Math.min(bar.open, bar.close));
          const top = py(Math.max(bar.open, bar.close));
          plot.strokeColor = plot.fillColor = candleColor[bar.direction];
          plot.lineWidth = 1.5;
          plot.moveTo(x, py(bar.low));
          plot.lineTo(x, py(bar.high));
          plot.stroke();
          if (top === bottom) {
            plot.moveTo(x - bodyWidth / 2, bottom);
            plot.lineTo(x + bodyWidth / 2, bottom);
            plot.stroke();
          } else {
            plot.rect(x - bodyWidth / 2, bottom, bodyWidth, top - bottom);
            plot.fill();
          }
        }
        return;
      }

      const series = intradayChart(chart.intraday, chart.previousClose);
      details.color = ink;
      details.string = series ? `第 ${chart.day + 1} 天 · 最新 ${formatHourOfDay(series.latest.hour)}   ${money(series.latest.price)} 金币`
        : `第 ${chart.day + 1} 天`;
      values.string = `昨收参考 ${money(chart.previousClose || null)} 金币 · 涨跌幅 ${formatSignedPercent(series?.latestChangePercent ?? null)}`;
      showTurnover(chart.turnover);
      if (!series) return;
      drawScale(series.min, series.max, chart.previousClose);
      drawTurnover(series.turnover);
      series.ticks.forEach(({ hour, x }, i) => tickAt(i, x, formatHourOfDay(hour)));
      if (series.previousCloseY !== null) {
        plot.strokeColor = muted;
        plot.lineWidth = 1.5;
        const reference = py(series.previousCloseY);
        for (let x = 0; x < width; x += 9) {
          plot.moveTo(px(0) + x, reference);
          plot.lineTo(px(0) + Math.min(x + 5, width), reference);
        }
        plot.stroke();
      }
      plot.strokeColor = accent;
      plot.lineWidth = 2;
      series.points.forEach(({ x, y, joinsPrevious }, i) => {
        if (!joinsPrevious) return;
        const previous = series.points[i - 1];
        plot.moveTo(px(previous.x), py(previous.y));
        plot.lineTo(px(x), py(y));
      });
      plot.stroke();
      plot.fillColor = accent;
      series.points.forEach(({ x, y }, i) => {
        plot.circle(px(x), py(y), i === series.points.length - 1 ? 3.5 : 2.5);
      });
      plot.fill();
    };
  }
}
