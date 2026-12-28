# 随机房间地图 · 原版地图生成接口调研

> 后续实装状态以 [`RandomRooms/README.md`](RandomRooms/README.md) 为准；本文保留当时的接口调研原文。

日期：2026-12-19　｜　版本：Together 5.5.9 / CUCoreLib 1,331,712 B　｜　范围：只读反编译，不改运行时代码。以下除特别说明外均为源码推演，**尚未在本机联机实测**。

## 交付件

- [`design/map_base_1024.png`](design/map_base_1024.png)：**1024×1024 像素，1 像素 = 1 地块**。纯底图，无预设分区，可直接用绘图软件涂写。
- [`design/map_base_coordinate_sheet.png`](design/map_base_coordinate_sheet.png)：带外置坐标尺、chunk 编号和读图说明的 1600×1410 展示版。地图部分仍是 1:1 的 1024×1024。
- [`design/map_base_1024.svg`](design/map_base_1024.svg)：同尺寸可编辑矢量底图，`viewBox="0 0 1024 1024"`。分组：subgrid-32 / chunk-grid-64 / quarter-grid-256 / world-zero-axes。

说明：底图是**设计坐标纸**，不是原版洞穴的地形截图。原版洞穴是连续分形噪声，没有可按房号搬的房间模板；本图只复刻了它的真实尺寸、坐标和 chunk 网格。

## 一句话结论

原版是 `FastNoiseLite` 连续洞穴生成器，不是 SCP:SL 式 room graph；但世界数据就是 `ushort[,] worldBlocks`（private，可反射访问）+ 256 个 64×64 `Tilemap`，且有官方的 `WorldMP.OnWorldgenFinish` 事件和原版 chunk 哈希纠错通道。**可以在房主生成结束后，把预先做好的房间模板写成地块，靠原版同步发给原版客户端。** 这条路线不用客户端装 MOD；但仍需实机验证同步延迟、碰撞更新与玩家出生时机。

## 1. 原版地图的准确尺寸

| 项目 | 实查值 | 依据 |
|---|---:|---|
| 地块尺寸 | **1024 × 1024 tiles** | `WorldGeneration.cs:4890-4891`：`width = chunkWidth * (uint)CHUNKSIZE; height = chunkHeight * (uint)CHUNKSIZE;`；`CHUNKSIZE=64` 在 :53；`WorldChunkSync.WORLDSIZE=1024` 在 :42 |
| chunk 数 | **16 × 16**，共 256 个 | `level1` 场景 WorldGeneration：`chunkWidth=16`, `chunkHeight=16`；`WorldChunkSync.cs:34-45` |
| 每 chunk | **64 × 64 地块** | `WorldGeneration.CHUNKSIZE = 64` |
| 同步子块 | **32 × 32** 地块，每 chunk 4 个，共 32×32 个 | `WorldChunkSync.cs:34-45` `SYNCHUNK_TILESIZE=32`, `SYNCHUNK_DIMENSION=32` |
| 世界坐标范围 | x,y ∈ [−512, +512) | `halfWidth = width/2 = 512`；见 :253-255 |
| 起始层（第一层） | `biomeDepth = 0` 的砾石荒原；地表约在 `y=512` 一线上下 | 原版 terrain 分支、`WorldPlaceEntities` |

### 坐标约定（底图同此）

- 地块索引：x 从左到右 `0..1023`；y 从下到上 `0..1023`（**图像上方 = y 增大**）。设计底图的像素 (x,y) 与地块索引一一对应；图像像素列 x 对应地块 x，像素行 `1023−y` 对应地块 y。
- `WorldToBlockPos(Vector2 pos)`（`WorldGeneration.cs:873-876`）`= new Vector2Int((int)(pos.x + 512), (int)(pos.y + 512))`。
- `BlockToWorldPos(Vector2Int pos)`（:4952-4955）`= (pos.x − 512 + 0.5, pos.y − 512 + 0.5)`；即**地块中心** = `(索引 − 511.5)`。例：地块 (1023,1023) 中心是 (511.5,511.5)。
- 世界原点 (0,0) 在四块地块 511/512 的**交界点**，不是某一格的中心。金色十字/圆环标的就是它。
- chunk 索引 = `block / 64`（整数截断）；x=0..15 自左向右，chunk y=0..15 自下而上。坐标页用 C0..C15 表列、R15..R0 表行（R 号与 chunk y 相同：**R15 在最上**）。
- 同步子块索引 = `block / 32`，共 32×32 个；每 chunk 4 个。

## 2. 原版生成流水线（真实控制点）

`WorldGeneration.Start()`（:485）启动 `StartCoroutine("InstantiateWorld", true)`；`InstantiateWorld(bool generate)`（:4880-4950）负责分配 worldBlocks/chunks，并调用 `GenerateWorld()`。

