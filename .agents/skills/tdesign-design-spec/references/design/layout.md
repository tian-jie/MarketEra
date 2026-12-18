# TDesign Web 中后台 Layout 布局

来源：TDesign 官网 `https://tdesign.tencent.com/design/layout`，上游源码 `Tencent/tdesign/site/src/pages/design/layout_zh-CN.vue`（最近同步 `94653bc`，2025-11-27）；布局使用指南来自官方设计指南 `Tencent/tdesign-common/docs/web/design/layout.md`（`develop` 分支）。两份资料已整合，本文同时覆盖「何时使用 + 布局规律 + 常见用法 + 推荐慎用」和「栅格 / 断点 / 栅格行为」两大部分。

无设计文件场景下，布局、导航、应用壳、Header 高度和品牌位唯一约束先查 `../modules/M04-layout-navigation.md`。本文作为 Web 中后台 Layout、栅格、断点和布局组件映射的补充资料；涉及具体实现时，再按当前技术栈查 `Layout`、`Grid`、`Row`、`Col`、`Menu` 等组件 API。Mobile / Miniprogram 只参考栅格和间距原则，页面结构必须回到对应端场景卡和 API。

## 核心规则

- 本文主规则适用于 Web 中后台和桌面浏览器应用壳，不作为 Mobile / Miniprogram 页面框架规范。
- 布局是 Web 中后台页面统一交互和视觉风格的基础，优先用 TDesign 布局组件组织页面，不要手写大量 `div` 和 CSS 复刻。
- Web 设计团队标准画板宽度为 `1440px` 或 `1920px`；标准画板下左侧菜单栏 `232px`，对应内容区域 `1208px`。
- 为保证 `1920px * 1080px` 等主流分辨率下的展示效果，内容区域应限定最大宽度，建议不超过 `1688px`；取值可按实际情况决定。
- 布局区域包含 `Content`、`Header`、`Aside`、`Footer` 4 类。
- TDesign 栅格基数为 `8px`；官方推荐间距阶梯为 `4`、`8`、`12`、`16`、`24`、`32`、`40`、`48`、`64`、`96`、`160`，其中 `4px`、`12px` 是 8 倍数原则之外的小间距例外。
- Web 内容区域采用 `12` 栅格系统，在栅格中放置内容区块时应从列开始，到列结束。
- `Header` / `Aside` / `Content` / `Footer`、侧边栏宽度和桌面断点只按 Web 中后台理解；Mobile 和 Miniprogram 主要使用 `Row` / `Col` 栅格，不等同 Web 应用壳 `Layout`。

## 何时使用

布局用于页面区域划分，稳定地呈现相对应的内容。页面布局通常划分为：内容区域（`Content`）、顶部区域（`Header`）、侧边区域（`Aside`）和底部区域（`Footer`）。

- 需要统一 Web 中后台页面的交互和视觉风格时，优先用 TDesign 布局能力组织页面区域。
- 需要划分页面骨架、确定导航位置、控制内容区宽度和栅格时使用本文。
- 单页组件选型和具体 props、事件、插槽回到当前技术栈 API；页面任务流程查 `offices-task.md`。

## Web 布局区域

布局中可以包含以下 4 种区域，`Header` 和 `Footer` 可固定，`Aside` 在内容过高时也可固定。

![布局组成](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-1.jpg)

| 区域 | 位置 | 典型内容 |
| --- | --- | --- |
| `Content` | 主体内容区 | 页面主要信息、表单、表格、详情、卡片 |
| `Header` | 页面顶部 | 顶部导航、全局操作、品牌信息 |
| `Aside` | 主体内容两侧 | 侧边导航、分组菜单、辅助导航 |
| `Footer` | 页面底部 | 辅助信息、版权、次要链接 |

## 导航布局分类

导航用于组织产品功能与内容，引导用户在页面间移动。TDesign 包含 3 种导航布局类型。

### 侧边导航布局

![侧边导航布局](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-2.jpg)

- 组成：`Aside` + `Content`（`Footer` 可选）。
- 特点：页面间切换效率高，但压缩内容区横向空间。
- 适用：导航层级较深、导航效率要求高的页面，如后台、控制台、系统管理。

### 顶部导航布局

