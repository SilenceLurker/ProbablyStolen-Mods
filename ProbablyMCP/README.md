# Probably MCP 0.4.4

让支持 MCP 的 AI 客户端通过工具操作当前加载的《深空当铺》存档。AI 模型由客户端提供，游戏 Mod 在 Unity 主线程处理请求。本仓库随附 Probably Registry 0.3.1。

已按 2026-12-10 官方安全规则预适配，声明目标为 1.0.0 和 1.0.1；当前编译／扫描基线仍为 100-Rev13。1.0.1 游戏内测试待更新后进行，见[兼容性记录](../ModSupport/COMPATIBILITY.md)。Node 服务由外部 MCP 客户端启动，`server.mjs`、测试脚本和本机配置必须留在游戏 Mod 发布目录之外。安装时只复制 `packages/ProbablyMCP`，不要复制整个源码目录。

## 安装和连接

将 `packages/ProbablyMCP` 复制到游戏的 `Mods` 目录，启用 Probably Registry 和 Probably MCP，重启游戏并加载店铺。从源码构建时，在仓库根目录执行以下命令，并将 `GameRoot` 换成游戏目录。

```powershell
$gameRoot = '<游戏安装目录的绝对路径>'
dotnet build .\ProbablyMCP\ProbablyMCP.csproj -c Release "-p:GameRoot=$gameRoot"
```

MCP 客户端通过 Node.js 18 或更新版本启动本目录的 `server.mjs`，使用 stdio。通用客户端配置示例中请把路径换成实际位置。

在支持本地 `stdio` MCP 的 Agent 客户端中添加以下配置。把 `args` 中的路径换成下载或克隆仓库后 `server.mjs` 的绝对路径。DeepSeek 等模型的配置由 Agent 客户端管理。

```json
{
  "mcpServers": {
    "probably-mcp": {
      "command": "node",
      "args": ["<仓库绝对路径>/ProbablyMCP/server.mjs"]
    }
  }
}
```

桥接服务自动查找游戏的 Probably MCP 数据目录。也可通过 `PROBABLY_MCP_DIR` 指定桥接目录。服务启动后调用 `game_state`，返回 `ready: true` 表示已经连到加载的店铺。

## 工具

| 工具 | 用途 |
| --- | --- |
| `game_state` | 查看存档是否加载、营业阶段、天数和现金 |
| `gameplay_state` | 结构化读取顾客、对话、可见选项、确认弹窗、当前报价、营业阻塞原因与夜间日志，无须截图 |
| `gameplay_action` | 用最新快照的 `snapshotRef` 和 `actionId` 执行一个可用动作，随后重新查询 |
| `inventory` | 列出自有物品的种类、名称、数量及温度标签 |
| `containers` | 查询店铺仓库、液体容器和机器，返回容量、组分、内部槽位、按钮及状态 |
| `inspect_item` | 用 `itemRef` 查看某一个具体物品的详细信息 |
| `move_item` | 将 `quantity` 个物品移入指定 `storageRef`，遵守槽位接收与取出限制 |
| `use_item` | 将 `itemRef` 对 `targetRef` 使用一次，沿用原版物品操作 |
| `pour_liquid` | 从非空液体容器向另一个容器倒液，沿用原版容量、过滤与温度处理 |
| `item_action` | 对物品执行原版 `activate` 或 `toggle` 操作 |
| `machine_button` | 触发指定机器的可用 `buttonRef`，查询状态与产物确认结果 |
| `finisher_recipes` | 查询化学成型配方、每批用量、有效成分和干燥要求 |
| `select_finisher_recipe` | 为原版化学成型机选择 `recipeId`，生产仍需操作机器按钮 |
| `batch_actions` | 一次提交 1～32 个容器／机器步骤，按顺序执行，出错即停并返回逐步结果 |
| `contacts` | 列出已解锁电话，支持订货的注册顾客带有 `npcId` |
| `supplier_offers` | 根据 `npcId` 查询当前可用货单及折扣 |
| `schedule_supplier` | 用 `npcId` 和货单 `tierId` 预约次日送货 |
| `shop_shutter` | 用 `open` 或 `close` 触发原版卷帘门按钮 |

