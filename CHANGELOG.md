# 更新记录

## 2.0.1（2026-12-15）

- 公开版仅附示例数据，完整数据请向社区管理员获取。
- 管理版：更新离线图鉴后，在模型表悬停看双角度预览，右键看大图或定位图鉴；支持按有无图片筛选。
- 管理版：指令可添加个人备注并用拼音搜索，同名条目也能分别收藏。
- 挤服可设置最后一局还剩几分钟时等下一轮，重启提醒可单独开启。
- 开启失败重试后，确认满员或连接重试耗尽时可提前恢复空位监测。
- 修复部分系统缩放下识别不到满员弹窗的问题，改善小窗口和超宽屏识别。
- 优化自动倒计时跟服和同步，减少切服后仍显示上一服时间的情况。
- Page Up / Page Down 只微调当前阶段，核弹单独校准，换局自动重置。新配置常规偏移从 0 秒开始，保留已有设置。
- 准星新增 20 套精选方案，支持 RX 码和 PNG 分享。导入会新建并选中方案，保留原方案。
- 卡片快捷键可只复制，也可先打开游戏聊天框，松键粘贴、手动发送。
- 可勾选文本和图片卡片，打包成 `.rxpack` 分享或批量导入。
- 优化深色主题和小窗口布局，右下角左键切换深浅色，右键选择跟随系统。
- 修复多处卡片保存、图片管理和备份恢复问题，减少异常时的数据丢失。

## 2.0.0（2026-12-13）

- 公开版仅附示例数据，完整数据请向社区管理员获取。
- 管理版：模型表扩充至 522 条，按 12 大类、69 个分组整理，方便按阵营和角色查找。
- 管理版：新增离线模型图鉴，按需下载后可看双角度预览、收藏模型、复制换模指令。
- 管理版：全局搜索默认跳过模型表，点「范围」可自选搜索表格并记住选择。
- 管理版：恢复部分指令的注解和备用写法，长注解自动换行，搜索命中处会高亮。
- 管理版：优化在线选人，切换服务器后清除上一服的选择，减少选错人的情况。
- 服务器列表支持筛选和置顶，筛选后已勾选的服务器仍会参与监测。
- 优化进服画面识别，减少游戏正在加载时重复发起连接的情况。
- 自动倒计时跟服更准，在游戏或倒计时页可用 Page Up 加 1 秒、Page Down 减 1 秒。
- 误删卡片后 10 秒内可按 Ctrl+Z 撤销，分组和星标一并恢复。
- 改进卡片拖动排序，重启工具箱后记住上次的卡片视图。
- 设置中可选择启动页，调整屏幕提示的位置、字号、时长和透明度。
- 改善小窗口下的导航和卡片布局，加快设置页和关于页首次打开速度。
- 修复切出游戏或关闭热键后，按键宏可能仍按住目标键的问题。

## 1.9.4（2026-12-10）

### 挤服核心重构与体验升级
- **「自动进服（默认）」防 30 秒冷却模式（双端通用）**：
  - 将主分段重构为 **「自动进服」** 与 **「古法挤服」**（原连按回车 / 单一 IP / 多服轮询整合归入「古法挤服」并补充冷却提醒）。
  - 「自动进服」支持配置 **`账号`**（默认 `有 VIP（有空位即进）` ≥1 空位；`无 VIP（避开8预留位）` 固定需 >8 空位）、**`检测频率`**（1/2/3 秒）与 **`触发进服后`**（`停止` / `失败后重试`），设置自动保存至 `settings.ini`；满员期间仅查 A2S 人数、零发包不触发 30 秒冷却，空位达标走 `steam://rungame/4000/.../+connect` 后台直连（[MainForm.JoinAndOcr.cs](src/MainForm.JoinAndOcr.cs) / [MainForm.Core.cs](src/MainForm.Core.cs)）。
  - 选择「失败后重试」时**内置强制开启后台识屏防误踢**（隐藏冗余「进服后自动停」勾选框，仅「古法挤服」保留）：冷却期间每 2 秒后台以 `PrintWindow(PW_RENDERFULLCONTENT)` 抓帧检查游戏画面（GMod 可放后台但建议不要最小化），识别到加载即停、确认未进服则 35 秒冷却后继续自动蹲位（[Native.cs](src/Native.cs) / [MainForm.JoinAndOcr.cs](src/MainForm.JoinAndOcr.cs)）。
