# Starbound 式宇宙模组：方案完善度、可行性与细化设计

> 版本：v3.9（在 v3.8 基础上新增 Def 驱动的恒星/世界类型系统：六种 Starbound 式恒星、固定世界类型、派系定居规则、恒星气候/污染/光照、`requiredPlanetLayers`、星图贴图回退与检视面板修复，2026-12-04）
> 基准版本：RimWorld 1.7.5028 rev48（Odyssey 已启用）
> 目标模组：`C:\Applications\Steam\steamapps\common\RimWorld\Mods\RimBoundUniverse`（packageId `HRG164hjo.RimBoundUniverse.Core`，支持 1.7）
> 证据来源：反编译源码 `C:\Users\Admin\Documents\#SourceCode\#ludeon_rimworld`；原版 XML `C:\Applications\Steam\steamapps\common\RimWorld\Data`；LAO 1.6 `C:\Applications\Steam\steamapps\workshop\content\294100\3568552579`
> 说明：下文所有 `路径:行号` 均相对上述源码/XML 根目录；反编译代码无原始注释，仅作为实现参考。

### v3.9 增量（2026-12-04）

- **Def 驱动的类型系统**：新增 `RBU_StarTypeDef` 与 `RBU_WorldTypeDef` 两类 Def（`Main/Core/Defs/TypeDefs/RBU_StarTypes.xml 与 RBU_WorldTypes.xml`），经 `RBUTypeCatalogBridge` 载入 Verse-free 目录 `RBUTypeCatalog`，离线验证用 `RegisterDefaults()` 使用同一组规则。当前为 6 恒星 + 9 世界类型（7 行星 + 2 卫星）。
- **六种 Starbound 式恒星**：Gentle 30 / Temperate 16 / Radioactive 8 / Frozen 14 / Fiery 14 / Dark 6（权重和 88，按 Starbound 式离散分布）。恒星通过 `temperatureShift` / `rainfallShift` 影响世界生成的原版 `OverallTemperature` / `OverallRainfall`，通过 `pollution` 影响 `WorldGenerator.GenerateWorld` 的污染参数；Radioactive 直接把污染抬到 95%。
- **允许世界类型与固定概率**：`allowedWorldTypes` 按权重决定该恒星下可出现的 `RBU_WorldTypeDef`；`fixedWorldTypeChance=1` 表示生成的世界**一定**来自固定 Def（即用户确认的语义）。为消歧另有 `proceduralWorldTypeChance` 别名，设置后 `fixed = 1 - procedural`。
- **世界类型影响**：偏好的 biome 权重、禁用的 biome、温度偏移区间、降雨偏移、科技等级门槛、派系禁用/强制、所需 PlanetLayer 链、Dark 光照豁免与永久 GameCondition 均写入 Def。Radioactive 世界由两个 ExtremeDesert 条目修正为 ExtremeDesert:5 + Desert:3，避免实质单 biome。
- **派系规则**：`MinTechLevelHabitat` 默认 Animal（最低限制），XML 用 RimWorld 标准写法 `<minTechLevelHabitat IsNull="True" />` 落回 Archotech；`disallowedFaction` 无条件拒绝，`forcedFaction` 无条件放行，二者冲突时 forced 优先并输出 Error 日志；剧情强制派系（玩家派系、`requiredCountAtGameStart>0`、`replacesFaction`、`ScenPart_PlayerFaction`）豁免。补丁挂在 `FactionGenerator.CanExistOnLayer` 与 `GenerateFactionsIntoWorldLayer` 上。
- **单一大气层与 `requiredPlanetLayers`**：三层大气合并为 `RBU_Atmosphere`，真空世界使用 `RBU_VacuumShell`；世界类型未定义 layer 时落回仅 Surface。旧卫星档案没有 WorldTypeDef 时保留 v3.8 的 Surface → 单层卫星壳 → Orbit 链，不会失去层入口。
- **Dark 恒星光照**：新增 `GameCondition_RBUDark` 与 `RBU_DarkStar` Def，通过原版 `SkyTarget(0, EclipseSkyColors, 1, 0)` 把所有地块自然光压到 0%；`SkyManager.SkyManagerUpdate` postfix 作为安全钳制。Biome 与 landmark 可通过 `RBU_LightExtension.allowNaturalLightInDark` 豁免。永久条件的注入使用 `RBUWorldGenContext` 的**一次性快照**，因为 `MapGenerator.GenerateMap` 早于 `GameComponent.StartedNewGame`，锚点当时尚不存在。
- **星图图标**：`RBU_StarTypeDef.iconPath` / `RBU_WorldTypeDef.iconPath` 可指定贴图；缺失时由 `ContentFinder<Texture2D>.Get(path, false)` 返回 null 并只警告一次，回退到原程序化圆点。图标尺寸与尺寸档对齐：Small 12 / Medium 16 / Large 20 / Huge 24，卫星 5/6/7。
- **检视面板**：patch `WITab_Planet.FillTab` 在绘制期间临时把 `Find.World.info.name/seedString` 换成 RBU `DisplayName/SeedString`，结束后恢复；`get_Desc` 追加 `World class: <RBU_WorldTypeDef.label>`，随机/未定义类型显示 `undefined class`。创建世界页也显示 star/world class 与已解析的污染值。
- **验证**：主工程 0 警告 0 错误；P0 离线检查从 30 项扩展到 **37 项全部 PASS**；新增反射检查 6 组全部 PASS，确认 1.7 中派系生成、地图/天空、GameCondition、检视面板与 PlanetLayer 的补丁目标真实存在。仍需游戏内实测 Dark 光照豁免、派系规则表现与动态 layer 链。

---

### v3.8 增量（2026-12-04）

- **行星尺寸不变**：沿用 v3.7 的 60/80/100/120 与 8/9/10/10 细分、9:9:5:1 权重；用户已放弃"所有星球细分统一 10"的计划。
- **卫星成为可进入世界**：每个行星 0–2 颗卫星，ID 改用 `M-` 前缀，独立 `.moon` 文件；`GameComponent_UniverseAnchor` 增加 `ActiveMoonId/ActiveMoonIndex`，星图与创建世界页均可点选卫星并生成/加载其独立存档。
- **卫星尺寸**：Small Moon 半径 40/sub 7（21,870 瓦片）、Medium Moon 半径 50/sub 8（65,610）、Large Moon 半径 60/sub 9（196,830）；权重 3:4:3。细分刻意不统一为 10，以保持小卫星的生成成本梯度。
- **宜居规则**：Small 恒真空；Medium 按 `MoonSeed` 34% 宜居；Large 67% 宜居。宜居卫星沿用行星 biome 池；真空卫星固定 `RBU_RockyMoonZone/RBU_SandyMoonZone`。
- **单一卫星层**：卫星不再使用三层大气；注入器按 `RBUWorldGenContext.IsMoon/Vacuum` 只建立一个 `RBU_MoonAtmosphere` 或 `RBU_MoonVacuum` 层，缩放半径为地表 1.03×，并保留 Surface → 卫星层 → Orbit 的缩放链。
- **真空 biome 自建**：借鉴 LAO `LAO_Luna` 的思路（vacuum、无风/植物/动物、恒定低温、陨石坑、强制岩层），但全部使用 `RBU_` 前缀；不依赖 LAO 1.6。新增 `BiomeWorker_RBUMoonZone`、`Vacstone`/`Vacstone_Rough` 地形，并复用 1.7 Odyssey 的 `CratersLarge/Medium/Small`。
- **验证**：主工程 0 警告 0 错误；离线 P0 检查 30/30 PASS；10 个 Def XML 可解析。仍需游戏内实测水星式真空地表、卫星缩放链与跨卫星迁移恢复。

---

## 摘要：总体结论（v3）

方案进入**可实施**状态。v2 的两个引擎硬约束不变：

1. **原生 `.rws` 必须包含完整 Game，不能是纯指针。** `SaveGame` 用 `Scribe_Deep.Look(ref target, "game")` 写整个 Game（`Verse/GameDataSaveLoader.cs:127-143`），加载要求 `game`/`world`/`maps` 节点齐全（`Verse/SavedGameLoaderNow.cs:20-27`、`Verse/Game.cs:573-607`）。`Scribe` 单例且 `InitLoading` 要求 `mode=Inactive`（`Verse/ScribeLoader.cs:19-25`），无法在 `LoadGame` 中途嵌套加载第二个文件。因此最终形态是"**完整活跃星球存档 + 锚点**"，宇宙/星系/星球文件作为外置数据库。

2. **"使当前派系关系与其对齐"不能靠直接替换 `Faction.relations`。** 该字段是 private List（`RimWorld/Faction.cs:24`），真正的状态还包括 `attackTargetsCache`、Lord 通知等（`Faction.cs:943-1084`）。v3 进一步核对发现：`SetRelation`（`:431-450`）**本身不触发** `Notify_RelationKindChanged`，只是替换双方 List；`SetRelationDirect`（`:641-657`）在双方 `HasGoodwill` 时会直接报错返回；真正"设置精确 goodwill 且双侧写"的公开入口是 `ChangeGoodwill_Debug`（`:1370-1379`，内部写双方 `baseGoodwill`/`kind` 并调用 `CheckKindThresholds`），随后用 `Notify_GoodwillSituationsChanged`（`:628-639`）补另一侧通知。**P0 实现按此结论落地。**

v3 新增的五项决策：四层文件命名与目录、大气三层"非真空 Orbit"实现法、两个研究 defName、WNA 两处兼容、好感漂移的"离境即封存"策略。综合完善度约 **72%**，可行性中高；剩余主要是玩法层（旅途经济、UI、地下层成本）。

---

## 一、原版能力边界（证据汇总）

