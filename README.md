# Give UI（SPT 5 移植版）

版本 `1.3.0` · 适配 SPT `5.0.0` · **纯服务端 mod**（不需要装客户端插件）

把 [give-ui](https://github.com/angel-git/give-ui) 的功能搬进 SPT 服务器自带的网页里：
点一下就把物品以**系统邮件**的形式发到你的档案，进游戏后在「消息」里领取。

界面有两种打开方式，功能完全一样：

- **双击 `Give UI.exe` 启动器**（推荐，不用记网址，会自动找到服务器并用内嵌窗口打开）
- 浏览器打开 `https://127.0.0.1:6969/GiveUI/index.html`

---

## 功能

| 分类 | 说明 |
| --- | --- |
| 物品 | 5,489 件可发放物品（武器 / 武器配件 / 装备 / 装备配件 / 弹药 / 容器 / 食物饮料 / 药品 / 钥匙 / 通行证文件 / 其他 共 11 个一级分类、108 条类目路径），支持分类树筛选、按名称或模板 ID 搜索、批量数量发放 |
| 预设 | 490 个武器 / 装备预设，一键整套发放（含全部配件） |
| 仓库 | 查看仓库里的物品与数量，任意物品「复制一个」（完整子树，保留配件与耐久） |
| 商人 | 查看声望 / 消费额 / 忠诚等级，直接设置声望与消费额 |
| 技能 | 26 项技能查看与设置（1–51，与游戏内一致） |
| 档案 | 等级（1–79）、经验、阵营、塔科夫币（TarCoin）余额查看与增加/扣除/设为、存档内的武器 / 装备预设一键重发 |
| 杂项 | 四季活动（冬 / 夏 / 万圣 / 圣诞）、增加仓库行数、51 个礼物码领取 |
| 邮件 | 最近 40 条系统邮件回执，确认东西真的发出去了 |

界面语言：物品名支持 `ch / en / ru / jp / kr / fr / ge / pl` 八种（右上角切换，默认跟随服务器语言）。

---

## 安装

1. 关闭 SPT 服务器。
2. 把压缩包解压到**游戏根目录**（例如 `E:\EFT5 1010\`），确保得到：

   ```
   SPT_Runtime\user\mods\GiveUI\GiveUI.dll
   SPT_Runtime\user\mods\GiveUI\README.md
   SPT_Runtime\user\mods\GiveUI\wwwroot\index.html
   SPT_Runtime\user\mods\GiveUI\wwwroot\app.css
   SPT_Runtime\user\mods\GiveUI\wwwroot\app.js

   GiveUI 启动器\Give UI.exe          ← 可选，双击即用
   ```

3. 启动服务器。日志里出现下面两行就说明加载成功：

   ```
   模组：Give UI 版本1.1.0 (GUID: give-ui | targets SPT: ~5.0.0) 作者：angel-git 已加载
   [GiveUI] loaded v1.3.0.0, web UI: /GiveUI/index.html
   ```

> 只新增文件，不覆盖、不修改任何 SPT 或游戏文件。

---

## 使用

### 方式一：启动器（推荐）

双击 `GiveUI 启动器\Give UI.exe`：

- 它会依次尝试 `https://127.0.0.1:6969` 和 `http://127.0.0.1:6969`，哪一个能连上就用哪一个；
- 连上后在内嵌窗口里打开界面（不用记网址、不用处理证书警告，自签证书自动放行）；
- 服务器没开时，界面上会出现「启动 SPT 服务器」按钮（能找到 `SPT_Runtime\SPT.Server.exe` 时才显示），点了会帮你把服务器拉起来并等它就绪；
- 工具栏「浏览器打开」可以随时改用系统浏览器；
- 窗口大小和位置会被记住（存在 `%LOCALAPPDATA%\GiveUI\launcher.json`）。

启动器需要机器上有 **.NET 10 桌面运行时**（装了 SPT 5 的机器一般都有）和 **WebView2 运行时**（Win10/11 自带 Edge 即有）；
万一 WebView2 不可用，它会自动退回用系统浏览器打开，不会卡住。

### 方式二：浏览器

```
https://127.0.0.1:6969/GiveUI/index.html     ← SPT 默认使用 HTTPS
http://127.0.0.1:6969/GiveUI/index.html      ← 如果你的服务器是 HTTP
```

自签证书会提示不安全，点「继续访问 / 高级 → 继续」即可。

### 界面说明

- 右上角选择档案，点顶部的页签切换功能。
- 物品 / 预设 / 礼物都走系统邮件，进游戏后在「消息」里领取。
- 页面底部「操作记录」会显示每一条实际执行的命令，方便核对。
- 游戏正在运行、甚至在战局里也可以使用这个页面；但**建议在藏身处或主菜单发放**，因为战局中客户端持有的档案会在战局结束时回写服务器，可能覆盖刚发放的内容。

---

## 它是怎么实现的

所有写操作都不会自己乱改档案，而是转成游戏内**同一套** `spt` 聊天命令，交给 SPT 的
`CommandoDialogChatBot`（Commando）和 `SptDialogueChatBot`（SPT 好友）执行：

| 界面操作 | 实际命令 |
| --- | --- |
| 发放物品 | `spt give <模板ID> <数量>` |
| 发放预设 | `spt give-preset <预设ID>`（本 mod 注册的命令） |
| 复制仓库物品 | `spt give-profile-item <物品ID>`（本 mod 注册的命令） |
| 设置声望 | `spt trader <商人昵称> rep <数值>` |
| 设置消费额 | `spt trader <商人昵称> spend <数值>` |
| 设置等级 | `spt profile level <等级>` |
| 设置技能 | `spt profile skill <技能> <数值>` |
| 季节活动 | `itsonlysnowalan` / `givemesunshine` / `veryspooky` / `hohoho` |
| 增加仓库行数 | `givemespace` |
| 领取礼物 | 礼物码本身 |

> 例外：塔科夫币（TarCoin）没有对应的 `spt` 聊天命令。档案页的 TarCoin 面板直接调用 SPT 的
> `TarcoinStoreService`（增加走 `CreditAsync`，扣除/设为直接写 `TarCoinBalance` 并推送余额通知），
> 改动后立即 `SaveProfileAsync` 落盘。

所以效果和你在游戏里手打命令**完全一致**，不会出现「网页改了档案导致存档异常」的问题。

---

## 兼容性

- 纯服务端 mod，**不含客户端插件、不含 Harmony 补丁**，不与任何 BepInEx 插件冲突。
- 只注册 8 条 HTTP 路由（`/give-ui/api/*` 与 `/launcher/give-ui/api/*`）和 2 条聊天命令，不改动 SPT 既有路由。
- 已在装有 Aster、KORD BREACH、SPT-CommunityFixes、Lots of Loot Redux、LiveFleaPrices、SPTushonka、Storyline、Haavk.Server 等 mod 的整合包上实测加载与使用正常。
- 物品图标从 `https://assets.tarkov.dev` 直接加载；没有网络时会只显示文字，不影响任何功能。

## 卸载

删除 `SPT_Runtime\user\mods\GiveUI` 整个文件夹，重启服务器即可。

---

## 故障排查

| 现象 | 原因 / 处理 |
| --- | --- |
| `/GiveUI/` 返回 404 | 路径必须写全：`/GiveUI/index.html`（没有默认文档） |
| 页面一直转圈 | 服务器没起来，或浏览器被其他程序占用端口；看服务器日志 |
| 搜索框一次只能进一个字母 | 1.1.0 已修复；如果仍然出现，说明 `wwwroot\app.js` 是旧文件，重新解压覆盖即可 |
| 点「发放」没反应 | 看页面底部「操作记录」与服务端日志；物品是进「消息」领取，不是直接进仓库 |
| 商人按钮是灰的 | 该商人在数据库里没有昵称（例如 Fence），命令无法定位，属正常 |
| 中文名字显示成方块 | 浏览器字体问题；可右上角切换到 English 验证 |
| 启动器提示「未连接」 | 服务器没开：点「启动 SPT 服务器」，或自己先启动服务器再点「重试」 |
| 启动器提示需要 WebView2 | 装一下 [WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)；或直接用浏览器访问 |
| 启动器打不开（缺 .NET） | 安装 .NET 10 桌面运行时（`Microsoft.WindowsDesktop.App 10.x`） |
| 服务器启动报 `CryptographicException: 拒绝访问` | 与 mod 无关：Windows 无法把 SPT 自带证书的私钥写入用户密钥库。重启电脑通常即可恢复；也可以在 `http.json` 关掉 web 鉴权后重启 |

---

## 目录

```
SPT_Runtime\user\mods\GiveUI\
├─ GiveUI.dll              mod 本体
├─ README.md               本文件
├─ wwwroot\                网页界面（index.html / app.css / app.js）
└─ src\                    服务端 mod 的完整 C# 源码与 csproj（供参考 / 自行编译）

GiveUI 启动器\
├─ Give UI.exe             启动器
├─ *.dll / *.json          WebView2 与运行时依赖
└─ src\                    启动器的完整 C# 源码与 csproj
```

自行编译：

```powershell
# 服务端 mod
dotnet build src\GiveUI.csproj -c Release -p:SptRuntime="<你的 SPT_Runtime 路径>"

# 启动器（WinForms + WebView2），产物在 publish\
dotnet publish GiveUI 启动器\src\GiveUI.Launcher.csproj -c Release -r win-x64 --self-contained false -o publish
```

## 更新记录

- `1.3.0`：武器归类按游戏手册纠正（VSK-94 回精确射手步枪、AS VAL MOD.4 回突击步枪；仅 RFB 保留人工覆盖到突击卡宾枪）；档案页新增「塔科夫币（TarCoin）」面板（查看余额、快捷加币、自定义增加 / 扣除 / 设为该余额）；新增接口 `/launcher/give-ui/api/tarcoin`，成功后立即写档并推送游戏内余额刷新通知；物品分类树中「其他 › 钱」里的 TarCoin 物品模板已隐藏（余额改由该面板管理）。
- `1.2.1`：装备预设不再散成一件件、预设以满耐久发出。
- `1.2.0`：物品分类树重做（11 个一级分类、108 条类目路径、5,490 件物品）；分类树字体与折叠三角放大；隐藏 412 件不可用模板。
- `1.1.0`：新增 `Give UI.exe` 启动器（内嵌浏览器，免记网址、自动放行自签证书）；修复物品 / 预设 / 仓库搜索框只能逐字母输入的问题。
- `1.0.0`：首个移植版（物品 / 预设 / 仓库 / 商人 / 技能 / 档案 / 杂项 / 邮件，八语言）。

## 许可

MIT。功能设计来自 [angel-git/give-ui](https://github.com/angel-git/give-ui)（MIT）。