可对 AI 说「看看我有没有水浴池，没有就查询化学设备商，预约明天送货」。供应商会检查联系人解锁、货单门槛和冷却时间。预约之后实际交易依照游戏流程进行。卷帘门关闭可能弹出游戏原有确认框，工具返回的是按钮调用结果，AI 应重新查询状态确认。

## 容器操作与咖啡因片

先调用 `inventory` 和 `containers`。同款瓶子各有独立的 `itemRef`，内部槽位使用 `storageRef`，按钮使用 `buttonRef`。引用在当前存档会话内有效，读档后必须重新查询。堆叠拆分、物品消耗后也应重新查询。容量与组分统一用微升 `Ul`，1000 微升等于 1 mL。没有温度标签的物品返回 `null`。

`move_item` 自动寻找可放入的位置，每次操作一个可接收槽位，不提供指定坐标或自动旋转。禁止把箱子塞进自身或自身内部的箱子。`pour_liquid` 每次使用原版倒液量，暂不支持指定毫升数；滴管、容器容量与过滤器会影响实际转移量。`use_item` 可能消耗材料，机器操作可能消耗电量。长按按钮暂不开放。

机器查询同时返回普通按钮和单选按钮，例如原版加热板的关／低／高档位。`kind` 区分 `button`、`radio`、`toggle`，`selected` 表示单选或开关当前状态，均可用 `machine_button` 操作。档位改变后实际液温仍需通过容器温度查询。更好的化学水浴池的 ±1°C 按钮也沿用这个接口。

本机原版加热板按升级数量切换温控能力：0 个组件固定目标 99°C，1 个固定 160°C，2 个及以上解锁目标温度加减按钮，每次变化 5°C，下限 26°C、上限 160°C。关／低／高与目标温度是两组独立控制。查询结果中的 `heatingPlate` 返回升级数量、可调标志、当前目标、固定目标与边界；AI 应按实际可用按钮操作并复查目标值。调低目标不会立即让样品降温，当前液温应从样品容器读取。

移液前应根据实际库存的容量和余量规划步骤，优先用大容量量取主体，再用小量筒和滴管补余量。举例，若容器均为空、干净且原液充足，137 mL 可以拆成 100 + 25 + 5 + 5 + 1 + 1 mL，每份通常需装入量具、转入目标两次操作。空滴管可通过 `use_item` 对原液容器吸液，再用 `pour_liquid` 或 `use_item` 滴出。不能把有残留或发生反应后的液体倒回原液瓶；实际转移后需核对组分和体积。步骤由 AI 安排，可用批量工具一次提交；当前不包含自动移液求解器。

### 批量操作

`batch_actions` 接收 `steps` 数组，每步包含 `tool` 和 `arguments`，参数与对应单步工具相同。支持 `inspect_item`、`move_item`、`use_item`、`pour_liquid`、`item_action`、`machine_button`、`select_finisher_recipe`。允许重复步骤，不允许嵌套批量；订货和卷帘门仍单独操作。单批最多 32 步，请求 JSON 上限 16384 字符。

例如已有干净的空 5 mL、1 mL 滴管，量筒内有足够的同种原液，可以一次完成抽出 6 mL 并回倒原液瓶。下面引用为占位符，使用前须换成当前查询到的真实引用。

```json
{
  "steps": [
    { "tool": "use_item", "arguments": { "itemRef": "pipette-5", "targetRef": "cylinder" } },
    { "tool": "use_item", "arguments": { "itemRef": "pipette-1", "targetRef": "cylinder" } },
    { "tool": "pour_liquid", "arguments": { "itemRef": "pipette-5", "targetRef": "stock-bottle" } },
    { "tool": "pour_liquid", "arguments": { "itemRef": "pipette-1", "targetRef": "stock-bottle" } },
    { "tool": "inspect_item", "arguments": { "itemRef": "cylinder" } }
  ]
}
```

桥接先校验整批参数，再在 Unity 主线程依次调用原有单步入口，每步重新核对当前物品引用和游戏限制。步骤在一次处理内连续执行，不模拟框选手势，也不等待加热、冷却、动画或生产计时。需要等待的工序应分批，随后查询状态。

