# Glossary: Chinese (Simplified) (zh-Hans)

Passenger's words in 中文(简体): how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**The file is `zh-Hans`**: .NET's chain takes zh-CN and zh-SG to it (zh-CN → zh-Hans → zh), and Traditional Chinese
(zh-TW, zh-HK, zh-Hant) never reaches it.

**Address:** none where it can be helped, as Chinese software writes; where a sentence must address the reader, 你, the
voice of Microsoft's Simplified Chinese (decisions.md).

**Titles** are verb first: 打开文件, 生成解决方案, 查找用法.

**Punctuation:** full-width in Chinese text (，。：；？！（）), half-width inside Latin words, code and numbers. A
half-width space stands between Chinese and Latin letters, digits or an `{argument}` (`在 {folder} 中打开`, `Git 存储库`),
none beside full-width punctuation. Quotation marks around a name are “…” (`“{name}”`).

**Ellipsis:** an action title that asks more ends in the one character … (U+2026), exactly as in English (Passenger
takes it off by that character); never …… or ...

**Plurals:** `other` alone (CLDR): Chinese has no plural forms. A plural may be written `{n, plural, other {# 个文件}}`, but keep each exact case the English has (`=0 {没有找到文件}`), and a measure word (个, 项, 行, 次) after `#`.

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals), `translit` (Hindi,
  Punjabi) for the English word written in the language's script, as the language's developers say it.
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- A term that is missing: choose it by the same sources and rules (Microsoft's terminology for Visual Studio first,
  then what the language's developers say), and add it under "Added while translating" at the end of this file, with
  the file and key where it first appears, in the change that first uses it, so every translation after uses it too.
- Plural forms, quotation marks and spacing follow the conventions above; a title (a menu, an action, a tool window, a
  button) follows the title style above, a sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| solution | 解决方案 |  | a .sln or .slnx and the projects it lists |
| project | 项目 |  | a .csproj or other project file |
| solution folder | 解决方案文件夹 |  | a folder inside a solution |
| open folder | 打开的文件夹 |  | the folder the window has open |
| file | 文件 |  |  |
| folder | 文件夹 |  |  |
| path | 路径 |  | a file's place on disk |
| item | 项 |  | a file a project includes (New Item) |
| reference | 引用 |  | a project's, package's or assembly's |
| target framework | 目标框架 |  | net10.0 and the like |
| template | 模板 |  | a project or item template |
| workload | 工作负载 |  | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | 运行时 |  | the .NET runtime |

### Build and run

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| build | 生成 |  | noun; and the verb (Build Solution) |
| rebuild | 重新生成 |  | Rebuild Solution |
| clean | 清理 |  | Clean Solution |
| run | 运行 |  | the verb; the Run window takes the noun |
| run configuration | 运行配置 |  | what Run and Debug start |
| launch profile | 启动配置文件 |  | launchSettings.json's profiles |
| startup project | 启动项目 |  |  |
| build configuration | 生成配置 |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | 发布 |  |  |
| deploy | 部署 |  |  |
| output | 输出 |  | a build's or a program's |
| console | 控制台 |  |  |
| terminal | 终端 |  | also the Terminal window |
| process | 进程 |  | a running program's |
| program | 程序 |  |  |
| app | 应用 |  |  |
| environment variable | 环境变量 |  |  |
| device | 设备 |  | a phone, tablet or this machine |
| emulator | 仿真器 |  | Android's |
| simulator | 模拟器 |  | an iOS simulator |

### Debugging

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| debug | 调试 |  | the verb; the Debug window |
| debugger | 调试器 |  |  |
| breakpoint | 断点 |  |  |
| method breakpoint | 方法断点 |  |  |
| data breakpoint | 数据断点 |  | breaks when a value changes |
| condition | 条件 |  | a breakpoint's |
| tracepoint | 跟踪点 |  | a breakpoint that logs a message |
| exception | 异常 |  |  |
| exception settings | 异常设置 |  |  |
| watch | 监视 |  | an expression watched while paused |
| evaluate expression | 计算表达式 |  |  |
| expression | 表达式 |  |  |
| value | 值 |  |  |
| variable | 变量 |  |  |
| local variable | 局部变量 |  | also the Locals |
| call stack | 调用堆栈 |  | the Frames |
| frame (stack) | 帧 |  | a stack frame |
| thread | 线程 |  |  |
| step over | 逐过程 |  |  |
| step into | 逐语句 |  |  |
| step out | 跳出 |  |  |
| smart step into | 智能逐语句 |  | chooses which call to step into |
| run to cursor | 运行到光标处 |  |  |
| set next statement | 设置下一语句 |  |  |
| Just My Code | 仅我的代码 |  |  |
| attach to process | 附加到进程 |  |  |
| detach | 分离 |  |  |
| pause | 暂停 |  | Pause Program |
| resume | 继续 |  | Resume Program |
| stop | 停止 |  |  |
| restart | 重新启动 |  |  |
| Hot Reload | 热重载 |  | applies code changes to a running app |
| Step Back | 后退一步 |  | goes back to a recorded moment |
| Step Forward | 前进一步 |  |  |
| Record Calls | 记录调用 |  | turns step back debugging's recording on |
| step back debugging | 后退调试 |  | the feature's name; never historical debugging |
| decompile | 反编译 |  |  |
| Compiled Code | 已编译的代码 |  | tool window: IL and decompiled C# |
| module | 模块 |  | a loaded assembly (Modules) |
| symbol | 符号 |  | a code symbol; debug symbols |
| Live Visual Tree | 实时可视化树 |  | tool window: a running app's elements |
| Select Element | 选择元素 |  | picks an element in the running app |
| inspector | 检查器 |  | Passenger's part inside a running app |

### Code

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| code | 代码 |  |  |
| refactor | 重构 |  | Refactor This… |
| rename | 重命名 |  |  |
| extract method | 提取方法 |  |  |
| inline | 内联 |  |  |
| change signature | 更改签名 |  |  |
| safe delete | 安全删除 |  |  |
| move | 移动 |  | Move… (a type, a file) |
| pull members up / push members down | 上移成员 / 下移成员 |  |  |
| optimize imports | 优化导入 |  | removes and sorts the usings |
| code cleanup | 代码清理 |  |  |
| reformat code | 重新格式化代码 |  |  |
| fixes and refactorings | 修复和重构 |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | 灯泡 |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | 代码补全 |  | the code completion list |
| parameter info | 参数信息 |  |  |
| go to declaration | 转到声明 |  |  |
| find usages | 查找用法 |  |  |
| usage | 用法 |  |  |
| hierarchy | 层次结构 |  | Call Hierarchy, Type Hierarchy |
| declaration | 声明 |  |  |
| definition | 定义 |  |  |
| implementation | 实现 |  |  |
| namespace | 命名空间 |  |  |
| type | 类型 |  | a code type (class, struct) |
| class | 类 |  |  |
| interface | 接口 |  |  |
| struct | 结构类型 |  |  |
| enum | 枚举 |  |  |
| member | 成员 |  |  |
| method | 方法 |  |  |
| function | 函数 |  |  |
| property | 属性 |  |  |
| field | 字段 |  |  |
| event | 事件 |  |  |
| parameter | 参数 |  |  |
| argument | 实参 |  |  |
| attribute | 特性 |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | 关键字 |  |  |
| statement | 语句 |  |  |
| generated code | 生成的代码 |  |  |
| source generator | 源生成器 |  |  |
| analyzer | 分析器 |  |  |
| language server | 语言服务器 |  |  |
| error | 错误 |  |  |
| warning | 警告 |  |  |
| Problems | 问题 |  | tool window |
| solution-wide analysis | 解决方案范围的分析 |  |  |
| code clones | 代码克隆 |  | Find Code Clones |
| Dependency Map | 依赖关系图 |  | tool window |

### The editor

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| editor | 编辑器 |  |  |
| tab | 选项卡 |  | an editor's tab |
| split | 拆分; 取消拆分 |  | Split Right, Unsplit |
| caret | 光标 |  | the text cursor |
| selection | 选定内容 |  |  |
| line | 行 |  | a line of text |
| column | 列 |  | a column of text or of a table |
| line break | 换行符 |  |  |
| indent | 缩进 |  | indentation |
| whitespace | 空白 |  | Show Whitespaces |
| soft wrap | 自动换行 |  |  |
| collapse, expand | 折叠, 展开 |  | folding |
| bookmark | 书签 |  |  |
| gutter | 装订线 |  | the editor's margin of marks |
| encoding | 编码 |  | a file's |
| undo, redo | 撤消, 重做 |  |  |
| copy, paste, cut | 复制, 粘贴, 剪切 |  |  |
| save, save all | 保存, 全部保存 |  |  |
| open, close | 打开, 关闭 |  |  |
| reload | 重新加载 |  |  |
| delete | 删除 |  | a file, a row: gone |
| remove | 移除 |  | from a list or a project: kept elsewhere |
| add | 添加 |  |  |
| new | 新建 |  | New File, New Project |
| duplicate | 创建副本 |  |  |
| comment | 注释 |  | a code comment |
| find, replace | 查找, 替换 |  |  |
| find in files | 在文件中查找 |  |  |
| find action | 查找操作 |  |  |
| go to | 转到 |  | Go to File, Go to Line, Go to Symbol |
| navigate | 导航 |  | the menu |
| preview | 预览 |  | XAML, Markdown, HTML preview |
| designer | 设计器 |  | View Designer |
| Toolbox | 工具箱 |  | tool window |
| control | 控件 |  | a UI control |
| element | 元素 |  | a XAML or UI element |
| binding | 绑定 |  | a data binding |
| read-only | 只读 |  |  |

### The window

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| tool window | 工具窗口 |  |  |
| Explorer | 资源管理器 |  | tool window: the folder's and solution's files |
| Structure | 结构 |  | tool window: the file's outline |
| stripe | 侧边栏 |  | the bars of tool window buttons down the window's sides |
| layout | 布局 |  |  |
| dock, float, pin | 停靠, 浮动, 固定 |  |  |
| toolbar | 工具栏 |  |  |
| title bar | 标题栏 |  |  |
| status bar | 状态栏 |  |  |
| menu | 菜单 |  |  |
| context menu | 上下文菜单 |  |  |
| dialog | 对话框 |  |  |
| window | 窗口 |  |  |
| action | 操作 |  | an IDE command |
| shortcut | 快捷键 |  | a key that runs an action |
| keymap | 键盘映射 |  |  |
| Welcome | 欢迎 |  | the start page |
| recent | 最近 |  | Recent Files, Recent Solutions |
| What's New | 新增功能 |  |  |
| update | 更新 |  | Passenger's own update |
| Restart to Update | 重新启动以更新 |  |  |
| download | 下载 |  |  |
| install, uninstall | 安装, 卸载 |  |  |
| sign in | 登录 |  |  |
| password | 密码 |  |  |
| browser | 浏览器 |  |  |

### Settings and the look

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| Settings | 设置 |  | the dialog, and its pages |
| setting, option | 设置, 选项 |  | a row of Settings |
| Apply, Cancel, OK | 应用, 取消, 确定 |  | a dialog's buttons |
| Appearance | 外观 |  | Settings page |
| theme | 主题 |  |  |
| dark, light | 深色, 浅色 |  | a theme's variant |
| color scheme | 配色方案 |  | the code's colors |
| icon theme | 图标主题 |  |  |
| font, font size | 字体, 字号 |  |  |
| display scale | 显示缩放 |  |  |
| high contrast | 高对比度 |  |  |
| language | 语言 |  | the language a person reads (Settings \| General \| Language) |
| programming language | 语言 |  | C#, XAML, GDScript |
| system | 系统 |  | as in "System follows your system's languages" |

### Trust and agents

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| trusted folder | 受信任的文件夹 |  |  |
| trust | 信任 |  | Trust Folder |
| untrusted | 不受信任 |  |  |
| agent | 智能体 |  | a coding agent connected over MCP: AI 智能体 where the word stands alone (a heading, Settings' page) or prose says what connects, else bare (智能体 Shell, 智能体：{work}); an SSH agent (SSH 代理), a message broker (消息代理) and a proxy keep 代理 (decisions.md #14) |
| MCP server | MCP 服务器 |  |  |
| tool | 工具 |  | an agent's MCP tool |
| allow, deny | 允许, 拒绝 |  | an agent's question |
| Local History | 本地历史记录 |  |  |
| change set | 变更集 |  | an entry of Local History |
| label | 标签 |  | Put Label |

### Git

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| repository | 存储库 |  |  |
| commit | 提交 |  | noun and verb |
| amend | 修正提交 |  | change the last commit |
| push | 推送 |  |  |
| pull | 拉取 |  |  |
| fetch | 提取 |  |  |
| branch | 分支 |  |  |
| tag | 标记 |  | a Git tag |
| remote | 远程 |  |  |
| merge | 合并 |  |  |
| rebase | 变基 |  |  |
| cherry-pick | 挑拣 |  |  |
| stash, unstash | 储藏, 应用储藏 |  |  |
| stage, unstage | 暂存, 取消暂存 |  | Git's index |
| conflict | 冲突 |  |  |
| resolve | 解决 |  |  |
| Accept Yours, Accept Theirs | 采用当前, 采用传入 |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | 工作区 |  | the files checked out |
| worktree | 工作树 |  | git worktree |
| diff | 差异 |  | Show Diff |
| compare | 比较 |  | Compare Files, Compare with Branch |
| revision | 修订 |  |  |
| history | 历史记录 |  | Show History, the log |
| roll back | 回滚 |  | Rollback Lines: put lines back as committed |
| revert | 还原 |  | a commit undone by a new one |
| check out | 签出 |  |  |
| clone | 克隆 |  |  |
| annotate | 批注 |  | Annotate with Git Blame |
| submodule | 子模块 |  |  |
| detached HEAD | 分离的 HEAD |  |  |
| signing | 签名 |  | Commit Signing |

### Packages and tests

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| package | 包 |  | a NuGet package |
| feed | 源 |  | a NuGet feed |
| version | 版本 |  |  |
| vulnerability | 漏洞 |  |  |
| deprecated | 已弃用 |  |  |
| transitive | 可传递 |  | a package another brings in |
| restore | 还原 |  | NuGet's restore |
| user secrets | 用户机密 |  | Manage User Secrets |
| development certificate | 开发证书 |  | the HTTPS one |
| test | 测试 |  |  |
| Unit Tests | 单元测试 |  | tool window |
| test session | 测试会话 |  |  |
| continuous testing | 连续测试 |  |  |
| coverage | 覆盖率 |  | Coverage window |
| passed, failed, skipped | 已通过, 失败, 已跳过 |  | a test's outcome |
| step definition | 步骤定义 |  | a Reqnroll binding |
| Step Library | 步骤库 |  | tool window |
| feature file, scenario, step | 功能文件, 场景, 步骤 |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| container | 容器 |  |  |
| image | 镜像 |  | a container image |
| service | 服务 |  | a Compose or .NET service |
| replica | 副本 |  |  |
| resource | 资源 |  | an Aspire resource |
| orchestration | 编排 |  | Add Aspire Orchestration |
| dashboard | 仪表板 |  |  |
| logs, traces, metrics | 日志, 跟踪, 指标 |  |  |
| structured logs | 结构化日志 |  |  |
| telemetry | 遥测 |  |  |
| endpoint | 终结点 |  | Visual Studio's word (终结点资源管理器) and Microsoft's ASP.NET Core documentation's, kept over everyday 端点 (decisions.md #9) |
| request, response | 请求, 响应 |  |  |
| port | 端口 |  |  |
| volume | 卷 |  | a container volume |

### Profiling

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| Performance Profiler | 性能探查器 |  | tool window |
| profile | 探查 |  | the verb: run under the profiler |
| snapshot | 快照 |  |  |
| memory snapshot | 内存快照 |  | Get Memory Snapshot |
| heap | 堆 |  |  |
| allocation | 分配 |  |  |
| recording | 录制 |  |  |

### Databases

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| database | 数据库 |  |  |
| DB Deck | 数据库工作台 |  | Passenger's database tool window: a workbench (工作台), as 甲板 is a ship's deck alone (decisions.md #5) |
| connection | 连接 |  | a database connection |
| connection string | 连接字符串 |  |  |
| table, row | 表, 行 |  |  |
| query | 查询 |  |  |
| schema | 架构 |  |  |
| migration | 迁移 |  | an EF Core migration |

### Godot

| English | 中文(简体) | Keep | Note |
|---|---|---|---|
| game | 游戏 |  | a Godot game |
| scene, node, script | 场景, 节点, 脚本 |  | as Godot's editor names them |
| signal | 信号 |  |  |
| shader | 着色器 |  |  |
| addon | 插件 |  | Passenger's Godot addon |
| export, export template | 导出, 导出模板 |  |  |
| game loop | 游戏循环 |  | Pause Game Loop |
| frame (game) | 帧 |  | a game's frame (Next Frame) |
| Godot's editor | Godot 编辑器 |  | the person's Godot editor |

## Added while translating

| English | 中文(简体) | Keep | First at (file, key) |
|---|---|---|---|
| Show (an action's verb) | 显示 |  | ActionTitles ShowLog |
| View (the menu) | 视图 |  | MenuTitles View |
| Refresh | 刷新 |  | ActionTitles DatabaseRefresh |
| Rerun | 重新运行 |  | ActionTitles Rerun |
| abort (a rebase, a merge, a cherry-pick) | 中止 |  | ActionTitles AbortRebase |
| X Tool Window (the action showing it) | X 工具窗口 |  | ActionTitles ShowBuild |
| folding | 折叠 |  | MenuTitles Folding |
| Go to Source | 转到源代码 |  | SharedWords GoToSource |
| unpin | 取消固定 |  | ActionTitles UnpinTab |
| log (a program's) | 日志 |  | ActionTitles ContainersLog |
| trace | 跟踪 |  | ActionTitles ContainersShowTrace |
| graph (Aspire's) | 关系图 |  | ActionTitles AspireGraph |
| Commit / Roll Back (a database's) | 提交 / 回滚 |  | ActionTitles DatabaseCommit |
| Finder (macOS's) | 访达 |  | SharedWords Finder |
| Surround With… | 外侧代码… |  | ActionTitles SurroundWith |
| Code Metrics | 代码度量值 |  | ToolWindowTitles CodeMetrics |
| Auto Hide | 自动隐藏 |  | DockingWords AutoHide |
| (window) edge | 边缘 |  | DockingWords LeftEdge |
| regex | 正则表达式 |  | TextSearch RegexStopped |
| match (search) / occurrence | 匹配项 |  | NavigationWords Matches |
| file mask; scope; directory | 文件掩码; 范围; 目录 |  | NavigationWords FileMask |
| File Nesting | 文件嵌套 |  | ExplorerWords FileNesting |
| shared project | 共享项目 |  | ExplorerWords SharedUnimported |
| Dependencies | 依赖项 |  | ExplorerWords Dependencies |
| Trash | 回收站 |  | EditorWords DeletedOutright |
| glyph | 字形 |  | EditorWords MissingGlyphs |
| byte order mark | 字节顺序标记 |  | TextWords ByteOrderMarkAdded |
| Sort Ascending / Descending | 升序排序 / 降序排序 |  | TableWords SortAscending |
| Note / Unnecessary code (a problem's kind) | 提示 / 不必要的代码 |  | MarkerWords ToldAt |
| Welcome to Passenger | 欢迎使用 Passenger |  | WelcomeWords WelcomeTitle |
| Solution Filter | 解决方案筛选器 |  | WelcomeWords |
| Vim mode; mapping; flag | Vim 模式; 映射; 标志 |  | VimWords NotDone |
| outline (Structure) | 大纲 |  | ToolWindowWords OutlineShowsHere |
| Callers / Callees | 调用方 / 被调用方 |  | ToolWindowWords Callers |
| Supertypes / Subtypes | 超类型 / 子类型 |  | ToolWindowWords Supertypes |
| token (lexical) | 标记 |  | ToolWindowWords CloneSetTip |
| staged / partly staged (a changed file's tag) | 已暂存 / 部分暂存 |  | VcsWords StagedTag |
| Unversioned Files | 未受版本控制的文件 |  | ToolWindowWords UnversionedGroup |
| Pop / Apply / Drop (a stash) | 弹出 / 应用 / 删除 |  | ToolWindowWords PopStash |
| advisory (security) | 公告 |  | ToolWindowWords Advisory |
| severity Low / Moderate / High / Critical | 低 / 中 / 高 / 严重 |  | ToolWindowWords SeverityLow |
| Downgrade | 降级 |  | ToolWindowWords DowngradePackage |
| Prerelease | 预发行版 |  | ToolWindowWords Prerelease |
| package source mapping | 包源映射 |  | ToolWindowWords LeftOutByMapping |
| Health | 运行状况 |  | ToolWindowWords DetailsHealth |
| Data Inspector | 数据检查器 |  | ToolWindowWords DataInspector |
| User code (Just My Code) | 用户代码 |  | ToolWindowWords UserCodeColumn |
| Shell path (Settings row) | Shell 路径 |  | ToolWindowWords ShellPathNamesNone |
| View Designer | 查看设计器 |  | ActionTitles FormDesignOnly |
| IDE (gender in pt) | IDE |  | WindowWords IdeInternalErrors |
| design-time build | 设计时生成 |  | WindowWords WaitingToRename |
| string (code) | 字符串 |  | WindowWords IndentationAlready |
| code-behind / markup | 代码隐藏文件 / 标记文件 |  | WindowWords NoCodeBehind |
| writable; Make Writable | 可写; 设为可写 |  | WindowWords MakeWritable |
| prefix key | 前缀键 |  | WindowWords PrefixPressed |
| release notes | 发行说明 |  | WindowWords NoReleaseNotes |
| Trust Parent Folder / Open Without Trusting | 信任父文件夹 / 打开但不信任 |  | WindowWords TrustParent |
| Restore / Maximize / Minimize (window buttons) | 还原 / 最大化 / 最小化 |  | WindowWords Restore |
| central package management | 集中式包管理 |  | WindowWords NotCentralized |
| diagnostic port | 诊断端口 |  | WindowWords WaitingForDiagnosticPort |
| Match case / Words / Regex | 区分大小写 / 全字匹配 / 正则表达式 |  | WindowWords OptionMatchCase |
| Vim's mode names (NORMAL, INSERT, VISUAL…) | kept as Vim writes them |  | WindowWords VimModes |
| override (n.) | 重写 |  | SettingsWords SignpostInheritingLabel |
| popup | 弹出窗口 |  | SettingsWords WindowFontFamilyNote |
| ligatures | 连字 |  | SettingsWords LigaturesLabel |
| fold (v.) | 折叠 |  | SettingsWords FoldFileHeaderNote |
| autosave | 自动保存 |  | SettingsWords OptimizeImportsOnSaveNote |
| formatter | 格式化程序 |  | SettingsWords CSharpFormatterLabel |
| Docker image tag | 镜像标签 |  | SettingsWords DockerHubTagsLabel |
| lockfile | 锁文件 |  | SettingsWords WebRuntimeFromLockfileChoice |
| container engine | 容器引擎 |  | SettingsWords ContainerEngineLabel |
| Edit and Continue | 编辑并继续 |  | SettingsWords HotReloadWhileDebuggingLabel |
| symbol server | 符号服务器 |  | SettingsWords SymbolServersLabel |
| headless | 无头模式 |  | SettingsWords GodotTestsWindowedNote |
| delegate | 委托 |  | SettingsWords CompletionParenthesesNote |
| Always for this folder | 始终针对此文件夹 |  | SettingsWords AgentFoldersNote |
| Live Templates / Postfix Completion | 实时模板 / 后缀补全 |  | SettingsWords LiveTemplatesPage |
| Languages and Frameworks | 语言和框架 |  | SettingsWords LanguagesPage |
| Version Control | 版本控制 |  | SettingsWords VersionControlPage |
| Trusted Folders | 受信任的文件夹 |  | SettingsWords TrustPage |
| Narrator (Windows) | 讲述人 |  | SettingsWords SoundCuesNote |
| English (a language's own name) | English |  | SettingsWords LanguageEnglish |
| base type; inheritors | 基类型; 继承者 |  | AssistWords SelectBaseAndMembers |
| fix (n.); Quick-fix; Refactoring | 修复; 快速修复; 重构 |  | AssistWords QuickFixKind |
| severity; diagnostic | 严重性; 诊断 |  | AssistWords RoslynTakes |
| raw string | 原始字符串 |  | AssistWords RawStringCannotSay |
| untracked / tracked (Git) | 未跟踪 / 已跟踪 |  | AssistWords UntrackedFolder |
| hook (Reqnroll) | 挂钩 |  | AssistWords Hooks |
| Scenario Outline; doc string | 场景大纲; 文档字符串 |  | AssistWords GherkinExamples |
| Gherkin tag | 标签 |  | AssistWords GherkinTag |
| input action; autoload; group (Godot) | 输入动作; 自动加载; 组 |  | AssistWords AddInputAction |
| uniform; render mode (shaders) | uniform; 渲染模式 |  | AssistWords ShaderRenderMode |
| overload | 重载 |  | AssistWords MoreOverloads |
| record; union; local function | 记录; 联合类型; 本地函数 |  | AssistWords TheDeclared |
| type parameter; named argument | 类型参数; 命名实参 |  | AssistWords CompletionKind |
| Select None; Next (a dialog's button) | 取消全选; 下一步 |  | AssistWords SelectNone |
| Rename Anyway / Delete Anyway | 仍然重命名 / 仍然删除 |  | AssistWords RenameAnyway |
| theme source | 主题源 |  | ThemeWords PathsNoList |
| package manager | 包管理器 |  | UpdatesWords PackagedCommandByNone |
| disk image | 磁盘映像 |  | UpdatesWords NoBundleIdentifier |
| archive / unpack | 压缩包 / 解压 |  | UpdatesWords UnpackedByHand |
| record (C#) | 记录 |  | ExtensionWords SignatureOfParameters |
| previewer | 预览器 |  | XamlWords StartingPreviewer |
| constructor / modifier | 构造函数 / 修饰符 |  | ExtensionWords ConstructorNamed |
| method group | 方法组 |  | ExtensionWords MethodGroup |
| interpolated string | 内插字符串 |  | ExtensionWords InterpolationDiffers |
| handler | 处理程序 |  | LspWords HandlersMissing |
| listen (on a port) | 侦听 |  | LspWords NothingListens |
| markup extension | 标记扩展 |  | XamlRefactoringWords MarkupExtensionNoValue |
| data context / data template | 数据上下文 / 数据模板 |  | XamlDiagnosticWords CannotResolveInDataContext |
| start tag / end tag (XML) | 开始标记 / 结束标记 |  | XmlWords StartTagNotClosed |
| form (WinForms) / component tray | 窗体 / 组件栏 |  | FormWords InTray |
| throw (an exception) | 引发 |  | PostfixTemplates ThrowsExpression |
| stylesheet | 样式表 |  | WebWords HttpStylesheetsOnly |
| container registry | 注册表 |  | WebWords RegistryByVariable |
| evaluation (n.); implicit evaluation | 计算; 隐式计算 |  | DebuggerWords AnEvaluation |
| hit (a breakpoint's); hit count | 命中; 命中次数 |  | DebuggerWords HitCountUnread |
| snapshot point | 快照点 |  | DebuggerWords SnapshotLimitOutOfRange |
| bind (a breakpoint) | 绑定 |  | DebuggerWords NoModuleYet |
| stop (n., the debugger's) | 停止 |  | DebuggerWords FromEarlierStop |
| throw (an exception) | 引发 |  | DebuggerWords EvaluationThrew |
| thread (gender) | 线程 |  | DebuggerWords NeedsThreads |
| managed code / heap | 托管代码 / 托管堆 |  | DebuggerWords NoAbortOutsideManagedCode |
| debuggee | 被调试程序 |  | DebuggerWords CastRefusedTo |
| box / unbox | 装箱 / 取消装箱 |  | DebuggerWords ValueNotBoxed |
| backing field | 支持字段 |  | DebuggerWords DataNoBackingField |
| relay (the device's debugger relay) | 中继 |  | DebuggerWords RelayClosedBeforeHello |
| array | 数组 |  | DebuggerWords NotAnArrayType |
| span (OpenTelemetry) | 跨度 |  | TelemetryWords SpanHierarchy |
| dump (heap) | 转储 (堆转储) |  | ProfilerWords HeapDumpLacks |
| exit code / signal | 退出代码 / 信号 |  | ExitCodes Code |
| socket | 套接字 |  | LiveTreeWords SocketTooLong |
| Get Snapshot | 获取快照 |  | ProfilingWords GetSnapshot |
| Call Tree / Hot Spots / Flame Graph | 调用树 / 热点 / 火焰图 |  | ProfilingWords CallTreeTab |
| garbage collection / generation | 垃圾回收 / 代 |  | ProfilingWords NoCollections |
| Unhandled (exception) | 未经处理 |  | DebuggingWords Unhandled |
| scope (the debugger's Variables) | 作用域 |  | DebuggingWords ScopeNoValue |
| debug adapter | 调试适配器 |  | DebuggingWords AdapterMissing |
| workspace | 工作区 |  | LaunchWords AppHostAlreadyRunning |
| Run/Debug Configurations | 运行/调试配置 |  | LaunchWords ConfigurationsTitle |
| Use external console | 使用外部控制台 |  | LaunchWords UseExternalConsole |
| Exe path / Working directory | 可执行文件路径 / 工作目录 |  | LaunchWords WorkingDirectoryLabel |
| self-contained / framework-dependent | 独立 / 依赖框架 |  | LaunchWords FrameworkDependent |
| program arguments | 参数 (not 实参) |  | LaunchWords ArgumentsLabel |
| Compose override file | 覆盖文件 |  | LaunchWords OverrideUnwritten |
| network (Docker) / mount | 网络 / 挂载 |  | ContainerWords DetailsMounts |
| health / healthy / unhealthy | 运行状况 / 运行状况良好 / 运行状况不佳 |  | ContainerWords UnhealthyStreak |
| plugin | 插件 |  | ContainerWords ScoutMissing |
| set aside / put back | 移到一旁 / 放回原处 |  | ContainerWords SettingAside |
| MSBuild target / task | 目标 / 任务 |  | MSBuildWords Target |
| evaluate (MSBuild) | 评估 (not the debugger's 计算) |  | MSBuildWords CouldNotEvaluate |
| body / header (HTTP) | 正文 / 标头 |  | EndpointWords Body |
| trim (assemblies) | 剪裁 |  | DeviceWords BuildTrimmed |
| Accept Yours / Accept Theirs (activity names) | 采用当前 / 采用传入 |  | VcsWords AcceptYoursActivity |
| input action / input map | 输入动作 / 输入映射 |  | GodotWording AddActionAsked |
| autoload (Godot) | 自动加载 |  | GodotWording NoAutoload |
| export preset (Godot) | 导出预设 |  | GodotWording ExportPresetsSection |
| Play (Godot's editor's) | “运行” |  | GodotWording BuildingForPlay |
| helper (Passenger's, in a game) | 帮助程序 |  | GodotWording HelperFailed |
| plugin (Godot) | 插件 |  | GodotWording PluginsSection |
| layer (Godot) | 层 |  | GodotWording LayersSection |
| the person (the one at the window, in a refusal) | 用户 |  | Refusals TrustIsThePersons |
| banner (over the editors or the window) | 横幅 |  | Refusals AgentInstalls |
| Debug console | 调试控制台 |  | Refusals InputFromStarter |
| view (a database's) | 视图 |  | Refusals NoDatabaseTable |
| worker (Azure Functions') | 工作进程 |  | Refusals FunctionsUnprofiled |
| instrumentation (Android's) | 插桩（instrumentation） |  | Refusals NoInstrumentation |
| seam (where a fake stands in) | 接缝 |  | Refusals FakeNeedsSeam |
| sealed / static (a class) | 密封的 / 静态的 |  | Refusals FakeNeedsSeam |
| live stop (the debugger's) | 当前停止点 |  | Refusals LiveStop |
| emulation (x64 on Arm) | 仿真 |  | Refusals OnlyNativeSdkOn |
| Podman machine | Podman 虚拟机 |  | Refusals X64OnlyUnrunnableOn |
| design-time factory (EF Core) | 设计时工厂 |  | Refusals NoEfFactoryConnection |
| Applications (macOS's folder) | “应用程序”文件夹 |  | Refusals CommandOfTranslocatedCopy |
| another program's own screens and settings (Android Studio's Device Manager and SDK Manager, Xcode's Settings, Docker Desktop's settings) | kept as that program writes them | keep | Refusals NoTargets |
| moment (step back debugging) | 时刻 |  | DebuggingWords MomentOf |
| past stop | 过去的停止点 |  | DebuggingWords GoingOnFromLiveStop |
| plot (a column across calls) | 绘制 |  | ToolWindowWords PlotColumn |
| display (X's, which a window opens on); desktop session; X forwarding | X 显示; 桌面会话; X 转发 |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | 类图 |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | 分区 |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | 拦截器 |  | ActionTitles, GoToInterceptor; Microsoft Learn's Chinese |
