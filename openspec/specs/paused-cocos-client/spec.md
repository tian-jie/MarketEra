# paused-cocos-client Specification

## Purpose

Cocos Creator 客户端暂停开发，但仓库保留可回归的源码和既有发布链路。活跃界面见 web-client。

## Requirements

### Requirement: Cocos development is paused
`cocos/` 与 `client/minigame` MUST 保留在仓库并可回归，MUST NOT 作为活跃界面开发目标。`client/minigame` MUST 只提供 TypeScript 源码，不是完整 Creator 工程，也不是微信构建产物。`npm install` MUST NOT 被当作构建或启动游戏。微信小游戏构建若继续使用，MUST 导入 Creator 生成的平台产物，MUST NOT 直接导入该源码目录。

#### Scenario: Source directory is not a Creator project
- **WHEN** 操作者把 `client/minigame/` 当作 Creator 工程打开
- **THEN** 它不能作为已配置场景的工程运行，需要先放入独立 Creator 3.x 工程再导入脚本

### Requirement: Import keeps five runtime scripts
导入到 Creator 的运行脚本 MUST 包含 `PlayScreen.ts`、`api.ts`、`market-screen.ts`、`market-stream.ts` 和 `view.ts`。MUST NOT 导入 Node 测试文件。`.meta` MUST 留在 Creator 工程内。可选硬链接 MUST 使用同一文件系统上的文件硬链接，MUST NOT 使用符号链接，也 MUST NOT 用硬链接覆盖尚未备份的目标文件。硬链接只共享这些 `.ts` 文件；原子保存、Git 或复制可能断开链接，断开后 MUST 重新建立，MUST NOT 假定永久同步。新增源码文件 MUST 单独建立链接。恢复普通复制前 MUST 先备份，并只移除目标工程中的链接文件。

#### Scenario: Hard link shares the inode
- **WHEN** 在同一文件系统上按硬链接方式导入 `PlayScreen.ts`
- **THEN** 仓库路径和 Creator 路径显示相同 inode，且链接计数至少为 2

### Requirement: Paused client still follows the game API
本地预览的 Api Base Url MUST 指向可访问的游戏 API，默认 `http://127.0.0.1:5000`。手机 MUST NOT 把 `127.0.0.1` 当作开发机。微信发布 MUST 使用已配置的 HTTPS request 合法域名和 WSS socket 合法域名。客户端 MUST 用用户名和密码登录，MUST NOT 调用 `wx.login()`。界面 MUST 使用简体中文。访客约每 15 秒轮询。登录后 MUST 按 market-stream 连接行情；推送不可用时 MUST 回退轮询。核对后才提交限价单。刷新 MUST 只请求数据，MUST NOT 推进世界时间。构建成功 MUST NOT 被当作开发 API 可以公开部署。

#### Scenario: WeChat login is not used
- **WHEN** Cocos 客户端在微信环境登录游戏
- **THEN** 它提交用户名和密码，不调用 `wx.login()`
