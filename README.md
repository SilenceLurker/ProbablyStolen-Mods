# 深空当铺 Mod

《深空当铺》（Probably Stolen）的开源 Mod 源码。当前清单声明支持 1.0.0 和 1.0.1，构建和扫描基线为 100-Rev13。

| Mod | 用途 |
| --- | --- |
| [通用内容注册前置](ContentRegistry/README.md) | 为内容包提供物品、液体、成品机配方、封面、立绘、顾客与电话等注册接口。参见[开发指南](ContentRegistry/DEVELOPMENT.md)和[示例包](ContentRegistry/Examples/ExamplePack)。 |
| [可能更好的化学](BetterChemistry/README.md) | 增加冰格、控温水浴、低温絮凝、高温分馏与阳离子树脂重金属回收。依赖通用内容注册前置。 |
| [Probably MCP](ProbablyMCP/README.md) | 通过本地 Agent 查询库存、操作设备并经营店铺。依赖通用内容注册前置。 |

## 安装

1. 按下方命令构建，把各项目 `packages` 下的对应 Mod 文件夹复制到游戏的 `Mods` 目录。
2. 在游戏 Mod 菜单中启用通用内容注册前置、所需扩展，然后重启游戏。
3. 使用 Probably MCP 时，在 Agent 客户端中配置本地 stdio 服务，并加载店铺存档。见 [Agent 接入说明](ProbablyMCP/README.md#安装和连接)。

## 从源码构建

在仓库根目录运行以下 PowerShell 命令。`$gameRoot` 指向本机安装的游戏，构建会引用该目录里的 Unity Mono 程序集。

```powershell
$gameRoot = '<游戏安装目录的绝对路径>'
dotnet build .\ContentRegistry\ProbablyRegistry.csproj -c Release "-p:GameRoot=$gameRoot"
dotnet build .\BetterChemistry\BetterChemistry.csproj -c Release "-p:GameRoot=$gameRoot"
dotnet build .\ProbablyMCP\ProbablyMCP.csproj -c Release "-p:GameRoot=$gameRoot"
dotnet build .\ContentRegistry\Examples\ExamplePack\ExamplePack.csproj -c Release "-p:GameRoot=$gameRoot"
```

安装包分别位于 `ContentRegistry/packages/ProbablyRegistry`、`BetterChemistry/packages/BetterChemistry`、`ProbablyMCP/packages/ProbablyMCP` 和 `ContentRegistry/packages/RegistryExample`。Agent 启动脚本 `ProbablyMCP/server.mjs` 从仓库目录运行。

## 许可证

此仓库的 Mod 源码、文档与原创示例素材采用 [MIT 许可证](LICENSE)。游戏本体、程序集及游戏内素材的权利归各自权利人所有。
