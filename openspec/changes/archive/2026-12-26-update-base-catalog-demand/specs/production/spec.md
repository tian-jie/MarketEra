# Spec Delta

## MODIFIED Requirements

### Requirement: New worlds seed the default catalog
空存储的新世界 MUST 按默认目录写入初始参考价、批产量、工时、工费、耗材和工具耐久。相对本次变更前的默认目录，只有三行耗材增加：首饰增加普通衣服 24，装饰品增加普通衣服 24，精致家具增加普通衣服 72 和装饰品 2。其余商品的初始参考价、产量、工时、工费、工具耐久和耗材 MUST 保持不变。初始参考价只是新世界基准，MUST NOT 覆盖已有世界，也 MUST NOT 改写已有行情或历史成交。原料成本、工费和每小时增值只用于核算参考价，MUST NOT 在运行时另收。基础口粮初始参考价 MUST 为 3,100 分（31 金币）。

#### Scenario: Fresh world uses the ration reference
- **WHEN** 空存储初始化新世界
- **THEN** 基础口粮初始参考价为 3,100 分，且四种原料可按原产量和 1 游戏小时采集

#### Scenario: Fresh world adds the luxury inputs
- **WHEN** 空存储初始化新世界
- **THEN** 首饰和装饰品的耗材都含 24 件普通衣服，精致家具的耗材含 72 件普通衣服和 2 件装饰品，这三行的初始参考价仍分别是 148,100、174,516 和 401,048 分

#### Scenario: Saved recipes stay on the previous inputs
- **WHEN** 已有世界保存的首饰配方没有普通衣服耗材，且用本次默认目录启动
- **THEN** 该世界的首饰配方、行情和在制批次保持原样
