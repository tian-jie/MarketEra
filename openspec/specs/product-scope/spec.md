# product-scope Specification

## Purpose

界定本期已经关闭的能力，以及不得当作验收的历史材料和未确认提案。尚未启用的公司与股市不得提前实现或验收。

## Requirements

### Requirement: Closed capabilities stay unavailable
本期 MUST NOT 提供企业、公司股市、住房建造维修租赁交易、玩家或机器人个人消费、金融贷款和银行存款利息。商品市场 MUST NOT 提供期货。玩家之间 MUST NOT 通过本规格新增定向转账或赠送。上述能力在专门变更归档前 MUST 保持关闭。

#### Scenario: Housing has no entry
- **WHEN** 玩家使用本期新世界的网页或经营接口
- **THEN** 没有住房入口、初始房源或住房交易

### Requirement: Retired material is not acceptance
旧版虚拟商业街区的阶段门禁、店铺、信誉、商会、分期、三个市场、旧经济参数、旧接口和旧决策 MUST NOT 作为交易版需求或验收。衣食住评审中的自动进餐、维修曲线和生活日预算是未确认建议，MUST NOT 写成现行规则。双市场产品方案和可研里的工资、维修件、运送包及成本数字是未确认提案，MUST NOT 写成现行参数。`MarketEra.Sim --city-rations` 在旧报价和一次补满 30 天储备规则下产生的 140 日数字 MUST NOT 作为现行验收阈值，除非按现行机器人与城市规则重新运行并更新规格。旧店铺场景模拟退出码为 0 MUST 只表示运行完成，MUST NOT 表示交易版经济验收通过。

#### Scenario: Old ration report does not set the price target
- **WHEN** 验收现行城市采购或机器人报价
- **THEN** 不得用尚未重跑的 140 日收盘价或满足率作为通过标准

### Requirement: Future dual market is not enabled
已确认的远期方向是：商品现货与公司流通股分成两个市场，连接同一个经营经济，但标的和交割资产不同；商品成交交割金币和库存；股票成交不交割公司库存。公司治理、上市条件和远期参数尚未确认。在对应变更归档前，系统 MUST NOT 实现该股市或公司实体。本规格 MUST NOT 把该方向当作本期验收。

#### Scenario: Current world has no equity book
- **WHEN** 检查本期游戏 API 和网页导航
- **THEN** 不存在公司股市、流通股持仓或股票下单入口