`GenerateWorld()`（:1923-1938）的固定顺序：

1. `WorldPreprocess()`
2. `WorldCreateBackground()`
3. `WorldGenerateTerrain()` —— 分形噪声写地形（:3211 起）
4. `WorldGenerateWorldBorders()` —— **只在最左/最右各 8 列写 block 14，不封上下边**（:2478-2503）
5. `WorldPlaceChip()` —— 芯片遗迹，只有部分深度才进
6. `UpdateWorld()` —— 全图 SetTile 到 Tilemap
7. `WorldPlacePlayer()`（:2505）
8. `WorldPlaceEntities()`（:1967）
9. `FinishWorldGeneration()`（:4639）

### 2.1 地形不是房间图

- `WorldGenerateTerrain()` 按 `biomeDepth` 硬分支；第一层/深层用 `FastNoiseLite` 的 `Cellular`（frequency 0.06，3 octaves，FBm，lacunarity 1.5），`caveNoise.GetNoise(i,k) > −0.715f` 写实心块 1，否则 0；再用 dirtPerlin、biomeMap 改写种类，`GenerateOres()` 写矿脉。没有任何 room graph、BSP、房间/门/连接通道的数据结构。
- `WorldGenerateWorldBorders()` 只加左右边界，不是四面围墙；用房主的房间图时要自己封边界。
- `WorldGenerateStructures()`（:2555 起）才是原版的「物件摆放」：随机选点后 `GenerateObjectAtPos` 把 Structure prefab 的 Tilemap 印章写进 worldBlocks，`GenerateEntityAtPos` 再 Instantiate 预制体里的 Item/BuildingEntity/`DOSPAWN` 子物体。素材包括 BioContainer、SteelBridge、CratePod、MiniPod、SteelThing、WoodCross、LifePods 等。

### 2.2 关键接口/数据

| 符号 | 位置 | 作用与坑 |
|---|---|---|
| `WorldGeneration.world` | :47 | 当前世界静态单例 |
| `uint width,height,chunkWidth,chunkHeight` | :30-34 | 运行时为 1024/1024/16/16 |
| `ushort[,] worldBlocks` | :36 private | 地块阵列，`[x,y]`；读取/改写可反射拿 FieldInfo |
| `Tilemap[,] chunks` | :38 private | 16×16 的 Tilemap；另有 renderChunks/chunkScripts 等 |
| `public TileBase[] tiles` | :47 | tile id → TileBase 的全局调色板。`UpdateWorld` 就是 `tiles[worldBlocks[i,j]]` 填进去 |
| `public UnityEvent[,] ChunkUpdated` | :61 | 某 64×64 chunk 重画完成后触发 |
| `SetBlock(Vector2Int,ushort)` | :878 起 | 写数组 → 刷新所在 64×64 chunk。Together 在该函数前缀塞了发块队列（见 §4），**逐格大面积铺图会撞队列上限** |
| `SetBlockNoUpdate` | :895 | 不刷 Tilemap；注意它把坐标 clamp 到 width−2/height−2 |
| `UpdateChunk(Vector2Int chunk)` | :1595 | 遍历该 chunk 的 64×64，全部 SetTile 并 Invoke ChunkUpdated |
| `UpdateChunkClosest(Vector2Int blockPos)` | :1589 | `UpdateChunk(blockPos / 64)` |
| `UpdateWorld()` | :1533 | 遍历 1024² 全部 SetTile；粗刷用，耗时较大 |
| `GenerateObjectAtPos(Vector2Int pos, Tilemap tilemap, float blockChance=1f, bool genMode=false)` | :1650 | 把 prefab Tilemap 印章转成 worldBlocks。`genMode:true` 直接写 worldBlocks（不走 SetBlock）；`false` 逐格 SetBlock（会放大广播负担）。越界一格用 try/catch 吞掉 |
| `GenerateEntityAtPos(Vector2 pos, GameObject basObj)` | :1712 | 遍历 children，只 Instantiate `Item`/`BuildingEntity`/名叫 `DOSPAWN` 的 child；pos 会先减 (0.5,0.5)，再加 child.localPosition。**它只是 Instantiate，本身不发网络包**；生成后的注册见 §5 |

### 2.3 Together 把入口和终点都接走了

