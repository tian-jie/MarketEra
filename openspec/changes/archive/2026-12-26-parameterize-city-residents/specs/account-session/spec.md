# Spec Delta

## ADDED Requirements

### Requirement: Successful authentication records last login
成功创建账号或成功登录 MUST 记录该次认证的墙钟时间。失败登录 MUST NOT 更新该时间。会话令牌 MUST 仍只存在于当前 API 进程。重启后原令牌 MUST NOT 继续有效，原账号 MUST 仍可重新登录，最近认证时间 MUST 保留。存储 MUST NOT 因此保存明文密码。

#### Scenario: Registration and login update the timestamp
- **WHEN** 用户创建账号，API 重启后用原用户名和密码再次登录
- **THEN** 两次成功认证都更新最近认证时间，重启前的令牌不能再访问需要登录的接口

#### Scenario: A failed login leaves the timestamp
- **WHEN** 已有账号使用错误密码登录
- **THEN** 最近认证时间保持失败前的值
