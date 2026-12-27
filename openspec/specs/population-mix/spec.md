# population-mix Specification

## Purpose

管理员设定机器人数量和居民比率，系统在每轮城市需求开始时按近七日登录的玩家锁定居民数。

## Requirements

### Requirement: Admin sets the population mix
管理端 MUST 允许管理员同时提交机器人数量和居民比率。机器人数量 MUST 是闭区间 0 到 10000 的整数。居民比率 MUST 是闭区间 0 到 100 的十进制数，最多 4 位小数。保存成功后 MUST 立即按该机器人数量调整在岗与休眠，MUST NOT 删除机器人。本轮已经锁定的居民数和已经产生的城市缺口 MUST NOT 因这次保存而改变。若按当前近 7 日活跃玩家数和新参数推算的下一轮锁定居民数大于 0，且与本轮锁定居民数不同，七种需求商品的入库库存 MUST 立即按 `本轮库存 × 推算居民数 ÷ 本轮锁定居民数` 等比缩放（一半远离零取整），以保留各商品库存可用天数；推算居民数为 0 时 MUST NOT 改写库存。浮动需求的千分件结转 MUST NOT 因缩放而改变。

#### Scenario: Valid mix is saved
- **WHEN** 管理员提交机器人数量 80 和居民比率 1，且当前本轮居民数已经锁定
- **THEN** 两个参数保存成功，本轮居民数和本轮缺口保持保存前的值

#### Scenario: Mix rescales warehouse stock to preserve coverage
- **WHEN** 本轮锁定居民数为 160、基础口粮库存为 3,200，管理员把机器人数量改为 80、居民比率改为 1 并保存成功，且没有近 7 日活跃玩家
- **THEN** 本轮居民数仍为 160、本轮口粮缺口不变，基础口粮库存变为 1,600

#### Scenario: Out of range mix is rejected
- **WHEN** 管理员提交负数、超过上限、或居民比率多于 4 位小数
- **THEN** 机器人数量、居民比率、在岗状态和本轮居民数都保持原值

### Requirement: Resident count is fixed at each ration hour
每个口粮需求小时（第 1、25、49… 游戏小时）开始时，系统 MUST 锁定居民数，取 `(近 7 日活跃玩家数 + 机器人数量) × 居民比率` 后按一半远离零取整。配比 MUST 使用管理员填写的机器人数量，MUST NOT 使用当时在岗台数。该锁定值 MUST 一直用到下一轮口粮需求小时之前。居民数为 0 MUST 是合法结果。

#### Scenario: Ratio scales users plus the configured bot count
- **WHEN** 口粮需求小时开始时，近 7 日活跃玩家为 2，机器人数量为 80，居民比率为 1
- **THEN** 本轮锁定居民数为 82

#### Scenario: Dormant bots still count through the configured total
- **WHEN** 实际存在 160 个机器人但管理员填写的机器人数量为 80，活跃玩家为 0，居民比率为 1
- **THEN** 本轮锁定居民数为 80

#### Scenario: Half rounds away from zero
- **WHEN** 活跃玩家为 1，机器人数量为 0，居民比率为 0.5
- **THEN** 本轮锁定居民数为 1

### Requirement: Active players logged in during seven wall-clock days
活跃玩家 MUST 是最近 168 个墙钟小时内成功注册或成功登录过的玩家账号，同一账号只计一次。城市买家和机器人 MUST NOT 计入。失败登录 MUST NOT 更新最近认证时间。没有认证时间的账号 MUST NOT 计入。7 日 MUST 按墙钟计算，MUST NOT 按游戏日折算。

#### Scenario: A login inside the window counts once
- **WHEN** 同一玩家在过去 168 个墙钟小时内登录两次，且没有其他玩家登录
- **THEN** 活跃玩家数为 1

#### Scenario: An older login drops out
- **WHEN** 某玩家最后一次成功登录早于 168 个墙钟小时之前
- **THEN** 该玩家不计入活跃玩家

### Requirement: Missing mix uses the current defaults
没有单独保存过人口参数的世界 MUST 使用机器人数量 160 和居民比率 1。空存储初始化后，在首轮需求锁定前 MUST 仍表现为 160 名居民。旧账号缺少认证时间时 MUST 不计入活跃玩家，直到该账号再次成功注册或登录。

#### Scenario: Default mix reproduces 160 residents
- **WHEN** 新世界到达第 1 游戏小时，机器人数量为 160，居民比率为 1，且没有活跃玩家
- **THEN** 锁定居民数为 160
