# 深空当铺通用内容注册前置

前置 ID 为 `probably.registry`，当前为 **v0.3.1**，内容格式版本为 `1`。本地构建使用 Steam 版游戏目录内的 Unity Mono 程序集。

已按 2026-12-10 官方安全规则预适配，声明目标为 1.0.0 和 1.0.1。当前编译／扫描基线仍为本机 100-Rev13，1.0.1 运行验收待更新后进行，见[兼容性记录](../ModSupport/COMPATIBILITY.md)。

给其他 Mod 作者接入时，请从[开发指南](DEVELOPMENT.md)开始。指南包括可编译的内容包模板、字段表、C# 接口和测试步骤。

## 安装与构建

在游戏根目录运行：

```powershell
dotnet build .\ContentRegistry\ProbablyRegistry.csproj -c Release -p:InstallMod=true
dotnet build .\ContentRegistry\Examples\ExamplePack\ExamplePack.csproj -c Release
```

第一条会将前置安装到 `Mods/ProbablyRegistry`。第二条生成独立示例包 `ContentRegistry/packages/RegistryExample`。在测试档验收时，可以将示例目录放到 `Mods`，在游戏菜单先启用前置，再启用示例并重启。

## 内容包接入

在模组的原生 `manifest.xml` 中声明依赖：

```xml
<Prerequisites><Mod>probably.registry</Mod></Prerequisites>
```

将 `content.json` 放在内容包根目录。游戏仍需要列在 manifest 中的入口 DLL，纯数据包可以使用空的 `IMod`。用 C# 做机器、复杂物品或自定义控制时，可在 `Init` 中调用 `ContentRegistry.RegisterItemFactory(manifest, localId, factory)`。调用 `ContentRegistry.Register(manifest, pack)` 可提交同格式的 C# 数据。游戏通过前置依赖解析程序集引用，内容包只携带自己的 DLL。

前置先读取已启用的依赖包。原版初始化物品目录时，前置按**液体定义 → 物品和工厂 → 原版成品机配方**注入。入口和注册错误分别写进游戏日志。

| 内容 | 注册入口 |
|---|---|
| 基础物品、容器和化学品 | `items`。自定义图放 `Textures/Items`，填无扩展名的 `sprite`。`gameItemType` 可设置原版商品类型，`tags` 是额外的游戏标签。 |
| 自定义机器或复杂物品 | C# `RegisterItemFactory`。工厂在正常生成和恢复物品时调用，前置设置物品 ID 和来源。 |
| 封面 | 游戏原生模组页使用 `preview.png`，创意工坊使用上传的预览图。其他内容包可将封面图放进 `Textures/`，配置 `cover`，再用 `ContentRegistry.GetCover(modId)` 获取。 |
| 精确立绘替换 | `portraits` 的 `original` 填原版立绘键，`variants` 使用 `Textures/` 里的图。原版立绘字典的查图入口会应用规则。 |
| 顾客同类随机立绘 | 使用 `originalPrefix` 或 `faction`，也可两项同时限定。柜台和店外的主顾客按权重抽取，同一个顾客实例沿用抽中的图。精确规则优先，其次按 `priority`，同级使用靠后的加载顺序。 |
| 顾客、电话和次日预约 | `npcs` 支持基本顾客、电话簿联系人、货单和折扣。出场也可通过 C# 顾客工厂或电话对白扩展。 |
| 新液体、可过滤絮体 | `liquids`。支持粒径、滤耗、毒性、局部颜色和可选的全局沸点。省略沸点时不会被原版蒸发器计为挥发成分。 |
| 化学成品机配方 | `finisherRecipes`。原版用配方 ID 创建产物，`outputItem` 填本包物品的短 ID 或其他包的完整 ID。要让成品走原版纯度评级，在物品上同时配置 `activeIngredient`。 |

新物品和液体的完整 ID 都是 `模组ID.本地ID`，统一转成小写。组分表用完整的液体 ID，原版组分沿用 `water`、`starch` 等原版 ID。容器容量用 **mL**，组分和配方批量用 **µL**。

示例包包含常规物品、自定义工厂、封面和双图池、自定义液体及原版成品机配方。测试档中可拨打 **83210**，验证顾客到店、货单解锁和批发折扣。

## 化学拓展

温控反应、分离执行，以及冰格、制冰、融冰和絮凝等工艺，属于独立的[更好的化学](../BetterChemistry/README.md)。旧的本地试验配置需要把 `reactions` 和 `separations` 移出前置的 `content.json`。

## 作者说明

这个前置最初只是打算给我自己用，后来才免费开源分享。使用、修改和分发请遵守项目许可证。免费分享不代表我参与、认可或授权使用者做出的所有事情，更不代表我同意有人拿它攻击别人。

如果你发现漏洞，欢迎把问题和复现信息告诉我。我会在能力和精力允许的范围内尝试修复，也愿意承认和处理自己代码里的问题。但发现漏洞后主动拿它攻击、破坏他人的人，是在作出自己的选择；这种行为不代表我的意图或立场，我也不支持、不协助，更不会替它背书。

说直白一点：有问题可以反馈，我愿意修；有人拿漏洞去搞事，请把实施攻击的人和做这个免费前置的人分清楚。愿意维护项目，不等于愿意替别人搞事背锅。

以上是作者对项目用途和维护态度的说明；项目的使用许可与免责声明以开源许可证为准。
