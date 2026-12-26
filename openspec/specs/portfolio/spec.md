# portfolio Specification

## Purpose

持仓展示可用数量、加权成本、估值和已实现盈亏。卖出必须通过限价单完成，点击卖出本身不提交，也不保证成交。

## Requirements

### Requirement: Holdings expose available quantity and average cost
持仓 MUST 展示总数量、扣除冻结后的可用数量、平均成本、估值和未实现盈亏。买入成交额及佣金 MUST 计入成本；卖出 MUST 按数量比例扣减成本，剩余持仓平均成本保持不变。卖出已实现盈亏 MUST 等于成交额减卖出佣金再减分摊成本。成本未知时 MUST 保持未知，清仓后重新买入才开始累计。恢复存档时已有成本和成交 MUST 保留，缺失部分 MUST NOT 补算。

#### Scenario: Partial sale keeps the remaining average cost
- **WHEN** 持仓有已知平均成本，并卖出其中一部分
- **THEN** 剩余数量的平均成本与卖出前相同，已实现盈亏只分摊被卖出的成本

### Requirement: Valuation prefers the bid
当前市值 MUST 等于总持仓量乘估值单价。有买一时估值 MUST 使用买一，否则 MUST 回退到最后行情价，并标明使用了回退价格。该估值 MUST NOT 表示全部持仓都能按此价成交。网页资产估值 MUST 为总现金加商品持仓估值，MUST NOT 把独立耐久物品另行计价。

#### Scenario: No bid uses the last trade
- **WHEN** 持仓商品没有买一，但有最后成交价
- **THEN** 估值使用最后成交价，并标记为回退价格

### Requirement: Sell from holdings is a confirmed limit order
「我的持仓」MUST 能为有持仓的商品打开限价卖单。商品和卖出方向 MUST 固定。点击卖出 MUST NOT 立即成交或提交订单。可卖数量 MUST 取可用数量；可用数量为零或持仓数据不可用时入口 MUST 禁用。确认 MUST 使用现有卖出限价接口，并再次按最新可用数量和涨跌停校验。

#### Scenario: Sell click only opens the form
- **WHEN** 玩家在持仓卡片点击「卖出」
- **THEN** 打开该商品的限价卖单页，且尚未提交订单

### Requirement: Trade history is the account's own fills
成交记录 MUST 只包含本账号实际成交，按从新到旧分页，一张订单可以有多笔。未成交订单和他人成交 MUST NOT 出现。买入成交的已实现盈亏 MUST 为空。

#### Scenario: Open order is absent from fills
- **WHEN** 账号有未成交活动订单，且没有新的实际成交
- **THEN** 成交记录不包含该活动订单