![顶部导航布局](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-3.jpg)

- 组成：`Header` + `Content`（`Footer` 可选）。
- 特点：横向空间展示效率高，但损失导航空间、降低页面导航切换效率。
- 适用：主要操作在内容区、对页面切换效率要求不高的页面。为保证信息布局稳定，内容区域宽度常设置为固定宽度。

### 混合导航布局

![混合导航布局](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-4.jpg)

- 组成：`Header` + `Aside` + `Content`（`Footer` 可选）。
- 特点：顶部导航与侧边导航组合使用，兼顾横向导航容量和切换效率。
- 适用：信息架构复杂、对导航效率有一定要求的应用型网站。

## 固定布局

当顶部需要承载重要功能时，可以将顶部区域、底部区域固定，保证其在内容滚动时始终可见；当内容区域过高时，可以将侧边区域固定。

![布局固定区域](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-5.jpg)

| 固定方式 | 图示 | 规则 |
| --- | --- | --- |
| 固定顶部 | `l-5` 对应「固定顶部区域」 | 顶部导航常驻可见，仅内容区滚动 |
| 固定底部 | `l-5` 对应「固定底部区域」 | 底部辅助信息和全局操作常驻可见 |
| 固定侧边 | `l-5` 对应「固定左侧区域」 | 内容过高时侧边导航常驻，内容区独立滚动 |

- 固定区域与滚动区域必须在同一个页面骨架内明确划分，避免出现双滚动条或内容被遮挡。
- 固定 `Header` / `Aside` / `Footer` 时，仍按 `../modules/M04-layout-navigation.md` 约束高度与 Token，不硬编码尺寸。
- 是否需要固定取决于该区域内容对滚动上下文的依赖：全局导航和全局操作优先固定，正文内容默认跟随页面滚动。

## 栅格系统

栅格以规则的网格阵列指导和规范网页中的版面布局以及信息分布，提高界面内布局的一致性，节约成本。

### 网格基数

![网格基数 8px](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-6.jpg)

- 网格基数是栅格系统中的基本网格单位，需在栅格化之前先定义。
- 作用：规范设计、指导版式与内容布局、辅助页面元素对齐和间距设定，并节省设计开发沟通成本。
- TDesign 网格基数为 `8px`，粒度大小合适且能够匹配多数主流屏幕。

### 栅格组成

![栅格组成：列、槽、安全边距](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-7.jpg)

栅格由列（column）、槽（gutter）、安全边距（margin）组成。

| 组成 | 定义 | TDesign 默认 |
| --- | --- | --- |
| 列 column | 假想的垂直块，用于对齐内容；用百分比或固定值定义宽度，非固定值时随栅格宽度增减 | 内容区 `12` 栅格 |
| 槽 gutter | 列之间的间隔，用于分隔内容，通常为固定值 | `16px` |
| 安全边距 margin | 内容与屏幕边缘之间的间隔，定义所有尺寸屏幕下最小的呼吸空间 | `24px`，也可按实际情况确定，建议使用 8 的倍数 |

### 布局栅格

![12 栅格系统](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-8.jpg)

- 用于组成栅格的列数称为列结构；`8`、`12`、`16`、`24` 是响应式布局中最常见的列结构。
- 在栅格中放置内容区块时，内容区块的位置应从列开始、到列结束。
- 为平衡灵活性与复杂度，TDesign 内容区域采用 `12` 栅格系统，支持 `1`、`1/2`、`1/3`、`1/4`、`1/6`、`1/12` 等分栏。

![无侧边栏布局栅格](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-9.jpg)

- 无侧边栏布局栅格：内容区域占据页面全部宽度。

![定宽侧边栏布局栅格-展开](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-10.jpg)

- 定宽侧边栏布局栅格-展开：侧边栏宽度在一组断点范围内固定，剩余空间分配给内容区域；默认展开侧边栏宽度 `232px`。

![定宽侧边栏布局栅格-收起](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-11.jpg)

- 定宽侧边栏布局栅格-收起：默认收起侧边栏宽度 `64px`。

![侧边栏响应式收起](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-12.jpg)

- 侧边栏区域可设置为响应式布局：当浏览器宽度小于配置的断点值时，侧边导航自动从展开态变为收起态；TDesign 默认断点值为 `992px`。

