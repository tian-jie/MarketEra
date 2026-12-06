using System;
using System.Numerics;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketEra.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeTradingWorld : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trading_worlds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Hour = table.Column<long>(type: "bigint", nullable: false),
                    LastOrderId = table.Column<long>(type: "bigint", nullable: false),
                    BotStartingInventoryApplied = table.Column<bool>(type: "boolean", nullable: false),
                    HasOrders = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_worlds", x => x.Id);
                    table.CheckConstraint("ck_trading_world_singleton", "\"Id\" = 1");
                });

            migrationBuilder.CreateTable(
                name: "trading_bots",
                columns: table => new
                {
                    Index = table.Column<int>(type: "integer", nullable: false),
                    Cash = table.Column<long>(type: "bigint", nullable: false),
                    WorldId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_bots", x => x.Index);
                    table.ForeignKey(
                        name: "FK_trading_bots_trading_worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "trading_worlds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_markets",
                columns: table => new
                {
                    Category = table.Column<string>(type: "text", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    MidFen = table.Column<long>(type: "bigint", nullable: false),
                    MidFractionNanofen = table.Column<int>(type: "integer", nullable: false),
                    Bought = table.Column<long>(type: "bigint", nullable: false),
                    Sold = table.Column<long>(type: "bigint", nullable: false),
                    PreviousClose = table.Column<long>(type: "bigint", nullable: true),
                    Open = table.Column<long>(type: "bigint", nullable: true),
                    Close = table.Column<long>(type: "bigint", nullable: true),
                    DayPreviousClose = table.Column<long>(type: "bigint", nullable: true),
                    HasIntraday = table.Column<bool>(type: "boolean", nullable: false),
                    HasCandles = table.Column<bool>(type: "boolean", nullable: false),
                    TurnoverBuy = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    TurnoverSell = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    TurnoverAuction = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    WorldId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_markets", x => x.Category);
                    table.ForeignKey(
                        name: "FK_trading_markets_trading_worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "trading_worlds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_players",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Cash = table.Column<long>(type: "bigint", nullable: false),
                    HasTrades = table.Column<bool>(type: "boolean", nullable: false),
                    WorldId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_players", x => x.Id);
                    table.ForeignKey(
                        name: "FK_trading_players_trading_worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "trading_worlds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_bot_holdings",
                columns: table => new
                {
                    BotIndex = table.Column<int>(type: "integer", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    CostBasis = table.Column<decimal>(type: "numeric", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_bot_holdings", x => new { x.BotIndex, x.Category });
                    table.ForeignKey(
                        name: "FK_trading_bot_holdings_trading_bots_BotIndex",
                        column: x => x.BotIndex,
                        principalTable: "trading_bots",
                        principalColumn: "Index",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_trading_bot_holdings_trading_markets_Category",
                        column: x => x.Category,
                        principalTable: "trading_markets",
                        principalColumn: "Category",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trading_daily_candles",
                columns: table => new
                {
                    Category = table.Column<string>(type: "text", nullable: false),
                    Day = table.Column<long>(type: "bigint", nullable: false),
                    Occurrence = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: true),
                    Open = table.Column<long>(type: "bigint", nullable: false),
                    High = table.Column<long>(type: "bigint", nullable: false),
                    Low = table.Column<long>(type: "bigint", nullable: false),
                    Close = table.Column<long>(type: "bigint", nullable: false),
                    PreviousClose = table.Column<long>(type: "bigint", nullable: true),
                    TurnoverBuy = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    TurnoverSell = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    TurnoverAuction = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_daily_candles", x => new { x.Category, x.Day, x.Occurrence });
                    table.ForeignKey(
                        name: "FK_trading_daily_candles_trading_markets_Category",
                        column: x => x.Category,
                        principalTable: "trading_markets",
                        principalColumn: "Category",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_intraday_points",
                columns: table => new
                {
                    Category = table.Column<string>(type: "text", nullable: false),
                    Hour = table.Column<int>(type: "integer", nullable: false),
                    Occurrence = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: true),
                    Price = table.Column<long>(type: "bigint", nullable: false),
                    TurnoverBuy = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    TurnoverSell = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    TurnoverAuction = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_intraday_points", x => new { x.Category, x.Hour, x.Occurrence });
                    table.ForeignKey(
                        name: "FK_trading_intraday_points_trading_markets_Category",
                        column: x => x.Category,
                        principalTable: "trading_markets",
                        principalColumn: "Category",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_price_history",
                columns: table => new
                {
                    Category = table.Column<string>(type: "text", nullable: false),
                    Hour = table.Column<long>(type: "bigint", nullable: false),
                    Occurrence = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: true),
                    Price = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_price_history", x => new { x.Category, x.Hour, x.Occurrence });
                    table.ForeignKey(
                        name: "FK_trading_price_history_trading_markets_Category",
                        column: x => x.Category,
                        principalTable: "trading_markets",
                        principalColumn: "Category",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_accounts",
                columns: table => new
                {
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Username = table.Column<string>(type: "text", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_accounts", x => x.PlayerId);
                    table.ForeignKey(
                        name: "FK_trading_accounts_trading_players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "trading_players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_fills",
                columns: table => new
                {
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Hour = table.Column<long>(type: "bigint", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    Side = table.Column<string>(type: "text", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Price = table.Column<long>(type: "bigint", nullable: false),
                    Total = table.Column<long>(type: "bigint", nullable: false),
                    Cash = table.Column<long>(type: "bigint", nullable: false),
                    RealizedPnl = table.Column<BigInteger>(type: "numeric(39,0)", nullable: true),
                    Fee = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_fills", x => new { x.PlayerId, x.Position });
                    table.ForeignKey(
                        name: "FK_trading_fills_trading_markets_Category",
                        column: x => x.Category,
                        principalTable: "trading_markets",
                        principalColumn: "Category",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trading_fills_trading_players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "trading_players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_orders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    Side = table.Column<string>(type: "text", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    LimitPrice = table.Column<long>(type: "bigint", nullable: false),
                    Remaining = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Hour = table.Column<long>(type: "bigint", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: true),
                    BotIndex = table.Column<int>(type: "integer", nullable: true),
                    FilledNotional = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_orders", x => x.Id);
                    table.CheckConstraint("ck_trading_order_owner", "(\"PlayerId\" IS NULL) <> (\"BotIndex\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_trading_orders_trading_bots_BotIndex",
                        column: x => x.BotIndex,
                        principalTable: "trading_bots",
                        principalColumn: "Index",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trading_orders_trading_markets_Category",
                        column: x => x.Category,
                        principalTable: "trading_markets",
                        principalColumn: "Category",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trading_orders_trading_players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "trading_players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trading_player_holdings",
                columns: table => new
                {
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    CostBasis = table.Column<decimal>(type: "numeric", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trading_player_holdings", x => new { x.PlayerId, x.Category });
                    table.ForeignKey(
                        name: "FK_trading_player_holdings_trading_markets_Category",
                        column: x => x.Category,
                        principalTable: "trading_markets",
                        principalColumn: "Category",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trading_player_holdings_trading_players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "trading_players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trading_accounts_Username",
                table: "trading_accounts",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trading_bot_holdings_Category",
                table: "trading_bot_holdings",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_trading_bots_WorldId",
                table: "trading_bots",
                column: "WorldId");

            migrationBuilder.CreateIndex(
                name: "IX_trading_fills_Category",
                table: "trading_fills",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_trading_markets_WorldId_Position",
                table: "trading_markets",
                columns: new[] { "WorldId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_trading_orders_BotIndex",
                table: "trading_orders",
                column: "BotIndex");

            migrationBuilder.CreateIndex(
                name: "IX_trading_orders_Category",
                table: "trading_orders",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_trading_orders_PlayerId",
                table: "trading_orders",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_trading_player_holdings_Category",
                table: "trading_player_holdings",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_trading_players_WorldId",
                table: "trading_players",
                column: "WorldId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trading_accounts");

            migrationBuilder.DropTable(
                name: "trading_bot_holdings");

            migrationBuilder.DropTable(
                name: "trading_daily_candles");

            migrationBuilder.DropTable(
                name: "trading_fills");

            migrationBuilder.DropTable(
                name: "trading_intraday_points");

            migrationBuilder.DropTable(
                name: "trading_orders");

            migrationBuilder.DropTable(
                name: "trading_player_holdings");

            migrationBuilder.DropTable(
                name: "trading_price_history");

            migrationBuilder.DropTable(
                name: "trading_bots");

            migrationBuilder.DropTable(
                name: "trading_players");

            migrationBuilder.DropTable(
                name: "trading_markets");

            migrationBuilder.DropTable(
                name: "trading_worlds");
        }
    }
}
