# account-session Specification

## Purpose

玩家用用户名和密码建立仅在本次 API 进程内有效的会话。服务端只保存密码哈希，重启后必须用原账号重新登录。

## Requirements

### Requirement: First visit offers login or registration
没有会话时，客户端 MUST 引导登录或创建用户。创建用户 MUST 提交用户名和密码，并保存用户名与密码哈希。之后 MUST 能用同一用户名和密码登录。

#### Scenario: New account can sign in again
- **WHEN** 用户创建账号后 API 重启，并用原用户名和密码调用登录
- **THEN** 登录成功，且存储中没有明文密码

### Requirement: Session does not survive an API restart
会话令牌 MUST 只存在于 API 进程内存。重启或令牌失效后，客户端 MUST 用原账号重新登录。用户名和密码规则本期 MUST NOT 收紧，也 MUST NOT 引入完整用户体系。

#### Scenario: Restart drops the token
- **WHEN** API 进程重启
- **THEN** 重启前的令牌不能再访问需要登录的接口，原账号仍可重新登录

### Requirement: New player starts with cash and no holdings
新真人账号 MUST 获得 1,000,000 分（10,000 金币）且没有持仓。金额在协议中 MUST 使用整数分。

#### Scenario: Fresh account balance
- **WHEN** 一个新用户名创建成功
- **THEN** 该账号现金为 1,000,000 分，持仓为空

### Requirement: Successful authentication records last login
成功创建账号或成功登录 MUST 记录该次认证的墙钟时间。失败登录 MUST NOT 更新该时间。会话令牌 MUST 仍只存在于当前 API 进程。重启后原令牌 MUST NOT 继续有效，原账号 MUST 仍可重新登录，最近认证时间 MUST 保留。存储 MUST NOT 因此保存明文密码。

#### Scenario: Registration and login update the timestamp
- **WHEN** 用户创建账号，API 重启后用原用户名和密码再次登录
- **THEN** 两次成功认证都更新最近认证时间，重启前的令牌不能再访问需要登录的接口

#### Scenario: A failed login leaves the timestamp
- **WHEN** 已有账号使用错误密码登录
- **THEN** 最近认证时间保持失败前的值
