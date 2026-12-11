# 2026-12-10 Mod API 预适配记录

本记录覆盖 ContentRegistry、BetterChemistry、ProbablyMCP 与示例包。当前源码包含 Registry 0.3.1、Better Chemistry 0.3.2、Probably MCP 0.4.4。

## 官方依据与边界

- [API 变更](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.md)，查阅时 blob 为 `c8aa51dbf6b5366d8289b19a5e7bf0d073975806`。
- [安全、依赖与文件接口指南](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#capabilities-and-the-scanner)，查阅时 blob 为 `a22c98b7671bdd56da3b2b40a727c9ae7139ffeb`。

文档首节仍标为 Upcoming update。公告日期不等于本机更新状态；本机是 `VERSION 100-Rev13`、Steam build `26525552`、ModScanner 4。以下修改是根据已公开规则做的预适配，不能替代 1.0.1 的重新编译、扫描和存档实测。

## 对照结果

| 新规则或变化 | 本项目处理 |
| --- | --- |
| 禁用 reflection-external、native、dynamic-code、threads | 三个清单均维持空 Capabilities；未发现游戏端外部反射、原生调用、动态编译或自建线程。GetType().Name 只用于显示储物类型，没有成员反射 |
| Newtonsoft 非 None 的 TypeNameHandling 被拒绝 | 新增共享源码 SafeJson，显式关闭类型名解释，使用独立 JsonSerializer.Create，避免继承其他 Mod 的全局设置及转换器；应用于注册配置、化学配置、NPC 预约与 MCP 响应 |
| 完整发布目录扫描、严格 DLL 依赖 | 保留原生 Prerequisites；不复制游戏库／前置 DLL。增加发布预检，拒绝未列出的 DLL、废弃权限、扫描器 Pending 和脚本等不应进入这些包的文件 |
| files/network 强制开发者认证计划已撤回 | 不为这个已撤回的要求申请权限或改变架构。MCP 游戏端仍只使用自己的 ModData；外部 Node 服务单独运行并单独分发 |
| 版本匹配改为真实版本 | 三个清单与示例从 0.46D 改为 1.0.0、1.0.1；这是声明的目标范围，不是新版测试凭据 |
| 稳定容器跳过化学反应链 | 官方说明：存在 ChemicalHelper Harmony 补丁时关闭此优化。BetterChemistry 已有该类补丁，因此不增加依赖新版字段的改动 |
| 移除远征原型、净水器内部路径变更 | 项目没有引用被移除的远征类型，也没有补丁挂在净水器旧的私有去杂方法上 |
| VersionBuilds 多版本包 | 本次不用；官方明确旧版游戏可能拒绝携带第二套构建的包 |

更新版本为 Registry 0.3.1、BetterChemistry 0.3.2、MCP 0.3.1、示例 0.3.1。数据 schemaVersion 保持 1。JSON 正常字段格式保持不变；严格配置仍拒绝未知字段，读取深度限制为 24。

## 可复现检查

在仓库根目录运行，将 `$gameRoot` 换成实际游戏目录：

```powershell
$gameRoot = 'D:\SteamLibrary\steamapps\common\Probably Stolen'
dotnet build ContentRegistry/ProbablyRegistry.csproj -c Release "-p:GameRoot=$gameRoot"
dotnet build BetterChemistry/BetterChemistry.csproj -c Release "-p:GameRoot=$gameRoot"
dotnet build ProbablyMCP/ProbablyMCP.csproj -c Release "-p:GameRoot=$gameRoot"
dotnet build ContentRegistry/Examples/ExamplePack/ExamplePack.csproj -c Release "-p:GameRoot=$gameRoot"
dotnet run --project ProbablyMCP/tests/BatchTests.csproj -c Release "-p:GameRoot=$gameRoot"
node --test ProbablyMCP/server.test.mjs
./ModSupport/check-mod-compatibility.ps1 -GameRoot $gameRoot
```

预检工具只在开发环境读取程序集并调用本机扫描器，不会改写游戏扫描器或信任记录，也不能模拟尚未安装的新版扫描器。脚本自身位于 ModSupport，绝不放入 Mods 或工坊上传目录。每个包只将 manifest 中声明的前置程序集加入允许引用，不用所有 Mod 的 DLL 作为通用白名单。

## 新版到本机后的验收

1. 重新执行上述构建和预检，记录新的真实游戏版本与扫描器版本。
2. 在游戏中确认三个 Mod 正常加载；检查注册物品、电话预约与读档恢复。
3. 使用测试存档验证 MCP 查询、调温、批量倒液和失败停止；测试前后核对体积与组分。
4. 检查化学反应在样品成分或温度变化后触发，水浴结算与保存恢复正常。

实际升级前，不将本机扫描通过表述为新版运行兼容已完成。

本次本机结果：四个包 Release 编译通过；JSON 隔离与批量执行测试通过；Node stdio 桥接测试通过。扫描器 4 检查 Registry 358、BetterChemistry 228、MCP 253、示例 6 个方法，全部零 Findings、零 Pending、无能力要求。游戏内加载与交互仍待测试。
