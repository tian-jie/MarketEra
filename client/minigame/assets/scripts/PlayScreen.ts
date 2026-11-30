import {
  _decorator,
  Button,
  Canvas,
  Color,
  Component,
  EditBox,
  Graphics,
  Label,
  Layers,
  Mask,
  Node,
  ScrollView,
  sys,
  UITransform,
} from "cc";
import {
  advanceWorld,
  buildAcceptNpcContractBody,
  createDevSession,
  createGuild,
  createPlayer,
  devPlayerStorageKey,
  getLeaderboardAssets,
  getLeaderboardReputation,
  getLedger,
  getMarket,
  getOpsDaily,
  getPlayer,
  getWorld,
  isWeChatGame,
  joinGuild,
  postAction,
  postGuildMessage,
  signInWithWeChat,
} from "./api.ts";
import { setLocale, t } from "./locale/index.ts";
import {
  type MenuCategory,
  buttonsForLevel,
} from "./menu.ts";
import {
  formatActionStatus,
  formatBoard,
  formatOpsDailyAppend,
  ticksUntilDayEnd,
  type BoardLedgerLine,
  type BoardMarketCategory,
  type BoardPlayer,
} from "./view.ts";

const { ccclass, property } = _decorator;

@ccclass("PlayScreen")
export class PlayScreen extends Component {
  @property(Label) statusLabel: Label | null = null;
  @property(EditBox) baseUrlBox: EditBox | null = null;
  @property(EditBox) tokenBox: EditBox | null = null;
  @property(EditBox) playerIdBox: EditBox | null = null;
  @property apiBaseUrl = "http://127.0.0.1:5000";

  private baseUrl = "";
  private token = "";
  private playerId = "";
  private signingIn = false;
  private loginIdInput: EditBox | null = null;
  private uiRoot: Node = null!;
  private layoutRoot: Node | null = null;
  private boardLabel: Label | null = null;
  private boardScroll: ScrollView | null = null;
  private boardText = "";
  private menuLevel: MenuCategory | "root" = "root";

  start() {
    this.node.layer = Layers.Enum.UI_2D;
    this.ensureUi();
    this.wireButtons();
    this.uiRoot.on(Node.EventType.SIZE_CHANGED, this.resizeUi, this);
    this.readInputs();
    if (isWeChatGame() || this.savedPlayerId()) void this.login();
    else void this.refreshBoard();
    console.log("[PlayScreen] UI ready");
    console.log(`[PlayScreen] canvas root: ${this.uiRoot.name}, layer: ${this.uiRoot.layer}`);
  }

  onDestroy() {
    this.uiRoot?.off(Node.EventType.SIZE_CHANGED, this.resizeUi, this);
  }

  private getCanvasRoot(): Node {
    let cur: Node | null = this.node;
    while (cur) {
      if (cur.getComponent(Canvas)) return cur;
      cur = cur.parent;
    }
    const scene = this.node.scene;
    const named = scene?.getChildByName("Canvas");
    if (named) return named;
    return this.node;
  }

  private applyUi2DLayer(node: Node) {
    node.layer = Layers.Enum.UI_2D;
  }

  private resizeUi() {
    const status = this.statusLabel?.string;
    this.ensureUi();
    this.wireButtons();
    if (status) this.setStatus(status);
  }

  private styleLabel(label: Label, text: string, fontSize: number) {
    label.string = text;
    label.fontSize = fontSize;
    label.lineHeight = fontSize + 6;
    label.useSystemFont = true;
    label.color = new Color(28, 42, 39, 255);
    label.overflow = Label.Overflow.CLAMP;
    label.horizontalAlign = Label.HorizontalAlign.LEFT;
    label.verticalAlign = Label.VerticalAlign.CENTER;
  }

  private uiNode(parent: Node, name: string, width: number, height: number, x = 0, y = 0) {
    const node = new Node(name);
    this.applyUi2DLayer(node);
    node.addComponent(UITransform)!.setContentSize(width, height);
    node.setPosition(x, y, 0);
    parent.addChild(node);
    return node;
  }

  private fill(node: Node, color: Color, radius = 0) {
    const { width, height } = node.getComponent(UITransform)!.contentSize;
    const graphics = node.addComponent(Graphics)!;
    graphics.fillColor = color;
    graphics.roundRect(-width / 2, -height / 2, width, height, radius);
    graphics.fill();
  }