- **服务器列表新增「回合」列与边缘缓存中转（双端通用）**：
  - 列表由 6 列扩充为 7 列（在 `地图` 与 `延迟` 间新增 **`回合`** 列并支持表头点击排序，同步调整 150% DPI 自适配列宽并加宽 `地址` 列避免端口号截断）。
  - 在 `rx-tools.pages.dev` 侧新增公开只读边缘缓存路由 `GET /api/server-status`（15 秒 `caches.default` + Isolate 内存单飞，零 KV 写入开销、按需触发零闲置负担）；客户端仅在「挤服助手」可见时拉取、并与 A2S 轮询解耦，支持本地每秒自减、20+ 分钟长倒计时与中转异常时降频（30s）自动直连源站兜底（[player_worker.js](build/pages/player_worker.js) / [MainForm.ServerList.cs](src/MainForm.ServerList.cs)）。

### 安全性全量审计加固
- **更新信任链、数据保护与图床安全**：严格收敛自更新及重定向 HTTPS 域名白名单并在自更新拉起前增加二次 SHA256 复核；还原备份强剥离敏感配置键、`.rxbak` 导出自动剔除云端删除凭证；强化 `custom-images\` 路径穿越/UNC 拦截及远程图重定向 SSRF 校验；全面替换共享无正则 `MiniJson` 并加固服务端 `_worker.js` / `player_worker.js` / `rx-hub.mjs` 恒定时间比对与防错信息泄露（[MainForm.About.cs](src/MainForm.About.cs) / [MainForm.DataBackup.cs](src/MainForm.DataBackup.cs) / [MainForm.Custom.cs](src/MainForm.Custom.cs) / [MiniJson.cs](src/MiniJson.cs)）。
- **双端验证扩展**：管理版自检增至 **140 项**、玩家版自检增至 **59 项**（[MainForm.SelfTest.cs](src/MainForm.SelfTest.cs)）。

---

## 1.9.3（2026-12-08）

### 新增功能与体验优化
- **「自定义复制」全面升级（原「自定义文案」，双端通用）**：
  - 新增图片与 GIF 快捷复制卡片（`custom.txt` 无损兼容 `[RXIMG:LOCAL]` / `[RXIMG:URL]` + `[RXMETA:DEL]<token>`）：静态图默认本地保存，点卡片写入静态位图进游戏聊天框 `Ctrl+V` 直发；GIF 动图推荐上传生成直链，在聊天框粘贴直链由游戏渲染动图（[MainForm.Custom.cs](src/MainForm.Custom.cs) / [ModernControls.cs](src/ModernControls.cs)）。
  - 添加/编辑图片弹窗支持文件选择、剪贴板导入、窗口内直接 **`Ctrl+V` 粘贴**与文件拖入，智能引导横幅与双向防误用确认，并新增右上角 **`?` 工作原理与说明**弹窗；主页新增 `全部 / 文案 / 图片` 筛选、支持页面直接拖入建卡、真 GIF 预览框与右键一键本地/直链互转。
  - **免费图床智能分流与云端删图退配额**：2 MB 以内走免登录 PICUI；2~10 MB 走绑定在 `rx-tools.pages.dev` 的 Cloudflare R2（`rx-images`），单张上限 10 MB、字节 SHA-256 秒传去重、单 IP 上限 100 MB；首次上传自动保存 32 位 `delToken`，右键或编辑删除时支持 `POST /api/img/delete` 物理销毁 R2 原图、清理边缘缓存并退还对应 IP 与总桶配额（[player_worker.js](build/pages/player_worker.js) / [stats.py](build/stats.py)）。
  - **内置一次性图片样例**：管理版与玩家版单文件 exe 均嵌入静态图资源，首次启动或老版本更新后首次启动按 `settings.ini` 中的 `CustomSampleVer=1` 一次性写入「唐蛇-直链GIF图样例」（无删除凭证，防误删）与「蛆猝死-本地静态图样例」（`custom-images\sample_qucusi.jpg`），用户手动删除后不再复活（[MainForm.Core.cs](src/MainForm.Core.cs) / [build.ps1](build/build.ps1)）。

### 修复与细节打磨
- **交互与右键菜单修复**：修复 `CustomPhraseCard` 右键误触发左键复制的问题（[ModernControls.cs](src/ModernControls.cs)）；修复 `Toast` 隐藏时顺带关闭当前右键菜单的问题（[Widgets.cs](src/Widgets.cs)）；为未自定义右键菜单的文本框挂载精简右键菜单（移除原生 `从右到左的阅读顺序` / `Unicode 控制字符` 冗余项，只读文本框仅保留复制/复制全部/全选，[MainForm.Core.cs](src/MainForm.Core.cs)）。
- **双端验证扩展**：管理版自检增至 **133 项**、玩家版自检增至 **53 项**（覆盖卡片左右键分离、图片/GIF 编码解析、PICUI/R2 协议解析与配额/删除凭证解析、内置样例解包与去重，[MainForm.SelfTest.cs](src/MainForm.SelfTest.cs)）。

---

## 1.9.2（2026-12-01）

### 新增功能与体验优化
- **自定义按键（按键宏）**：左侧导航「实战工具」新增「自定义按键」独立页面，支持自由组合触发键与最多 6 个目标按键，提供「切换按住 / 切换连发 / 瞬时组合」三种模式；内置开箱即用的 `=` 自动奔跑（`W + Shift`）与 `-` 自动前进预设，支持按 `S` 自动停止与切出 GMod / 关闭热键 / 退出时自动松键防卡键，配置持久保存至 `settings.ini`（[MainForm.Macros.cs](src/MainForm.Macros.cs) / [Native.cs](src/Native.cs) / [Theme.cs](src/Theme.cs)）。
- **挤服列表「同步线上」与布局优化**：挤服页新增「同步线上」按钮并支持启动检查更新时从独立线上清单 `servers.json` 无损增量合并（已存在 IP 自动跳过、严格保留玩家原有备注与已缓存服名）；同步调整挤服页首行工具栏间距与列表提示文案，修复 960px 默认窗体及 125% DPI 下右侧控件裁切问题（[MainForm.ServerList.cs](src/MainForm.ServerList.cs) / [MainForm.JoinAndOcr.cs](src/MainForm.JoinAndOcr.cs)）。
- **倒计时带标注预设同步与老用户无损迁移**：从内置「标准对局(带标注)」移除已过时的首条 `17:00 事件①`（无标注默认预设「标准对局」保持不变）；启动加载配置时若检测到老用户的「标准对局(带标注)」与旧版默认 14 节点完全一致则自动无损升级，玩家自行修改过的方案严格保留不覆盖；管理版自检增至 **126 项**（[Overlay.cs](src/Overlay.cs) / [MainForm.JoinAndOcr.cs](src/MainForm.JoinAndOcr.cs) / [MainForm.SelfTest.cs](src/MainForm.SelfTest.cs)）。

---

## 1.9.1（2026-11-23）

### 新增功能与界面优化
- **在线选人 & `Alt+K` 原地联动**：顶栏新增「在线选人」入口，同步挤服收藏夹服务器名单，支持拼音搜索、隐藏 Bot、3 种排序与「查找我在哪个服」；`Alt+K` 快捷搜索支持直接输入 **`@`**、点击目标胶囊或按 `Ctrl+T` 原地切换在线玩家列表，设为目标后立即退回指令检索；目标名含分号 `;` 时自动加引号防止控制台误拆句（[OnlinePlayerPicker.cs](src/OnlinePlayerPicker.cs) / [CommandPalette.cs](src/CommandPalette.cs) / [MainForm.Navigation.cs](src/MainForm.Navigation.cs)）。
- **独立「设置」页（管理版）**：左侧导航栏底部新增「设置」页（[MainForm.Settings.cs](src/MainForm.Settings.cs)），将界面主题/侧栏折叠/关闭缩进托盘、`Alt+K` 位置/透明度/选人偏好、全局热键、数据更新与备份、日志占用查看与一键清空集中收拢并与原快捷入口双向实时同步；「关于与更新」同步精简并新增「更多设置…」快捷跳转，导航栏新增紧凑高度自适应防重叠缩放（[ModernControls.cs](src/ModernControls.cs) / [Theme.cs](src/Theme.cs)）。
- **屏幕准星方案卡片与可选收进托盘**：准星页新增可视化方案卡片条（4 套默认/最多 6 套自定义、支持保存覆盖/新建/右键重命名与删除）及中心位置 `±20px` 微调（[Overlay.cs](src/Overlay.cs) / [MainForm.JoinAndOcr.cs](src/MainForm.JoinAndOcr.cs)）；支持可选「点关闭 `(×)` 缩进系统托盘」与重复启动单实例唤醒（不销毁窗口句柄、不掉热键）。
- **纯说明卡片分层 & 文案精简**：数据表中不可展开的纯解释性条目升级为暖琥珀圆角提示卡片 + `说明` 胶囊徽标，与蓝色可折叠分类头清晰区隔（[Widgets.cs](src/Widgets.cs)）；全量精简新增界面的技术术语，并修复 `Alt+K` 右下角透明度胶囊省略号截断。

### 底层安全与稳定性加固
- **性能与安全**：OCR 改用 `SoftwareBitmap.LockBuffer` 零 PNG 内存直传与 `TaskCompletionSource` 异步等待；更新下载禁止 HTTPS 降级跳转、限制下载体积并在生产默认拒绝 `file://`；`MiniJson` 严格校验字面量；`HubKey` 支持本地 DPAPI 加密持久化（`HubKeyEnc`），备份脱敏同时剔除明文/密文密钥；新增按来源限流的 `Native.LogWarn`、`GetLogSizeBytes()` / `ClearLog()` 与退出时释放 `Overlay`；管理版自检增至 **121 项**。