响应包含 `complete`、`completedSteps`、从 0 开始的 `failedIndex` 和逐步 `results`。首个异常、按钮调用失败、搬运数量不足或倒液未发生时停止，后续步骤不执行，MCP 响应标记为错误并保留逐步结果。完成的步骤不会回滚；失败步骤也可能已产生部分效果。超时或部分失败后必须先核对状态，不得直接重发整批。堆叠拆分产生的新引用应查询后放在下一批使用。`complete` 只表示这些调用已完成，不代表温度或产量已经达到目标。

咖啡片的操作顺序如下，AI 应按实际装备、组分和机器反馈逐步执行。

1. 查询库存与容器，确认咖啡原料、溶剂、过滤装置、蒸发装置、成型机及供电是否齐备。
2. 用原版物品使用、槽位搬运和机器按钮完成加工；每次查询目标容器的咖啡因、溶剂和杂质含量，不把按钮已调用当作加工已完成。
3. 调用 `finisher_recipes` 获取当前配方。本机原版 `caffeine_pill` 要求每批 5000 微升且原料干燥，最终产物仍由原版检查与计算。
4. 将准备好的容器放入成型机 `container` 槽，设置 `select_finisher_recipe`，检查模块、电力与状态，再触发可用的产出按钮。
5. 查询 `output` 槽和剩余原料，按需要搬运成品。原料不足、槽位拒绝、按钮禁用或结果不明时应停下并报告。

这些工具提供逐步制作接口，尚未在真实存档中验收从咖啡豆到咖啡因片的完整流程。自定义 Mod 机器能暴露标准容器和按钮时可复用；特殊滑块、数值设置及自定义弹窗仍需要专门适配。

## 无画面的营业交互

0.4.0 新增 `gameplay_state` / `gameplay_action`。AI 先查询结构化状态，再从 `state.actions` 中选择 `enabled=true` 的动作。动作包括原生对话继续与选项、普通游戏确认框、物品式选项菜单、开关店、叫号／结束接待和当前普通买卖报价。不会通过屏幕识别或任意对象路径调用游戏函数。

```json
{ "snapshotRef": "从最新 gameplay_state 返回值取得", "actionId": "从该快照 actions 取得" }
```

快照只可使用一次。执行前重新检查状态、报价、现金、对话及操作对象身份；变化时拒绝执行，要求重新读取。回调执行前消耗快照，即使回调部分执行后抛错，也不能用旧快照重试。读档会清除快照。营业交互不允许塞进 `batch_actions`，每个决定之后应重新观察。

`game_state` 增加存档槽、位置、电力、队列人数、当前顾客和游戏锁。`containers` 增加 `storages`，标记主仓库、前后柜台和展示柜，并枚举已解锁水龙头、排水口等固定设施；固定设施不能搬走。顾客柜台物品可检查，通用搬运／倒液接口不接受尚未购买的商品；挑选商品使用下述专用柜台动作。机器槽位以所属面板的 `role`／`label` 区分 `input`、`container`、`module`、`output` 等用途；`identifier` 保留原生值。

0.4.1 补充以下原生交互：

同时修正主库存绑定：使用原版界面和存档共同使用的 `EmporiumEntry.invElement`。0.4.0 误用了 `PlayerStore.GetStoreInventory()` 返回的独立内部容器，可能造成搬运回执成功但玩家在界面找不到物品；不能将旧版此类回执视为成功入库或已保存。

| 动作 kind | 行为与读取结果 |
| --- | --- |
| `select_trade_item` / `return_trade_item` | 在顾客前柜台和议价后柜台之间挑选／放回整件商品，遵守原生移除、容量和库存锁规则；使用 `trade.counterItems[].selectionActionId` 定位同名物品，执行后重新读取报价 |
| `buy_wholesale` | 按 `trade.wholesalePrice` 购买当前展示批次，报价不存在或余额不足时不可执行；所有权、扣款和库存转移交给原生交易流程；分页 Mod 的隐藏页不包含在当前报价中 |
| `open_day_end` | 关店后操作床铺，打开日终结算单；关店后的卷帘锁不阻止睡觉 |
| `finish_day` / `close_day_end` | 按原生按钮可用性确认睡觉／返回店铺；`dayEnd.services` 给出已解锁服务、费用和启用状态，`dayEnd.saving` 给出保存状态 |

