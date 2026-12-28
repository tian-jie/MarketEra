# Spec Delta

## MODIFIED Requirements

### Requirement: Compose keeps the internal port private
`npm run docker:game` 与 `npm run docker:admin` MUST 分别构建游戏镜像和管理镜像。`MARKETERA_GAME_POSTGRES` MUST 是游戏容器可访问的 PostgreSQL 连接串。管理容器 MUST 配置 `Admin__Username`、`Admin__PasswordHash` 和 `Admin__TrustedProxy`。`npm run deploy:compose` MUST 启动双容器。Compose MUST 只把游戏端口 5000 和管理端口 5444 映射到宿主机回环地址，游戏内部 5101 MUST 留在容器网络。Compose MUST NOT 生成 TLS 证书。Compose MUST 为游戏容器和管理容器各挂载一个可写日志目录，并把 Serilog 文件路径指到该目录。应用程序目录 MUST 仍然只读。

#### Scenario: Internal admin port is not published
- **WHEN** 使用仓库 Compose 部署
- **THEN** 宿主机没有游戏内部 5101 的公网或宿主机端口映射

#### Scenario: Log directory is writable
- **WHEN** 使用仓库 Compose 部署
- **THEN** 游戏容器和管理容器都能在各自的日志目录中创建日志文件，且挂载的应用程序目录保持只读
