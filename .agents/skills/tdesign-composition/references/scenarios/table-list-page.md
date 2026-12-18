# 表格列表页场景卡

用于后台管理列表、资源列表、数据检索、批量操作和结构化记录浏览。

表格、图标和真实组件红线先查 ``tdesign-design-spec` 的 `references/modules/M05-components-icons-charts.md``；本场景卡只给列表页默认组合。

## 默认组件组合

### Web

- 页面框架：`Layout`、`Card`、`Space`。
- 筛选区：`Form`、`Input`、`Select`、`DatePicker`、`Button`。
- 数据区：`Table`，按需要启用列配置、排序、筛选、选择、展开、编辑或固定列。
- 分页：`Pagination` 或 `Table` 内建分页能力，按项目既有模式选一种。
- 状态反馈：`Loading`、`Skeleton`、`Empty`、`Message`、`Popconfirm`。

### Mobile / Miniprogram

- 页面框架：使用当前项目页面容器，必要时用 `Cell`、`CellGroup`、`Grid`、`Row`、`Col` 组织内容，不照搬 Web `Layout` / `Card` / `Space`。
- 筛选区：`Form`、`Input`、`Picker`、`Cascader`、`DateTimePicker`、`Button`，复杂筛选可用 `Popup` / `Drawer` 承载。
- 数据区：结构化少列数据可用 `Table`；条目流优先用 `Cell`、`CellGroup`，Mobile React / Mobile Vue 可按需用 `List`。
- 分页：优先用接口分页、加载更多或 `PullDownRefresh`；只有当前栈 API 明确支持时才使用表格内建分页。
- 状态反馈：`Loading`、`Skeleton`、`Empty`、当前栈支持的 `Toast` / `Message`；破坏性操作用 `Dialog` 或当前栈支持的确认组件。

## 选型规则

- 结构化行列数据用 `Table`，条目流或卡片流用 `List` 或 `Card`。
- 禁止用 `table-filled`、表格截图、静态块或图标代替真实 `Table`。
- 操作列构建见下方「操作列构建」小节（Link / 动作用 `Space` 包裹，破坏性操作需确认）。
- 单元格内容过长时优先省略、悬浮说明或展开详情，不拉宽整表。
- Web 筛选区、工具栏、表格、分页和状态反馈的颜色、间距和边框优先直接写 `var(--td-*)` 形式的 CSS Variables；Mobile / Miniprogram 按当前端 Design Token 和组件变量确认。
- Web 表格操作图标必须来自 TDesign Icons manifest；Mobile / Miniprogram 按当前端图标 API 和项目图标方案确认。任何端都不使用 Emoji、自绘 SVG、外部 iconfont 或临时网络图片。
- Mobile / Miniprogram 数据密度更低，优先减少列数、拆详情页或使用条目流，不强行复刻 Web 宽表格。
- 小程序当前未同步 `List` 组件 API 时，不要假定可用；简单条目优先用 `Cell` / `CellGroup` 或项目已有列表封装。

## 操作列构建

- Web 操作列的 `Link` / `Button` 等动作一律用 `Space` 包裹统一间距（优先默认尺寸，具体间距交给当前端 Design Token 或组件变量），不要裸 `Link` 依次堆叠或手写 `gap` / `margin`。
- 破坏性操作（删除 / 禁用 / 下线 / 清空）：Web 用 `Popconfirm` 包裹触发按钮或 `Link`，给出说明后果的确认文案；Mobile / Miniprogram 用 `Dialog` 或当前栈支持的确认组件。确认后给当前端支持的 `Message` / `Notification` / `Toast` 结果反馈并刷新数据。
- 操作列只放高频动作，低频动作折叠到 `Dropdown`；删除等危险动作不放折叠菜单，保留可见确认入口。
- 操作列图标要求见上方「选型规则」图标条目（Web 用 TDesign Icons manifest，Mobile / Miniprogram 按当前端方案，任何端不用 Emoji、自绘 SVG 或外部 iconfont / 网络图片）。

## 栈差异提醒

- React：经 `tdesign-mcp-server` 的 `get-component-docs` 查 `react` 栈 `table` API，列渲染和事件按 JSX/onXxx 写法
- Vue Next：经 `tdesign-mcp-server` 的 `get-component-docs` 查 `vue-next` 栈 `table` API，自定义单元格按 Vue 插槽或项目列配置写法
- Vue 2：经 `tdesign-mcp-server` 的 `get-component-docs` 查 `vue` 栈 `table` API，自定义单元格按 Vue 2 scoped slot 或项目列配置写法
- Mobile React：经 `tdesign-mcp-server` 的 `get-component-docs` 查 `mobile-react` 栈 `table` API，表格能力和交互密度不等同 Web
- Mobile Vue：经 `tdesign-mcp-server` 的 `get-component-docs` 查 `mobile-vue` 栈 `table` API，事件、列配置和插槽按移动端 Vue API
- Miniprogram：经 `tdesign-mcp-server` 的 `get-component-docs` 查 `miniprogram` 栈 `table` API，属性、事件和插槽按小程序 API

## 验证清单

- 筛选、分页、排序的状态来源清晰，URL、store 或组件状态不要互相覆盖。
- 空数据、加载中、加载失败和无权限状态都有明确呈现。
- 批量操作需要选择状态、禁用条件和确认机制。
- 表格横向滚动、固定列和移动端降级策略明确。
- 批量操作完成后有当前端支持的 `Message` / `Notification` / `Toast` 等结果反馈，并刷新或更新表格数据。
- 成功、告警、错误和禁用状态未跨语义用色。
- Mobile / Miniprogram 需要验证触控选择、下拉刷新、加载更多、固定操作区和小屏幕溢出。

## 设计规范要点

- 适用自检项：`DS-001`、`DS-002`、`DS-003`、`DS-006`、`DS-007`、`DS-008`、`DS-010`、`DS-011`、`DS-012`。
- 结构化行列数据必须使用真实 `Table` 与列配置；禁止截图、静态块、图标或 `table-filled` 伪装。
- Web 筛选区、工具栏、表格、分页和状态反馈交付前按 ``tdesign-design-spec` 的 `references/design/checklist.json`` 的 `outputTemplate` 输出适用项结果。
