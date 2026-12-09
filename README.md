<p align="center">
<a href="https://github.com/yipianguying/Pane/releases/latest"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/hero-dark.jpg">
  <img src="docs/images/hero-light.jpg" alt="Pane：Windows 11 上的磨砂玻璃效率工具。启动器、剪贴板、截图、鼠标手势、超级面板、AI、备忘录、分词、文件对话框跳转、批量重命名、定时关机，以及电脑、网页版和 iPhone 之间的 Pane 云同步" width="100%">
</picture></a>
</p>

<p align="center">
  <a href="https://github.com/yipianguying/Pane/releases/latest"><img src="https://img.shields.io/github/v/release/yipianguying/Pane?style=flat-square&color=5874c9&label=%E6%9C%80%E6%96%B0%E7%89%88" alt="最新版"></a>
  <img src="https://img.shields.io/badge/Windows%20x64-11%20%E6%8E%A8%E8%8D%90%20%C2%B7%2010%20%E6%94%AF%E6%8C%81-5874c9?style=flat-square" alt="Windows x64：推荐 Windows 11，支持 Windows 10">
  <img src="https://img.shields.io/badge/%E7%95%8C%E9%9D%A2-%E7%AE%80%E4%BD%93%20%C2%B7%20%E7%B9%81%E9%AB%94-5874c9?style=flat-square" alt="界面：简体 · 繁體">
  <a href="LICENSE"><img src="https://img.shields.io/badge/%E8%AE%B8%E5%8F%AF%E8%AF%81-GPL--3.0-5874c9?style=flat-square" alt="许可证 GPL-3.0"></a>
  <a href="https://qm.qq.com/q/x1BlWfEO2e"><img src="https://img.shields.io/badge/QQ%20%E7%BE%A4-1131911368-5874c9?style=flat-square" alt="QQ 群 1131911368"></a>
</p>

<p align="center">
  <a href="https://github.com/yipianguying/Pane/releases/latest"><b>下载最新版</b></a> ·
  <a href="#能力">能力</a> ·
  <a href="#多端同步">Pane 云</a> ·
  <a href="#安装">安装</a> ·
  <a href="#隐私">隐私</a> ·
  <a href="#交流与参与">交流群</a> ·
  <a href="https://pane.lubeiluchen.com">官网</a> ·
  <a href="README.en.md">English</a>
</p>

<p align="center">
  一个常驻的小程序，把「快速启动 / 搜索」「剪贴板历史」「截图」「鼠标手势」这几类工具合在一起<br>
  界面是半透明的磨砂玻璃：大圆角、细高光边、柔和阴影，跟随系统深浅色；  只做用得到的功能，常驻占用尽量低<br>
  <sub>本仓库是 <a href="https://github.com/LBEILC/Pane">LBEILC/Pane</a> 的 fork：正式支持 Windows 10 2004+（真机验证），持续同步上游并针对低配置电脑做优化</sub><br>
  <sub>GitHub 下载较慢时，已有 Mirror酱 CDK 可以 <a href="https://mirrorchyan.com/zh/get-start?source=Pane">前往 Mirror酱 高速下载</a></sub>
</p>

<br>

<p><a name="能力"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-features-dark.png">
  <img src="docs/images/section-features-light.png" alt="01 / CAPABILITIES 能力：十一项能力，按需启用" width="100%">
</picture></p>

每一项都是一项「能力」，在 **设置 → 能力** 中单独开关：停用的能力不占热键、不装钩子，它的设置也从侧栏收起。