---

## 1.9.0（2026-11-19）

### 界面架构与效率革新
- **管理版工作台重构**：告别顶部拥挤的 10 个 Tab，升级为**可折叠左侧导航轨**（[NavRail](src/ModernControls.cs)）+ **顶部全局目标玩家栏**（跨 6 张表实时同步并记忆最近 8 个目标）+ **底部交互状态胶囊栏**（[StatusPillBar](src/ModernControls.cs)，点击胶囊直切准星/跳页/打开热键设置）。将「挤服助手」「屏幕准星」「倒计时」提升为一级直达页签，并将数据表底部预览压缩为 `44px` 按需展开代码栏，首屏可视高度提升近 **45%**（[MainForm.Navigation.cs](src/MainForm.Navigation.cs) / [MainForm.Data.cs](src/MainForm.Data.cs)）。
- **全局命令面板（`Alt+K` 全局热键与顶栏「呼出全局搜索弹窗」）**：支持**居中 / 左侧 / 右侧三档悬浮覆盖层**（侧边模式自动丝滑滑出并切换为完整命令的双行卡片，再按一次 `Alt+K` 自动收起并切回游戏焦点）与半透明调节（默认 `86%`，支持点击底栏胶囊与 `Ctrl+滚轮` 微调并持久化）及 Win11 硬件圆角；内置纯 C# 智能拼音引擎（支持全拼/首字母/混拼如 `xrq`、`jiqiren`、`jiqr`，含 `zh/ch/sh` 双字母声母、常见多音字、GBK 二级/繁体游戏字与系统兜底），支持跨 6 张数据表 + 自定义文案多词搜索、星标置顶与最近复制排序、快捷 `Enter`/`Shift+Enter`（`ulx`）复制（[CommandPalette.cs](src/CommandPalette.cs)）。
- **常用收藏汇聚与折叠列表性能优化**：数据表左侧新增 `★` 收藏开关（持久化至 `pins.txt` 并纳入 `.rxbak` 备份），右侧命令改用圆角等宽代码胶囊（Code Chip），支持搜索命中关键词局部高亮；同步重构 `WrapList` 为固定滚动条槽位、按需懒测与局部重绘，彻底解决分类展开/收起跨越视口高度时的掉帧卡顿（[Widgets.cs](src/Widgets.cs) / [Theme.cs](src/Theme.cs)）。