  private ensureUi() {
    this.uiRoot = this.getCanvasRoot();
    const loginDraft = this.loginIdInput?.string;
    this.loginIdInput = null;
    this.layoutRoot?.removeFromParent();
    this.layoutRoot?.destroy();

    const canvasSize = this.uiRoot.getComponent(UITransform)?.contentSize;
    const canvasWidth = canvasSize?.width || 390;
    const canvasHeight = canvasSize?.height || 844;
    const scale = Math.min(canvasWidth / 390, canvasHeight / 620);
    const width = Math.min(460, canvasWidth / scale);
    const height = canvasHeight / scale;
    const root = this.uiNode(this.uiRoot, "MobileLayout", width, height);
    root.setScale(scale, scale, 1);
    this.layoutRoot = root;
    this.fill(root, new Color(232, 239, 234, 255));

    const inset = 16;
    const top = height / 2 - 52;
    const bottom = -height / 2 + 32;
    const innerWidth = width - inset * 2;
    const gap = 8;
    const buttonHeight = 54;
    const buttonWidth = (innerWidth - gap) / 2;
    const buttons = buttonsForLevel(this.menuLevel).filter(({ name }) => name !== "BtnNewPlayer" || !isWeChatGame());
    const rows = Math.ceil(buttons.length / 2);
    const actionsTop = bottom + rows * buttonHeight + (rows - 1) * gap;
    const showLoginInput = this.menuLevel === "shop" && !isWeChatGame() && !this.playerIdBox;
    const bodyTop = top - 108;
    const boardTop = bodyTop - (showLoginInput ? 54 : 0);
    const boardBottom = actionsTop + 16;

    const header = this.uiNode(root, "Header", width, 148, 0, height / 2 - 74);
    this.fill(header, new Color(24, 58, 51, 255));
    const title = this.uiNode(root, "Title", innerWidth, 36, 0, top - 18).addComponent(Label)!;
    this.styleLabel(title, "MarketEra", 28);
    title.isBold = true;
    title.color = new Color(250, 249, 240, 255);

    const status = this.uiNode(root, "StatusLabel", innerWidth, 44, 0, top - 62).addComponent(Label)!;
    this.styleLabel(status, "", 14);
    status.enableWrapText = true;
    status.color = new Color(218, 234, 221, 255);
    this.statusLabel = status;

    if (showLoginInput) {
      const inputNode = this.uiNode(root, "LoginPlayerId", innerWidth, 46, 0, bodyTop - 23);
      const inputBackground = this.uiNode(inputNode, "Background", innerWidth, 46);
      this.fill(inputBackground, new Color(253, 252, 246, 255), 8);
      const input = inputNode.addComponent(EditBox)!;
      input.inputMode = EditBox.InputMode.SINGLE_LINE;
      input.maxLength = 128;
      const text = this.uiNode(inputNode, "Text", innerWidth - 24, 42).addComponent(Label)!;
      this.styleLabel(text, "", 16);
      const placeholder = this.uiNode(inputNode, "Placeholder", innerWidth - 24, 42).addComponent(Label)!;
      this.styleLabel(placeholder, t("auth.playerId"), 16);
      placeholder.color = new Color(73, 91, 85, 255);
      input.textLabel = text;
      input.placeholderLabel = placeholder;
      input.string = loginDraft ?? (this.playerId || this.savedPlayerId());
      this.loginIdInput = input;
    }

    const boardHeight = boardTop - boardBottom;
    const board = this.uiNode(root, "Board", innerWidth, boardHeight, 0, (boardTop + boardBottom) / 2);
    this.fill(board, new Color(253, 252, 246, 255), 8);
    const scroll = board.addComponent(ScrollView)!;
    scroll.horizontal = false;
    const viewport = this.uiNode(board, "View", innerWidth - 24, boardHeight - 24);
    viewport.addComponent(Mask)!;
    const content = this.uiNode(viewport, "Content", innerWidth - 24, boardHeight - 24);
    content.getComponent(UITransform)!.setAnchorPoint(0.5, 1);
    content.setPosition(0, (boardHeight - 24) / 2, 0);
    scroll.content = content;
    this.boardScroll = scroll;
    const boardNode = this.uiNode(content, "BoardLabel", innerWidth - 24, 22);
    boardNode.getComponent(UITransform)!.setAnchorPoint(0.5, 1);
    this.boardLabel = boardNode.addComponent(Label)!;
    this.styleLabel(this.boardLabel, "", 16);
    this.boardLabel.overflow = Label.Overflow.RESIZE_HEIGHT;
    this.boardLabel.enableWrapText = true;
    this.boardLabel.verticalAlign = Label.VerticalAlign.TOP;
    this.setBoard(this.boardText);

    for (const [index, { name, key }] of buttons.entries()) {
      const x = (index % 2 === 0 ? -1 : 1) * (buttonWidth + gap) / 2;
      const y = actionsTop - buttonHeight / 2 - Math.floor(index / 2) * (buttonHeight + gap);
      const buttonNode = this.uiNode(root, name, buttonWidth, buttonHeight, x, y);
      const secondary = name === "BtnBack" || name.startsWith("BtnLang");
      this.fill(buttonNode, secondary ? new Color(207, 223, 212, 255) : new Color(33, 91, 77, 255), 8);
      const caption = this.uiNode(buttonNode, "Caption", buttonWidth - 20, buttonHeight - 8);
      const label = caption.addComponent(Label)!;
      this.styleLabel(label, t(name === "BtnDevLogin" ? (isWeChatGame() ? "auth.wechat" : "auth.login") : key), 15);
      label.enableWrapText = true;
      label.horizontalAlign = Label.HorizontalAlign.CENTER;
      if (!secondary) label.color = new Color(255, 255, 250, 255);
      const button = buttonNode.addComponent(Button)!;
      button.target = buttonNode;
      button.transition = Button.Transition.SCALE;
      button.zoomScale = 0.97;
    }
  }

