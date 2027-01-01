# RX 工具箱

## V2.0.11

- 公开版仅附示例数据，完整数据请向社区管理员获取。
- 修复挤服助手刷新服务器信息时，列表短暂闪白的问题。
- 修复鼠标划过服务器列表时，勾选框、星标和文字偶尔闪烁的问题。

## 功能

- **指令速查与分类折叠**：单击条目直接复制指令；主指令 / 备用写法 / `ulx` 控制台写法三档切换；点击任意含子条目的分类标题即可平滑展开/收起（自动兼容独立提示横幅）
- **目标替换**：命令里的 `^` 自动替换成目标玩家名（名字带空格会自动加引号）
- **搜索与分类目录**：空格分词筛选、Esc 清空、右上角「分类 ▾」自动展开并跳转
- **条目编辑与按页锁定**：内置编辑器仅锁定你真正修改过的页签至 `data-custom.txt`，未改页签继续随官方底表更新
- **数据策略与 `.rxbak` 本地备份**：支持更新前弹窗询问/自动替换/暂存为 `phrases.new.json`，并提供多表差异明细与手动/自动 `.rxbak` 完整快照与选择性还原
- **自动挤服与屏幕倒计时**：A2S 查询服务器状态 + Windows OCR 识别进服；点击穿透倒计时悬浮窗（支持多方案与时间链变色/闪烁/描边标注）
- **外置准星与三档主题**：置顶透明窗口（6 种矢量样式或自定义图片）；护眼浅色 / 跟随系统 / 夜间深色三档主题；8 项可自定义全局热键 + `Ctrl+F10` 一键归还热键
- **纯 C# 原地更新**：同目录 `.upd` 下载与 64 位 SHA256 校验、`.old` 原地改名替换与异常回滚，主程序固定命名为 `Rx工具箱.exe`（后续升级不破坏快捷方式）
- **在线版本库 / 自动更新**：可选，指向你自己的服务端即可

## 构建

只需 Windows + 自带的 .NET Framework 4.8（`csc.exe`），**不需要**装 .NET SDK：

```powershell
powershell -File build\build.ps1
```

产物在 `dist\`。

## 数据格式

`phrases.json`：一个对象，每个键是一张表，值是条目数组。

```json
{
  "指令表": [
    { "title": "▓ 常用命令", "text": "" },
    {
      "title": "强制缴械",
      "text": "!strip ^",
      "ulx": "ulx strip ^",
      "note": "包括技能/特殊装备"
    }
  ]
}
```

| 字段 | 说明 |
|---|---|
| `title` | 条目名；以 `▓` 开头表示大类标题；`text` 为空表示分组标题 |
| `text` | 主指令，点击时复制的默认内容 |
| `alt` | 备用指令（可选，如角色表的 `devforcespawn` 变体） |
| `ulx` | 控制台 ulx 写法（可选；留空则对 `!` 开头的命令自动加 `ulx ` 前缀） |
| `note` | 标题右侧的灰色小字注解 |

程序内部把条目编码成 `标题 \u0001 主指令 [\u0002 备用] [\u0004 ulx] [\u0003 注解]`，
由 `DevSplitItem` / `DevJoinItem` 负责拆装。

## 自检与调试

```powershell
set RX_SELFTEST=1
dist\Rx工具箱.exe        :: 不建窗口跑断言，结果写 selftest.log，失败退出码 1

set RX_DUMP_UI=1
dist\Rx工具箱.exe        :: 把每个页签的控件坐标写成 dump-ui.log

dist\Rx工具箱.exe --dev  :: 多实例 + 标题带 DEV，方便与正式版同时开
```

## 隐私

- 启动时默认检查版本和公告，更新源及镜像可收到请求 IP 和工具箱版本，服务端可据此统计使用量。可在「设置 → 更新与备份」关闭自动检查，手动检查和下载仍会联网。
- 启动时会查询收藏服务器。刷新、进服提醒、挤服和自动倒计时可能继续向游戏服务器、状态代理或状态站查询人数、玩家名单及回合信息。可移除收藏、停止监测或切换到手动倒计时。关闭自动更新只影响更新检查。
- 加载远程图片会访问图片所在站点。主动上传图片时，图片会交给所选图床（RX 图床或 PICUI）。持有直链的人可以查看图片，请先遮挡隐私信息。仅使用本地图片可避免这类上传。
- 提交反馈时，RX 反馈服务会收到正文、填写的联系方式和所选截图链接。截图会上传到 RX 图床。提交前可预览或取消附带环境与错误摘要，也可移除截图。请勿提交密码或密钥。
- 点击外部链接或使用浏览器查验时，目标站点会收到浏览器请求及链接所含的信息。仅查看工具箱内计算的文件摘要不会上传程序。
- 管理版的在线版本库会按你的操作向配置的服务发送凭证和所选数据。无需使用时可不配置。云端看板使用已配置的服务查询统计信息。

## Code signing policy

**Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).**

- Committers and reviewers: [@Dauskwn](https://github.com/Dauskwn) (repository owner)
- Approvers: [@Dauskwn](https://github.com/Dauskwn)
- Privacy policy: See [network activity and privacy](#隐私) for startup requests, optional services and user controls.
- Build: `.github/workflows/build.yml` compiles `src/*.cs` + `build/program.cs` with the `csc.exe`
  bundled with .NET Framework 4.8, runs `RX_SELFTEST=1` verification, then submits the artifact for signing.
- Status: signing application in progress.

## 许可

[MIT](LICENSE)。允许自由使用、修改与再分发（需保留原作者版权及许可声明）。本工具完全免费开源，官方未授权任何收费版本，请勿从付费或倒卖渠道购买。