- `Together/WorldGeneration_GenerateWorld_MultiplayerPatch.cs:292-296` 的 Prefix 直接 `return false`，实际改跑 `WorldMP.Patched_GenerateWorld(world)`（`Together/WorldMP.cs:706-822`）。主机在 :748 用 `new LastBeforeGenerationState()` 保存 `Random.state`、rules、biomeOverride、biomeDepth、loot/trap 等并广播；客户端 Apply 后本地也跑同一套生成。所以**不能只 Harmony 原来的 GenerateWorld 就当生效**。
- `Together/WorldGeneration_FinishWorldGeneration_MultiplayerPatch.cs:16-19` 的 Prefix 也改成 `WorldMP.Patched_FinishWorldGeneration()`（WorldMP.cs:1137-1400）。它做完联机收尾后调用 reverse patch 的原版 FinishWorldGeneration。
- **官方完成事件**：`public static event Action WorldMP.OnWorldgenFinish`（WorldMP.cs:162），在 `Patched_FinishWorldGeneration` 的 :1389 `OnWorldgenFinish?.Invoke()`。它发生在 `CreatePlayerCharacters()`（:1376）之后、`SharedMain.LocalWorldIsGenerating=false`（:1399）之前。官方 `CasualtiesMultiplayerAPI/BattleRoyale.cs:67,207` 就是订阅它并在回调里起协程。**不要另造一个猜时机的 WaitUntil**；但记得服务器和客户端都会走到这个事件，自己的处理要 `if (!Net.IsServer) return;`。
- 该事件触发时玩家角色已创建。若此时换图，玩家脚下旧地形可能消失；要做「先停玩家/关输入 → 写新图 → 推块 → 传送出生 → 恢复」，不能假设此时没有玩家。

## 3. 适合本玩法的接法：Debug 空地当画布

`Together/WorldMP.cs:457-484`：`WorldMP.LoadDebugWorld(bool)`（无参版 :452；`StartDebugWorld()` :377 清默认 debug 槽）→ `SceneManager.LoadScene("SampleScene")`，world 出现后设 **`biomeOverride = (OverrideSceneType)2`（Debug）**。`biomeDepth=0` 时原版只剩：把 `y<halfHeight` 全部填成 block 1 的平地、左右 8 列的边界，没有首层的矿/结构/绝大多数实体。

建议（待你拍板，不改代码）：

1. 房主从官方 Debug 入口开图，开图参数经 Together 的 `LastBeforeGenerationState` 广播；客户端本地先得到同一块 Debug 平地。
2. 订阅 `WorldMP.OnWorldgenFinish`（服务端才处理），在它之后写我们自己的 `worldBlocks`。清掉 Debug 填充的 block1，填入房间/过道模板。
3. 改完对受影响 chunk 调 `world.UpdateChunk(new Vector2Int(cx,cy))`（或最后 `UpdateWorld()` 一次），并确保 `world.generatingWorld=false`。
4. 客户端不需要新包格式：原版 `WorldChunkSync` 定时发现本地哈希和服务端不同，会把 32×32 的压缩块发回来。首次进图或切图可以把 `WorldChunkSync.singleton.timer_TilemapSync=10f`（官方 BattleRoyale 在换位阶段就这么做）催一下。
5. 再把玩家传送到红/蓝出生点；`Server_TeleportCharacter(Vector2)` 等有现成房主 API。

注意：原版 Debug 流程也会走 `WorldGenerateWorldBorders`（左右各 8 列 block14）和 Debug 下的一些零散内容，**不能把「Debug」当成绝对空图**；自定义布局要从清零整个 `worldBlocks` 开始覆盖。

### 为什么不推荐直接重写原版地形函数

做 SCP 式房间图时不需要 FastNoiseLite。重写 `WorldGenerateTerrain` 还要同时处理 Together 的两层 Prefix、所有客户端状态、布局的确定性种子、原版后续的 `WorldPlaceChip`/`WorldPlaceEntities` 插东西。先用官方 Debug 空地 + `OnWorldgenFinish` 后改块，能绕开原版地形/结构这些大坑。

## 4. 原版联机同步：自己写 worldBlocks，客户端会收到

- 客户端 `WorldChunkSync.TilemapSyncUpdate` 约每 **1.061102 s** 发 `SERVER_HeyUhhMyChunksAreLikeThisBruh`：以相机/存活玩家所在 syncchunk 为基准，`val=(x−4, y−5)` 后 clamp 0..24，一口气报 **8×8 个「每块 32×32」的 HashRegion**（`WorldChunkSync.cs:361-398`）。
- 服务器收到后与 `Server_ChunkHashes` 比：不同才把对应 32×32 块按距离排队（队列上限 100；若 `server_chunksync_queue.Count>200` 直接别过；同一块有 2 秒冷却）。服务器 `LateUpdate` 每帧按 `max(玩家数/2,1)` 条发送，`Server_Sendchunk` 把 32×32 个 block 压 Deflate → `CLIENT_WorldTilemapChunk`（默认 Unreliable，可传 reliable=true）。`FixChunkHashes.Rent` 每帧把哈希数组清零，所以它会重新计算并发现差异。
- 客户端 `ClientReceiver_WorldTilemapChunk`（:492）解压后按行覆写 `worldBlocks`，再 `UpdateChunkClosest(32×32子块坐标)` → 重刷所在 64×64 Tilemap 的 SetTile 并 Invoke `ChunkUpdated`。两块半块都到就重画两次（幂等）。
- `Server_CheckPlrPosChunk`（:400）只补发玩家周围「known_chunks 为 false」的块；初始 known_chunks 由 `Server_Sendchunk` 设 true。后来改块的差异**靠上面的哈希纠错**，不是靠 known_chunks。
- 因此：**不要逐格 SetBlock 铺全图**。Together 的 `WorldGeneration_SetBlock_MultiplayerPatch`：普通 changed-block 队列最多 96（超出静默丢），block37 另有可靠通道上限 256；频繁大规模 SetBlock 既慢又可能丢更新。直接改 `worldBlocks` → 刷 host Tilemap → 等客户端哈希自动纠错回收。这条端到端路径只从源码推演，延迟和碰撞刷新务必实机验证。
- **block id 必须是 0..255**：`Server_Sendchunk` 把 `array[k+num,i+num2]` 强转 `(byte)`；超过会截断。原版地图瓦片 id 本身也就一字节够用，自己挑 tiles 时守住这条。
- 世界 fluids 是另一套同步（`_FLUID_SYNC_ENABLED`），本调研不涉及；如果房间要带水再单独处理。