### 间距

![间距阶梯](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-13.jpg)

- 为保持页面布局一致性，在不同区域放置内容元素时应保持间距的规律性。
- TDesign 推荐一组具有韵律的间距值：`4`、`8`、`12`、`16`、`24`、`32`、`40`、`48`、`64`、`96`、`160`。
- 在遵循 8 倍数原则的基础上，增加 `4`、`12` 两档小间距，以灵活满足不同应用场景；`64px` 以上用于大页面留白和展示型排版。

## 响应式布局

只使用一种内容布局方式，有时无法较好适配各种尺寸的显示设备；此时可使用响应式布局，通过设置断点（布局变化的临界点）实现布局切换。当浏览器宽度小于配置的断点值时，侧边区域的导航自动从展开态变为收起态。

### 断点系统

![响应式栅格断点](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-14.jpg)

- 响应式栅格通过设置断点（布局变化的临界点）实现布局切换，只使用一种内容布局方式无法较好适配各种尺寸的显示设备。
- 断点系统兼顾平板端设备，同时对 PC 端断点进行细分，并考虑不同浏览器特性差异，使栅格系统更好适配主流电脑显示器和浏览器。
- 实际使用中可依据业务需求选取部分断点，也可适当使用自定义断点。

TDesign 基于不同显示设备共设置 3 个断点：

| 断点 | 断点值 | 响应区间 | 槽宽 | 栅格行为 | 设备参考 |
| --- | --- | --- | --- | --- | --- |
| `sm` | `768px` | `768px-991px` | `16px` | 内容区块根据不同的断点进行堆叠或缩放 | 平板 |
| `md` | `992px` | `992px-1199px` | `16px` | 内容区块根据不同的断点进行堆叠或缩放 | 超小尺寸电脑 |
| `lg` | `1200px` | `> 1200px` | `16px` | 大于断点值时始终保持水平排列 | 小尺寸电脑 |

注意：Safari 浏览器中纵向滚动条的出现和消失会改变响应式判断所依据的宽度值，若此时宽度恰好在断点附近，可能导致布局出现非预期改变。因此 PC 端并没有直接把主流屏幕宽度用作断点值，而是下调一定宽度以规避滚动条影响。

## 栅格行为

在不同的断点范围内，系统存在不同的栅格方式。

### 固定栅格

![固定栅格最小宽度-无侧边栏](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-15.jpg)

- 固定栅格具有固定列宽、固定槽宽和固定安全边距；内容宽度在特定断点范围内不发生变化，取值可按实际情况决定。
- 无侧边栏布局：固定栅格最小宽度为 `768px`（最小断点值）；浏览器宽度小于该值时页面不再缩小，浏览器出现横向滚动条。

![固定栅格最小宽度-侧边栏](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-16.jpg)

- 侧边栏布局：固定栅格最小宽度为 `704px`（页面最小宽度 `768px` 减去收起侧边栏 `64px`）；内容区域小于 `704px` 时页面不再缩小，出现横向滚动条。

### 流式栅格