| 领域 | 1.7 实际情况 | 对方案的影响 |
| --- | --- | --- |
| 多星球 | 不支持。`Game.World` 单字段（`Verse/Game.cs:103-116`），`Find.World` 静态转发（`Verse/Find.cs:100-109`），`WorldGrid` 单个 root surface（`RimWorld.Planet/WorldGrid.cs:13,43`） | "一次一个 World 活跃"是唯一安全路径 |
| 存档结构 | `Game.ExposeData` 顺序：currentMapIndex → 小组件 → worldInt → maps → CameraDriver（`Game.cs:393-405`）；自定义 `GameComponent` 随存档保存（`Game.cs:443,475-487`） | 锚点用 `GameComponent`（构造签名 `(Game)`） |
| 存档指针化 | `.rws` 必须含完整 Game（`GameDataSaveLoader.cs:134`、`SavedGameLoaderNow.cs:20-27`）；`Scribe` 单例不可嵌套加载（`ScribeLoader.cs:19-25`） | 纯指针存档不可行，见 3.1 |
| crossRef 时序 | `Game.LoadGame` 在 `:611` 完成 `FinalizeLoading`，之后 `FinalizeInit`(:636)、`GameComponentUtility.LoadedGame()`(:646) | 加载后对齐关系安全，用 `LoadedGame()` 钩子 |
| PlanetLayer | 运行时 class（`RimWorld.Planet/PlanetLayer.cs:15`）；`PlanetLayerDef.layerType/tileType` 可扩展（`PlanetLayerDef.cs:60-62`、`WorldGrid.cs:201`）；内建仅 Surface / Orbit | 大气三层可自建，模式见 LAO XML |
| 世界生成确定性 | `seedString → StableStringHash → int seed`（`WorldGenerator.cs:180-183`）；`Rand` 为无状态哈希（`Verse/Rand.cs:14-16,35`）；每层每 GenStep 派生 seed（`WorldGenerator.cs:92-93`） | 设想 1 成立，可由坐标派生 |
| 气候/biome | `Tile` 存 biome/temperature/rainfall（`Tile.cs:10-28`）；1.7 无 biome 温度上下限，适配在 `BiomeWorker.GetScore`（`BiomeWorker.cs:8`）；已有 `Tile.Biomes` 多 biome（`Tile.cs:56-79`） | 设想 5 部分原生支持 |
| 派系生成 | `requiredCountAtGameStart` 循环生成，同 Def 可多实例（`FactionGenerator.cs:62-99`）；`FirstFactionOfDef` 只取第一个（`FactionManager.cs:163-173`） | 多实例需补缓存补丁 |
| 派系关系 | `Faction.relations` private List（:24）；写 API 中 `SetRelation` 只换 List、不通知（:431-450），`SetRelationDirect` 对 goodwill 派系直接报错（:641-657），`ChangeGoodwill_Debug` 双侧写且不报错（:1370-1379） | 外部真源同步用 `ChangeGoodwill_Debug` + `Notify_GoodwillSituationsChanged` |
| 派系 ID | `GetUniqueLoadID() => "Faction_" + loadID`（`Faction.cs:1381-1384`）；`loadID` 单调分配（`UniqueIDsManager.cs:103-106,308-327`） | 仅存档内稳定，跨文件需自定义 GUID |
| Gravship | 飞行体是 WorldObject（`RimWorld.Planet/Gravship.cs:9`）；射程按同一 WorldGrid 的 tile 距离（`GravshipUtility.cs:595-636`）；Core 飞船是一次性结局（`ShipCountdown.cs:57-90`） | 星际旅行需新建坐标与切换机制 |
| 地形/定居 | 1.7 用 `Traversability`（`Verse/Traversability.cs:3-8`）与 `TerrainDef.affordances`（:154）；`TileFinder.cs:34` 拒绝 `canBuildBase=false` | 补丁点明确 |

---

## 二、对八项设想的逐条评估（v3）

| # | 设想 | 完善度 | 可行性 | 结论与关键缺口 |
| --- | --- | --- | --- | --- |
| 1 | 宇宙生成 | 高 | 高 | 确定性成立；四层文件与 ID 派生规则已定（3.1、3.2） |
| 2 | 宇宙、派系和游戏 | 中高 | 中高 | 外部列表 + 官方写 API 对齐路径已确认；WNA 兼容两点已定（3.4、3.8） |
| 3 | 星际旅行 | 中低 | 中 | 需明确星系内=行星际；跨星球切换走存档加载；燃料/射程经济未定义 |
| 4 | 宇宙机制 | 高 | 高 | 四层文件划分、目录、崩溃恢复已定（3.1、3.9） |
| 5 | 星球气候 | 较高 | 高 | 通过 `BiomeWorker` 打分实现极端星球；注意 1.7 无温度上下限字段 |
| 6 | 新 PlanetLayer | 较高 | 中高 | 大气三层采用 LAO 式"非真空 Orbit"；地下三层同法起步，成本过高则降级为 pocket map（3.3） |
| 7 | 原版改动 | 中高 | 高 | 补丁点明确，研究 defName 已定（3.7） |
| 8 | 模组兼容 | 较高 | — | LAO 暂不兼容；WNA 两处兼容已定；biome Def 指纹仍需定义 |

**综合完善度：约 72%**——架构与工程规范已定，P0 进入编码实现。**综合可行性：中高。**

---

## 三、细化方案：九个架构决策

### 3.1 决策 A：四层持久化 + 存档锚点（P0）

**文件命名与目录（用户指定，已冻结）**

存储根目录：`RimWorld by Ludeon Studios\Universes\<universeId>\`
（运行时用 `GenFilePaths.SaveDataFolderPath` + `Universes` + `universeId` 拼出，避免硬编码用户目录）

```
Universes/
└── <universeId>/
    ├── <universeId>.universe   # 宇宙层：种子、派系名册、全局关系、星系索引、造访记录
    ├── <systemId>.system       # 星系层：恒星、行星/卫星清单与各星球 profile
    ├── <planetId>.world        # 星球层：单星球 profile、局部关系、改动标记、快照引用
    └── （每个 planetId 一个 .world 文件）
```

| 层 | 文件 | 内容 | 生命周期 |
| --- | --- | --- | --- |
| 存档层 | `<save>.rws`（原生格式） | 当前活跃星球的完整 Game（World + Maps + Pawns + Factions）+ 锚点 GameComponent | 玩家可见，随原生保存/加载 |
| 宇宙层 | `<universeId>.universe` | universeSeed、生成规则版本、Def 指纹、派系名册（含 GUID）、全局关系列表、星系索引、造访记录 | 独立文件，跨存档共享 |
| 星系层 | `<systemId>.system` | 星系坐标、恒星类型、行星/卫星索引与种子、已生成标记 | 首次访问时生成，之后固定 |
| 星球层 | `<planetId>.world` | 该星球 profile、局部关系列表、最后一次完整状态快照引用、改动标记 | 独立文件，按需读写 |

**为什么存档必须是完整 Game**

`SaveGame` 写整个 Game（`GameDataSaveLoader.cs:134`），加载要求 `game`/`world`/`maps` 节点（`SavedGameLoaderNow.cs:20-27`、`Game.cs:573-607`）。`Scribe` 单例在 `InitLoading` 时要求 `mode=Inactive`（`ScribeLoader.cs:21-25`），且 `FinalizeLoading` 会清空 crossRefs（`ScribeLoader.cs:107-113`），无法中途再加载第二文件。`SafeSaver` 只保证单文件 `.new/.old` 原子替换（`SafeSaver.cs:28-77`），两文件无事务。

**你的设想精确落地为：**

- "存档中存储当前宇宙信息和活跃星球信息" → 存档里的锚点存 `universeId` / `systemId` / `activePlanetId`，活跃星球的完整状态就是原生 Game 本身。
- "读取存档时按信息读取对应宇宙文件和星球文件" → 在 `GameComponentUtility.LoadedGame()`（`Game.cs:646`）里读取 `<universeId>.universe` 与 `<planetId>.world`，校验 revision 并对齐非原生状态。
- "其余星球保存在宇宙文件和星球文件中，不存储于存档中" → 完全保留。非活跃星球的数据只在外部文件里。
- "一次只有一个 World 活跃" → 成立且是硬约束；不做运行时 `World` 替换，星球切换走原生存档加载。

**锚点实现**

```csharp
public sealed class GameComponent_UniverseAnchor : GameComponent
{
    public string UniverseId;
    public string SystemId;
    public string ActivePlanetId;
    public long UniverseRevision;
    public string OwnerSaveId;
        public GameComponent_UniverseAnchor(Game game) { }
    public override void ExposeData()
    {
        Scribe_Values.Look(ref UniverseId, "universeId");
        Scribe_Values.Look(ref SystemId, "systemId");
        Scribe_Values.Look(ref ActivePlanetId, "activePlanetId");
        Scribe_Values.Look(ref UniverseRevision, "universeRevision");
        Scribe_Values.Look(ref OwnerSaveId, "ownerSaveId");
    }
}
```

构造器必须签名 `(Game)`——`Game.FillComponents` 用 `Activator.CreateInstance(item2, this)`（`Game.cs:475-487`）。**1.7 细节**：`GameComponent` 本身没有 `(Game)` 构造器（`Verse/GameComponent.cs`），派生类声明 `(Game game)` 但不写 `: base(game)`（与 WNA 的 `GameComp_*` 一致）；写成 `: base(game)` 会编译失败。

**跨星球切换流程**

1. 旅行发起 → patch `GameDataSaveLoader.SaveGame` prefix（`:127`）先写当前星球文件与宇宙文件（造访记录、关系镜像）
2. 解析目标星球坐标 → 读 `<systemId>.system` 拿 profile
3. 若目标星球有快照 → 加载对应 `.rws`；否则用 `planetSeed` 生成新 World（`WorldGenerator.GenerateWorld`，`WorldGenerator.cs:30`）
4. 更新锚点的 `ActivePlanetId`，保存
5. `LoadedGame()` 中读 `<planetId>.world`，对齐本地关系

**明确不做**：纯指针 `.rws`；运行时替换 `Current.Game.World`。

---

### 3.2 决策 B：坐标与种子（P0）

- 星系坐标 `(x, y)` 保持 Starbound 式 int32 范围 `[-2147483647, 2147483647]`，中间运算用 `long` 防溢出。
- 派生：`systemId = Hash64(universeSeed, (long)x, (long)y)`；`planetSeed = Hash64(systemId, planetIndex)`；`moonSeed = Hash64(planetSeed, moonIndex)`。
- `Hash64` 用 MurmurHash3-128 低 64 位或 xxHash64；不要用 `StableStringHash`（32 位，碰撞不可忽略）。P0 已实现 MurmurHash3 x64 派生。
- ID 字符串格式：`U-<16hex>` / `S-<16hex>` / `P-<16hex>`。
- profile 首次访问时生成并写入对应层级文件，之后固定——这是设想 8"已生成星球不改 biome"的实现基础。
- 生成时把 `planetSeed` 作为 `World.info.seedString`（`WorldInfo.cs:32,38`），复用原版 GenStep。

---

### 3.3 决策 C：PlanetLayer 分层策略（P1）

**大气三层：模仿 LAO 的"非真空 Orbit 层"**（用户指定）

LAO 的做法（`Defs/PlanetLayerDefs/PlanetLayers.xml`）已经证明这条路径在 1.7 之前可行，且不需要改引擎：

```xml
<PlanetLayerDef Name="RBU_LowAtmosphereBase" ParentName="OrbitLayer" Abstract="True">
  <isSpace>false</isSpace>                      <!-- 关键：非真空，允许生物与天气 -->
  <defaultBiome>TemperateForest</defaultBiome>
  <defaultMapWorldObject>RBU_Atmosphere</defaultMapWorldObject>
  <settlementWorldObjectDef>SpaceSettlement</settlementWorldObjectDef>
  <worldGenSteps Inherit="False"><li>Tiles</li></worldGenSteps>
