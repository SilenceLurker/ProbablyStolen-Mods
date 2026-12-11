# Probably Registry 开发指南

适用前置 **v0.3.1**，数据格式 **`schemaVersion: 1`**，前置 Mod ID **`probably.registry`**。当前验证基线为 Steam build `26525552`／100-Rev13。清单预先声明 1.0.1 适配目标，尚不代表已在新版游戏内验证。详见[兼容性记录](../ModSupport/COMPATIBILITY.md)。

## 1. 建一个内容包

先安装前置。新建自己的 SDK 样式 C# 类库，使用 `netstandard2.1`。项目可以放在游戏目录之外，构建时传入游戏根目录。只提交 JSON 的包也需要一个受游戏加载的 `IMod` 入口，前置会读取已启用、声明依赖的模组根目录下的 `content.json`。

一个可用的项目文件，保存为 `WorkshopExample.csproj`：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <AssemblyName>WorkshopExample</AssemblyName>
    <GameManaged>$(GameRoot)/Probably Stolen_Data/Managed</GameManaged>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Assembly-CSharp">
      <HintPath>$(GameManaged)/Assembly-CSharp.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="UnityEngine.CoreModule">
      <HintPath>$(GameManaged)/UnityEngine.CoreModule.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="ProbablyRegistry">
      <HintPath>$(GameRoot)/Mods/ProbablyRegistry/ProbablyRegistry.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

将入口保存为 `Entry.cs`。这个版本在 F9 的 Spawn 栏加一个测试按钮，发包前可移除调试注册。

```csharp
using ProbablyRegistry;

public sealed class WorkshopExample : IMod
{
    private ModManifest manifest;

    public void Init(ModManifest metadata) => manifest = metadata;

    public void OnEnable()
    {
        string id = ContentRegistry.Qualify(manifest, "sample");
        ModHelper.AddDebugFunction(manifest.ID, ModHelper.DEBUG_CATEGORY_SPAWN,
            "Spawn registry sample",
            () => ModHelper.MoveItemToInventory(ModHelper.SpawnItem(id)));
    }

    public void OnDisable() => ModHelper.RemoveDebugFunctions(manifest.ID);
}
```

在 Mod 安装目录下放 `manifest.xml`，为自己的模组替换 ID、名称、作者和目标游戏版本。示例保留本地包使用的版本标记，发布前以目标游戏的 `mod-scan` 显示为准。

```xml
<?xml version="1.0" encoding="utf-8"?>
<Manifest>
  <ID>myname.workshop_example</ID>
  <Name>Workshop Example</Name>
  <Author>MyName</Author>
  <ModVersion>0.1.0</ModVersion>
  <Description>Probably Registry 内容包示例。</Description>
  <GameVersions><Version>1.0.0</Version><Version>1.0.1</Version></GameVersions>
  <Prerequisites><Mod>probably.registry</Mod></Prerequisites>
  <Assemblies><Assembly>WorkshopExample.dll</Assembly></Assemblies>
  <Capabilities />
</Manifest>
```

在同一 Mod 目录放 `content.json`。这个例子在运行时引用游戏里的已有图标，完整物品 ID 为 `myname.workshop_example.sample`。

```json
{
  "schemaVersion": 1,
  "items": [
    {
      "id": "sample",
      "name": "测试样品",
      "description": "用于验证内容包已加载。",
      "vanillaAtlas": "Items/items_misc",
      "sprite": "manual1",
      "value": 1
    }
  ]
}
```

构建后，把 `bin/Release/netstandard2.1/WorkshopExample.dll` 与上述两个文件放入 `Mods/WorkshopExample/`。可选资源与子目录见下一节。

```powershell
dotnet build .\WorkshopExample.csproj -c Release '-p:GameRoot=C:\Games\Probably Stolen'
```