睡觉会触发原生结算和存档。必须读回天数、阶段与夜间日志确认完成，不能把“关店”或“已调用睡觉”当成过夜成功。确认睡觉后原生按钮隐藏，保存期间不再暴露可执行的日终动作。顾客离场也可能自动接入下一位，每次操作后先检查当前顾客再决定是否叫号。

0.4.3 增加夜间服务与租金信息；2026-12-10 已实测第五晚启用清洁、第六晚停用、第七晚重新启用，核对扣费、夜间清洁报告及原生存档；周日支付 200 租金后读回欠租 0、下周租金 209：

- `game_state.rent` / `gameplay_state.shop.rent`：`payingRent`、本期含欠款的 `amountDue`、`baseAmount`、`arrears`、`daysUntilDue`。倒计时 0 表示今天到期；非租赁状态数值为 null，不把按揭当租金。支付后重新读取，不据初始租约的“待定”或旧报价猜测。
- 日终结算打开时，`dayEnd.services[].toggleActionId` 指向 `toggle_night_service`，按可见原生复选框切换。`selectedCost` 是已选服务费用合计；费用在原生过夜时结算，切换本身不扣款。选择过多导致余额不足时，原生结束营业按钮仍不可用。
- 强制、冷却、按钮不可用、其他确认遮挡及保存中均不能切换。按本地化服务名称、格式化费用、开关状态唯一匹配，不依赖列表顺序；歧义或 UI／模型不一致时不提供操作。读回新状态确认选择，每次点击使用新快照，禁止重放旧开关动作。
- 这只是控制接口，不自动决定清洁频率。经营者可据约定隔天启用清洁，并在结束营业前复查实际选中状态。
- `amountDue` 是原生当前租金值。支付当天，原生倒计时仍可能为 0，而金额已更新为下一周租金；它不是独立的“今日尚未支付”标记。结合支付回执、现金变化、欠租和房东对话判断，不能因倒计时仍为 0 重复支付。

0.4.2 补充以下交互，已完成构建和模拟保护测试。实机验证了重新打开交易、商人 1/2 → 2/2 → 1/2 翻页并选购、手册向后翻页及关闭、治安档案读取／刷新／关闭。手册向前翻页尚未单独实测。

| 动作／字段 | 行为与范围 |
| --- | --- |
| `open_trade` | 当前普通买卖顾客已到店且交易面板关闭时，调用原生打开面板方法，解决“没打开就无法选货”的循环限制 |
| `merchant_previous_page` / `merchant_next_page` | 可选适配 Merchant Stock Pager 0.2.1 的原生 UI 按钮；无需把该 Mod 设为必装依赖，不读取或改写其隐藏备货 |
| `trade.paging` | 返回 Mod 页码文本及可解析的当前页／总页数，不能解析时为 null；整个 paging 为 null 也不代表商人只有一页，须先打开交易面板 |
| `trade.stockScope` | 固定为 `displayed_counters`，商品和批发报价只代表当前展示批次；翻页后重新读商品、报价及快照，不沿用旧 actionId |
| `book_previous_page` / `book_next_page` / `close_book` | 原生多页手册翻页和关闭；`book` 提供当前页码文本及正文 |
| `refresh_security_record` / `close_security_record` | 刷新／关闭已打开的玩家治安档案；`securityRecord` 分别返回犯罪、警官、行动、调查进度和刑期，不把去重后的“无”混作任意字段，也不伪造数值通缉度 |
| `blendable` / `flavorText` | 物品是否带原生可搅拌标记及补充说明；商品名包含“酒精”不代表能取得化学液体 |

商人翻页使用原生交易面板下明确的 `MerchantStockPager/Prev`、`Next` 按钮及其已有回调。页码、可用性、商品或按钮对象变化时，旧决策会被拒绝。分页 Mod 只为本次来访保留额外商品，退出／读档不保存隐藏备货；跨页批发不作保证。治安档案字段来自可见原生面板，过夜及交易后应刷新；尚未打开档案时不返回隐藏情报。

