# Give UI for SPT 5.0.x（移植版 + 物品分类树）

> **本项目非原创。**
> 原始项目：[angel-git/give-ui](https://github.com/angel-git/give-ui)，作者 **angel-git**，MIT 许可。
> 本仓库只是把它适配到 **SPT 5.0.x** 并补上了物品分类树的个人移植版本，**未经原作者审核或背书**。
> 上游的功能设计、界面与绝大部分实现均归原作者所有；遇到问题请优先对照上游仓库，不要把本移植版的问题算到原作者头上。

一个跑在 SPT 服务器自带 Web 主机里的网页小工具：点一下就把任意物品以**系统邮件**的形式发进你的档案，进游戏在「消息」里领取。纯服务端 mod，客户端（BepInEx）侧不需要装任何东西。

- Mod GUID：`give-ui`
- 版本：`1.1.0`（移植号，非上游版本号）
- 适配：SPT `~5.0.0`
- 许可：MIT（见 `LICENSE`）

## 功能

| 页面 | 说明 |
| --- | --- |
| 物品 | 5,902 件物品，左侧分类树（123 条类目路径）+ 名称/模板 ID 搜索 + 批量数量发放 |
| 预设 | 490 个武器/装备预设，一键整套发放 |
| 仓库 | 查看仓库物品与数量，任意物品「复制一个」（保留配件与耐久） |
| 商人 | 声望 / 消费额 / 忠诚等级查看与直接设置 |
| 技能 | 26 项技能查看与设置（1–51） |
| 档案 | 等级、经验、阵营、存档内预设重发 |
| 杂项 | 四季活动、仓库行数、礼物码 |
| 邮件 | 最近 40 条系统邮件回执 |

## 相对上游的改动

1. **SPT 5.0.x 适配**：`IModMetadata` + `IModBlazorMetadata`、SPT 5 的 DI 与 Web 主机接口、路由注册方式。
2. **物品分类树**（`wwwroot/app.js` / `app.css`）：上游只有一个按 SPT 根类分组的原生下拉（组合物品/可堆叠物品…），实际没法找东西。本移植版改为两级以上侧栏树，可折叠、可筛选、与搜索叠加、支持深链 `?cat=武器/突击步枪`。
3. **分类数据生成器**（`tools/build_categories.py`）：从 SPT 数据库的 `templates/items.json` + `locales/global/*.json` 离线生成 `wwwroot/categories.json`（中文）与 `categories.en.json`（英文），前端按语言自动选用；数据缺失时自动降级，不影响发放功能。

## 目录

```
src/                     服务端插件源码（C# / SPT 5）
wwwroot/                 网页界面（html/js/css + 分类数据）
tools/build_categories.py 分类树生成器（Python 3，可选）
安装说明.md               面向使用者的安装/排错文档
README-upstream.md       上游原始 README（保留原样，便于对照）
```

## 构建

需要 .NET SDK 10 与 SPT 5 的服务端程序集（`SPTarkov.Server.Core` / `SPTarkov.Server.Web` 等）。
把 `SPT_Runtime` 下的相关 DLL 作为引用加入 `src/GiveUI.csproj`（或复用你本地的 SPT 项目引用），然后：

```
dotnet build src/GiveUI.csproj -c Release
```

产物 `GiveUI.dll` 连同 `wwwroot/` 一起放进：

```
<SPT 根目录>/SPT_Runtime/user/mods/GiveUI/
```

## 重新生成分类树

```
python tools/build_categories.py ch   # → wwwroot/categories.json
python tools/build_categories.py en   # → wwwroot/categories.en.json
```

脚本读取 `SPT_Runtime/SPT_Data/database/templates/items.json` 与 `locales/global/*.json`，需要 Python 3。

## 免责

仅供单机 / 自建私服使用；请勿用于任何官方线上环境。使用本工具修改存档造成的任何后果由使用者自行承担。