  private rebuildUi() {
    this.ensureUi();
    this.wireButtons();
    void this.refreshBoard();
  }

  private goRoot() {
    this.menuLevel = "root";
    this.rebuildUi();
  }

  private openCategory(category: MenuCategory) {
    this.menuLevel = category;
    this.rebuildUi();
  }

  private wireButtons() {
    const map: Record<string, () => void> = {
      BtnLangZh: () => {
        setLocale("zh-CN");
        this.rebuildUi();
      },
      BtnLangEn: () => {
        setLocale("en-US");
        this.rebuildUi();
      },
      BtnBack: () => this.goRoot(),
      BtnCatShop: () => this.openCategory("shop"),
      BtnCatTrade: () => this.openCategory("trade"),
      BtnCatProduce: () => this.openCategory("produce"),
      BtnCatFinance: () => this.openCategory("finance"),
      BtnCatGuild: () => this.openCategory("guild"),
      BtnCatWorld: () => this.openCategory("world"),
      BtnDevLogin: () => this.login(),
      BtnRefreshPlayer: () => this.refreshPlayer(),
      BtnLedger: () => this.refreshPlayer(),
      BtnBuyNpc: () => this.act({ type: "buyFromNpc", category: "grain", quantity: 1 }),
      BtnSellNpc: () => this.act({ type: "sellToNpc", category: "grain", quantity: 1 }),
      BtnPlaceBuy: () =>
        this.act({
          type: "placeOrder",
          region: "main",
          side: "buy",
          category: "grain",
          limitPriceFen: 10_000,
          quantity: 1,
        }),
      BtnPlaceSell: () =>
        this.act({
          type: "placeOrder",
          region: "main",
          side: "sell",
          category: "grain",
          limitPriceFen: 10_000,
          quantity: 1,
        }),
      BtnAcceptContract: () => this.act(buildAcceptNpcContractBody("grain", 1)),
      BtnCompleteContract: () => this.act({ type: "completeNpcContract", category: "grain", quantity: 1 }),
      BtnCraft: () => this.act({ type: "processCraft", runs: 1 }),
      BtnTrain: () => this.act({ type: "trainSkill", skill: "commerce", destinationLevel: 1 }),
      BtnMarket: () => this.refreshPlayer(),
      BtnCreateGuild: () => this.createGuildFlow(),
      BtnJoinGuild: () => this.joinGuildFlow(),
      BtnGuildMsg: () => this.guildMessage(),
      BtnGuildDonate: () => this.act({ type: "guildDonate", amountFen: 1000 }),
      BtnGuildBorrow: () => this.act({ type: "guildBorrow", amountFen: 1000 }),
      BtnGuildRepay: () => this.act({ type: "guildRepay", principalAmountFen: 500, interestAmountFen: 0 }),
      BtnInstallment: () => this.act({ type: "setInstallment", dailyAmountFen: 5000 }),
      BtnDrawLoan: () => this.act({ type: "drawLoan", amount: 10_000 }),
      BtnRepayLoan: () => this.act({ type: "repayLoan", principalAmount: 1000, interestAmount: 0 }),
      BtnInsurance: () => this.act({ type: "buyInsurance", riskType: "inventoryMarkdown" }),
      BtnInvest: () => this.act({ type: "invest", principalFen: 1000 }),
      BtnAssetsBoard: () => this.leaderboards(true),
      BtnRepBoard: () => this.leaderboards(false),
      BtnAdvanceTick: () => this.advance(),
      BtnSettleDay: () => this.settleDay(),
      BtnOpsDaily: () => this.opsDaily(),
      BtnNewPlayer: () => this.newPlayer(),
    };

    for (const [name, handler] of Object.entries(map)) {
      const child = this.layoutRoot?.getChildByName(name);
      if (!child?.getComponent(Button)) continue;
      child.on(Button.EventType.CLICK, handler, this);
    }
  }