`gameplay_state` 的 `otherVisiblePanels` 报告其他可见界面文本。可通过 MCP 操作的交互以当次 `actions` 为准。放大镜验真、议价、原版电话下单和垃圾场以外的夜间目的地尚未接入。

0.4.3 实测覆盖原版咖啡加工、萃取、过滤、夜间蒸发、成型与销售，以及反应堆维修、清洁和周租。主菜单需要玩家手动选档。0.4.4 的新拾荒交互待进档实测。

### 0.4.4 拾荒和维修

1. 打烊后执行 `open_afterhours`。后柜台有物品时先处理原版离店确认，再用 `response_choice` 选背包，地图打开后执行 `travel_dumping_ground`。
2. 用 `scavenge` 搜索一次，再读取 `state.afterhours.scavenging` 查看剩余次数、原版受伤概率和地面掉落。搜索沿用原版随机掉落，包括垃圾和可能出现的废金属。
3. 查询 `containers`，从 `scavenging_ground` 取 `itemRef`，用 `move_item` 搬进 `left_pocket`、`right_pocket` 或已装备背包的内部槽位。用 `return_to_shop` 返回，地上有剩余物品时游戏可能要求确认。离开时地上的东西会留下。
4. 回店后重新读库存与 `game_state.reactors`。用 `use_item` 将废金属或普通垃圾用在反应堆上，再读完好度与 `willExplodeNextNight`。原版垃圾修理会损失最大完好度。

- 熔炉详情会列出回收模组是否安装。按原版给熔炉装供电件和回收模组，把六份普通垃圾放进输入槽，结算后检查输出槽的四份废金属。
- 库存和机器槽位中的电池列出 `energy`、`maxEnergy`、`bandwidth`。滤水容器详情列出已装滤材，滤材显示剩余与最大耐久。倒液后同时核对滤材耐久和液体成分。
- `trade.item` 是 `accept_trade` 作用的当前选中项。可用 `select_sale_item` 换选后柜台商品，或用 `trade.sellAll` 给出的原版整批报价及动作。成交后重新读取现金和柜台以确认实际售出件数。可用放大镜查看的商品带 `requiresInspection` 标记。
- `game_state.property` 读出买断价格、原版资金条件、产权、按揭和组织退出状态。等房东的原版互动出现后，走对话和确认选项完成购店。

本轮还确认了交易限制：`accept_trade` 调用原生当前单件接受操作，即使面板总额汇总了多件后柜台商品，也不能将它当作整批出售。逐件选择、成交并核对现金与库存；`buy_wholesale` 仍只购买当前展示批次。一次游戏主线程长停顿导致成交请求超时，恢复后核对现金证实已成交，未重发；超时不能等同失败。

## 桥接规则

服务采用 MCP 2025-06-18 的换行 JSON-RPC stdio 传输。游戏和服务通过本机 ModData 请求文件通信。每个请求有唯一编号、10 秒有效期和存档会话标识。游戏写下执行回执后才调用操作，超时结果需通过状态查询核对。读档或开新档会刷新会话，旧请求会被拒绝。执行回执留在 ModData 供故障核对。

游戏运行时可使用 Mod 的启用状态控制桥接可用性。当前连接的是本地游戏操作，联机接管接口仍待实现。

编译检查和模拟桥接测试覆盖协议、错误和超时路径。真实游戏内操作需在启用后验证。

运行 `node --test ProbablyMCP/server.test.mjs` 可验证 stdio 握手、工具参数、并发拒绝、部分响应读取和超时结果。游戏 Mod 使用原生文件 API，已通过本机 ModScanner 静态扫描。

运行 `dotnet run --project ProbablyMCP/tests/BatchTests.csproj -c Release` 可验证批量整批预校验、执行顺序、部分失败后停止、原生返回失败及会话／过期中断。测试使用模拟单步执行器，真实游戏内批量移液仍待验收。

协议依据见 [MCP stdio 规范](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports)。