在游戏的 Mods 菜单启用前置和内容包，然后重启。使用测试存档操作；在游戏根目录创建空的 `dev.txt` 并重启后，F8 可看日志和运行 `mod-scan myname.workshop_example`，F9 可执行上面的测试按钮。发布目录只携带内容包自己的 DLL 和资源。 [官方开发工具](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#dev-tools) · [官方依赖加载规则](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#depending-on-another-mod)

## 2. 数据字段

前置在资源加载时读取数据，并在原版物品目录初始化时按**液体定义、物品、原版成品机配方、顾客**的顺序注入。顶层只需填写实际使用的字段。未知字段会导致文件解析失败，定义校验错误会带着模组和条目标识写进日志。

新物品、液体和顾客的完整 ID 为小写的 `模组ID.本地ID`。组分表填写完整液体 ID，使用原版组分时直接填写 `water`、`starch` 等原版 ID。组分和批量按 **µL**，沸点按 **°C**，`containerCapacityMl` 按 **mL**。发布后保持已进入存档的 ID 稳定。

| 字段 | 用法 |
|---|---|
| `cover` | 填模组 `Textures/` 直属图片的文件名，不带扩展名。其他模组可以通过 `GetCover(modId)` 读取。游戏 Mods 页的封面使用原版 `preview.png` 或工坊预览图。 |
| `items` | 每项填 `id`、`name` 或 `nameKey`、`sprite`。自定义图标放 `Textures/Items/`。引用原版图标时填 `vanillaAtlas`。可选 `description`、`descriptionKey`、`value`、`gameItemType`、`tags`、`containerCapacityMl`、`blendable`、`soluble`、`compositionUl`、`activeIngredient`。本地化键从本包的 `Localization/` 读取。 |
| `portraits` | 填 `original` 精确匹配；按类型匹配用 `originalPrefix` 和/或 `faction`。键、前缀和阵营区分大小写。资源放 `Textures/`，候选项填 `texture` 和正整数 `weight`。精确匹配取首个可用图，随机池适用于柜台与店外主顾客，同一个顾客实例沿用第一次抽中的图。精确匹配优先，其次按 `priority`，同优先级靠后的规则胜出。 |
| `npcs` | 注册顾客和可选的联系人。支持基于派系声望、在该顾客处实付的总额和个人好感筛选货单与批发折扣。详见后文。 |
| `liquids` | 填 `id`，可填 `name` 或 `nameKey`。颜色用六位十六进制 `color`，权重用 `colorWeight`。过滤用 `particleSize`、`filterResidualFraction`（0–1）、`filterDurabilityPerStep`、`filterRemovalUlPerStep`。定义 `boilingPointC` 会把该组分注册为原版的可挥发成分。毒性用原版 `lethality` 系数，原版摄入代谢列表按正数 `metabolismRatePerDay` 纳入。净水机行为用 `canBeRemovedByPurifier`、`purifierResidualBasisPoints` 和 `purifierRemovalUl`。 |
| `finisherRecipes` | 填 `outputItem`（本包短 ID 或完整的 Mod 物品 ID）、`activeIngredient` 和 `batchVolumeUl`，可填 `name`、`nameKey`、`requireDry`。原版成品机用输出物品 ID 作为配方 ID；物品定义的 `activeIngredient` 和配方应一致，成品才能按该组分评级。 |

可参考[示例包的 JSON](Examples/ExamplePack/content.json)，其中包含液体和原版成品机配方的联合注册。

## 3. C# 接口与设备接入

公开类型在 `ProbablyRegistry` 命名空间中。内容包可以在 `Init` 中提交定义或注册工厂。游戏生成新物品、重建已保存的物品时会按稳定 ID 查找工厂。每次工厂运行应构造一个新的 `GameItem`。

| 接口 | 用法 |
|---|---|
| `ContentRegistry.Qualify(manifest, localId)` | 取得小写完整 ID，可传给原版 Spawn 或后续处理接口。 |
| `ContentRegistry.Register(manifest, pack)` | 用 C# 提交 `ContentPack`，需要声明前置依赖，并设置 `SchemaVersion = ContentRegistry.ApiVersion`。每个模组提交一次；成功提交后以 C# 数据为准。 |
| `ContentRegistry.RegisterItemFactory(manifest, localId, factory)` | 注册自定义物品或机器。可以与同包 JSON 共用，物品 ID 要各自唯一。 |
| `ContentRegistry.GetCover(modId)` | 读取已启用包的封面，找不到时返回 `null`。 |

工厂可用原版机器界面创建设备，界面、供电、处理间隔和进度由设备所属拓展实现。添加供货来源、掉落或售卖规则时可使用原版入口。 [官方机器界面](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#machine-windows) · [官方掉落表](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#loot-tables)

## 4. 顾客、联系人和货单

以下条目放进 `content.json` 的 `npcs` 数组，本包需先定义一个本地 ID 为 `sample` 的物品。

```json
{
  "id": "supplier",
  "name": "测试试剂商",
  "faction": "FACTION_BLACK_MARKET",
  "openingLine": "预约的货带来了，看看吧。",
  "affinityPerPurchase": 1,
  "phone": {
    "number": 83210,
    "cooldownDays": 1,
    "greeting": "想订哪批货？我明天可以送到。"
  },
  "stockTiers": [
    { "id": "basic", "name": "基础货单", "items": [{ "item": "sample", "quantity": 2 }] },
    {
      "id": "advanced",
      "name": "进阶货单",
      "requires": { "minReputation": 5, "minSpent": 2, "minAffinity": 1 },
      "items": [{ "item": "water_tablet", "quantity": 2 }]
    }
  ],
  "discounts": [{ "percent": 10, "requires": { "minSpent": 2 } }]
}
```

- `nameKey`、`openingLineKey` 可引用本包本地化。 `vanillaSprite` 使用原版立绘键，`portrait` 使用本包 `Textures/` 里不带扩展名的图片名。
- `phone.number` 需为原版拨号可用的唯一号码，范围 1–999999999。 `startsUnlocked` 默认开启。在任务里给号码时用 `startsUnlocked: false`，完成后调用 `NpcRegistry.SetPhoneUnlocked`。来电可配置 `greetingKey`、`confirmation` 或 `confirmationKey`。
- 原版派系取自 NPC 的 `faction`。 `requires` 同时满足它填写的所有门槛。消费额按该 NPC 的原版成交回调累计。 `startingAffinity` 默认 0，`affinityPerPurchase` 默认 0，可用 `ChangeAffinity` 更新委托带来的个人关系。
- 电话列出每个符合门槛的完整货单。 `items[].item` 可填写本包短 ID、完整的 Mod 物品 ID 或原版物品 ID。短 ID 优先匹配本包。符合条件的折扣取最高档，套用原版整批批发价。 `wholesaleOnly: true` 时整批购买，默认也允许原价单买。
- 预约确认后，前置按存档保存到店日期、货单、数量和折扣率。次日开门时交给原版来访队列。每个 NPC 同时只有一条未完成预约，基础售价沿用到店时的原版定价。

| `NpcRegistry` 接口 | 用法 |
|---|---|
| `RegisterNpcFactory(manifest, localId, factory)` | 初始化时登记返回新 `StoreClient` 的工厂。可与同 ID 的 `npcs` 定义合用，复用电话、立绘与货单配置。工厂负责自身的原版顾客初始化。 |
| `RegisterPhoneDialog(manifest, localNpcId, factory)` | 以 C# 接管该 NPC 的通话对白。号码仍写在 NPC 定义的 `phone` 中。工厂参数为原版 `StorePhoneClient`，返回 `Dialogue`。 |
| `TryQueueNpc(npcId, tierId = null)` | 当前营业场景下直接加入原版顾客队列，可从原版顾客生成钩子调用。 |
| `TryScheduleNpc(npcId, tierId = null)` | 预约下一个游戏日。可从电话对白、任务或者其他入口显式调用。省略档位时采用首个可用货单。 |
| `GetOffers(npcId)`、`HasAppointment(npcId)` | 查询当前可约货单和待处理预约。 |
| `SetPhoneUnlocked(npcId, unlocked = true)`、`GetSpent(npcId)`、`GetAffinity(npcId)`、`ChangeAffinity(npcId, delta)` | 查询和更新当前存档的联系人与关系状态。 |

需要触发具体来访时传入完整 NPC ID，例如 `probably.registry.example.supplier`。注册本身建立顾客定义，电话和显式入队是首版出场入口。

## 5. 验证和发布

1. 用 F8 扫描前置与内容包，确认版本匹配、依赖解析和扫描结果。进入测试档后找前置日志中的 `Loaded …/content.json` 和 `Injected … pack(s)`。
2. 先生成样品，再按功能验证。检查立绘匹配、随机池、原版成品机能否选择新配方，以及重新读档后的自定义物品和液体。装完整示例包时拨打 **83210**，先预约基础货单，再检查重复拨号、存读档、次日只出现一次，以及累计消费和声望门槛达到后的报价变化。
3. 发布到创意工坊时，把前置列为必需物品，并保留 `<Prerequisites>`。验收订阅版时可临时移开相同 ID 的本地包，以确保测试实际加载的是订阅文件。 [官方工坊发布指南](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#steam-workshop)

温控反应、分离规程和冰格制冰等玩法见[独立化学拓展](../BetterChemistry/README.md)。从本地早期试验版迁移时，将 `reactions` 和 `separations` 从前置 `content.json` 移出，避免前置把它们识别为未知字段。