### 游戏内 HUD、可视化与工作流
- **真 32-bit 每像素透明 HUD（`UpdateLayeredWindow`）**：彻底淘汰洋红扣色与锯齿边缘——矢量准星支持抗锯齿、0~2px 黑色外描边与透明度滑块；自定义 PNG 完整保留 8-bit Alpha 半透明光晕；预览框右键支持暗底/亮底/棋盘格切换；倒计时默认升级为高清黑边纯数字，并可选开启半透明胶囊背板与进度条，同时修复低频呼吸脉冲掉帧问题；`Toast` 升级为带状态灯的圆角浮层（[Native.cs](src/Native.cs) / [Overlay.cs](src/Overlay.cs)）。
- **可拖动倒计时时间轴 & A2S 雷达增强**：倒计时页顶部新增横向交互时间轴画布（[TimelineCanvas](src/ModernControls.cs)），支持**直接点击/拖动轨道调整倒计时进度**并实时预览变色/闪烁/事件触发，同时支持标钉悬停查看与点击定位；挤服助手 A2S 解析出**当前地图**、**实时延迟（Ping ms）**并在人数徽标底部绘制容量进度条，支持按地图/延迟排序（[MainForm.ServerList.cs](src/MainForm.ServerList.cs) / [MainForm.JoinAndOcr.cs](src/MainForm.JoinAndOcr.cs)）。
- **现代自定义卡片 & 安全性/Bug 修复**：自定义文案改用左色条 + 两行正文预览卡片（[CustomPhraseCard](src/ModernControls.cs)），支持 `{target}` 动态目标与多行右键 `; ` 控制台串联复制（[MainForm.Custom.cs](src/MainForm.Custom.cs)）；「关闭热键」按钮新增游戏原生危险快捷键误触警告提示；修复热键关闭态改键误重开全局热键及右键复制替换命令漏替换目标 ID 问题（[MainForm.Hotkeys.cs](src/MainForm.Hotkeys.cs) / [MainForm.Data.cs](src/MainForm.Data.cs)）。