</PlanetLayerDef>
<!-- RBU_LowAtmosphere / RBU_MidAtmosphere / RBU_HighAtmosphere 继承该抽象层 -->
```

要点：

- `ParentName="OrbitLayer"` + `<isSpace>false</isSpace>`：保留轨道层的球面 tile 与可抵达性，但按大气环境生成。
- 配套 `MapGeneratorDef`：LAO 用 `defaultUnderGridTerrain=LAO_Air` + `genSteps=[Atmosphere, ScenParts, FogSpace]`（`Defs/MapGeneration/AtmosphereMapGenerator.xml`）；RBU 自建 `RBU_Air` 地形与三步 genSteps。
- 温度递减、抵达科技等级、事件白名单放在自定义 `DefModExtension`（LAO 用 `LayeredAtmosphereOrbitDefModExtension`），RBU 用自有扩展类，避免 `LAO_` 前缀。
- LAO 的 `PlanetLayerGroupDef` / `PlanetDef` 用于把多颗星球挂到同一 World；RBU 1.7 采用"一星球一 World"，因此只借用 **层定义模式**，不借用星球分组框架。

**地下三层：同法起步，成本过高时降级**（用户指定）

- 首选：同样定义 `ParentName="SurfaceLayer"` 的 `RBU_DeepUnderground` / `RBU_MidUnderground` / `RBU_ShallowUnderground`，配抽象岩层地形与非地表 MapGenerator，用"下降/上升"入口切换。
- 降级触发：若实测每颗星球多出三层约 3×10⁵ tile 的球面导致世界生成/绘制明显卡顿，或层间 WorldObject 连接被 LAO 式 patch 频繁破坏，则改为 pocket map + `Tile.Mutators`，只在实际进入时生成局部地下地图。
- 降级是**实现策略变更**，不改变玩法层的"三层"设定；P1 先做大气三层，地下层在 P1 末期实测后决定。

| Starbound 层 | v3 实现 |
| --- | --- |
| Surface / Space | 原版 Surface / Orbit 层 |
| Atmosphere（低/中/高） | `PlanetLayerDef ParentName="OrbitLayer"` + `isSpace=false` + 自建空气 MapGenerator（P1） |
| Subface / 地下三层 | 同上采用 `SurfaceLayer` 派生层；成本过高则 pocket map + tile mutator（P1 末 / P2） |

---

### 3.4 决策 D：派系关系的外部真源与对齐（P0，与 A 同级）

**外部表示**

宇宙文件与星球文件各存一份关系列表：

```xml
<relations scope="global|local:planetId">
  <relation a="guid-A" b="guid-B" goodwill="35" kind="Neutral" />