  private readInputs() {
    this.baseUrl = this.baseUrlBox?.string.trim() || this.apiBaseUrl.trim();
    if (isWeChatGame()) return;
    if (this.tokenBox?.string) this.token = this.tokenBox.string;
    if (this.playerIdBox?.string) this.playerId = this.playerIdBox.string;
  }

  private savedPlayerId() {
    try {
      return sys.localStorage.getItem(devPlayerStorageKey(this.baseUrl)) ?? "";
    } catch {
      return "";
    }
  }

  private rememberPlayerId(playerId: string) {
    try {
      sys.localStorage.setItem(devPlayerStorageKey(this.baseUrl), playerId);
    } catch {
      return;
    }
  }

  private setStatus(text: string) {
    if (this.statusLabel) this.statusLabel.string = text;
  }

  private setBoard(text: string) {
    this.boardText = text;
    const label = this.boardLabel;
    const scroll = this.boardScroll;
    const content = scroll?.content?.getComponent(UITransform);
    const viewport = scroll?.content?.parent?.getComponent(UITransform);
    if (!label || !scroll || !content || !viewport) return;
    label.string = text;
    label.updateRenderData(true);
    const labelSize = label.node.getComponent(UITransform)!.contentSize;
    content.setContentSize(labelSize.width, Math.max(viewport.contentSize.height, labelSize.height));
    scroll.scrollToTop();
  }

  private isLoggedIn(): boolean {
    return Boolean(this.token && this.playerId);
  }

  private async refreshBoard() {
    this.readInputs();
    if (!this.isLoggedIn()) {
      this.setBoard(t(isWeChatGame() ? "auth.wechat" : "auth.signedOut"));
      return;
    }
    try {
      const [world, playerRaw, marketRaw, ledgerRaw] = await Promise.all([
        getWorld(this.baseUrl, this.token),
        getPlayer(this.baseUrl, this.token, this.playerId),
        getMarket(this.baseUrl, this.token, "main"),
        getLedger(this.baseUrl, this.token, this.playerId),
      ]);
      const player = playerRaw as BoardPlayer & { cashFen: number };
      const market = marketRaw as { categories?: BoardMarketCategory[] };
      const ledger = ledgerRaw as BoardLedgerLine[];
      this.setBoard(
        formatBoard(t, {
          loggedIn: true,
          world,
          player,
          marketCategories: market.categories ?? [],
          ledger,
        }),
      );
    } catch (err) {
      this.setBoard(t("auth.refreshFailed"));
      console.warn("[PlayScreen] refreshBoard failed", err);
    }
  }

  private async cashAfterRefresh(): Promise<number> {
    if (!this.isLoggedIn()) return 0;
    const player = (await getPlayer(this.baseUrl, this.token, this.playerId)) as { cashFen: number };
    return player.cashFen;
  }

  private async login() {
    if (this.signingIn) return;
    this.readInputs();
    if (isWeChatGame()) {
      await this.completeLogin(() => signInWithWeChat(this.baseUrl));
    } else {
      const input = this.loginIdInput ?? this.playerIdBox;
      const playerId = input ? input.string.trim() : this.savedPlayerId() || this.playerId;
      if (!playerId) {
        this.setStatus(t("auth.playerId"));
        return;
      }
      await this.completeLogin(async () => ({ playerId, token: await createDevSession(this.baseUrl, playerId) }));
    }
  }