---

## 1.8.3（2026-11-19）

### 安全与更新体验
- **在线更新加固与进度可视**：默认更新地址及跳转链接强制校验 HTTPS（本地回环调试地址除外）；支持下载百分比实时进度条，系统代理不可达时自动尝试直连回退；`.old` 旧文件改为重启后延时/启动清理并支持异常回退（[MainForm.About.cs](src/MainForm.About.cs) / [program.cs](build/program.cs)）。
- **备份脱敏与防误覆盖**：`.rxbak` 备份导入/导出自动对 `HubKey=` 进行脱敏处理，避免误传泄漏密钥；应用云端数据表前自动创建本地备份（`ApplyDataOverrides`），且仅落盘存在实际差异的条目（[MainForm.DataBackup.cs](src/MainForm.DataBackup.cs) / [MainForm.Data.cs](src/MainForm.Data.cs)）。

### 体验优化与修复
- **表格编辑防护与对比精准化**：`EditDataTab` 基于临时副本编辑，提供保存/取消明确确认及单元格文本规范化；`ComputeTabDiff` 与备份对比限定在各自段名范围内，列表摘要解析改为高性能流式读取（[MainForm.DevHub.cs](src/MainForm.DevHub.cs) / [MainForm.DataBackup.cs](src/MainForm.DataBackup.cs)）。
- **多屏定位与输入法清理**：屏幕准星/倒计时支持按游戏窗口所在显示器坐标精准定位（`GetTargetScreenBounds`），副屏也能居中对齐；切英文输入法时若临时加载了系统英文布局，退出发送时自动卸载还原，不残留多余输入法（[Overlay.cs](src/Overlay.cs) / [Native.cs](src/Native.cs) / [MainForm.JoinAndOcr.cs](src/MainForm.JoinAndOcr.cs)）。
- **服务端与发布工程化**：Worker 鉴权增加缓存与写入限流（[build/pages/_worker.js](build/pages/_worker.js)），开发者提交接口清晰透传 4xx/5xx 错因；新增 `build/verify.ps1` 与 `build/local_update_test.py` 一键回归及本地模拟自更新脚本（管理版自检增至 **87 项**）。

---

## 1.8.2（2026-11-17）

### 新增与优化
- **分类表默认收起与一键展开/收起**：启动时各数据表可折叠分组默认全收起；单次运行期间切换标签页、切换窗口、切换写法或填写目标 ID 均保留你手动调整的折叠状态；搜索区下方新增「全部展开 / 全部收起」联动切换按钮（[Widgets.cs](src/Widgets.cs) / [MainForm.Data.cs](src/MainForm.Data.cs)）。
- **悬浮窗前台切换自动补置顶**：屏幕准星与倒计时悬浮窗检测到前台窗口切换后延迟 `220ms` 自动补齐 `MakeTopmost`（配合 2 秒轻量兜底，`SWP_NOACTIVATE` 不抢游戏焦点），解决从桌面切回游戏或配合全屏缩放工具时悬浮窗被遮挡的问题（[MainForm.Core.cs](src/MainForm.Core.cs)）。

### 修复与数据同步
- **修复「上传到服务器」偶发 `bad sha256` 失败**：`JsonEsc` 对 `< ' '` 控制字符改用标准 `\u00xx` 无损转义（不再替换为 `' '` 导致与本地原文哈希不一致），同时 `DevCell` 在导出/提交快照时清理粘贴带入的隐藏控制字符（自检增至 **79 项**）。
- **数据表更新**：合入合作开发者实测修订（物品表枪械栏 `L85` 替换为 `cw_kk_ins2_cstm_l85`、`127` 标题修正为 `血肉枪/SCP-122`、技能表 `SCP-5000模式（5K）` 标题调整）。

---

## 1.8.1（2026-11-17）

### 修复与调整
- **修复 `WrapList` 快速连点多分类标题失效**：禁用 `ControlStyles.StandardDoubleClick` 避免 500ms 内连续点击被判定为双击吞掉，并将可折叠标题切换提前到 `OnMouseDown` 即时触发，消除上方分组收起动画位移导致 `OnMouseClick` 点偏的问题（管理版自检增至 **78 项**）。
- **补充管理版识别后缀**：主窗口标题、`关于` 页主标题以及 `exe` 程序集属性（`AssemblyTitle` / `AssemblyProduct` / `AssemblyDescription`）统一增加 `（管理版）` 标识，与玩家版明确区分。
- **规范开源与免费声明**：将 [MainForm.About.cs](src/MainForm.About.cs) 与 [使用说明.txt](docs/使用说明.txt) 中的授权与开源措辞调整为标准 MIT License 表达，并明确提示请勿从任何付费或倒卖渠道购买。

