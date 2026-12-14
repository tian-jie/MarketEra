import { _decorator, Button, Canvas, Color, Component, EditBox, Graphics, Label, Layers, Mask, Node, screen, ScrollView, sys, UITransform, Vec2, view } from "cc";
import { createApi, resolveApiBaseUrl, type Category, type LivingAction, type MarketChart, type PortfolioTrade, type Quote, type Side, type Order, type TradePage } from "./api.ts";
import { MarketScreen } from "./market-screen.ts";
import { createMarketStream } from "./market-stream.ts";
import { dailyCards, housingCards, livingLayout, livingName, pricedLivingAction, sizedWorkAction, usedAssetCards, workButtonLabel, workCards } from "./living.ts";
import { GameNavigation, dailyCandleChange, dailyCandleSelection, dailyChart, depthRows, errorMessage, estimateHolding, formatAverageCost, formatGameHour, formatHourOfDay, formatMoney, formatSignedMoney, formatSignedPercent, formatTurnoverScale, intradayChart, marketCategories, orderStatusName, percentScale, phaseName, quoteFor, sideName, turnoverLabels, type ChartTab } from "./view.ts";

const { ccclass, property } = _decorator;
const livingTabs = ["采集", "制造", "生活", "二手", "住房"] as const;
type LivingTab = typeof livingTabs[number];
const W = 390;
const H = 780;
const ink = new Color(55, 30, 24);
const muted = new Color(103, 65, 51);
const accent = new Color(153, 43, 19);
const workActive = new Color(203, 106, 20);
const workDisabled = new Color(205, 205, 205);
const workDisabledText = new Color(92, 92, 92);
const pale = new Color(255, 224, 206);
const surface = new Color(255, 241, 230);
const paper = new Color(255, 250, 245);
const white = new Color(255, 255, 255);
const header = new Color(101, 29, 18);
const inputBorder = new Color(156, 96, 75);
const warning = new Color(146, 30, 36);
const positive = new Color(39, 99, 66);
const candleColor = { up: new Color(166, 43, 38), down: positive, flat: muted };
const turnoverColor = { buy: candleColor.up, sell: candleColor.down, auction: new Color(121, 116, 111) };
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
      if (this.signedIn !== !!this.screen.account) this.build();
      else this.updateUi();
    }, createMarketStream(apiBaseUrl));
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
    if (this.navigation.page === "living" && this.screen.livingError !== "living_unavailable") void this.screen.refreshLiving();
  }

  private updateCountdown() {
    if (this.navigation.page !== "living" || !this.root?.isValid) return;
    this.updateUi();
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
  private box(parent: Node, name: string, x: number, y: number, w: number, h: number, color?: Color) {
    const size = parent.getComponent(UITransform)!.contentSize;
    const node = new Node(name);
    node.layer = Layers.Enum.UI_2D;
    node.addComponent(UITransform).setContentSize(w, h);
    node.setPosition(x + (w - size.width) / 2, (size.height - h) / 2 - y, 0);
    parent.addChild(node);
    if (color) {
      const g = node.addComponent(Graphics);
      g.fillColor = color;
      g.roundRect(-w / 2, -h / 2, w, h, 8);
      g.fill();
    }
    return node;
  }

  private label(parent: Node, text: string, x: number, y: number, w: number, h: number, size = 15, color = ink) {
    const label = this.box(parent, "Label", x, y, w, h).addComponent(Label);
    label.string = text;
    label.fontSize = size;
    label.lineHeight = size + 4;
    label.color = color;
    label.overflow = Label.Overflow.CLAMP;
    label.horizontalAlign = Label.HorizontalAlign.LEFT;
    label.verticalAlign = Label.VerticalAlign.CENTER;
    label.enableWrapText = false;
    return label;
  }

  private button(text: string, x: number, y: number, w: number, h: number, action: () => void, primary = false, parent = this.root) {
    const node = this.box(parent, text, x, y, w, h, primary ? accent : pale);
    const label = this.label(node, text, 2, 0, w - 4, h, 15, primary ? white : accent);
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
    this.root = this.box(host, "MarketEra", (width - W) / 2, (height - H) / 2, W, H, surface);
    this.fit();
    this.box(this.root, "Header", 0, 0, W, 76, header);
    const title = page === "home" ? "MarketEra" : page === "market" ? "交易市场" : page === "depth" ? "五档盘口"
      : page === "commodity" ? `${this.itemName(this.screen.category)}详情` : page === "orders" ? "活动订单"
      : page === "living" ? "经营" : page === "portfolioSale" ? `卖出${this.itemName(this.portfolioSaleCategory)}` : "我的持仓";
    this.label(this.root, title, 16, 7, 172, 34, 26, white).isBold = true;
    const clock = this.label(this.root, "", 16, 43, 172, 24, 14, pale);
    clock.overflow = Label.Overflow.SHRINK;
    let backButton: Button | undefined;
    if (page !== "home") {
      const back = this.navigation.backPage;
      const backLabel = back === "commodity" ? "返回商品" : back === "market" ? "返回市场" : back === "portfolio" ? "返回持仓" : "返回首页";
      backButton = this.button(backLabel, 188, 16, 102, 44, () => {
        if (page === "portfolioSale" && this.screen.orderBusy) return;
        if (page === "commodity" || page === "portfolioSale") this.screen.editOrder();
        this.navigation.back();
        this.build();
      }).button;
    }
    this.button("刷新", 298, 16, 76, 44, () => {
      void this.screen.refresh(true);
      if (page === "portfolio") void this.screen.refreshTradeHistory();
      if (page === "living") void this.screen.refreshLiving();
    });

    const updates = page === "home" ? this.buildHome()
      : page === "portfolio" ? [this.buildPortfolioDetail(), this.buildTradeHistory()]
      : page === "portfolioSale" ? this.buildPortfolioSale(this.portfolioSaleCategory)
      : page === "living" ? [this.buildLiving()] : page === "orders" ? [this.buildOrders()]
      : page === "depth" ? [this.buildDepth()] : page === "commodity" ? this.buildCommodity() : this.buildMarket();
    this.updateUi = () => {
      const { market, marketError } = this.screen;
      clock.string = market ? `${formatGameHour(market.hour)}${marketError ? " · 更新失败" : ""}`
        : marketError ? "行情加载失败 · 可刷新" : "正在加载行情…";
      if (page === "portfolioSale" && backButton) backButton.interactable = !this.screen.orderBusy;
      for (const update of updates) update();
    };
    this.updateUi();
  }

  private buildHome() {
    const entry = this.box(this.root, "Market entry", 12, 92, 366, 196, pale);
    this.label(entry, "游戏首页", 12, 12, 342, 24, 15, muted).isBold = true;
    this.label(entry, "交易市场", 12, 42, 342, 37, 28).isBold = true;
    this.label(entry, "查看实时行情、日 K 线与当日分时。", 12, 86, 342, 26, 16);
    const mark = this.box(entry, "Market mark", 275, 30, 68, 52).addComponent(Graphics);
    mark.strokeColor = accent;
    mark.lineWidth = 3;
    mark.moveTo(-28, -14);
    mark.lineTo(-12, 1);
    mark.lineTo(1, -5);
    mark.lineTo(26, 16);
    mark.stroke();
    this.button(this.signedIn ? "进入交易市场" : "浏览交易市场", 24, 226, 342, 48, () => {
      this.navigation.openMarket();
      this.build();
    }, true);

    if (!this.signedIn) return [this.buildSignIn()];
    const updateAccount = this.buildPortfolioPreview(300, true);
    this.button("我的持仓 · 成交记录", 24, 402, 342, 48, () => this.openPortfolio());
    this.button("经营", 24, 460, 342, 48, () => this.openLiving("采集"), true);
    return [updateAccount];
  }

  private openLiving(tab: LivingTab) {
    if (!this.navigation.openLiving(!!this.screen.account)) return;
    this.livingTab = tab;
    this.build();
    void this.screen.refreshLiving();
  }

  private buildLiving() {
    const tabs = livingTabs.map((tab, i) => ({ tab, ...this.button(tab, 12 + 74 * i, 86, 70, 44, () => {
      this.livingTab = tab;
      this.build();
    }, tab === this.livingTab) }));
    const tab = this.livingTab;
    tabs.forEach(({ tab: entry, button }) => { button.interactable = entry !== tab; });
    const status = this.label(this.root, "", 24, 135, 342, 44, 14, muted);
    status.enableWrapText = true;
    const needsTradeReview = tab === "住房" || tab === "二手";
    const price = needsTradeReview ? this.input("设置挂牌价 (金币)", 24, 716, 342, EditBox.InputMode.DECIMAL) : undefined;
    const workQuantity = tab === "采集" || tab === "制造"
      ? this.input("工作批数", 128, 716, 238, EditBox.InputMode.NUMERIC) : undefined;
    const workQuantityLabel = workQuantity ? this.label(this.root, "工作批数", 24, 716, 98, 44, 14, muted) : undefined;
    if (workQuantity) workQuantity.string = "1";
    const initialLayout = livingLayout(H, false, false);
    const list = this.scrollBox("Living cards", 12, initialLayout.listTop, 366, initialLayout.listHeight);
    let feedback = "";
    let review: { action: LivingAction; description: string } | undefined;
    const reviewLabel = this.label(this.root, "", 24, 656, 167, 48, 13, ink);
    reviewLabel.enableWrapText = true;
    const confirm = this.button("确认", 198, 658, 82, 44, () => {
      if (!review || !ready() || !reviewAvailable()) return;
      const { action } = review;
      review = undefined;
      void this.screen.performLiving(action);
    }, true);
    const cancel = this.button("取消", 286, 658, 80, 44, () => {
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
    const cardsFor = () => !this.screen.living ? [] : tab === "住房" ? housingCards(this.screen.living)
      : tab === "二手" ? usedAssetCards(this.screen.living) : tab === "生活" ? dailyCards(this.screen.living)
        : workCards(this.screen.living, tab === "采集");
    let cards = cardsFor();
    const reviewAvailable = () => review?.action.action !== "use-luxury" || cards.some(({ buttons }) =>
      buttons?.some(({ action, unavailable }) => action.action === "use-luxury" && action.item === review?.action.item && !unavailable));
    return () => {
      const { living, livingLoading, livingBusy, livingError, livingActionError, livingActionDone } = this.screen;
      status.color = feedback || livingActionError || livingError ? warning : muted;
      status.string = livingBusy ? "正在提交，请勿重复操作…" : feedback || (livingError ? errorMessage(livingError)
        : livingActionError ? errorMessage(livingActionError) : livingLoading ? "正在更新经营数据…"
          : livingActionDone ? "操作成功 · 上下滑动查看更多" : "上下滑动查看更多 · 时间与结算以服务器为准");
      if (currentView !== living) {
        currentView = living;
        cards = cardsFor();
      }
      const showPrice = !!price && cards.some((card) => card.buttons?.some((entry) => entry.priceInput));
      const layout = livingLayout(H, showPrice || !!workQuantity, !!review);
      if (price) {
        price.node.active = showPrice;
        price.enabled = !livingBusy;
        if (layout.priceY !== undefined) price.node.setPosition(0, (H - 44) / 2 - layout.priceY, 0);
      }
      if (workQuantity && layout.priceY !== undefined) {
        workQuantity.enabled = ready();
        workQuantity.node.setPosition(128 + (238 - W) / 2, (H - 44) / 2 - layout.priceY, 0);
        workQuantityLabel!.node.setPosition(24 + (98 - W) / 2, (H - 44) / 2 - layout.priceY, 0);
      }
      if (layout.reviewY !== undefined) {
        reviewLabel.node.setPosition(24 + (167 - W) / 2, (H - 48) / 2 - layout.reviewY, 0);
        confirm.button.node.setPosition(198 + (82 - W) / 2, (H - 44) / 2 - layout.reviewY - 2, 0);
        cancel.button.node.setPosition(286 + (80 - W) / 2, (H - 44) / 2 - layout.reviewY - 2, 0);
      }
      const key = JSON.stringify([cards, layout.listHeight]);
      if (key !== rendered) {
        rendered = key;
        const offset = scroll?.getScrollOffset();
        const cardHeight = (card: typeof cards[number]) => 40 + card.lines.length * 22 + (card.buttons?.length ? 49 : 0);
        list.setHeight(layout.listHeight);
        scroll = list.reset(cards.reduce((sum, card) => sum + cardHeight(card) + 6, 0));
        buttons = [];
        workingLabels = [];
        let y = 0;
        for (const card of cards) {
          const panel = this.box(list.content, card.title, 0, y, 366, cardHeight(card), paper);
          this.label(panel, card.title, 12, 5, 342, 28, 17).isBold = true;
          card.lines.forEach((line, i) => {
            this.label(panel, line, 12, 34 + i * 22, 342, 22, 14, muted).overflow = Label.Overflow.SHRINK;
          });
          card.buttons?.forEach(({ label, action, unavailable, working, priceInput, confirmation }, i) => {
            const control = this.button(label, 12 + 115 * i, 35 + 22 * card.lines.length, 107, 42, () => {
              if (!ready() || unavailable) return;
              feedback = "";
              const { action: name, ...fields } = action;
              const isWork = name === "produce" || name === "craft";
              const terms = isWork ? sizedWorkAction(action, workQuantity?.string ?? "")
                : priceInput ? pricedLivingAction(name, price?.string ?? "", fields) : action;
              if (!terms) {
                review = undefined;
                feedback = isWork ? "请输入有效的工作批数（1 至 2147483647）。" : "请输入有效的金币金额（最多两位小数）。";
              } else if (needsTradeReview || confirmation) {
                const priceLabel = terms.limitPrice == null ? "" : ` / ${name === "buy-used" ? "最高 " : ""}${money(terms.limitPrice)} 金币`;
                review = { action: terms, description: `${label} ${card.title}${priceLabel}${confirmation ? `\n${confirmation}` : ""}` };
              } else void this.screen.performLiving(terms);
              this.updateUi();
            }, true, panel);
            if (action.action === "produce" || action.action === "craft") {
              const background = control.button.node.getComponent(Graphics)!;
              if (working || unavailable) {
                background.clear();
                background.fillColor = working ? workActive : workDisabled;
                background.roundRect(-107 / 2, -42 / 2, 107, 42, 8);
                background.fill();
              }
              control.label.color = unavailable && !working ? workDisabledText : white;
              control.label.overflow = Label.Overflow.SHRINK;
              if (working) {
                control.label.fontSize = 12;
                control.label.lineHeight = 13;
                control.label.enableWrapText = true;
                workingLabels.push(control.label);
              }
            }
            buttons.push({ button: control.button, unavailable: unavailable === true });
          });
          y += cardHeight(card) + 6;
        }
        if (offset) scroll.scrollToOffset(new Vec2(0, Math.min(offset.y, scroll.getMaxScrollOffset().y)));
      }
      if (living) for (const label of workingLabels) label.string = workButtonLabel(living, Date.now());
      for (const { button, unavailable } of buttons) button.interactable = ready() && !unavailable;
      const available = reviewAvailable();
      reviewLabel.string = available ? review?.description ?? "" : "当前无法使用，请核对加成和库存。";
      confirm.button.node.active = cancel.button.node.active = !!review;
      confirm.button.interactable = ready() && available;
    };
  }

  private buildMarket() {
    if (this.signedIn) return [this.buildPortfolioPreview(86, false), this.buildQuotes(183)];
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

  private buildSignIn() {
    this.box(this.root, "Sign in", 12, 300, 366, 286, paper);
    this.label(this.root, "登录或创建账号", 24, 308, 342, 32, 20).isBold = true;
    this.label(this.root, "用户名", 24, 345, 342, 20, 14);
    const username = this.input("输入用户名", 24, 367, 342, EditBox.InputMode.SINGLE_LINE);
    this.label(this.root, "密码", 24, 415, 342, 20, 14);
    const password = this.input("输入密码", 24, 437, 342, EditBox.InputMode.SINGLE_LINE, true);
    const submit = (kind: "login" | "register") => void this.screen.authenticate(kind, {
      username: username.string, password: password.string,
    });
    const login = this.button("登录", 24, 489, 104, 44, () => submit("login"), true);
    const register = this.button("创建账号", 136, 489, 104, 44, () => submit("register"));
    const retry = this.button("重试会话", 248, 489, 118, 44, () => void this.screen.restoreSession());
    const status = this.label(this.root, "", 24, 539, 342, 38, 14, muted);
    status.enableWrapText = true;
    return () => {
      const { authBusy, authError, canRetrySession } = this.screen;
      login.button.interactable = register.button.interactable = !authBusy;
      retry.button.node.active = canRetrySession;
      status.color = authError ? warning : muted;
      status.string = authBusy ? "正在验证账号…" : authError ? errorMessage(authError) : "登录后即可交易并查看持仓。";
    };
  }

  private buildPortfolioPreview(top: number, onHome: boolean) {
    this.box(this.root, "Account overview", 12, top, 366, 88, paper);
    const name = this.label(this.root, "", 24, top + 5, 232, 22, 16);
    name.isBold = true;
    if (onHome) this.button("退出登录", 266, top + 7, 100, 44, () => this.screen.signOut());
    else {
      this.button("我的持仓", 266, top + 7, 100, 38, () => this.openPortfolio());
      this.button("活动订单", 266, top + 47, 100, 36, () => {
        if (!this.navigation.openOrders(this.signedIn)) return;
        this.build();
        void this.screen.refreshAccountData();
      });
    }
    const cash = this.label(this.root, "", 24, top + 29, 232, 24, 15);
    const holdings = this.label(this.root, "", 24, top + 55, onHome ? 342 : 232, 25, 14);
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
    this.box(this.root, "Quotes", 12, top, 366, H - top - 16, paper);
    const list = this.scrollBox("Quote rows", 24, top + 50, 342, H - top - 100);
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
    this.label(this.root, this.signedIn ? "滑动查看更多" : "上下滑动 · 点商品查看详情。", 24, H - 52, this.signedIn ? 114 : 342, 23, 14, muted);
    if (this.signedIn) {
      this.button("二手市场", 144, H - 59, 106, 36, () => this.openLiving("二手"));
      this.button("住房市场", 258, H - 59, 108, 36, () => this.openLiving("住房"));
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
