# Starbound 式宇宙模组：方案完善度、可行性与细化设计

> 版本：v3（依据 2026-12-03 第二轮用户反馈，落实文件命名、层实现、研究 defName、WNA 兼容与 P0 工程规范）
> 基准版本：RimWorld 1.7.5028 rev48（Odyssey 已启用）
> 目标模组：`C:\Applications\Steam\steamapps\common\RimWorld\Mods\RimBoundUniverse`（packageId `HRG164hjo.RimBoundUniverse.Core`，支持 1.7）
> 证据来源：反编译源码 `C:\Users\Admin\Documents\#SourceCode\#ludeon_rimworld`；原版 XML `C:\Applications\Steam\steamapps\common\RimWorld\Data`；LAO 1.6 `C:\Applications\Steam\steamapps\workshop\content\294100\3568552579`
> 说明：下文所有 `路径:行号` 均相对上述源码/XML 根目录；反编译代码无原始注释，仅作为实现参考。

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
- [x] **P1 无游戏环境验证完成**：七项验证全部通过（见下 P1 段）
- [ ] P1 游戏内实测：见下方「P1 实测清单」

**P0 验证结果**（验证工程：`output/universe_mod_20261203/p0-verify/`，可重复运行 `dotnet run -c Release`）：

| 检查项 | 结果 | 说明 |
| --- | --- | --- |
| 种子派生确定性 | PASS | 同一 `(universeId, x=-2147483647, y=2147483647)` 两次派生得到同一 `systemId` / `planetSeed` / `moonSeed`；不同字符串哈希不同 |
| 四层文件往返 | PASS | `<universeId>.universe` / `<systemId>.system` / `<planetId>.world` 写入后重新读取，revision、行星清单、visited、关系列表、seedString 全部一致 |
| 原子写入回滚 | PASS | 写入 v1→v2 生成 `.bak`，`RestoreFromBackup` 后内容恢复为 v1 |
| 关系记录 XML | PASS | `RelationRecord` 序列化/反序列化后字段与相等性一致 |

注：`File.Replace` 在部分受保护目录会被拒绝，实现中优先尝试 `File.Replace`，失败时回退 `File.Copy(overwrite)`；`.bak` 仍保证可回滚。逐 tile 的世界生成一致性属于 P1 验收范围。

P0 游戏内实测通过后，才进入 P1；不在 P0 阶段引入玩法系统。

### P1 验证结果（同一验证工程，现含七项）

| 检查项 | 结果 | 说明 |
| --- | --- | --- |
| 种子派生确定性 | PASS | 见上（P0 项保留） |
| 四层文件往返 / 原子回滚 / 关系记录 | PASS | 见上（P0 项保留） |
| 星系目录确定性 | PASS | int32 边界坐标 `(-2147483647, 2147483647)` 两次派生的 systemId、biome、温度、class、卫星数、覆盖率逐字段一致；行星数在 1–7 |
| 极端 biome 分布 | PASS | 320 个派生星球中 71 个为极端气候（offset ≥ 20），覆盖率落在 0–1、卫星数 0–2，无越界 |
| 迁移清单往返 | PASS | pawn（姓名/技能/特质/伤病/背包）与地面物品经 XML 序列化后字段完整还原 |

**P1 代码结构**（均在 `RimBoundUniverse`）：

| 目录 | 内容 |
| --- | --- |
| `RBUCore/StellarCatalog.cs` | `PlanetProfile`、`StellarCatalog.DerivePlanet`：种子驱动的行星参数纯函数（无游戏运行时依赖） |
| `RBUCore/RBUWorldGenContext.cs` | 世界生成期 static 桥，携带目标星球 profile，生成后清除 |
| `RBUTravel/MigrationManifest.cs` | 迁移清单 POCO（pawn/thing/skill/trait/hediff），跨存档只带 defName 与数值 |
| `RBUTravel/TravelBridge.cs` | 跨场景 static 桥 + 磁盘 marker（崩溃恢复） |
| `RBUTravel/UniverseTravelController.cs` | 捕获清单、飞往已有存档（可靠）、飞往新星球（实验性）、到达恢复 |
| `RBUTravel/UniverseMapWindow.cs` | 星图 UI：坐标输入、行星 profile 预览、旅行触发、已访问列表 |
| `RBUHarmony/Patch_WorldGeneration.cs` | GenerateWorld prefix 注入 seedString/coverage；温度偏移；极端 biome |
| `RBUHarmony/Patch_TerrainUnlocking.cs` | 两阶段研究门控的通行/定居 patch |
| `RBUMapGen/` | `GenStep_RBUAtmosphere`、`MapParent_RBUAtmosphere` |

**P1 游戏内实测清单**（开发者菜单 `RBU/*`）：

1. `P1: Verify atmosphere defs` — 三层 PlanetLayer、两项研究、RBU_Air 地形、RBU_Atmosphere 地图生成器全部加载，无 ConfigError。
2. `P1: Verify star catalog determinism` — 同一坐标两次派生 profile 一致。
3. `P0: Verify anchor and external round-trip` — 锚点仍随存档往返（P1 改动未破坏）。
4. **飞往已有存档星球**：先在当前星球建好 `RBU_<planetId>` 存档，再从星图选该坐标 → `P1: Dump migration manifest` 确认 pawn/物品数量 → 落达后确认殖民者与物品未丢、派系好感为该星球局部值。
5. **来回切换关系不串**：A→B→A，确认各星球局部关系独立。
6. **大气层可进入并返回**（依赖 scenario 层注册）：确认三层出现在层切换 UI、可进入 `RBU_Atmosphere` 地图并返回。
7. **飞往新星球（实验性）**：星图选未建档坐标，观察 marker 阶段 `source-saved-before-generate → world-generated → destination-saved`，确认新存档生成且身份为宇宙X的对应星球。

**P1 已知限制（进入 P2 前需决策）**：

- **大气层 scenario 注册未完成**：1.7 的 `PlanetLayer` 实例严格由 scenario 的 `ScenPart_PlanetLayer` 创建（`WorldGrid.cs:95-156`），且 1.7 无原版 `PlanetLayerGroupDef`/`WITab_PlanetLayer`（LAO 自研）。当前 Def 已就位但层不会自动出现在世界里；需在 P2 patch scenario 注入三个 `ScenPart_PlanetLayer` 并设层间连接，或决定降级为 pocket map。实测清单第 6 项据此判断。
- **飞往新星球为实验性**：走 `QueueLongEvent(levelToLoad="Play")` + 自建 `Game/GameInitData` + `GenerateWorld`，时序复杂，需实测；可靠路径是先为每颗星球建档再用 `LoadGame`。
- **迁移为简化模型**：pawn 的 skill/trait/hediff 用 defName 重建，基因/装备/关系细节未完整迁移；Gravship 原生快照（things/pawns/roofs/areas）未直接复用，当前用通用地图抓取。P2 可改为软引用 Gravship 快照。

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
- `RimWorld.Planet/PlanetLayer.cs:15,207`、`PlanetLayerDef.cs:60-62`、`WorldGrid.cs:13,43,201` — 层扩展
- `RimWorld/GravshipUtility.cs:362,456-571,595-659` — 旅行与射程
- LAO `Defs/PlanetLayerDefs/PlanetLayers.xml`、`Defs/MapGeneration/AtmosphereMapGenerator.xml` — 非真空 Orbit 层模式参考