---

## 1.8.0（2026-11-17）

> [!IMPORTANT]
> **重要更新提醒（升级用户必读）**
> 1. **主程序文件名固定为 `Rx工具箱.exe`**：自本版本起取消文件名中的版本号后缀（由原 `RX工具箱 V1.7.exe` 改名为 `Rx工具箱.exe`），今后升级版本号也不再改名。**此次更新完成后，原有的“V1.7”桌面快捷方式会失效**，请删除旧快捷方式并右键 `Rx工具箱.exe` 重新创建，或手动修改原快捷方式的目标路径。
> 2. **曾自定义过指令/物品表的用户请核对数据与备份**：若你此前在「编辑条目」中修改过条目（目录中存在 `data-custom.txt`），旧版本升级时可能未将官方新版 `phrases.json` 覆盖写入对应列表。1.8.0 起改为仅锁定你亲手修改过的页签，并在「关于 → 数据对比与备份管理…」中支持拉取最新官方表、查看新旧差异明细、按页清除本地覆盖及 `.rxbak` 完整备份/选择性还原，建议更新后点开核对并及时备份。

### 新增与优化
- **指令列表分类折叠**：点击任意含下属条目的分类标题栏（普通分类与 `▓` 一级大类）即可展开/收起，无需额外按钮，带约 150ms 平滑抽屉动画与旋转指示箭头；自动兼容顶部/中间无下属条目的“提示/说明”独立横幅。
- **折叠状态与交互联动**：收起后右侧显示已收起条目数；切写法（主指令 / `devforcespawn` / `ulx`）或填写目标 ID 时保留折叠状态；右上角「分类 ▾」跳转自动展开目标分组；方向键上下选择自动跳过已折叠条目。
- **数据更新自主选择与本地备份还原中心**：
  - 在「关于」页新增「更新时数据表处理」策略选项：**询问我**（默认，先下载校验再由用户选“替换(先自动备份) / 暂存为 `phrases.new.json`”）、**自动替换未改页（保留自改页）**、**仅下载暂存不自动替换**。
  - 修复 `SaveDataOverrides` 过去会一次性把全部 6 张表锁进 `data-custom.txt` 的问题：改为只记录用户真正修改过的页签，未改动页签持续随官方 `phrases.json` 同步更新。
  - 新增「数据对比与本地备份管理」中心（`关于` 页与「编辑条目」均可进入）：支持不升 exe 单独检查/拉取最新官方数据、查看每张表增删改差异明细、清除单页本地修改、手动/自动完整备份为单文件 `.rxbak`（涵盖 `custom.txt` / `data-custom.txt` / `phrases.json` / `settings.ini` / `servers.txt` / 自定义准星图）、导出外部备份文件，以及按勾选部分即时热还原（还原前自动防误操作备份）。

### 架构与安全改进
- **主程序固定命名与旧名平滑迁移**：产物固定为 `Rx工具箱.exe`；从 `RX工具箱 V1.x.exe` 自动更新进入 1.8.0 时，启动后会在同目录内以纯 C# 原地迁移更名为 `Rx工具箱.exe` 并弹出引导提醒。
- **重构自动更新为纯 C# 原地改名替换**：移除 `powershell.exe -EncodedCommand` 与 `%TEMP%\*.exe` 中转，改为同目录 `.upd` 下载与 64 位 SHA256 校验、`.old` 原地改名替换、`--after-update <oldPid>` 进程退出握手清理与启动失败原子回滚保护，减少安全软件误报（自检扩至 **76 项**）。
- **死代码清理**：移除 `Native.cs` 中未使用的 `SendInput` / `SendScan` / `PressKey` 相关 P/Invoke 与结构体定义。

---

## 1.7.5（2026-11-17）

- 数据表与 `ulx` 映射优化；新增屏幕倒计时（时间链）悬浮窗与 `F9`/`Ctrl+F9`/`F10` 热键；三档主题（默认护眼浅色）；自绘滚动条与全量安全审计修复。

---

## 1.6.0（开发中）

规划见 `docs/开发计划-V1.6.md`。开工前先确认该文档第 6 节的三个问题。

### 计划内
- （待填）`rx-core.cs` 拆分
- （待填）死代码清理

### 修复
- （待填）

---

## 1.5.0

外部审计（Gemini）+ 重构改进版合入。审计报告见 `docs/审计报告-V1.4.md`。

### 阻断级修复
- **OCR 自动停止没有复位状态**：只置 `autoOn=false`，`typingOn` 仍为 true → 下次 F6 要按两次、
  按钮显示成"停止中"、且游戏输入法永久卡在英文。现在统一走 `StopActiveJoin()`，一并还原输入法。