![流式栅格](https://cdn.jsdelivr.net/gh/Tencent/tdesign@94653bc27ad60521fbe8c917f88adb0f38678b30/site/src/pages/design/assets/layout/l-17.jpg)

- 流式栅格具有流式列宽、固定槽宽和固定安全边距；内容宽度随浏览器宽度变化而相应增大或缩小。
- 浏览器宽度大于最小断点值 `768px` 时，内容区域随浏览器宽度变化而相应增减；无侧边栏、侧边栏收起和侧边栏展开三种结构都保持 `24px` 安全边距。

## 推荐与慎用示例

布局使用指南中最容易踩坑的是内容区宽度控制和超宽屏导航位置，以下为官方推荐 / 慎用示例。

### 限定内容区最大宽度

为了保证内容区域不被过度拉伸，应注意限定其最大宽度，取值可根据实际情况决定。TDesign 中标准画板宽度为 `1440px`、左侧菜单栏 `232px`，其内容区域为 `1208px`；为了保证主流屏幕分辨率 `1920px * 1080px` 下的展示效果，建议内容区域最大宽度为 `1688px`。

![推荐：内容区限定最大宽度](https://tdesign.gtimg.com/site/design/guide/layout/layout-7@2x.png)

![慎用：内容区无限拉伸](https://tdesign.gtimg.com/site/design/guide/layout/layout-8@2x.png)

- 推荐：内容区设置 `max-width`（示例为 `1688px`），超宽屏下两侧留白。
- 慎用：内容区跟随视口无限拉伸，导致行宽过长、可读性下降和信息密度失衡。

### 超宽屏下的内容对齐

当需要兼顾带鱼屏等超宽屏幕时，对于包含左侧导航的网页，可以考虑采用内容区域左对齐的方式，以避免左侧导航与内容区域之间的距离过大，提升切换效率。

![推荐：内容区左对齐](https://tdesign.gtimg.com/site/design/guide/layout/layout-9@2x.png)

![慎用：内容区居中拉远导航](https://tdesign.gtimg.com/site/design/guide/layout/layout-10@2x.png)

- 推荐：带侧边导航的页面在超宽屏下让内容区靠左对齐侧栏，保持导航与内容的视觉关联和切换效率。
- 慎用：将内容区整体居中，导致侧边导航与内容区之间出现大段空白。

## 组件映射

| 设计需求 | 优先组件或能力 |
| --- | --- |
| Web 应用壳 | `Layout`、`Header`、`Aside`、`Content`、`Footer` |
| 侧边导航 | `Menu + Layout` 侧栏组合 |
| 顶部导航 | 官方顶部导航 / `Menu.HeadMenu` 等价组合 |
| 内容区栅格 | `Row` / `Col` 或当前栈 Grid 能力 |
| 元素间距 | `Space`、组件布局 props、设计变量 |
| 卡片化内容区 | `Card` + 栅格布局 |
| 表单布局 | `Form` / `FormItem` 的布局能力，必要时配合 `Row` / `Col` |

## 实现建议

- Web React / Vue：应用壳优先使用 `Layout` / `Header` / `Aside` / `Content` / `Footer`，侧边导航优先使用官方 `Menu + Layout` 组合，顶部导航优先使用官方顶部导航 / `Menu.HeadMenu` 等价组合。
- 侧边导航与顶部导航一般不要在同一页面同时完整并存；如业务必须并存，全页只能保留一个 Logo + 系统名称品牌位。
- 与标准侧栏或顶部导航组合时，`Header` / `t-layout__header` 默认使用 `var(--td-comp-size-xxxl)` 高度；自定义时同时设置 `height`、`min-height` 和 `flex-shrink: 0`，避免被内部控件或 flex 布局压缩。
- 混合导航并存时，顶部承载一级导航，侧边承载二级及以下导航，不要让顶部和侧边重复承载同一层级。
- Mobile / Miniprogram：不要复刻 Web 应用壳，按当前端优先选 `Navbar`、`TabBar`、`Tabs`、`SideBar`、`Row` / `Col`、`Grid`、`Cell` 等组件。

## 禁止行为

- 禁止把 Web `Layout` 应用壳概念直接套到 Mobile 或 Miniprogram。
- 禁止忽略 `8px` 栅格基数，随意写 `margin: 13px`、`gap: 17px` 等无规律间距。
- 禁止在 Web 侧边栏布局中不考虑 `232px` 展开、`64px` 收起和 `992px` 响应断点。
- 禁止侧栏和顶栏各放一套 Logo / 系统名称。
- 禁止把 `Header` / `t-layout__header` 改成非组件尺寸阶梯值，或只写 `height` 导致被 flex 布局压缩。
- 禁止在内容区手写大段 flex/grid 样式复刻当前端 TDesign `Layout`、`Row`、`Col`、`Space` 已有能力。
- 禁止为了填满屏幕牺牲固定宽度内容区的可读性和信息稳定性。
- 禁止让内容区在超宽屏下无限拉伸；应设置最大宽度（设计建议值 `1688px`，用容器 `max-width` 表达，属设计建议非 Token），标准画板 `1440px` 下左侧菜单栏 `232px` 对应内容区 `1208px`。
- 禁止带侧边导航的页面在带鱼屏等超宽屏下把内容区居中，导致导航与内容区距离过大；应优先内容区左对齐。