## 5. 生成后的物品/建筑/战利品是否同步

`GenerateEntityAtPos` 只是 Instantiate，但 Together 给新物体的启动流程加了自动注册入口：`Item_Awake_MultiplayerPatch.cs:18` 给 Item 挂 `ItemMP` 组件；`ItemMP.Start` 和 `BuildingEntity.Start` 都会在条件满足时自动入网。因此生图后直接 Instantiate 的新对象有机会自己同步：

- `Together/ItemMP.cs:24-28`：`if (Multiplayer.IsNetworkActiveAndIsWorldGenerated() && ScavPlayer.GetDistanceToNearestLivingPlayer(...).Item2 < 4096f) NetObjectRegistry.NewGO(gameObject);`
- `Together/BuildingEntity_Start_MultiplayerPatch.cs:115-118`：world 存在 && `!world.generatingWorld` && activeInHierarchy && `ObjectShouldBeSynced` && `SharedMain.WorldInSimRange(pos)` → `NetObjectRegistry.NewGO`。
- 官方 `BattleRoyale.cs:133-205` 的 SpawnWeapons 就是生图结束后对 `Resources.Load("shotgun"/"rifle"/...)` 直接 `Object.Instantiate`（:123）；它在 :183 暂把 `generatingWorld=true`，Instantiate 后 :204 又设回 false，让 Start 在两个 tick 间能注册。这说明「生成后用原版武器的预制体造随机战利品」有官方路径可循。
- `GenerateObjectAtPos` 写的是世界 Tilemap 印章；用它造房间结构不依赖实体同步。`GenerateEntityAtPos` 直接实例化 prefab 里的 items/buildings，走上述 Start 注册；但箱子容器内容、自定义掉落、自定义物品行为还没验证，**留到下一阶段**。

## 6. 本地已有的可复用基础

- `CU_ServerPilot/MapEditor.cs`：手动刷块工具（world.SetBlock），可见这是单机/旧时代的做法，联机要换成 §3/§4 的批改+哈希纠错思路。
- `CU_ServerPilot/MapSave.cs`：v4 静态地图存档，已有 blocks/fluids/items/decorations/buildings 的存取与反射访问 world.chunks、UpdateChunk、刷新全部 256 chunk（`RefreshChunks` :573-595），可参考它怎么从 outside 访问 private 世界数据。它没处理 Together 5.5.9 的联机同步。
- `CU_ServerPilot/PVP_RECON.md` 是旧 KrokMP 4.0.1.0 时代侦察，不建议当 Together 5.5.9 事实依据。

## 7. 尚未实机验证的点（下一阶段按这个顺序试）

1. 主机 `StartDebugWorld()` → `OnWorldgenFinish` → 清世界+贴一张测试房间 → 客户端看得到，进屋有碰撞、不掉地面。先单机/双机最小 test。
2. 首次进图同步耗时、只改 local 后客户端多久到齐；晚加入客户端是否也能靠 hash 纠错对齐。
3. 玩家出生时机：新图出生点是否需要在更新地块后由房主传送并 `Server_RemindPlayersCurrentState`，避免旧位置卡墙/坠落。
4. 生成后的箱子和内容物同步；容器是否需要在生成后显式注册。
5. 若做死亡/回春切换地图，原版 chunk 状态与 BlockDamage 等还需另清。

---
关键源码：`.cache/recon/v559/game/WorldGeneration.cs`、`.cache/recon/v559/mp/Together/WorldMP.cs`、`WorldChunkSync.cs`、`WorldGeneration_*_MultiplayerPatch.cs`、`.cache/recon/v559/mp/CasualtiesMultiplayerAPI/BattleRoyale.cs`。