- **手动档每次 Tick 提前 return**：游戏在后台时 `lastEnter` 不更新，导致 OCR 与状态栏刷新被永久短路。
- **OCR 跑在 UI 线程**：每 2 秒截屏 + PNG + WinRT 识别同步阻塞 100~400ms；且
  `SoftwareBitmap` / `InMemoryRandomAccessStream` / `DataWriter` 全部没释放，挂机半小时泄漏近千个非托管对象。
  现改为后台线程 `TriggerOcrCheckAsync` + 引擎缓存 + 严格 using。
- **抓键弹窗期间热键兜底误触发**：改键时按 F6 会启动挤服、按 Ctrl+F9 会退出程序。已加 `capturingKey` 守卫，
  并按用户自定义的 `hkVk/hkMod` 动态轮询。
- **挤服中切换模式/增删服务器**：目标列表与实际运行状态脱节；刷新人数的后台回调还会按旧下标写入新列表，
  把真名/人数写串行并持久化。已加 `favVersion` 版本号 + 地址双重校验。
- **刷新人数写错列**：`"查询中…"` 写到第 2 列（服务器名）而不是人数列。

### 重要修复
- 剪贴板：重复 SetText、被锁时静默把玩家原剪贴板（可能是密码）粘进控制台；现在带 3 次重试，
  写入失败跳过本拍，并在启停时备份/还原玩家剪辑板。
- `ToggleTyping` 抢前台时无条件 `SW_RESTORE` 会把最大化窗口打回窗口态；改为仅最小化时才还原。
- 退出时未还原输入法。
- 编辑收藏时无法清空备注名。

### 结构调整
- 删除约 1000 行死代码（旧自动挡、旧收藏下拉、autoexec 绑定、UIA 弹窗扫描）。
- 移除 `UIAutomationClient/Types/WindowsBase` 三个 WPF 程序集引用，启动更快。
- GOC 页用 `#if !NO_GOC` 完整包裹（此前只有调用点被包裹，1500 行仍编进 exe）。
- 字体改为享元缓存池（`fontPool`），反复开弹窗不再增长 GDI 句柄。

### 界面与交互
- 服务器列表：双击缓冲（`BufferedListView`）不闪；点表头排序（含"空位优先"）；只有人数列上色，
  其余列恢复深灰，满员/空位带文字后缀；正在挤的行首显示 ▶。
- 底部新增「备注（可选）」输入框、「粘贴加服」按钮，IP 框/备注框回车即可加入收藏。
- 指令表/模型表：每行右侧直接显示指令预览，不用再逐条点；顶部预览框有空状态提示；
  筛选支持空格分词多关键词。
- 移除 `lblGuide` 幽灵空白行，列表多出一整行高度。
- 热键改动后，按钮、手动档引导、准星说明、使用指南里的键名全部联动更新。

### 未采纳
- 审计方附带的 `src/split/`（6 个 partial class 拆分文件）**无法编译**：拆分点落在方法体中间，
  `rx-form-goc.cs` 第 34 行起就是构造函数语句直接挂在类里。本次只合入可编译的单文件版本，
  拆分由我们自己按方法边界重做（见下个待办）。

## 1.4.0

### 挤服重做（工具 → 挤服助手）
- 一个开始键 F6 + 三模式单选：手动档 / 单一 IP / 收藏轮询（原 Ctrl+F10 重复键已去掉）
- 服务器列表改为三列 ListView（名字 / 人数 / 地址）：
  · 单击选中 = 单一 IP 的目标；勾选 = 参与收藏轮询
  · 人数列红=满员、绿=有空位、灰=查询失败
- 人数改为手动「刷新人数」一次性并发查询（不再后台常驻轮询）
- 单一 IP 模式隐藏勾选框与全选按钮；手动档隐藏列表、改用图文引导
- 新增「?」使用指南：按当前模式给出①分步操作 ②原理与工作流
- 新增「★ 加入收藏」（自动用 A2S 查服务器名当备注）、「删除选中」
- 模式与列表勾选状态进 settings.ini（JMode）

### 修复
- 手动档恢复可用：去掉 V1.4 早期误留的「必须填地址 / 玩家名」校验
- 底栏与标签页停靠顺序反了，状态栏盖住页面底部（底部提示被裁切）
- 列表默认选中项会被 ListView 焦点逻辑改掉，改为延时校正到第一行

## 1.2.0

### 新增
- 挤服：人数 >=50 时 250ms 高频轮询，人数下降沿立即发起连接（5 秒防抖）
- 挤服：读取 garrysmod\console.log 判断 加载中/已进服/被拒，动态调整重连节奏
- 热键改为 RegisterHotKey 系统级注册，注册失败自动回退轮询
- 底栏状态文字启用 AutoEllipsis，长服务器名不再折行裁切