  private async newPlayer() {
    this.readInputs();
    if (isWeChatGame()) return;
    await this.completeLogin(async () => {
      const { id } = (await createPlayer(this.baseUrl, "MyShop", "grain", "sign")) as { id: string };
      this.rememberPlayerId(id);
      return { playerId: id, token: await createDevSession(this.baseUrl, id) };
    });
  }

  private async completeLogin(signIn: () => Promise<{ playerId: string; token: string }>) {
    if (this.signingIn) return;
    this.signingIn = true;
    this.setStatus(t("auth.pending"));
    try {
      const { playerId, token } = await signIn();
      this.playerId = playerId;
      this.token = token;
      if (!isWeChatGame()) {
        this.rememberPlayerId(playerId);
        if (this.loginIdInput) this.loginIdInput.string = playerId;
        if (this.playerIdBox) this.playerIdBox.string = playerId;
        if (this.tokenBox) this.tokenBox.string = token;
      }
      await this.refreshBoard();
      this.setStatus(t("auth.signedIn"));
    } catch (error) {
      this.setStatus(t("auth.failed"));
      if (!this.isLoggedIn()) await this.refreshBoard();
      console.warn("[PlayScreen] sign-in failed", error);
    } finally {
      this.signingIn = false;
    }
  }

  private async refreshPlayer() {
    this.readInputs();
    if (!this.isLoggedIn()) {
      this.setStatus(t("status.setPlayerIdFirst"));
      return;
    }
    await this.refreshBoard();
  }

  private async act(body: object) {
    this.readInputs();
    if (!this.isLoggedIn()) {
      this.setStatus(t("status.setPlayerIdFirst"));
      return;
    }
    const result = (await postAction(this.baseUrl, this.token, this.playerId, body)) as {
      accepted: boolean;
      reason?: string | null;
      cashFen: number;
    };
    if (result.accepted) {
      await advanceWorld(this.baseUrl, this.token, 1);
    }
    await this.refreshBoard();
    const cash = await this.cashAfterRefresh();
    this.setStatus(formatActionStatus(t, result.accepted, result.reason, cash));
  }

  private async createGuildFlow() {
    this.readInputs();
    const g = await createGuild(this.baseUrl, this.token, this.playerId, "MyGuild");
    this.setStatus(JSON.stringify(g));
  }

  private async joinGuildFlow() {
    this.readInputs();
    const guildId = prompt(t("prompt.guildId")) ?? "";
    const g = await joinGuild(this.baseUrl, this.token, this.playerId, guildId);
    this.setStatus(JSON.stringify(g));
  }

  private async guildMessage() {
    this.readInputs();
    const guildId = prompt(t("prompt.guildId")) ?? "";
    const g = await postGuildMessage(
      this.baseUrl,
      this.token,
      this.playerId,
      guildId,
      t("guild.defaultMessage"),
    );
    this.setStatus(JSON.stringify(g));
  }

  private async leaderboards(assets: boolean) {
    this.readInputs();
    const rows = assets
      ? await getLeaderboardAssets(this.baseUrl, this.token)
      : await getLeaderboardReputation(this.baseUrl, this.token);
    this.setStatus(JSON.stringify(rows));
  }

  private async advance() {
    this.readInputs();
    if (!this.isLoggedIn()) {
      this.setStatus(t("status.setPlayerIdFirst"));
      return;
    }
    const w = (await advanceWorld(this.baseUrl, this.token, 1)) as { day: number; tick: number };
    await this.refreshBoard();
    this.setStatus(t("board.dayTick", { day: w.day, tick: w.tick }));
  }

  private async settleDay() {
    this.readInputs();
    if (!this.isLoggedIn()) {
      this.setStatus(t("status.setPlayerIdFirst"));
      return;
    }
    const world = await getWorld(this.baseUrl, this.token);
    const ticks = ticksUntilDayEnd(world.tick);
    await advanceWorld(this.baseUrl, this.token, ticks);
    await this.refreshBoard();
    const ops = (await getOpsDaily(this.baseUrl, this.token)) as Parameters<typeof formatOpsDailyAppend>[1];
    this.setStatus(formatOpsDailyAppend(t, ops));
  }

  private async opsDaily() {
    this.readInputs();
    const d = await getOpsDaily(this.baseUrl, this.token);
    this.setStatus(formatOpsDailyAppend(t, d as Parameters<typeof formatOpsDailyAppend>[1]));
  }
}