</relations>
```

- 键用**自定义 GUID**，不用 `GetUniqueLoadID()`——后者是 `Faction_<loadID>`（`Faction.cs:1381-1384`），只在单个存档内稳定。
- 每个 Faction 实例在宇宙文件里注册 `{guid, defName, instanceIndex, homePlanet}`，运行时维护 `GUID ↔ Faction` 双向字典。

**对齐策略（外部为真源，但不替换原生存储）**

| 时机 | 动作 | 钩子 |
| --- | --- | --- |
| 加载后 | 读 `<planetId>.world` 的本地关系 → 用官方写 API 对齐 | `GameComponent.LoadedGame()`（`Game.cs:646`）；crossRef 已在 `:611` 完成 |
| 保存前 | 把 `Faction.relations` 镜像回写星球文件 / 全局列表 | `GameDataSaveLoader.SaveGame` prefix（`:127`）；不要在 `ExposeData` 中写，加载时也会调用 |
| 关系变化时 | Harmony postfix on `TryAffectGoodwillWith`(`:579`) / `ChangeGoodwill_Debug`(`:1370`) 标脏 | 保证写前捕获到最新值 |
| 星球切换前 | 先落盘再切换 | 旅行流程步骤 1 |

**P0 实现要点（v3 修正）**

- 设置精确值：`Faction.ChangeGoodwill_Debug(other, target - BaseGoodwillWith(other))`（`:1370-1379`）——它同时写双方 `baseGoodwill` 与 `kind`，且不会因 `HasGoodwill` 报错。
- 补齐通知：随后 `a.Notify_GoodwillSituationsChanged(b, false, null, GlobalTargetInfo.Invalid)` 与反向调用（`:628-639`），让另一侧缓存/Lord 刷新。
- **不要** `SetRelationDirect`（对 goodwill 派系报错返回，`:641-645`）；**不要**指望 `SetRelation` 触发通知（它只换 List，`:431-450`）。
- `GoodwillWith` 叠加 `GoodwillSituationManager.GetMaxGoodwill`（`Faction.cs:514-526`），外部文件存的是 `baseGoodwill`，不是最终 goodwill。
- `SetRelation` 反向 relation 的 `baseGoodwill` 默认 100（`:431-450`），外部列表读回时显式设置双向值。

**多实例派系**

`requiredCountAtGameStart` 循环已支持同 Def 多实例（`FactionGenerator.cs:62-99`），但 `FirstFactionOfDef` 等缓存只取第一个，需 patch。运行时新增用 `NewGeneratedFactionWithRelations` + `Find.FactionManager.Add`（`:125-208`、`:93-105`）；移除需先删 Settlement（`WorldObjectsHolder.cs:195-207`），再 `RemoveAllRelations`（`Faction.cs:659-669`），设 `temporary=true` 走 `QueueForRemoval`（`FactionManager.cs:386-419`）。

---

### 3.5 决策 E：旅行系统（P1–P2）

- **星系内（行星/卫星际）**：复用 Gravship 的 `GenerateGravship → TravelTo → Arrive*`（`GravshipUtility.cs:362,456-571`），其殖民地快照（things/pawns/区域/屋顶）正好承载跨存档迁移（`Gravship.cs:19-43,557-634`）。把落点解析从同一 WorldGrid 的 tile 距离（`:595-636`）换成目标星球存档。
- **星际间**：新增研究 `InterstellarDrive` + 新建筑（XML 继承复用 Core 飞船部件），新 StatDef，新宇宙星图 UI。新增类：`StellarCoordinate`、`UniverseTravelController`、`StellarRouteResolver`、`UniverseMapUI`。
- **DLC 软引用**：不编译期强引用 Odyssey 类型；用字符串 defName + `GetNamedSilentFail` + `ModsConfig.OdysseyActive` 守卫，Harmony 用字符串重载。

---

### 3.6 决策 F：气候与 biome（P1）

- 星球 profile 决定 `World.info.seedString` 与 `PlanetCoverage`，`WorldGenStep_Terrain` 正常生成（`WorldGenStep_Terrain.cs:265-323`）。
- 极端星球通过自定义 `BiomeWorker` 打分实现（1.7 无 `BiomeDef.minTemperature/maxTemperature`，适配在 `BiomeWorker.GetScore`，`BiomeWorker.cs:8`）。
- 一张地图多 biome 用原生 `Tile.Biomes` / MixedBiome（`Tile.cs:56-79`）与 `map.BiomeAt(c)`（`MapGenUtility.cs:634`）。
- 宇宙文件记录 Def 指纹（创建时 biome defName 集合哈希），实现"已生成不改、未生成应用新 biome"。

---

### 3.7 决策 G：海洋与山地可通行/可定居（P2）

**研究项目 defName（用户指定，已冻结）**

| defName | 语义 | 解锁内容 | 补丁点 |
| --- | --- | --- | --- |
| `RBU_SuperiorPassibility` | 高等通行性 | 水 tile 与不可通行山地可穿行 | `TileFinder.IsValidTileForNewSettlement`(`TileFinder.cs:34`)、`WorldPathGrid.CalculatedMovementDifficultyAt`(`:125`) |
| `RBU_ImpassableHabitat` | 不可通行生境 | 可在水地形/山地上建造并定居 | `GenConstruct.CanBuildOnTerrain`(`:207`)、`GenStep_Settlement.cs:38,46` |

依赖顺序：`RBU_SuperiorPassibility` → `RBU_ImpassableHabitat`。行走层不 patch `PathFinder`，解锁后改 `TerrainDef.traversability`/`affordances` 再重算 `PathGrid` 更稳。

---

### 3.8 决策 H：模组兼容（本轮范围）

- **LAO**：暂不兼容（仅 1.6）。只借用其层定义的 XML 模式（见 3.3），不使用 `LAO_` 前缀，避免 defName 冲突。
- **WNA 兼容点 1 —— `WorldComp_WNAGenerate` 的修复效果仅限定于当前活跃 World**（用户指定）：
  - WNA 的 `WorldComp_WNAGenerate`（`Source/WNA/WNAWorldComp/WorldComp_FactionGenerate.cs`）每 173,205 tick 补员/复活定居点；由于 RBU 一个存档只有一个 World 活跃，天然不应影响其他星球。
  - 实现：以字符串方式软引用（`AccessTools.TypeByName("WNA.WorldComp_WNAGenerate")`），patch 其周期生成入口，检查 `GameComponent_UniverseAnchor.Current != null && anchor.ActivePlanetId == 当前星球`；不在活跃星球上下文（如星球切换的中间态、预览读档）时直接跳过，避免修复写进错误的星球文件。
  - WNA 不存在时不加载该 patch（字符串重载 + try/catch）。
- **WNA 兼容点 2 —— `WNA_FactionWNA` 的派系关系变动总是同步为全局派系关系变动**（用户指定）：
  - 在关系捕获/标脏时判断任一侧 `def.defName == "WNA_FactionWNA"`，该条关系**同时**写入当前星球的 `<planetId>.world` 与宇宙文件的全局列表（即使按默认规则它应是局部的）。
  - 这样威灵诺德联合会跨星球行为一致，避免"在 A 星打伤它、到 B 星却恢复中立"的割裂。
  - 不硬引用 WNA 程序集，只比较 defName 字符串。
- **加载顺序**：`loadAfter` Core + 五 DLC（已在 About.xml 配置）与 Harmony；`loadBefore` 任何 patch `TileFinder` / `FactionGenerator` 的模组。
- **biome Def 指纹**：写入宇宙文件，已生成星球不改。

---

### 3.9 决策 I：一致性与崩溃恢复（P0）

两个文件无事务（`SafeSaver.cs:28-77` 只保证单文件原子替换），必须显式处理：

- **宇宙文件带 `revision` 与 `ownerSaveId`**（锚点里的 GUID）；加载时校验 revision，不一致则拒绝或提示合并。
- **写入顺序**：先写外部文件（宇宙/星球），再写原生存档——存档是最后提交的"事务点"。
- **文件独占**：用 `FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)` 防止两个存档同时写同一宇宙。
- **备份**：宇宙文件写入前保留上一版（`.bak`），失败可回滚。P0 实现 `AtomicFile.Write`：写 `.tmp` → 备份旧文件为 `.bak` → 替换 → 异常时从 `.bak` 回滚。
- **多存档共享同一宇宙**：不推荐；每个存档应有独立 universeId，共享宇宙需要显式"复制宇宙"功能。

---

### 3.10 决策 J：好感漂移与任务锁定的处理（v3 调整）

v2 的"周期校验修正漂移"被用户方案取代：

- 绝大多数派系的好感度变动**局限于当前 World 内的局部列表**；离境时正在进行的任务一律中止，当前好感度整体写入当前星球的 `<planetId>.world` 局部列表。
- 进入新 World 时，读取该星球的局部关系列表；若该星球尚未建立局部列表，则回退到宇宙文件的全局关系列表。
- 因此**不再需要周期性修正自然好感漂移**：漂移只发生在当前活跃星球，离境即被封存为"那一刻的真相"；任务锁定在离境时随任务中止而解除。
- 例外：WNA_FactionWNA 按 3.8 兼容点 2 强制写全局。
- 代价：跨星球好感度不连续（符合 Starbound 式"每个星球独立社会关系"的体验）；需要在 UI 上明确标注"本地关系"与"全局关系"。

---

## 四、分期路线（v3）

| 阶段 | 目标 | 关键交付 | 验收标准 |
| --- | --- | --- | --- |
| **P0 地基** | 持久化与关系同步 | 锚点 GameComponent、四层文件读写、ID/种子派生、外部关系对齐、原子写入回滚 | 同种子两次派生逐位一致；锚点随存档往返；外部关系改值后加载生效且 AI 无异常；写入中断可回滚 |
| **P1 核心玩法** | 能玩起来 | 星图 UI、Gravship 跨星球、大气三层（LAO 式）、极端 biome、两阶段研究 | 从 A 星球飞到 B，舰内殖民者/物品不丢；来回切换关系不串；大气层可进入并返回 |
| **P2 深度** | 补齐 Starbound 味道 | 地下三层（或 pocket map 降级）、星际 FTL、开发者工具（派系增删/多实例） | 地下地图可卸载；同 def 多实例不互相覆盖 |
| **P3 稳定** | 上线前 | WNA 双兼容点、Def 指纹、性能基准、长时运行测试 | 全模组加载无红字；长时间运行无内存膨胀 |

**当前执行顺序：先 P0，验证通过后继续 P1。**

---

## 五、风险清单（v3）

| 级别 | 风险 | 缓解 |
| --- | --- | --- |
| **P0** | 纯指针存档不可行 | 接受"完整 .rws + 锚点"，外部文件只存外置数据 |
| **P0** | 关系对齐绕过写 API 导致 AI 缓存不刷新 | 用 `ChangeGoodwill_Debug` + `Notify_GoodwillSituationsChanged`；不用 `SetRelationDirect`/`SetRelation` |
| **P0** | 两文件无事务，崩溃导致不一致 | 先写外部文件再写存档；revision 校验；`.bak` 回滚；文件独占 |
| **P1** | 跨文件派系 ID 不稳定 | 自定义 GUID，不用 `loadID` |
| **P1** | `SetRelation` 反向 goodwill 重置为 100 | 外部列表读回时显式设置双向 `baseGoodwill` |
| **P1** | 地下三层成本 | 先按 LAO 式 PlanetLayer 实现；实测过慢则降级 pocket map + tile mutator |
| **P1** | 同 Def 多实例被 `FirstFactionOfDef` 吞掉 | patch 缓存，建立稳定实例 ID |
| **P2** | 自然好感漂移与任务锁定造成外部/运行时不一致 | 离境即中止任务并封存局部关系；新星球读局部或全局；仅 WNA_FactionWNA 强制全局 |
| **P2** | 1.7 反编译源码与实际 DLL 偏差 | 所有 patch 目标在 1.7.5028 实测 |
| **P3** | Starbound 专有名词/美术 | 只借鉴机制，命名与美术原创 |

---

## 六、工程规范（v3，对齐 WhelingnortherAlliance）

| 项目 | 约定 |
| --- | --- |
| 模组根目录 | `C:\Applications\Steam\steamapps\common\RimWorld\Mods\RimBoundUniverse` |
| 源码目录 | `Source/RimBoundUniverse/`（按功能分子目录，如 `RBUCore/`、`RBUFaction/`、`RBUHarmony/`） |
| 工程文件 | `Source/RimBoundUniverse/RimBoundUniverse.csproj` + `RimBoundUniverse.sln`，`net10.0`，`AssemblyName=RimBoundUniverse` |
| DLL 输出 | `Main/Core/Assemblies/RimBoundUniverse.dll`（csproj `OutputPath=..\..\Main\Core\Assemblies\`） |
| XML 加载 | 根目录 `LoadFolders.xml`，`<v1.7>` 下 `/` + `Main/Core`（DLC 条件 folder 按 WNA 同款写法预留） |
| Defs 目录 | `Main/Core/Defs/`；P0 不新增 Def，P1/P2 按需加入 |
| 版本信息 | `Properties/AssemblyInfo.cs`，`GenerateAssemblyInfo=false` |
| Harmony | Mod 构造函数中 `new Harmony("hrg164hjo.rimbounduniverse").PatchAll(Assembly.GetExecutingAssembly())` |
| 引用 | `Assembly-CSharp.dll`、`UnityStubs.dll`、`Waylith.dll`、Workshop 1.7 `0Harmony.dll`，均 `Private=False` |

---

## 七、当前进度与下一步

- [x] v1 方案评估（六项并行调研）
- [x] v2 持久化与派系架构重写
- [x] v3 文件命名/层实现/研究 defName/WNA 兼容/漂移策略落定
- [x] **P0 编码完成**：`GameComponent_UniverseAnchor`、四层文件读写、MurmurHash3 派生、关系对齐、原子写入回滚、工程骨架与编译验证
- [x] **P0 无游戏环境验证完成**：`RimBoundUniverse.dll` 编译 0 警告 0 错误；四项验证全部通过（见下）
- [x] **P0 游戏内实测通过**：用户确认初步测试未见问题
- [x] **P1 代码完成**：星系目录数据层、世界生成种子/气候注入、跨星球切换控制器、星图 UI、大气三层 Def、两阶段研究 Def + patch、迁移清单。编译 0 警告 0 错误，八份 Def XML 格式校验通过
- [x] **P1 无游戏环境验证完成**：九项验证全部通过（见下 P1 段）
- [x] **P1 游戏内初步冒烟测试**：用户进入游戏测试，暂未发现问题（2026-12-04）
- [x] **P1 大气层 scenario 注册完成**：`RBUHarmony/Patch_PlanetLayers.cs` 在 `WorldGrid.CreateRequiredLayers` 期间临时注入三个 `ScenPart_PlanetLayer`，并补齐三份 `PlanetLayerSettingsDef`；不再依赖 LAO 的自动加层逻辑
- [x] **P1 新星球身份与坐标修复**：`TravelBridge` 携带目标 systemX/systemY/planetIndex，锚点在 `StartedNewGame` 先 adoption 再落盘，避免先生成错误宇宙/星球文件
- [x] **P1 迁移恢复补全**：补回背包物品、伤病与生物年龄，并修复技能 defName 缺失时的空引用
- [x] **v3.2 宇宙创建界面**：新建殖民地先显示 `Page_RBUUniverseSetup`：无宇宙时直接创建（可定制种子与派系，默认所有可加入 FactionDef 各一个实例），有宇宙时可选已有或新建；锚点改为采纳选择、不再静默生成
- [x] **v3.2 创建世界界面**：`Page_RBUCreateWorld` 替换原版 `Page_CreateWorldParams`，仅展示随机星系/星球的目录摘要（降雨、biome 分布、温度、人口、地标、污染），不预生成世界；保留地图大小与起始季节（高级设置）与生成按钮
- [x] **v3.2 命名与尺寸**：星系随机名；星球 `<星系>-<大写罗马数字>`，卫星追加 `-<小写字母>`；星球 profile 派生 map size（200–325）并写入外部文件与生成流程
- [x] **v3.2 入口可视化**：新增 `RBU_Universe` 主标签页（星图 + 大气层切换按钮）；Gravship 选中时增加 `RBU star map` gizmo；Surface→Low 的 zoom-out 链修复，滚轮可穿过三层大气
- [x] **v3.3 Harmony 补丁失败修复**：Player.log 显示 `Patch_MainMenuReset.Postfix` 目标未定义（`OnGUI` 实际声明在 `Verse.Root`，不在 `Root_Entry`），`PatchAll` 因此整体中断；改为在真正声明于 `Root_Entry` 的 `Start` 上重置一次性标记，并将 `RBUMod` 改为逐类补丁、逐类报告失败
- [x] **v3.3 Starbound / OpenStarbound 对比**：基于本机本体解包配置核对命名、星球尺寸、大气与宇宙持久化实现，结论见「Starbound 原生实现对比」
- [x] **v3.4 页面流程修复**：改为 patch `WindowStack.Add` 后摘除刚加入的剧本页，宇宙设置页先显示；确认/选择后点击 `Select scenario` 才重新加入剧本页。解决“两页同时出现、剧本页覆盖设置页”
- [x] **v3.4 空种子与原版派系 UI**：宇宙种子允许为空（原版 `StableStringHash("")` 是合法固定哈希）；派系配置直接调用 `WorldFactionsUIUtility.DoWindowContents`，默认按 `FactionGenerator.ConfigurableFactions` + `startingCountAtWorldCreation` 建实例
- [x] **v3.4 可视化选星 UI**：`Page_RBUCreateWorld` 加入 Starbound 风格恒星—同心轨道—可点击行星视图与右侧信息卡；点击行星即选中，不触发生成
- [x] **v3.4 单一生物群系与地图空洞排查**：确认 Testfaction 的 529,148 个地表 tile 只有 1 个 biome hash，根因是 `|temperatureOffset|>=20` 时 `BiomeFrom` 后处理强制全图单一 biome；改为按目录权重做 climate-valid 的确定性偏置。地表半径仍为 100、细分仍为 10，大气层 103/107.5/112 不影响地表 tile 数；存档实测水域 41.3%、不可通行 1.5%，属于 RimWorld 海洋/地形，不是体积导致的缺面。覆盖率上限收紧到 0.85，避免接近全壳的边缘参数
- [x] **v3.5 宇宙目录迁移**：`Universes` → `RBU_Universes`，`UniversePaths.MigrateLegacyUniverses()` 在游戏启动时把旧目录中的宇宙**复制**到新目录，旧目录保留为备份、绝不删除；`-savedatafolder` 仍受支持
- [x] **v3.5 星球尺寸改造**：覆盖率固定 1f（原版 Create World 本身支持 100%，见 `Page_CreateWorldParams.PlanetCoverages`）；真实尺寸由 `PlanetLayerSettings.radius` + `subdivisions` 承担，四档 Small/Medium/Large/Huge = 半径 80/95/110/125、细分 8/9/10/10（满覆盖约 6.6 万/19.7 万/59 万瓦片）。大气层半径按新地表半径的 1.03/1.075/1.12 倍同步
- [x] **v3.5 地形多样化**：覆盖率 1f 让原版跳过 `ConvertToIsland`，恢复 Perlin 大陆/海洋交错；再按星球种子注入海平面偏移（-650…+300 m）与低频区域起伏（120…400 m），并保留温和的 biome 偏置
- [x] **v3.5 派系上限**：确认 12 上限只存在于 `WorldFactionsUIUtility.DoWindowContents` 内的本地函数 `CanAddFaction`（UI 硬编码），`FactionGenerator` / `WorldGenerator` 无数量限制；用窄 IL transpiler 把该上限提升到 32，每种 `FactionDef` 的 `maxConfigurableAtWorldCreation` 仍生效
- [x] **v3.6 原版尺寸基准确认**：RimWorld 1.7 `Data/Core/Defs/Misc/WorldLayerSettingsDefs/PlanetLayerSettings.xml` 的 `Surface` 为 `radius=100 / subdivisions=10`（满覆盖约 590,490 瓦片，细分公式为 `10 × 3^subdivisions`）；Odyssey 的 `Orbit` 为 `radius=130 / subdivisions=5`
- [x] **v3.6 尺寸设置**：新增 `PlanetSizeRules` 纯数据层与 `RBUSettings`（Options → Mod Settings → RimBound Universe）。可选 Random（仅从勾选档位中确定性挑选）、Small/Medium/Large/Huge 固定档，以及 Vanilla 100/10 档；界面直接显示原版基准与每档瓦片数
- [x] **v3.6 设置作用域**：半径/细分写入 `<planetId>.world`，读取时不重算；已有星球、当前存档与星图显示均保留存储值，只有新编目的星球才应用新设置；旧档升级走固定 `Legacy()` 派生，与设置无关
- [x] **v3.7 尺寸档位与概率**：四档半径改为 Small 60 / Medium 80 / Large 100 / Huge 120（细分仍 8/9/10/10）；出现权重改为 9:9:5:1，Random 与 Legacy 派生均使用同一固定权重表；大气层按地表半径 1.03/1.075/1.12 倍、轨道层按 1.3 倍同步缩放
- [x] **v3.7 派系上限兼容方案**：放弃 v3.5 的"重写所有 12 常量"IL transpiler，改为只给 `WorldFactionsUIUtility` 生成的 `CanAddFaction` 本地函数挂一个 `Priority.Last` postfix；原版拒绝时，只要该 `FactionDef` 的 `maxConfigurableAtWorldCreation` 仍有余量就重新接受。不依赖具体上限实现方式，因此不会与其他解除上限的模组互相改写常量
- [x] **v3.7 永久敌对派系**：确认 RBU 宇宙设置页自己加了原版没有的 `!CanEverBeNonHostile` 过滤，导致 `Mechanoid`（label 为 mechanoid hive，即玩家所称 Mechhive）、`Pirate`、`TribeCannibal`、`Empire` 等永久敌对派系默认不被包含；已改为与 `Page_CreateWorldParams.ResetFactionCounts` 完全一致（按 `startingCountAtWorldCreation`，不再按 `displayInFactionSelection` 或敌对性过滤）
- [x] **v3.8 可进入卫星**：三档卫星尺寸 40/50/60、权重 3:4:3，Small 恒真空；独立 `.moon` 文件、锚点/星图/旅行入口、真空 biome 与单层卫星大气/真空壳已实现，离线检查 30/30 PASS
- [x] **v3.9 恒星与世界类型 Def**：6 恒星 + 9 世界类型、确定性选择、气候/污染注入、派系规则、动态 layer 链、Dark 光照、星图贴图回退、检视面板名称与 world class 修复已实现
- [x] **v3.9 地图生成时序修复**：`MapGenerator.GenerateMap` 早于锚点初始化，永久 GameCondition 改用一次性类型快照；旧卫星缺 WorldTypeDef 时回退单层壳链
- [x] **v3.9 构建与离线验证**：主工程 0 警告 0 错误；p0-verify 37/37 PASS；reflect-check 6/6 PASS；13 个 Def XML 全部可解析
- [ ] P1 完整游戏内实测：见下方「P1 实测清单」（需在 v3.9 修改后重跑）

**P0 验证结果**（验证工程：`output/universe_mod_20261203/p0-verify/`，可重复运行 `dotnet run -c Release`）：

| 检查项 | 结果 | 说明 |
| --- | --- | --- |
| 种子派生确定性 | PASS | 同一 `(universeId, x=-2147483647, y=2147483647)` 两次派生得到同一 `systemId` / `planetSeed` / `moonSeed`；不同字符串哈希不同 |
| 四层文件往返 | PASS | `<universeId>.universe` / `<systemId>.system` / `<planetId>.world` 写入后重新读取，revision、行星清单、visited、关系列表、seedString 全部一致 |
| 原子写入回滚 | PASS | 写入 v1→v2 生成 `.bak`，`RestoreFromBackup` 后内容恢复为 v1 |
| 关系记录 XML | PASS | `RelationRecord` 序列化/反序列化后字段与相等性一致 |

注：`File.Replace` 在部分受保护目录会被拒绝，实现中优先尝试 `File.Replace`，失败时回退 `File.Copy(overwrite)`；`.bak` 仍保证可回滚。逐 tile 的世界生成一致性属于 P1 验收范围。

P0 游戏内实测通过后，才进入 P1；不在 P0 阶段引入玩法系统。

### P1/P2 验证结果（同一验证工程，现含三十七项）

| 检查项 | 结果 | 说明 |
| --- | --- | --- |
| 种子派生确定性 | PASS | 见上（P0 项保留） |
| 四层文件往返 / 原子回滚 / 关系记录 | PASS | 见上（P0 项保留） |
| 星系目录确定性 | PASS | int32 边界坐标 `(-2147483647, 2147483647)` 两次派生的 systemId、biome、温度、class、卫星数、覆盖率逐字段一致；行星数在 1–7 |
| 极端 biome 分布 | PASS | 320 个派生星球中 71 个为极端气候（offset ≥ 20），覆盖率均为 1f、半径 70–130、细分 8–10、卫星数 0–2，无越界 |
| 迁移清单往返 | PASS | pawn（姓名/技能/特质/伤病/背包）与地面物品经 XML 序列化后字段完整还原 |
| 行星 profile 坐标往返 | PASS | int32 边界坐标 `(int.MinValue+1, int.MaxValue)` 与 index=4 写入 `PlanetProfile` XML 后逐字段还原 |
| 大气层 settings Def | PASS | 三份 `RBU_*AtmosphereSettings` XML 可解析且 `settings` 节点齐全 |
| 命名规则 | PASS | 星系名稳定；I / IV / IX / MCMLXXXVII 罗马数字与 `-IV-c` 卫星命名正确 |
| 行星摘要字段 | PASS | 降雨/人口/地标在 0–6、污染 0–1、地图尺寸∈{200..325}，biome 分布与名称 XML 往返一致 |
| 宇宙创建往返 | PASS | 自定义 seedText、派系 defName 列表写入 `.universe` 后可读回，且 `ListUniverses()` 可发现 |
| 新 UI 接线 | PASS | `RBU_Universe` MainButtonDef 指向 `MainTabWindow_RBUUniverse`，编译 DLL 存在 |
| 一次性标记重置 | PASS | 宇宙选择完成与 `Consume()` 后 `SetupPageShown` / `Completed` 均归零，下一次新建殖民地可再次显示设置页 |
| 空宇宙种子 | PASS | 空字符串可创建并往返 `.universe`，`SeedText` 保持为空、`Seed` 为固定哈希 |
| Biome 偏置 | PASS | 目录权重 65% 派生出 0.40 偏置；`Reset()` 后归零，不再存在全图强制单一 biome |
| 可视化选星接线 | PASS | 源码含 `WindowStack.Add` 门控与原版派系 UI 调用，编译 DLL 含 `RBUStarSystemView` |
| v3.5 目录迁移 | PASS | 在隔离的 SaveData 根目录创建旧 `Universes/<id>/<id>.universe`，迁移后新 `RBU_Universes` 中存在同文件且旧文件仍保留 |
| v3.5 满覆盖与尺寸档 | PASS（v3.7 口径） | 384 个派生星球覆盖率全部为 1f；当前四档半径已改为 60/80/100/120、细分 8/9/10/10，海平面/区域起伏在派生范围内 |
| v3.5 尺寸 XML 与旧档升级 | PASS | 半径/细分/尺寸名/海平面/区域起伏/噪声种子 XML 往返一致；旧 `planetCoverage=0.6` 的星球档在读取时升级为 1f 与新尺寸 |
| v3.5 派系上限配置 | PASS（v3.7 实现） | 已改为针对 `CanAddFaction` 本地函数的 `Priority.Last` postfix，不再使用 `MaxBasicFactions = 32` IL transpiler；见下方 v3.7 行 |
| v3.6 设置作用域 | PASS | 固定 Small 编目后改为 Vanilla：旧档仍为 Small (r=60)，新编目星球为 Vanilla (r=100)；仅 Huge 开启的 Random 模式全部得到 r=120；legacy 升级与当前设置无关 |
| v3.6 原版基准与校验 | PASS | 常量 100/10 与 130/5 一致，瓦片公式 6.6/19.7/59 万正确；非法模式与全不选档位安全回退到 Random + Medium |
| v3.7 尺寸与权重 | PASS | 6000 个确定性样本得到 2224/2260/1284/232，符合 9:9:5:1 且 Huge 最稀有；四档半径恰为 60/80/100/120 |
| v3.7 派系上限兼容 | PASS | `Patch_FactionLimit.cs` 改用 `Priority.Last` postfix 与 `AcceptanceReport.WasAccepted`，不再包含 `MaxBasicFactions`/`ReplaceFactionLimit` 全局常量重写 |
| v3.7 默认派系一致性 | PASS | `Page_RBUUniverseSetup.cs` 仅按 `startingCountAtWorldCreation <= 0` 跳过，不再含 `CanEverBeNonHostile` 或 `displayInFactionSelection` 过滤 |
| v3.8 卫星档位与权重 | PASS | 6000 样本得到 1774/2399/1827，符合 3:4:3；半径 40/50/60、细分 7/8/9 |
| v3.8 卫星宜居率 | PASS | Small 0/1282 宜居；Medium 32.3%；Large 70.0%，符合 0/34%/67% 设计 |
| v3.8 卫星文件往返 | PASS | 独立 `.moon` 文件保留半径/细分/尺寸名/宜居/biome/DisplayName 与访问状态 |
| v3.8 单层卫星壳与真空 biome | PASS | `RBU_MoonAtmosphere/RBU_MoonVacuum` Def、`RBU_RockyMoonZone/RBU_SandyMoonZone` 真空 biome 与动态 layer 链均在位 |
| v3.9 类型目录与固定概率 | PASS | 6 恒星 + 9 世界类型均可解析；Dark 的 glow=0、Radioactive 污染=0.95；3000 样本覆盖全部 6 种恒星；`fixedWorldTypeChance=0` 时返回程序化/undefined |
| v3.9 类型派生与持久化 | PASS | 480 个行星/卫星派生均带有效 star/world 类型、气候/污染越界为零、biome 属于世界类型白名单，XML 往返保留类型字段 |
| v3.9 科技等级与派系规则 | PASS | null→Archotech、Undefined→Animal、默认 Animal；forced 优先、disallowed 拒绝、剧情强制豁免源码齐备 |
| v3.9 类型 Def XML 与 GameCondition | PASS | 13 个 Def XML 全部可解析；6 恒星/9 世界类型；`IsNull="True"` 标准写法；`RBU_DarkStar` 指向 `GameCondition_RBUDark` |
| v3.9 地图生成快照 | PASS | `Begin()` 后 `Reset()` 仍保留 star/world 快照与一次性 pending，供 `MapGenerator.GenerateMap` 注入永久条件；消费后 pending 归零 |
| v3.9 旧卫星 layer 回退 | PASS | 无 WorldTypeDef 的真空卫星得到 `Surface>RBU_VacuumShell>Orbit`，宜居卫星得到 `Surface>RBU_MoonAtmosphere>Orbit` |
| v3.9 UI 与补丁接线 | PASS | 检视面板名称/world class、星图贴图回退与尺寸映射、创建页 star/pollution 显示、条件注入快照与动态 layer 链接线齐全 |

**P1 代码结构**（均在 `RimBoundUniverse`）：

| 目录 | 内容 |
| --- | --- |
| `RBUCore/StellarCatalog.cs` | `PlanetProfile`、`StellarCatalog.DerivePlanet`：种子驱动的行星参数纯函数（无游戏运行时依赖）；`legacySize` 参数供旧档升级使用 |
| `RBUCore/PlanetSizeRules.cs` | v3.6 纯数据尺寸规则：四档 + Vanilla 基准、Random/固定策略、启用档位与 `Legacy()` 固定派生；v3.7 半径 60/80/100/120、权重 9:9:5:1 |
| `RBUCore/RBUSettings.cs` | v3.6 ModSettings：尺寸模式与档位勾选，加载与 UI 变更后推入 `PlanetSizeRules` |
| `RBUCore/RBUWorldGenContext.cs` | 世界生成期 static 桥，携带目标星球 profile（含半径/细分/海平面/区域起伏、star/world 类型、气候/污染、layer 链）；生成后清除活动字段，但保留一次性类型快照供地图生成期注入永久条件 |
| `RBUCore/RBUTypeDefData.cs` / `RBUTypeCatalog.cs` | Verse-free 的 Def 镜像与确定性目录：恒星/世界类型权重选择、`fixedWorldTypeChance`、biome 白名单、科技等级回退 |
| `RBUDefs/RBUTypeDefs.cs` | `RBU_StarTypeDef` / `RBU_WorldTypeDef` / `RBU_LightExtension` 与 `RBUTypeCatalogBridge`，把 XML Def 载入纯数据目录 |
| `RBUDefs/GameCondition_RBUDark.cs` | `GameCondition_RBUDark` + `RBUDarkness`：Dark 恒星自然光 0%、biome/landmark 豁免与光照倍率查询 |
| `RBUHarmony/RBUWorldConditionInjector.cs` | 在 `MapGenerator.GenerateMap` 期间把 star/world 的永久 GameCondition 临时并入 `Scenario.AllParts`，结束后移除；使用一次性类型快照 |
| `RBUHarmony/RBUFactionRules.cs` | 派系科技门槛、disallowed/forced 冲突日志、剧情强制派系豁免 |
| `RBUHarmony/Patch_InspectPlanet.cs` | `WITab_Planet` 绘制期替换 RBU 名称/种子并追加 `World class` |
| `Main/Core/Defs/TypeDefs/RBU_StarTypes.xml 与 RBU_WorldTypes.xml` | 6 恒星 + 9 世界类型 Def 数据，含 allowedWorldTypes、biome、派系、layer 与光照字段 |
| `Main/Core/Defs/GameConditionDefs/RBU_GameConditions.xml` | `RBU_DarkStar` 永久 GameCondition Def |
| `RBUCore/UniversePaths.cs` | v3.5 目录改为 `RBU_Universes`，`MigrateLegacyUniverses()` 非破坏性复制旧库 |
| `RBUTravel/MigrationManifest.cs` | 迁移清单 POCO（pawn/thing/skill/trait/hediff），跨存档只带 defName 与数值 |
| `RBUTravel/TravelBridge.cs` | 跨场景 static 桥 + 磁盘 marker（崩溃恢复） |
| `RBUTravel/UniverseTravelController.cs` | 捕获清单、飞往已有存档（可靠）、飞往新星球（实验性）、到达恢复 |
| `RBUTravel/UniverseMapWindow.cs` | 星图 UI：坐标输入、行星 profile 预览、旅行触发、已访问列表 |
| `RBUHarmony/Patch_WorldGeneration.cs` | GenerateWorld prefix 注入 seedString 并强制 coverage=1f；`PlanetLayer.InitializeLayer` prefix 按尺寸档设置地表半径/细分，并把大气层（1.03/1.075/1.12 倍）与 Orbit（1.3 倍）半径随地表同步；温度偏移；`SetupElevationNoise` postfix 注入海平面/低频起伏；biome 按目录权重做 climate-valid 确定性偏置 |
| `RBUHarmony/Patch_FactionLimit.cs` | v3.7 对生成的 `CanAddFaction` 本地函数挂 `Priority.Last` postfix，撤销仅由"总数上限"造成的拒绝，保留每种 `FactionDef` 的 `maxConfigurableAtWorldCreation`；找不到本地函数时才用紧贴 `TotalFactionsAllowed` 的窄 fallback transpiler |
| `RBUHarmony/Patch_TerrainUnlocking.cs` | 两阶段研究门控的通行/定居 patch |
| `RBUHarmony/Patch_PlanetLayers.cs` | 在 `CreateRequiredLayers` 期间按 `requiredPlanetLayers` 临时注入 `ScenPart_PlanetLayer` 与 Surface/Orbit 连接，结束后还原 scenario；v3.9 支持单一大气/真空壳与旧卫星回退链 |
| `RBUUI/Page_RBUUniverseSetup.cs` | 新殖民地前置的宇宙创建/选择界面：种子可空、复用原版 `WorldFactionsUIUtility` 派系选择、已有宇宙列表；v3.7 默认派系列表与原版完全一致，保留永久敌对/隐藏派系 |
| `RBUUI/Page_RBUCreateWorld.cs` | Starbound 风格可视化选星页：恒星/同心轨道/可点击行星、右侧信息卡、只读目录摘要、保留高级设置与生成；v3.6 对已编目星球沿用存储尺寸 |
| `RBUUI/RBUStarSystemView.cs` | 2D 星系视图绘制：轨道、行星/卫星图标、确定性位置、点击命中与选中高亮；v3.9 支持 Def 贴图，缺失时回退程序化圆点，图标半径按 Small/Medium/Large/Huge 对齐 |
| `RBUUI/MainTabWindow_RBUUniverse.cs` | 主标签页：星图入口 + 三层大气显式切换按钮 |
| `RBUCore/RBUNames.cs` | 星系随机名、罗马数字行星名、卫星小写字母后缀 |
| `RBUHarmony/Patch_UniverseSetupFlow.cs` | patch `WindowStack.Add`：拦截新加入的 `Page_SelectScenario`，先显示宇宙设置页；确认后由设置页重新加入剧本页；一次性标记由 `RBUUniverseSetupState` 持有，返回主菜单（`Root_Entry.Start`）时重置 |
| `RBUMod.cs` | v3.3 逐类补丁 `PatchAllSafely`：单个补丁目标无效只记录该类的失败，不再让整个 `PatchAll` 中断；v3.6 提供 Options → Mod Settings 中的尺寸设置页 |
| `RBUHarmony/Patch_CreateWorldPage.cs` | 在 `Scenario.GetFirstConfigPage` 后用 RBU 创建世界页替换原版页 |
| `RBUHarmony/Patch_GravshipGizmo.cs` | 选中玩家 Gravship 时追加 `RBU star map` gizmo |
| `Main/Core/Defs/MainButtonDefs/RBU_MainButton.xml` | `RBU_Universe` 主标签按钮定义 |
| `Main/Core/Defs/PlanetLayerSettingsDefs/RBU_PlanetLayerSettings.xml` | 三层大气的球面半径/细分/相机参数（103 / 107.5 / 112） |
| `RBUMapGen/` | `GenStep_RBUAtmosphere`、`MapParent_RBUAtmosphere` |

**P1 游戏内实测清单**（开发者菜单 `RBU/*`）：

1. `P1: Verify atmosphere defs` — 三层 PlanetLayer、两项研究、RBU_Air 地形、RBU_Atmosphere 地图生成器全部加载，无 ConfigError。
2. `P1: Verify star catalog determinism` — 同一坐标两次派生 profile 一致。
3. `P0: Verify anchor and external round-trip` — 锚点仍随存档往返（P1 改动未破坏）。
4. **飞往已有存档星球**：先在当前星球建好 `RBU_<planetId>` 存档，再从星图选该坐标 → `P1: Dump migration manifest` 确认 pawn/物品数量 → 落达后确认殖民者与物品未丢、派系好感为该星球局部值。
5. **来回切换关系不串**：A→B→A，确认各星球局部关系独立。
6. **大气层可进入并返回**：打开 `universe` 主标签页 → `Switch to RBU_*Atmosphere`；或世界地图滚轮缩小，确认 Surface→Low→Mid→High→Orbit 链生效；可进入 `RBU_Atmosphere` 地图并返回，且场景/存档往返后层不丢失。
7. **飞往新星球（实验性）**：`universe` 主标签页 → `Open star map / travel`，或选中 Gravship 后点 `RBU star map` gizmo；选未建档坐标，观察 marker 阶段 `source-saved-before-generate → world-generated → destination-saved`，确认新存档生成且身份为宇宙X的对应星球。
8. **宇宙创建流程**：新建殖民地 → 宇宙设置界面；无宇宙时创建（改种子/派系），有宇宙时选择已有；进入游戏后 `P0: Verify anchor and external round-trip` 确认锚点指向所选宇宙。
9. **创建世界流程**：宇宙页确认后点击 `Select scenario` 才进入剧本页；选择剧本后在 Create World 页通过可视化星图点击行星，确认右侧信息卡/摘要同步且没有预生成世界；高级设置可改地图大小/起始季节；点击 Generate 后确认 `P1: Verify planet summary` / `P1: Verify naming rules` 通过。
10. **biome 与地形多样性复核**：生成一颗新的极端气候星球（|offset| ≥ 20），确认地表不再只有单一 biome 且陆地/海洋交错（不应只有一整片大陆）；若仍出现非海洋缺口，保存截图与 seed 供下一步定位。
11. **星球尺寸复核**：在 Options → Mod Settings → RimBound Universe 中切换尺寸模式（含 Vanilla 100/10 档），确认设置页显示原版基准、每档瓦片数与 9:9:5:1 权重；连续查看**新编目**的不同星系 profile，确认图标大小/半径/细分随设置变化且 `coverage` 恒为 100%，随机分布中 Huge 明显更少。再回到一个**已编目**星球，确认其尺寸仍是设置变更前的存储值，进入大星球时留意世界生成耗时与大气层/轨道层是否正常。
12. **宇宙目录复核**：确认新宇宙写入 `RBU_Universes`，旧 `Universes` 中的测试宇宙在游戏启动后自动出现在新目录且旧目录仍在（备份）；派系 UI 在添加超过 12 个基本派系时不再被拒绝。
13. **派系默认列表复核**：新建宇宙时确认机械巢群（`Mechanoid` / "mechanoid hive"）、`Pirate`、`TribeCannibal` 等永久敌对派系已出现在派系选择中；删除后用 Reset factions 可恢复。若同时安装其他解除派系上限的模组，确认双方仍能共存、游戏不出现 Harmony 异常。
14. **v3.9 六种恒星复核**：连续随机星系直到看到 Gentle/Temperate/Radioactive/Frozen/Fiery/Dark；创建世界页顶部应显示对应 `star=` 标签，恒星颜色与星图圆点颜色不同；Radioactive 世界的污染摘要应接近 95%，Frozen/Fiery 的温度档分别偏低/偏高。
15. **Dark 光照复核**：进入 Dark 恒星下的普通 biome，确认室外自然光恒为 0%（太阳能板不发电、夜间/白天无差别）；给目标 biome 或地标加 `RBU_LightExtension.allowNaturalLightInDark=true` 后重建地图，确认该地图自然光恢复。
16. **派系定居规则复核**：在 `RBU_World_Barren`（`minTechLevelHabitat IsNull`，即 Archotech）与 `RBU_World_Radioactive`（Spacer）上生成世界，确认低科技派系不再生成定居点；给某个 Def 同时配置 `forcedFaction`/`disallowedFaction` 时，Player.log 应出现冲突 Error 且强制派系仍生成；剧情强制派系不应被禁用。
17. **`requiredPlanetLayers` 复核**：分别生成普通行星（`RBU_Atmosphere`）、Barren/真空世界（`RBU_VacuumShell`）、宜居卫星与真空卫星，确认 Surface → 单层壳 → Orbit 的滚轮链可用、壳层可进入并返回；把世界类型的 `<requiredPlanetLayers>` 清空应只保留 Surface。
18. **检视面板与星图图标复核**：选中一颗新生成的星球，打开世界地图的“星球”tab，确认标题显示 RBU `DisplayName`、种子显示 RBU `SeedString`、描述末尾有 `World class: <label>`；随机/未定义类型显示 `undefined class`。给 Def 配一张贴图与一张不存在的贴图路径，确认前者生效、后者只警告一次并回退程序化圆点，图标大小随 Small/Medium/Large/Huge 变化。

**P1/P2 已知限制（进入下一阶段前需决策）**：

- **大气层场景连接待实测**：scenario 注册与 Surface→Low→Mid→High→Orbit 的 zoom 链已在代码中完成，并有主标签页显式切换按钮；滚轮链与实际层绘制是否按预期仍需游戏内确认。若层绘制/生成开销过高，再按 v3 决策降级为 pocket map。
- **Gravship 跨星球路径未复用原生快照**：`RBU star map` gizmo 与星图入口已可见，但迁移仍走通用清单而非 Gravship 原生快照；基因/社会关系/屋顶/区域详情未完整迁移。P2 可改为软引用 Gravship 快照。
- **派系多实例细节待实测**：`UniverseDocument.FactionDefNames` 已保存；v3.4 后直接由原版 `WorldFactionsUIUtility` 管理实例数，`Page_RBUCreateWorld` 把 defName 列表转成 `List<FactionDef>` 传入 `GenerateWorld`；同 def 多实例的社会关系缓存仍需游戏内确认。
- **飞往新星球为实验性**：走 `QueueLongEvent(levelToLoad="Play")` + 自建 `Game/GameInitData` + `GenerateWorld`，时序复杂；已修复身份/坐标先于落盘的问题，但完整流程仍需实测。可靠路径是先为每颗星球建档再用 `LoadGame`。
- **迁移为简化模型**：pawn 的 skill/trait/hediff/背包/生物年龄用 defName 与数值重建；基因、社会关系、装备/屋顶/区域详情未完整迁移；Gravship 原生快照（things/pawns/roofs/areas）未直接复用，当前用通用地图抓取。P2 可改为软引用 Gravship 快照。
- **v3.3 补丁修复需游戏内复核**：v3.2 的 Player.log 曾因 `Patch_MainMenuReset` 目标无效而丢失全部补丁；修复后应确认日志出现 `Harmony patch classes: N applied, 0 failed` 且不再有 `[RBU] Harmony patching failed`。若个别类失败，日志会逐类指出类名，便于定位。
- **v3.4 页面与地图修复需重开存档复核**：已有 Testfaction 已用旧的单一 biome 和 0.792 覆盖率生成，v3.4 只影响新生成的星球；要验证 biome 多样性需另建星球。Testfaction 的 41.3% 水域属于 RimWorld 海洋地形，不是渲染空洞；若用户仍观察到非海洋缺口，需要提供截图继续定位。
- **v3.4 可视化选星为目录视图**：当前显示当前星系内的行星与卫星，未实现 Starbound 的跨星系无限平移/缩放宇宙图；行星位置与颜色来自确定性目录哈希，不加载完整世界。
- **v3.5 派系上限提升的副作用**：原版 12 上限仅在 `WorldFactionsUIUtility.CanAddFaction` 中硬编码（另有未使用的 `MaxVisibleFactions=12/11` 常量），`FactionGenerator.InitializeFactions` 与 `WorldGenerator.GenerateWorld` 均按传入列表生成，没有第二道限制。提升到 32 后仍需留意：① 世界人口固定时更多派系会稀释每派系的定居点，可能出现无定居点派系；② 好感/关系为 O(n²)，Ideology 启用时每个派系额外创建 ideo；③ 部分第三方模组可能假设"最多 12 个"，需实测兼容性；④ 每种 `FactionDef` 的 `maxConfigurableAtWorldCreation` 仍生效，因此并非任意单一种族都能堆到 32。
- **v3.5 满覆盖与尺寸的性能边界**：覆盖率 1f 会生成完整球面（原版支持 `PlanetCoverages={0.3,0.5,1f}`），细分 8/9/10 约 6.6/19.7/59 万瓦片；Huge 档只放大半径、不提升到细分 11，以避免约 177 万瓦片的生成开销。大气层半径随地表半径缩放，但其 `extraCameraAltitude` 仍按原版半径 100 调校，极端尺寸下相机手感需游戏内复核。
- **v3.5 目录迁移不删除旧文件**：迁移采用复制而非移动，旧 `Universes` 保留为备份，因此磁盘上会短暂存在两份数据；如确认无需回退，可自行删除旧目录。已有 Testfaction 的已生成世界不会因目录/尺寸改动而改变，需新建星球验证。
- **v3.6 尺寸设置的作用边界**：设置只在星球**首次编目**（`.world` 文件不存在）时生效；已编目星球、已生成存档与星图显示都沿用存储值，因此若希望改变某颗已访问星球的尺寸，只能新建宇宙/星球。Vanilla 档只把半径/细分还原为 100/10，覆盖率在 RBU 中仍恒为 1f（原版也允许 100% 覆盖率）。
- **v3.6 细分数与性能**：设置界面显示的瓦片数为满覆盖理论值 `10 × 3^subdivisions`；Small 约 6.6 万、Medium 约 19.7 万、Large/Vanilla 约 59 万、Huge 同为 59 万但半径更大（单瓦片面积更大）。Huge 不会提升到细分 11（约 177 万瓦片），避免生成开销失控。
- **v3.7 尺寸与层半径**：半径 60/80/100/120 时，大气层分别为 61.8/64.5/67.2；82.4/86/90；103/107.5/112；123.6/129/134.4，轨道层分别为 78/104/130/156。XML 中的 103/107.5/112 只是 Vanilla 地表下的回退值，实际生成时由 `Patch_PlanetSize` 按当前地表半径重算。`extraCameraAltitude` 仍按原版半径 100 调校，极端尺寸下相机手感需游戏内确认。
- **v3.7 派系上限的兼容边界**：反射确认 1.7 中 `CanAddFaction` 编译为显示类 `<>c__DisplayClass8_0` 上的**实例方法** `<DoWindowContents>g__CanAddFaction|1`（唯一参数 `FactionDef f`，派系列表是捕获字段 `factions`），补丁会遍历 `WorldFactionsUIUtility` 的嵌套类型匹配该方法，而不是只找宿主静态方法。postfix 只撤销"总数上限"造成的拒绝；若另一个模组通过 prefix 完全阻断添加，或通过 postfix 在 RBU 之后再次拒绝，仍可能生效。每种 `FactionDef` 的 `maxConfigurableAtWorldCreation` 依然生效，因此单一种族不能无限堆叠。总数无上限后，世界人口固定会使派系定居点更稀疏，关系表为 O(n²)，Ideology 下每派系额外生成一个 ideo；若某个第三方模组假设"最多 12 个"，需实测兼容。
- **v3.7 永久敌对派系的代价**：把 `Mechanoid`、`Pirate`、`TribeCannibal` 等纳入默认列表后，它们会真实生成在世界里并全程敌对；隐藏派系（`Entities`、`HoraxCult`、`Salvagers` 等）与原版一致仍进入派系列表但不在 UI 中显示行。若只想恢复部分派系，可在宇宙设置页用 Delete 移除后继续。
- **v3.9 类型 Def 的生效边界**：`fixedWorldTypeChance=1` 时所有新编目世界都来自 `allowedWorldTypes`，旧 `.world/.moon` 文件不会重新派生类型，因此不会因 Def 改动而改已有存档；若想让旧档使用新类型，只能新建宇宙/星球。本轮默认 XML 未设置 `gameConditionDefs`（Dark 自动注入 `RBU_DarkStar`），也未给任何 biome/landmark 加豁免标记，需自行按玩法配置。
- **v3.9 Dark 光照依赖地图期条件注入**：由于 `MapGenerator.GenerateMap` 早于 `GameComponent.StartedNewGame`，永久条件用一次性快照注入；若异常中途放弃地图生成，快照会被下一次 RBU 世界生成覆盖。Biome/landmark 豁免是静态 Def 标记，运行时动态切换不会自动刷新已有地图光照条件。
- **v3.9 星图贴图**：当前只读取 Def 的 `iconPath` 并做一次性缺失警告，没有做图集打包或异步加载；自定义贴图需放在模组 `Textures/` 下且路径与 `ContentFinder<Texture2D>` 一致。尺寸档映射为固定像素半径，不随 UI 缩放变化。

---

## 五、Starbound 原生实现对比（v3.7）

本机参考：`C:\Applications\Steam\steamapps\common\Starbound`（本体，`assets/packed.pak` 约 861 MB、`doc/lua/*.md`）、`C:\Applications\OpenStarbound`（社区改版，本体 + `assets/opensb.pak` 约 11 MB、`win/asset_unpacker.exe`）。两者安装目录内**没有 C++ 源码**，因此以下结论来自解包后的配置/脚本与官方 Lua API 文档，而非反编译原生代码。

| 主题 | Starbound 本体 | OpenStarbound 差异 | RBU v3.7 现状与差距 |
| --- | --- | --- | --- |
| 星系命名 | `celestial/names.config` 是按权重排列的真实天文名表（`Persei`、`Achernar` 等），按坐标稳定生成 | `opensb.pak` 无命名相关 patch | `RBUNames` 用确定性合成词（head/tail/suffix，如 `Wyneth Major`）；稳定性等价，但缺少天文名表质感，P2 可把权重表做成 Def 可选接入 |
| 行星/卫星命名 | 引擎 API `celestial.planetName(coordinate)` 返回名称（Lua 文档 `doc/lua/celestial.md`），UI 直接显示；精确拼接格式在本地安装中不可见 | 不改命名 | 按用户指定规则显式实现 `<星系>-<大写罗马数字>-<卫星小写字母>`，行为可离线验证；与 Starbound 术语体系一致 |
| 恒星与世界类型 | `celestial.config` 的 `systemTypes` 选择恒星/星系类型，`orbitRegions` 按恒星类型分配 terrestrial/barren/gas giant 等行星类型 | 不改生成配置 | v3.9 用 `RBU_StarTypeDef.allowedWorldTypes` + `fixedWorldTypeChance` 实现同样的“恒星约束世界类型”；六种恒星（Gentle/Temperate/Radioactive/Frozen/Fiery/Dark）对应 Starbound 式语义，气候/污染/光照都通过原版世界生成参数生效 |
| 星球尺寸 | `celestial.config` 的 `planetaryTypes/satelliteTypes.variationParameters` 离散选择 `small/medium/large`；`terrestrial_worlds.config` 将三档映射为宽度 3000/4000/6000 及各自的 `space/atmosphere/surface/subsurface/underground1-3/core` 高度与地牢数 | 不改世界尺寸 | v3.7 提供四档 Small/Medium/Large/Huge（地表半径 60/80/100/120 + 细分 8/9/10/10）、Vanilla 100/10 档与 Random 勾选策略，出现权重 9:9:5:1，覆盖率恒为 1f；大气层 1.03/1.075/1.12 倍与轨道层 1.3 倍随地表缩放，星图图标大小随半径变化，设置只影响新编目星球。已接近 Starbound 的"离散尺寸档 + 权重"思路；纵向分层仅三层大气（无地牢密度差异），仍属部分等价 |
| 大气层 | 每个 terrestrial 世界配置里都有独立 `atmosphere` 层，高度随尺寸档变化 | 仅 `sky.config.patch` 调整恒星视觉 | 三层 `PlanetLayer` + 一张 `RBU_Atmosphere` 地图；缺少按 biome/尺寸的大气成分差异 |
| 宇宙持久化 | `storage/universe/` 下 `universe.dat` + `universe.chunks` + `<x>_<y>_<z>.system` / `..._<n>.world`，按坐标惰性生成 | `universe_server.config.patch` 只加脚本与 GC 参数 | 四层 XML（`.universe/.system/.world/.planet`）按哈希 ID 建档、带 revision 与 `.bak` 回滚；结构类似但预建目录、非惰性生成 |
| 星际旅行 | `celestial.flyShip(system, {"coordinate", {location, planet, satellite}})`，同一引擎内切飞行器位置，世界数据按目标坐标加载 | 客户端/渲染/输入改进，不改旅行模型 | 星图 + 跨存档迁移（清单、锚点、外部库）；更重但能在 RimWorld 的“单 World”约束下工作 |

**结论**：v3.9 后 RBU 的命名、离散尺寸档、宇宙分层以及“恒星类型约束世界类型”方向与原版 Starbound 一致；剩余差异主要是“**分层高度/地牢密度**”和“**天文名表**”两个可低成本补齐的点，以及跨星系无限平移的宇宙图（P2）。OpenStarbound 主要是客户端/渲染分支，不能作为宇宙生成机制的差异依据。

### 5.1 导航界面（Navigation Console）逆向结果

本机 `#modding/starbound/interface/cockpit/` 提供了可读 Lua/UI 配置，因此 UI 部分不需要猜测：

- `cockpit.config:1` 起定义窗口标题 `Navigation Console`、副标题 `Select your destination`、轨道颜色、相机缩放范围与背景星图。
- `cockpitview.lua:822-861`：先绘制中心恒星（`celestial.centralBodyImages`），再按 `celestial.planetPosition(planet)` 到中心的距离画同心轨道，随后逐颗绘制行星与卫星；气态巨行星使用 `planets/gasgiant.png`，可居住世界按 `visitableParameters.typeName` 选择贴图。
- `cockpitview.lua:707-721`：系统缩放按最外侧行星距离与 cluster size 自动 clamp；`cockpitview.lua:792-798` 负责屏幕坐标/系统坐标互转，是实现点击命中的关键。
- `cockpit.lua:851-1010`：`systemScreenState` 用 `closestLocationInRange` 取鼠标附近世界；左键单击设置 `selection` 并显示 `showClusterInfo`，再次点击已选中的目标进入行星放大视图；右键设置旅行目标。
- `cockpitview.lua:1136-1164`：行星图标按 `planetSize * systemCamera.scale` 缩放，卫星单独绘制；选中信息由 `showClusterInfo` / `showPlanetInfo` 填入侧栏。

用户提供的四张截图与上述实现完全对应：宇宙图（连线星系）→ 星系图（恒星+同心轨道）→ 选中行星侧栏 → 行星放大图。v3.5 的 `RBUStarSystemView` 在“中心恒星 + 同心轨道 + 点击选中 + 侧栏信息”骨架上让行星图标大小跟随物理半径；跨星系平移、飞船飞行标记和按世界类型换贴图属于 P2。

---

## 附录：关键源码索引

- `Verse/Game.cs:103-116,393-405,475-487,560-653,646` — Game.World、ExposeData、组件构造、加载流程与 LoadedGame
- `Verse/GameDataSaveLoader.cs:127-143,153-166` — SaveGame / LoadGame
- `Verse/SavedGameLoaderNow.cs:8-36` — 加载入口与节点要求
- `Verse/ScribeLoader.cs:19-25,94-113` — Scribe 单例与 crossRef 时序
- `Verse/CrossRefHandler.cs:30-72` — 引用解析
- `Verse/SafeSaver.cs:28-77` — 单文件原子替换
- `Verse/GameComponent.cs:19`、`Verse/GameComponentUtility.cs:56-70,88-102` — 组件生命周期
- `RimWorld/Faction.cs:24,277,431-450,487-526,579-669,943-1084,1370-1379,1381-1384` — 关系存储、API、通知与 ID
- `RimWorld/FactionRelation.cs:8-12,24-49,51-56` — 关系字段与序列化
- `RimWorld/FactionManager.cs:93-105,107-145,163-173,303-324,386-419` — 派系管理与缓存
- `RimWorld/GoodwillSituationManager.cs:19-46,78-109` — goodwill 上限缓存
- `RimWorld/FactionGenerator.cs:62-99,125-208` — 派系生成与新增
- `RimWorld.Planet/WorldGenerator.cs:30,33-34,92-93,180-183` — 世界生成与 seed
- `RimWorld/Page_CreateWorldParams.cs:32-34,59,177,203` — 原版覆盖率档位 0.3/0.5/1f、默认派系计数、派系 UI 与世界生成入口
- `RimWorld.Planet/WorldFactionsUIUtility.cs:22-24,28,145-156` — 12 个基本派系的 UI 上限来源（本地函数 `CanAddFaction`），以及未被使用的 `MaxVisibleFactions` 常量
- `RimWorld/FactionGenerator.cs:13-24,27-85` — 可配置派系来源、`InitializeFactions` 按传入列表生成、无 12 硬限制
- `RimWorld.Planet/PlanetLayer.cs:233-245,309-319,337-417`、`PlanetLayerSettings.cs:8-22` — 半径/细分层设置与球面细分，决定星球尺寸与瓦片数
- `RimWorld.Planet/WorldGrid.cs:96-158,197-206,667-677` — `CreateRequiredLayers`、`RegisterPlanetLayer` 与 `surfaceViewAngle = PlanetCoverage * 180`
- `RimWorld.Planet/WorldGenStep_Terrain.cs:91-124,215-260` — `SetupElevationNoise` 的 `ConvertToIsland`（覆盖率 < 0.9999）与地形噪声组成，解释"一整片大陆"成因
- `RimWorld.Planet/PlanetLayer.cs:15,207`、`PlanetLayerDef.cs:60-62`、`WorldGrid.cs:13,43,201` — 层扩展
- `RimWorld/GravshipUtility.cs:362,456-571,595-659` — 旅行与射程
- LAO `Defs/PlanetLayerDefs/PlanetLayers.xml`、`Defs/MapGeneration/AtmosphereMapGenerator.xml` — 非真空 Orbit 层模式参考