## 1.2.0 计划（原始）

版本号已约定：下次打包用 1.2（`pwsh -File buildump-version.ps1 1.2` 一键改三处）。

待做三项（已请审计方以补丁形式提供）：

- [ ] 满员时 A2S 轮询提速到 250ms，人数下降沿立即触发 steam://connect
- [ ] 读 `garrysmod/console.log` 判断「加载中 / 已进服 / 连接失败」，避免加载中重复连接卡死
- [ ] F5–F8 改用 RegisterHotKey，被占用时降级为轮询

暂不做（评估后收益/风险不匹配）：

- 准星改用 UpdateLayeredWindow（要重写 Overlay，无法快速验证）
- 卡片虚拟化网格（当前条目数量下收益有限）
- 游戏内 Quick-Bar / cfg 桥接（需改游戏绑定，超出工具范围）

## 1.1.0-dev（进行中）

### 新增
- 挤服分「自动挡 / 手动挡」：
  - 自动挡：循环 `steam://connect/ip:port`，不按键、不抢焦点，Steam 自己启动并连接
  - 手动挡：游戏前台时连发回车（`keybd_event`）
- 服务器收藏夹：`servers.txt`，支持查询名称、按备注名覆盖、下拉显示实时人数
- A2S 进服检测：比对 Steam 昵称判断是否已进服，进服自动停止
- 工具页拆分为「挤服 / 准星」两个子页
- 准星「同心圆」样式；V 形样式取代实心倒三角；线宽/臂长/间隙可调
- 列表页：长条目自动换行 + 行间分割线 + 像素级滚动（自绘 WrapList）
- 自定义页：卡片式一键复制 + 悬停预览 + 编辑条目

### 修复
- 自绘列表重复绘制 / 滚动方向错乱
- `steam://connect` 在 .NET 8 下因未启用 ShellExecute 而失效
- 连接请求过于频繁导致游戏加载卡死（改为未启动 15s / 加载中 45s 冷却）

### 修复（外部审计，第二轮）
- [x] 三个网络查询移到后台线程（Task.Run + BeginInvoke），UI 不再冻结
- [x] A2S 分包重组：剥离 12 字节分包头、按序号拼接、收齐即返回
- [x] A2S 包头校验（0xFFFFFFFF + 类型字节）与回包源 IP 校验
- [x] 支持域名地址（Dns 解析），不再要求纯 IP
- [x] GOC 推荐：候选 > 4000 时跳过 O(n²) Minimax，避免 6 位题卡死
- [x] Font / ToolTip / 右键菜单 / Toast 定时器释放
- [x] custom.txt 控制字符清洗 + 原子写（File.Replace，失败回退覆盖移动）
- [x] servers.txt 备注名中的 | 自动替换；读写失败写日志而非静默
- [x] 筛选后重置选中（不再错位选中）
- [x] ParseAddr 主机字符白名单，LaunchUrl 返回成败
- [x] 单实例 Mutex（普通版 / 内参版各一把，可同时运行）
- [x] 清理死代码：EnsureForeground / PostEnter / ShowCopyMenu / ColorsMatch / TotalMax
- [x] 准星提示文案改为「6色循环」，退出热键改为 Ctrl+F9


### 第三轮（旗舰模型审计后重整）
以该包为基底合并，补回被其删除的免责声明，并逐页实测：

- A2S 玩家名改为按 0x44 报文逐条精确匹配（修掉 BigCat 误判 Cat）
- GOC 推荐改用位掩码 FeedbackKey，1296 候选从数百毫秒降到数毫秒
- Interlocked + querySeq 版本号，消除强制查询的并发竞态
- SafeBeginInvoke 统一拦截窗口销毁时的回调异常
- 二元频率表大小写修正（原先全小写，与大写输出永不匹配，评分失效）
- 分包重组校验 4 字节 ID、拦截 BZip2 压缩包、未收齐即丢弃
- Process 对象释放、GOC 控件释放、日志加锁与轮转
- 新增：准星实时预览、进服检测名可编辑、指令表筛选统计与清空、
  卡片右键菜单、设置持久化 settings.ini
- 恢复：底部免责声明

### 明确拒绝的改动
- 不启用 SetProcessDPIAware：125% 缩放下会导致控件错位（已实测）
- GOC 阈值不采用 1200：默认 6×4=1296 会误入退化分支，改为 4000

## 1.0.0

首个发布版：指令表 / 模型表 / 职业表 / SCP角色 / 自定义 / GOC奇术小抄 / 工具