| | 能力 | 用途 | 默认用法 |
|:-:|---|---|---|
| <img src="docs/images/icons/search.svg" width="22" alt=""> | [启动器](#启动器) | 搜索应用和文件、计算算式、执行系统命令、搜索网页，对任意文字直接翻译或问 AI | `Alt+空格` |
| <img src="docs/images/icons/clipboard.svg" width="22" alt=""> | [剪贴板](#剪贴板) | 记录复制过的文字、图片和文件，随时查找并重新粘贴 | `Alt+V`，可替换 `Win+V` |
| <img src="docs/images/icons/scissors.svg" width="22" alt=""> | [截图](#截图) | 冻结屏幕后框选区域或吸附窗口，标注后复制、保存，或贴在屏幕上 | `Ctrl+F1` |
| <img src="docs/images/icons/gesture.svg" width="22" alt=""> | [鼠标手势](#鼠标手势) | 按住右键画方向，执行快捷键、窗口操作等动作 | 按住右键拖动 |
| <img src="docs/images/icons/pointer.svg" width="22" alt=""> | [超级面板](#超级面板) | 选中文字或文件后就地处理；在对话框和桌面上按场景切换内容 | 长按鼠标后退侧键 |
| <img src="docs/images/icons/ai.svg" width="22" alt=""> | [AI 与识别图片](#ai-与识别图片) | 翻译、提问、润色，识别图片中的文字；使用你自己的 API 或 ChatGPT 账号 | 在启动器、剪贴板、超级面板中使用 |
| <img src="docs/images/icons/memo.svg" width="22" alt=""> | [备忘录](#备忘录) | 随手记下文字，第一行就是标题；支持标签和 Markdown 预览 | 启动器中输入 `bw 内容` |
| <img src="docs/images/icons/words.svg" width="22" alt=""> | [分词](#更多小工具) | 把一段文字拆成词块，点选或拖选其中几块后复制 | 剪贴板文字条目上按 `Ctrl+B` |
| <img src="docs/images/icons/folder.svg" width="22" alt=""> | [文件对话框跳转](#更多小工具) | 在「打开 / 另存为」对话框中一键跳转到资源管理器中已打开的文件夹 | `Ctrl+G` |
| <img src="docs/images/icons/pencil.svg" width="22" alt=""> | [批量重命名](#更多小工具) | 替换文字、添加编号、更改扩展名，先预览再执行 | 启动器中输入「重命名」 |
| <img src="docs/images/icons/timer.svg" width="22" alt=""> | [定时关机](#更多小工具) | 在指定时间关机、重启或睡眠，执行前 1 分钟提醒 | 启动器中输入「30分钟后关机」 |
| <img src="docs/images/icons/cloud.svg" width="22" alt=""> | [Pane 云](#多端同步) | 在电脑、网页版和 iPhone 之间端到端加密同步剪贴板、备忘录和设置（可选） | 设置 → 账号 |

### 启动器

默认 `Alt+空格` 呼出，可以在 **设置 → 启动器** 中换成其他组合键，也支持连按两下 `Ctrl` 这类按法。

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-launcher-dark.jpg">
  <img src="docs/images/feat-launcher-light.jpg" alt="启动器：输入「报价」，上面一排动作，下面是文件" width="100%">
</picture></p>

- **搜索应用**：支持拼音和首字母（`wx` → 微信），同一程序的多个入口只显示一条；会记住你的选择，下次输入同样的字时直接排在「最佳结果」
- **便携软件**：不在开始菜单中的程序，可以拖进设置、指定文件夹扫描，或用 Pane 打开一次后自动记住
- **首页**：最近使用和已固定的应用；选中应用按 `Ctrl+K` 可以固定、设置应用快捷键、总是以管理员身份运行
- **其他结果**：算式、系统命令（锁屏、睡眠、设备管理器、控制面板各项…）、常用文件和文件夹、网页搜索关键字直达；网址和文件路径可以直接打开
- **对任何文字**都有一排动作：翻译、问 AI、搜索文件、AI 预设动作、网页搜索；按住 `Alt` 显示序号，`Alt+数字` 直接触发；`Ctrl+数字` 打开前 9 个结果
- 复制后几秒内呼出，刚复制的内容自动作为附件带入，可以直接交给 AI、识别图片或批量重命名

从启动器按 `Tab` 展开三个窗口，失去焦点时不关闭：

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-files-dark.jpg">
  <img src="docs/images/feat-files-light.jpg" alt="文件窗口：左边按类型分类，中间结果，右边预览" width="100%">
</picture></p>

- **文件**：[Everything](https://www.voidtools.com/) 驱动的文件搜索，按相关度或修改时间排序，按类型分类、预览、拖出文件
- **翻译**：边输入边翻译，中文自动译成英文，其余译成你设定的语言
- **AI 对话**：多轮对话，可以切换模型；关闭窗口后不保留

### 剪贴板

默认 `Alt+V`，可以在设置中一键替换系统的 `Win+V`（停用时先恢复系统设置）。

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-clipboard-dark.jpg">
  <img src="docs/images/feat-clipboard-light.jpg" alt="剪贴板历史：已固定、今天、图片和链接" width="100%">
</picture></p>

- 记录文字、图片、文件列表；搜索、固定、打标签、按类型筛选；`Shift+Enter` 粘贴为纯文本
- 呼出时不抢走当前窗口的焦点，直接粘贴回原来的输入框；也可以钉住面板，粘贴后不收起
- 图片条目粘贴成文件或另存时，按原图格式保存（PNG、JPG、GIF、WebP）
- 条目可以交给 AI 翻译、总结，按 `Ctrl+B` 识别图片或拆分文字，或存为备忘录
- 识别密码管理器等程序的「不进历史」标记，也可以排除指定程序

### 截图

默认 `Ctrl+F1`；也可以从托盘菜单、启动器（输入「截图」或 `jt`）、手势和超级面板发起。

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-screenshot-dark.jpg">
  <img src="docs/images/feat-screenshot-light.jpg" alt="截图：框选群公告的一块区域，画了矩形、箭头、文字、序号和荧光笔，下面是工具条和颜色、粗细选项" width="100%">
</picture></p>

- **冻结后再选**：按下的一刻冻结所有显示器；鼠标经过时自动吸附窗口和控件，点击选中，拖动框选，双击直接复制；放大镜显示像素和色值，按 `C` 复制颜色
- **标注**：矩形、椭圆、箭头、画笔、荧光笔、文字、序号、马赛克；画完仍可选中拖动、更改颜色和粗细，`Ctrl+Z` / `Ctrl+Y` 撤销和重做
- **截完**：`Enter` 复制，`Ctrl+S` 保存（默认存到「图片\Pane 截图」），`F3` 贴在屏幕上，或直接「识别图片」
- **贴图**：置顶的小窗，拖动移动、滚轮缩放、右键调透明度，可以同时贴多张

### 鼠标手势

- 按住右键画八方向手势，可以连成多段；按住右键时滚动滚轮、点击左键或中键也能触发动作（例如按住右键滚动滚轮切换标签页）
- 动作：发送快捷键或按键序列、网页搜索选中文字、运行命令、窗口操作、音量、任务切换、截图、打开程序或网址
- 按程序设置：全局规则之外，可以给某个程序单独添加规则或禁用
- 右键没有移动就松开，仍然是一次普通的右键；暂停 / 恢复手势：`Ctrl+Alt+Shift+W`
- 可以一键导入 WGestures 1 和 WGestures 2（`.wg28bw`）的配置

安装后自带下面这一套，可以在 **设置 → 鼠标手势** 中修改、删除和添加：

| 手势（按住右键） | 动作 | 快捷键 |
|---|---|---|
| ← | 后退 | `Alt+←` |
| → | 前进 | `Alt+→` |
| ↑ | 回到顶部 | `Home` |
| ↓ | 到底部 | `End` |
| ↓ → | 关闭标签页 | `Ctrl+W` |
| ← ↑ | 重新打开关闭的标签页 | `Ctrl+Shift+T` |
| 滚轮向上 / 向下（不画方向） | 切换到上一个 / 下一个标签页 | `Ctrl+Shift+Tab` / `Ctrl+Tab` |

### 超级面板

**长按**鼠标后退侧键呼出，内容随场景变化；**短按**照常是后退 / 前进，全屏程序中不触发。

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-super-dark.jpg">
  <img src="docs/images/feat-super-light.jpg" alt="超级面板：选中英文后自动翻译成中文" width="100%">
</picture></p>

- **选中文字**：翻译、总结、润色、解释、网页搜索、复制，结果可以直接替换原文；可选择选中外文时自动翻译
- **选中文件**：批量重命名等文件动作
- **在「打开 / 另存为」对话框中**：列出已打开的资源管理器文件夹和最近使用的文件夹，按数字键直接跳转
- **什么都没选时**：常用应用，以及剪贴板、截图、新建备忘录、文件搜索、启动器几个小工具

### AI 与识别图片

可选，不配置也不影响其他功能。在 **设置 → AI** 中二选一：

- **第三方 API**：内置 DeepSeek、通义千问、智谱 GLM、OpenAI，填写 Key 即可使用；也可以添加任意多个自定义服务商，API 格式选 OpenAI 兼容或 Anthropic，每家各自记住模型和 Key
- **ChatGPT 账号**：用账号登录，不需要 API Key

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-ocr-dark.jpg">
  <img src="docs/images/feat-ocr-light.jpg" alt="识别图片窗口：左边是截下来的群公告，右边是识别出的文字，下面一排动作和输入框" width="100%">
</picture></p>

**识别图片**：剪贴板中的图片按 `Ctrl+B`、复制图片后从启动器选择「识别图片」，或截图后直接识别，用你配置的模型识别文字、描述图片，还能接着追问；常用的提示词可以存成自己的按钮（需要支持识图的模型）。

可以设置代理和思考程度。只在你主动触发时才发送那一段内容；Key 和登录信息用 Windows 数据保护加密保存在本机。

### 备忘录

随手记下文字，第一行就是标题，改动自动保存；每条存成一个 `.md` 文件，其他编辑器也能打开。

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-memo-dark.jpg">
  <img src="docs/images/feat-memo-light.jpg" alt="备忘录：左边按标签筛选的列表，右边是带待办勾选框的 Markdown 预览" width="100%">
</picture></p>

- 可以设热键打开；在启动器中输入 `bw 内容` 直接存一条，搜索时也能搜到备忘录
- 标签（`Ctrl+T`）：可以直接选用剪贴板的标签，搜索框中输入 `#标签` 筛选
- 简单的 Markdown 预览（`Ctrl+E`），待办项显示为勾选框；常用的几条可以固定在最上面
- 剪贴板文字条目、分词窗口都能「存为备忘录」；开启 Pane 云后同步到其他电脑、网页版和 iPhone

### 更多小工具

- **分词**：在剪贴板的文字条目上按 `Ctrl+B`，把一段文字拆成词块，点选或拖选其中几块后复制、搜索或存为备忘录
- **文件对话框跳转**：在任何程序的「打开 / 另存为」对话框中按 `Ctrl+G`，直接跳到资源管理器当前打开的文件夹；`Ctrl+Shift+G` 从打开的和最近使用的文件夹中选择；也可以设为对话框一打开就自动跳转
- **批量重命名**：从启动器输入「重命名」、对复制带入的文件使用附件动作，或在超级面板中选中文件后打开；替换文字、添加编号、更改大小写和扩展名等规则可以叠加，改动在预览中标出，确认后才执行，可以撤销
- **定时关机**：在启动器中直接输入 `30分钟后关机`、`1.5小时后重启`、`23:30 睡眠`（也支持 `gj`、`shutdown` 这类写法）；执行前 1 分钟提醒，可以取消或推迟，托盘菜单中也能查看和取消

<br>

<p><a name="多端同步"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-cloud-dark.png">
  <img src="docs/images/section-cloud-light.png" alt="02 / PANE CLOUD 多端同步：电脑 · 网页版 · iPhone，端到端加密" width="100%">
</picture></p>

**Pane 云**是可选的付费服务：在多台电脑之间同步设置、使用记录、剪贴板和备忘录，复制的文字和图片几秒内出现在另一台设备上。不登录不影响任何本机功能。

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/sync-dark.jpg">
  <img src="docs/images/sync-light.jpg" alt="Pane 云：网页版的剪贴板页面和 iPhone 上的剪贴板，条目标明来自哪台设备" width="100%">
</picture></p>

| | |
|---|---|
| **端到端加密** | 内容在你的设备上用由密码派生的密钥加密后才上传，服务器只保存密文，拿不到你的密码，也无法解密你的数据 |
| **网页版** | 浏览器打开 [pane.lubeiluchen.com/app/](https://pane.lubeiluchen.com/app/) 登录，即可查看和复制剪贴板、编辑备忘录、管理标签，也能把文字和图片发送到电脑；可以添加到手机主屏幕 |
| **iPhone** | 测试版即将通过 TestFlight 开放：查看和复制电脑上的剪贴板和备忘录，通过分享菜单和快捷指令把文字、图片发送到电脑 |
| **区分设备** | 剪贴板中每条都标明来自哪台电脑、手机或网页 |
| **服务器** | 位于中国香港，国内访问走优化线路；服务器能看到的只有邮箱、昵称、头像、订阅、设备名，以及每条数据的大小和时间 |

开启方式：**设置 → 账号** 登录，**设置 → 数据 →「同步」** 打开；剪贴板同步单独开关，默认关闭。价格、试用和常见问题见 [官网](https://pane.lubeiluchen.com/pricing.html)，处理规则见 [隐私政策](https://pane.lubeiluchen.com/legal.html?doc=privacy)。

<br>

<p><a name="安装"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-install-dark.png">
  <img src="docs/images/section-install-light.png" alt="03 / INSTALL 安装：不需要管理员权限，自动更新" width="100%">
</picture></p>

| | |
|---|---|
| **系统** | **推荐 Windows 11**（x64），完整的磨砂玻璃效果和截图体验。**支持 Windows 10 2004（19041）及以上**（x64）：自动改用深浅色实底窗口和 GDI 截图，录屏、长截图、贴图等功能均可正常使用（本 fork 已在 Windows 10 真机验证）。磨砂玻璃、系统圆角等特效为 Windows 11 专属，Windows 10 上以实底窗口呈现 |
| **下载** | 在 [Releases](https://github.com/yipianguying/Pane/releases/latest) 下载 **安装包** `Pane-Setup-<版本>.exe`（推荐），或 **便携版** `Pane-Portable-<版本>.zip`；不要下载 Source code |
| **安装** | 安装包默认装到 `%LOCALAPPDATA%\Programs\Pane`，只装给当前用户，不需要管理员权限；设置、剪贴板历史、手势配置在 `%APPDATA%\Pane`。便携版解压到一个单独的文件夹即可使用，数据都存在程序旁边的 `data` 文件夹中，可以放进 U 盘 |
| **更新** | 有新版本时在后台下载，**设置 → 关于** 中显示这一版的更新内容，点击后重启更新；也可以设为下次启动时自动安装，或关闭自动更新。更新源可选 GitHub、Mirror酱 或 Pane 云。便携版不自动更新，有新版本时提示前往下载 |
| **卸载** | 安装版在系统的「已安装的应用」中卸载；便携版直接删除文件夹 |

> [!WARNING]
> 安装包没有代码签名，Windows SmartScreen 可能提示「Windows 已保护你的电脑」，点击 **更多信息 → 仍要运行**。

**可选的依赖**

- 文件搜索需要 [Everything](https://www.voidtools.com/) 1.4 或更新的版本在运行
- 界面字体默认使用 [MiSans](https://hyperos.mi.com/font)：官方安装包和便携版已内置常用字，未安装 MiSans 的简体系统也能直接显示；已安装完整版 MiSans VF 时优先使用完整版，如需完整字库可从小米官网安装。也可以在 **设置 → 通用 → 字体** 中换成本机任意字体；从源码构建时使用本机字体
- AI 功能需要你自己的 API Key 或 ChatGPT 账号

**从其他工具迁移**

- **WGestures**：**设置 → 鼠标手势 → 从 WGestures 导入**，先预览再整套替换；两者同时运行时，Pane 的手势先不启用
- **uTools 等也使用 `Alt+空格` 的工具**：在对方的设置中更改快捷键，或在 **设置 → 启动器** 中为 Pane 设置其他热键
- 用不到的能力直接在 **设置 → 能力** 中停用，与其他工具互不冲突

<br>

<p><a name="隐私"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-privacy-dark.png">
  <img src="docs/images/section-privacy-light.png" alt="04 / PRIVACY 隐私：不登录就能用全部本机功能" width="100%">
</picture></p>

- **不登录就能使用全部本机功能**；不登录时所有数据都只在本机，Pane 不收集任何使用统计
- 剪贴板历史和截图只存在本机；带「不进历史」标记的内容、你排除的程序都不记录
- 联网的情况：
  - 检查更新：访问 GitHub，或你选择的 Mirror酱、Pane 云
  - 使用 AI 功能和识别图片时，访问你配置的服务
  - 用搜索关键字搜索网页时（如「bd 天气」），向该站点获取搜索建议（可在设置中关闭）；平时输入不联网
  - 登录 Pane 账号、开启云同步后（可选）：见上方 [Pane 云](#多端同步)

截图中的文件、剪贴板内容都是演示数据。

<br>

<p><a name="交流与参与"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-community-dark.png">
  <img src="docs/images/section-community-light.png" alt="05 / COMMUNITY 交流与参与：QQ 群 · Issues · 从源码构建" width="100%">
</picture></p>

- **QQ 群「Pane官方交流群」：[1131911368](https://qm.qq.com/q/x1BlWfEO2e)**（点击链接直接加群）。使用中遇到问题、有想法，或者对 Pane 感兴趣，都欢迎加群交流
- 需要跟进的问题和功能建议，也可以提交到 [Issues](https://github.com/LBEILC/Pane/issues)，方便记录和回复；安全问题请按 [SECURITY.md](SECURITY.md) 报告

### 从源码构建

需要 Windows 11、.NET 10 SDK、Visual Studio 2022（含「使用 C++ 的桌面开发」工作负载，用来编译原生钩子层）。

```powershell
# 开发版（JIT），输出到 src/Pane.App/bin/jit
powershell -ExecutionPolicy Bypass -File src/Pane.App/scripts/build.ps1 -Mode jit

# 安装包（NativeAOT），输出到 dist/
powershell -ExecutionPolicy Bypass -File scripts/package.ps1
```

代码结构：`src/Pane.App`（WinUI 3 界面和服务，每项能力是一个模块）、`src/Pane.Gestures`（手势识别）、`src/Pane.Native`（C++ 鼠标钩子、选区读取、截图、Everything 查询）、`src/Pane.Setup`（安装程序外壳）、`tests/`。

### 许可证

[GPL-3.0](LICENSE)，附加一条第 7 节许可：允许与 Windows App SDK、VC++ 运行库、.NET 运行库、WebView2 SDK 这些微软组件一起分发（见 [LICENSE-EXCEPTION.md](LICENSE-EXCEPTION.md)）。用到的第三方组件和它们的许可见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)；图标来自 [Lucide](https://lucide.dev)（ISC）。

官方安装包和便携版内置的 MiSans 常用字子集版权归小米科技有限责任公司所有，按小米《MiSans 字体知识产权许可协议》随附于安装目录的 `ThirdParty\MiSans-LICENSE.pdf` 和 `MiSans-NOTICE.txt`；字体文件不在本仓库中，也不按 GPL-3.0 授权。

界面风格参考了 MyDockFinder；功能上参考了 uTools、WGestures、TieZ 和 PixPin 的交互（只参考交互，没有使用它们的代码）。
