# CU ServerPilot · RandomRooms v0.9.5 / 建筑地图

> 更新：2026-12-26。已并入 **CU_ServerPilot 0.27.4**（同一个 DLL；MapSave v7 兼容旧存档）。
> 目标环境：Casualties Unknown 1.1.0 + Together 5.5.11。
> 本轮只做了编译与离线 Smoke；没有启动游戏，实机验证由理鱼做。

## v0.9.5 / 0.27.10 — 缩窄随机地图、放宽竖井房型（2026-12-27）

- ZoneLeft/ZoneRight `128..896 → 224..800`；蓝出生`X0=124..220`、红`X0=804..900`（各内收96，仍以512对称）。保持总画布1024/world offset512、五层{140,285,430,575,720}、房间档位/模板保护/蓝图覆盖校验不变。
- 只缩窄后先用Zone256..768失败（每层9间，Small太少，竖井候选连不起）。改224..800并通过30种子，但100种子seed38断连，故放宽`IsRopeTier=Small三档+Normal三档`：`RopeRange`几何、候选生成、VerifyRules同步允许；大房/XL不连，仍5宽、全金属包壳、每房≤1根。
- 离线`--bpmanyrooms 100`和`300`均exit0：retried=99/294，uses=55..58，bpBuildings=899..1143，bpItems=19..225；gridUses=5413/16244，avgRetained95.6/95.7%，zero/low(<35%)/clipped(<60%)=0；19模板全部被使用。日志`.cache/bpm100_wideRope.log`、`.cache/bpm300_wideRope.log`。
- RandomRoomsPlugin.cs 一键竞态修：`_autoTutorialNotBefore=now+1.2`等待本地玩家进入`ClientIdToPlayerDict`；`_autoConfirmGate`每.2s重试SetLocalReady。`RequestFromProxyWarTab()`给代理战页独立入口（日志`[RR] ENTRY ProxyWarTab/random-generate-enter clicked.`）；原随机地图tab一键入口日志`[RR] ENTRY RandomMapTab one-click.`。
- 最终 DLL 11239936B SHA256 E93EE56C5A7C5C5727C5007D508BB7A2712FC6CDC7AB8B9A1E113C5B05BA02FF 已部署，未实机。

## v0.9.4 / 0.27.4 — 观战区也套用作者蓝图（2026-12-26）

- 之前 `BlueprintPlacer.Apply` 只遍历网格房和蓝/红出生点，没有为 `p.Hall` 套 `AuthorLounge`，所以正式随机图的观战区总是空的。作者模板其实有内容：34 个建筑 + 4 个物品 + 0 个手搭方块；不是被空房门槛过滤。
- 现在观战区也调用 `TryApplyTemplate`；`ArenaGenerator.VerifyContent` 新增 `HasLoungeBlueprint` 覆盖检查：library 有 Lounge 模板但 Hall 未套用就失败重试。
- 30 种子离线 Smoke：`BPMANYROOMS OK 30 seeds`、`TUSE AuthorLounge=30`，其它模板/留存/可达性校验照旧通过。本次未重启游戏，实机由理鱼验证。
- 版本 CU_ServerPilot 0.27.4 / RandomRooms 0.9.4；DLL 864256 B，SHA256 33F6BC1FA280329D5E91FF5ACD70699892C2F9707681E43453A3AD4F73C968EE（已部署到 plugins）。

## v0.9.2 / 0.26.1 — 正式随机图嵌入作者蓝图修复（2026-12-26）

- **空房/大型1没刷新**：正式图现在按 `EnabledTiers` 只生成有蓝图模板的档位（当前无 XL 模板，因此不再生成必空的 XL）；同一房会在同 tier 模板中比较 `KeptPercent` 选保留内容最多者，不再 first-success 碰运气。`ArenaGenerator.VerifyContent` 新增 `KeptPercent < 60` 即失败并换 actual seed 重试；并加了覆盖硬校验：每间grid房和BlueSpawn/RedSpawn都必须有对应的`BlueprintPlacement`，否则失败重试，不再允许漏房空着。
- 旧保护带每侧取3列并还会因为建筑陈旧 blockXY 锚点误删内容：现在水平门只保护最内1列，建筑/物品的保护判断只用实际坐标；离内界±4外的坏锚点会被清掉（灯光等合法的-1列锚保留）。
- 绳井/通风仍守原保护：下房的绳井整高、上房底10行、通风目标房底8行。若随机绳井贯穿作者 S5 的整列柱，留存会降到30%，现在会被60%门槛拒绝，不再上线这种空房。
- **红房变蓝样**：`BlueprintPlacer.Apply` 原来 Blue/Red 都套了 `ForTier("Spawn")[0]`（即 BlueSpawn）；现在按 `SourceName` 分别找 `BlueSpawn`/`RedSpawn` 各自套用。
- **攀爬绳只有半截可爬**：作者模板里 L1/M2/M3/M5/S5/S6 有多根 `climbingropeextended` 的 `points` 顶端超出房间内高（例 S5 高20、绳点 y9..34），从随机房贴到封顶天花板处后超出部分被埋。`BlueprintPlacer.TrimClimbableToRoom` 在 ShiftBuilding 后把顶端裁到 `floor + H - 1`，按新/旧总长度比例同步 `climbScaleY` 与 `climbTotalLength`，底部锚点与X不变；`BlueprintPlacement.ClimbablesTrimmed` 记录数量。定位点/自动绳/梯子不裁。
- **验证**：`dotnet build RandomRooms.Smoke\RandomRooms.Smoke.csproj -c Release` 0错误0警告；`dotnet run --project RandomRooms.Smoke -c Release --no-build -- --bpmanyrooms 100 <...>\room_blueprints`：`BPMANYROOMS OK 100 seeds; retried=96; uses=75..81; bpBuildings=1069..1448; bpItems=31..159`；`KEEP gridUses=7575 avgRetained=97.2% zeroTotal=0 low(<35%)=0 clipped(<60%)=0`；KEEPBY min≥60%：L1-4×100/M1-5×100/M6 99/S1 min60 avg76/S2 83/S3 68/S4 100/S5 min67 avg97/S6 67。早先30 seeds同样全过。
- **部署**：CU_ServerPilot0.26.1 / RandomRooms0.9.2，同一DLL `826880 B` SHA256 `0D4AE8E58C9AF9A6B53253CEE675C36DB630FBDC1B63D9D59CBFF8F9224D3DB7`；编译0错误、仅2条旧warning（ModUI.hoverStyle CS0169 / MpGifts._hooked CS0414）。未启动游戏，实机看蓝房/红房/大型1与窗台绳需理鱼验收。

## v0.9.1 / 0.24.0 — 分房存档散落物品二次平移修复（2026-12-25）

- **根因**：`RoomBlueprintRuntime.CaptureRoom` 保存房间 JSON 时已把 buildings 转成房间内框相对坐标，却忘了把 items.x/y 也转成相对坐标（仍写世界坐标）。套模板时 `BlueprintLibrary.ShiftItem` 又减 512 加目标内框原点 → 物品被二次平移飞离房间（例 BlueSpawn 的 aichip 从 −474.61 被贴到约 −958）。不是 `MapSave.CaptureItems` 漏选；日志确认本轮只点了整图保存，没点逐房保存。
- **修**：`CaptureRoom` 复制每个 `BlueprintItem` 后加 `b.x += 512f - rm.IX0; b.y += 512f - rm.Floor;`。已有的15个 `room_blueprints/*.json` 也逐个修了 items 坐标（只有 BlueSpawn 3、S1 11、M1 3、M2 27 共44件）。备份在 `.cache/recon/v559/pre_item_relative_fix/`。
- **回归**：把修好的44件物品加回世界坐标，和旧 `building_map1.json` 的44件房内物品（id,x,y）逐项一致；另3件 coffee/epda/pistol 原本就在房间外，继续忽略。Smoke 用修好的 `room_blueprints`：`ROOMLIB ... items=44 warnings=0`，`BPMANYROOMS OK 5 seeds ...`。
- **防再踩**：`MapSave.SaveMap` 保存整图后，若当前是建筑地图，会自动 `SaveAllRoomBlueprints()` 同步全部19间房文件，并写日志 `整图保存后已同步分房模板: N/19`。之后点右上角「保存地图」或逐房按钮都会更新 `room_blueprints`；整图存档里的 items 如有旧错位不再影响房间模板。
- **建议操作**：重启游戏→F5「建筑地图」→生成（会自动从 room_blueprints 贴回修好的散落物品）→看 BlueSpawn/M1/M2/S1 地上的物品是否回来了；若仍想重新摆也可以。你之前保存的 `saves/building_map_blank.json` 里那批旧错位 items 没有改，请以 `room_blueprints/*.json` 为准。
- **建筑实体三种植被**：它们本来就在118条清单里，只是显示名对不上搜索词：`crimsonbush` 猩红灌木→**猩红灌木丛**，`drybush` 枯灌木→**干枯灌木丛**，`crimsontree` 猩红树保留；都补了别名。UI搜索处新增「匹配显示 N / 118 种」。
- 本轮主工程编译 0 errors / 2 旧 warning；部署 `CU_ServerPilot.dll` 235008 B，SHA256 `EA19D786B619A288DDB38D85FC9566D2CFD38F519B26C883D0C09CC1FB6217CE`。未启动游戏。

## v0.9.0 / 0.23.0 — 紧凑八档、房间独立存档、撤回（2026-12-25）

### 1. 五层、八档房型（取消 XXL）
- 五层地板：`RowFloor = {140, 285, 430, 575, 720}`；出生点回到中间一层（Floor 430）。
- 八档（外沿 宽×高）：Small 28×24 / **SmallWide 36×24** / **SmallTall 28×32** / Normal 44×36 / **NormalWide 56×36** / **NormalTall 44×44** / Large 64×52 / XL 92×68。**XXL 已取消**。
- 新尺寸档与旧档是独立 tier，模板按 exact tier+宽高 匹配；抽到新档但没有对应房间文件时会保持空房，不会拿旧 Small/Normal 乱套。
- 队员出生采用出生房中央的安全列：Blue/Red 仍分别在左右 `[28,124)` / `[900,996)`；蓝红各取 27 个安全列，按离房中心从近到远分配首行，多人再向上隔 2.6 格排下一行；蓝房最靠外的最后一列仍留给教程终端。
- 关掉 `[Map] UseBlueprints=false` 仍可得到纯空房/只通道灯的随机图。

### 2. 建筑地图新 19 间 & 每间独立 JSON 存档（取代整合图）
- 玩家/模板目录：`BepInEx/plugins/CU_ServerPilot/room_blueprints/<房间名>.json`，schema `cu_room_blueprint/v1`，保存的是相对房间内框 (innerX0, floor) 的 `blocks`、`fluidsBase64`、`buildings`、`items`；以后修一间房只改对应文件。
- 建筑地图新19间顺序：顶部观战区 AuthorLounge + 中部左右 BlueSpawn/RedSpawn；第一排小房 S5,S1,S2,S3,S4,S6（含宽/高款）；第二排中房 M5,M1,M2,M3,M4,M6；第三排 L1..L4。F5「建筑地图」中的传送按钮、保存按钮已按新布局动态生成。
- **已从旧 building_map1.json 导出 15 个非XXL房文件**（已去重）：有效非空模板 10 个 = BlueSpawn + S1..S4 + M1..M4 + L1。S1 仅有 11 个物品，L1 仅有 3 个建筑，M2 带 6 梯子+4 绳等；新布局独有 S5/S6/M5/M6 还没有文件（空房），需理鱼自行装修并保存。旧整图 `building_map1.json` 原样保留未改，备份在 `.cache/recon/v559/pre_m05520/`。
- 打开建筑地图会自动读同名文件贴回对应房（尺寸不符就跳过）；在游戏里装修后用 F5 建筑地图页「保存此房」写单个文件，或「保存全部19间」；随机地图每次生成前都重新从 `room_blueprints` 读，因此保存后下一局就生效。
- 旧的 `saves/building_map1.json` + 旧 manifest 的整图模板路径是 v0.8.6 历史；现在优先 room_blueprints，旧整图只作兼容 fallback。新 `building_map_manifest.json` 已安装（19间）。

### 3. 撤回（Ctrl+Z 或面板按钮）
- `UndoManager` 每个世界保留最多 8 个全量快照（blocks/fluids/buildings/items/decorations，MapSave v7 同格式）；F5 任一页顶部有「撤回上一步 (Ctrl+Z)」按钮和剩余栈/上一步标签。
- 挂钩入口：方块放置/擦除/矩形填充、建筑实体放置、装饰生成/擦除、液体填充、控制台生成物品。按住同一鼠标拖动的一次连续笔画只入栈一次；读档/换世界时清空撤回栈。撤回使用 `MapSave.ApplySnapshot` 恢复全层并重新注册网络实体；未实机验证，若快捷键被输入框占焦点请先用按钮。

### 4. 本轮离线验证（在部署前跑）
- 主工程 `dotnet build CU_ServerPilot.csproj -c Release --no-restore`：0 错误，2 个旧 warning（ModUI.hoverStyle、MpGifts._hooked）；部署 DLL 234496 B，SHA256 `40033D807F85040CDDACF2E076316AB180C397CF93367AE977427C7A29783279`。
- baseline `--stats 200`：`OK 200 seeds; grid=70..75 rooms=73..78 walk=46..52 crouch=6 crawl=3 barbed=3 ropes=8..17 vents=1..4 maxVentLen=290 longVentTotal=413 retries=183`；`outerH=24..68 innerH=20..64 maxRoomOuterW=92 maxLongCorridor=17 maxRopes=17 routeMid=14..43 minWalkShare=78% maxLowShare=15% autoLamps=58..66`。
- 房间库 `--roomstats <room_blueprints>`：`ROOMLIB templates=10 rawBlocks=973 buildings=199 items=44 warnings=0`。
- `--bpmanyrooms 50 <room_blueprints>`：`BPMANYROOMS OK 50 seeds; retried=45; uses=27..41; bpBuildings=322..511; bpItems=23..224`；`TOTAL Large:292,Normal:351,NormalTall:303,NormalWide:305,Small:953,SmallTall:568,SmallWide:601,XL:256`，`USED Large:292,Normal:351,Small:953`（有模板的三档完全覆盖，其它新增/无模板档为空）。
- `--building`：`BUILDING OK rooms=19 (2 spawn + 1 lounge + 4 Small + SmallWide + SmallTall + 4 Normal + NormalWide + NormalTall + 4 Large); blank shells; automatic lamps=0; links=0; ropes=0; vents=0; loot=0`。新预览：`CU_ServerPilot/design/building_map_v0.23.png`、同名 `.tsv`、`_manifest.json`。

### 5. 怎么测
1. 关游戏→重启（本轮已停游戏；新DLL下次启动加载）；主菜单 **F5 → 随机地图 → 一键启动TEST房并生成地图**（或 F10 等 Host→F9）。
2. 随机图里应能见到你装修过的 Small 三图(S2/S3/S4等)、Normal(M1..M4)与 BlueSpawn 出生房模板，L1 也按 Large 档出现；新 SmallWide/SmallTall/NormalWide/NormalTall/XL 为空、无灯。观察模板与门洞/绳井交界是否自然。
3. **F5 → 建筑地图 → 生成建筑地图**：查看新19间，进 S5/S6/M5/M6 装修→ F5→「保存此房」。然后重启一局随机地图，看新装修是否被抽到对应新档（若只有 S5 一种 SmallWide，同档都会被它铺）。
4. 试撤回：F5 任一页顶部按钮或 Ctrl+Z，放置/擦除后应回到上一步；连续拖动一次只撤回一笔。
5. 日志筛选：`Select-String -Path 'D:\Steam\steamapps\common\Casualties Unknown\BepInEx\LogOutput.log' -Pattern '\[RR\] (room blueprints loaded|blueprint stamp|blueprint room)|RoomBlueprint|撤回' | Select-Object -Last 50`。
6. 离线回归命令（在 `CU_ServerPilot` 目录）：`& 'C:\Program Files\dotnet\dotnet.exe' run --project RandomRooms.Smoke -c Release -- --roomstats 'D:\Steam\steamapps\common\Casualties Unknown\BepInEx\plugins\CU_ServerPilot\room_blueprints'`；把 `--roomstats <dir>` 换成 `--bpmanyrooms 50 <dir>` 或 `--stats 200` 或 `--building out.ppm out.tsv manifest.json`。
- 未实机：Undo的Ctrl+Z输入/按钮、ApplySnapshot恢复效果、新模板实体(梯子/绳子/液体)出生与迁移后的实体、建筑地图自动加载保存流程，都要你实测。若发现残影或恢复不全，回传 `LogOutput.log` 的 `[CU_ServerPilot]`/`[RR]` 行。

> ↓ 以下是历史版本记录。

## v0.8.6 / 0.22.0 — 用 building_map1 的已装修房随机贴模板（历史）

- **只使用 `CU_ServerPilot/saves/building_map1.json` + 同插件目录 `building_map_manifest.json`**（路径在 `BepInEx/plugins/CU_ServerPilot/`）。每次随机生成前重新读档，改完 building_map1 后再开一局就会用上新装修。
- 模板块只读房间内框里的非空气块与全部 authored entities：**坐标归一化到房间内框原点后，按同档同尺寸平移到随机房**。同档型对同档型：Small 模板只能贴 Small 房，Normal 只能贴 Normal；**Blue/Red 两个出生房都套用 BlueSpawn 模板**。Large/XL/XXL 目前没有 authored 模板，保持空房。
- `building_map1` 已识别 **7 个模板**：BlueSpawn（40 建筑/3 物品/49 格方块），S1（11 物品，无改块）、S2（1 建筑/17 格）、S3（2 建筑/32 格）、S4（18 建筑/30 格）、M1（36 建筑/3 物品/184 格）、M2（32 建筑/27 物品/106 格；10 个可攀爬段）。M2 的绳上端 part 用 `blockX/blockY` 锚点归房，不因中心点在框外被丢掉。
- **去重**：存档里有 18 条完全重复的建筑记录（如 BlueSpawn 1 个 grate、S4 的 2 个 jumppad、M1 的 7 种 × 3 条）。加载时按完整 JSON 去重、保留第一条；原档 147 → 129 个唯一建筑。未改磁盘原档。3 个在房间外的物品（coffee/epda/pistol）忽略。
- **保留随机地图通道**：贴模板前为每个门外 3 列×门高、绳井下端/上端开口、vent 入房底部保留保护区；模板在这些格上的方块会跳过，邻近的实体会跳过并计入 skipped。其余内框格用模板块覆盖。贴完后重新 `VerifyReachability`（把可破坏材料视作可通行）和 `VerifyContent`：只要把该房从 BFS 切断/堵了所有通道, 该模板就回滚换下一个。
- **完整实体状态**：新增 `BlueprintLibrary.cs`（读档、去重、归属、归一化平移）、`BlueprintPlacer.cs`（逐房试贴/回滚/安全出生列），`ArenaPlan.BlueprintUses/Buildings/Items`。随机图生成完成后在 `AfterWorldSetup` 用 `MapSave.RebuildBlueprintEntities` 重建：建筑 health、blockPlacedOn 锚点、梯绳 Climbable 的 points/scale/autoSet、物品 condition、枪械、弹药、电池、液体 stacks、super 不损坏等状态，全部复用 MapSave v5–v7 的恢复代码与 Host 的 `SafeNewGO` 注册；梯绳 tracker 加入每 1 秒的 `Server_Announce` 以便后加入玩家。
- **出生安全列**：BlueSpawn 模板在旧固定出生 X 上会有设备/管道。BlueprintPlacer 扫描每房内框的 3 宽安全列（底部 6 格空气且远离 authored building anchor）。本轮 50 种子都是 blue=27 / red=27 列；TeamSpawn 蓝队从最左、红队从最右取；蓝队最后一个安全列留给教程终端。不足时回退旧列。
- **实测统计数据（离线）**：`--bpmany 50`：`BPMANY OK 50 seeds; retried=27; uses=43..57 avg=51.3; bpBuildings=425..711 avg=544.1; bpItems=87..353 avg=184.8`；`coverage Small=2007/2007 Normal=456/456 maxSkippedPerRoomB=16 maxSkippedPerRoomI=9`。即 50 个种子的每个 Small/Normal 房都成功贴上一个模板、两个出生房都套 BlueSpawn，全部通过 Rules/Reachability/Content。**未实机**。
- seed1 (`--bp 1`) 实际：`seed=1 rooms=68 grid=65 links=66 walk=44 crouch=5 crawl=3 barbed=3 rope=11 vents=2 routeRooms=25 routeMid=23 loot=55 fences=3 hallCol=0 tiers=35/11/8/6/5 bpRooms=48 bpBuildings=644 bpItems=146 blueSpawns=27 redSpawns=27`。其中 Small35/35、Normal11/11全部贴到模板 + Blue/Red =48。
- 配置（`BepInEx/config/com.stemfish.randomrooms.cfg`，首次启动 0.8.6 自动新增）：`[Map] UseBlueprints = true`、`BlueprintSaveName = building_map1`。文件缺失/解析失败会警告并回退到旧的无模板空房生成，不会中断 worldgen。
- **怎么测**：重启游戏到主菜单 → F5 →「随机地图」→ 一键 TEST 房，或 F10 → HUD 显示 Host → F9。应看到日志：`[RR] blueprints loaded: save=building_map1 templates=7 ... dupDropped=18`、`[RR] blueprint stamp: templatesReady=7 accepted=48 buildings=644 items=146 ...`、若干 `[RR] blueprint room=... tpl=...`、`[RR] blueprint entities spawn: buildings=644 items=146`、`[CU_ServerPilot] 物品树重建: ...`、`[CU_ServerPilot] 建筑重建: ...`。游戏里检查：Small 出现 S2 吊顶脚手架 / S3 小树 / S4 合金框设备 / S1 物资箱，大中房 M1 平台机架、M2 梯绳；所有 Large/XL/XXL 还没模板保持空房。Blue/Red 出生房有 BlueSpawn 的装饰但人不应该卡住；队色出生/教程终端应在空位。
- 已知待实机检查：模板实体的网格同步（SafeNewGO 后客户端能见全部 40+建筑/27物品）、可交互箱/枪械/电池状态、攀爬绳和梯子的位置（由原模板归一化后平移，不裁剪到框内）、出生房安全列是否仍得合理、模板后门洞边缘有没有看起来夹缝。

## v0.8.5 / 0.21.0 改了什么 — 只留通道灯、修复视野外实体未清

### 1. 自动灯规则（按 2026-12-22 反馈）
- **建筑地图完全无自动灯**：`BuildingMapGenerator.Generate()` 不再调用 `ArenaDecor.ApplyLightingOnly`，`p.Loot=0`、自动吸顶灯 **0**。19 个房间只是钢+合金空壳，所有灯具、箱子和内饰由理鱼在建筑地图里手放。`BuildingMapGenerator.Verify` 现在硬性要求 `p.Loot.Count==0`；`--building` 应输出 `automatic lamps=0 ... loot=0`。
- **正式随机地图只自动放通道灯**：`ArenaDecor.AddLighting` 删除了遍历 `p.Rooms` 的吸顶灯循环，只保留非 Rope `Links` 的 `corridor_lamp`。每条普通/低管仍 `count=Math.Max(1, len/32)` 盏，选空气格（优先 `Y+Height−2`，低管取中间），灯不会嵌在方块里。
- **房间零自动灯**：包括普通房、Blue/Red 出生房和观战大厅，自动灯为 0，留给理鱼的手放灯；每房 `Theme` 为空、`DecorCells=0`，不再有旧主题装饰。
- `ArenaGenerator.VerifyContent` 已改为现行规则：只允许 `lifepodlight` / `corridor_lamp`，任何 `Tag="lamp"` 直接失败；逐 Link 校验通道灯数量、灯格必须是 Air。`--stats` 每个种子都跑这个校验，输出 `autoLamps=…（corridor only；room lamps=0）`。
- **测试**：重启游戏 → F5 →「建筑地图」→ 生成建筑地图。进入房间后应**没有吸顶灯**、墙体正常; 只有你手动摆放的灯才亮。正式游玩：F5「随机地图」→ 一键 TEST 房，或 F10 → Host → F9；已生成地图的通道里应有照明灯、所有房间内顶灯为 0。
- **本轮验证**：主工程编译 0 errors / 2 个既有 warnings（ModUI.hoverStyle、MpGifts._hooked）；`--build` Smoke 输出 `automatic lamps=0 ... loot=0`；`--stats 1000` exit0：`OK 1000 seeds; … autoLamps=52..63 (corridor only; room lamps=0)`，`decorCells=0..0`。1000 种子全部通过 `VerifyContent`（房间灯 0、通道灯齐全）。运行 `--stats 1000`：`& 'C:\Program Files\dotnet\dotnet.exe' run --project 'D:\Projects\STEM_Fish_MOD\CU_ServerPilot\RandomRooms.Smoke' -c Release -- --stats 1000`。

### 2. 反复读档后视野外物资箱没清（堆箱子）
- **根因**：Together 的 `CullWorld.Flip` 会把离开视野的实体 `GameObject.SetActive(false)` 停放。旧 `MapSave` 的 `CaptureBuildings`、`CaptureDecorations`、`DestroyLooseMapObjects`、`ClearWorldEntities` 都用 `Object.FindObjectsOfType<T>()`，它只返回**激活**的场景对象。于是当镜头移开、箱子/建筑/装饰进入 inactive 后，读档清场看不到它们 → 旧箱子留下，重建又生一份，多次读档越堆越多。`Item.allItems` 只覆盖 Start 过的 Item，未首次激活的 Item 也可能漏。
- **修复**：新增 `MapSave.AllSceneComponents<T>()`：用 `Resources.FindObjectsOfTypeAll<T>()` 同时拿 inactive 对象，再过滤 `scene.IsValid() && scene.isLoaded`，**不会碰预制体资产**。`AllSceneItems()` 合并 `Item.allItems` 与 `AllSceneComponents<Item>()`。
- `CaptureItems`、`CaptureBuildings`、`CaptureDecorations`、`DestroyLooseMapObjects`、`ClearWorldEntities` 全部改用这套扫描；所以镜头拉远后保存不会漏掉失活箱子，读档也会先清掉它们。
- 读档日志的 `清空世界实体` 行现在多报 `含失活 N`，你可以据此确认失活对象被扫到。
- **测试**：① 进入建筑地图，在几个房间放一些物资箱/灯/其他建筑，走远让箱子离开镜头（Together 会停放）；再读同一档或另一档，然后走回来，应只有重建的一份，无上一轮残影。② 连续读档 5–10 次，回到原处数箱子/看地图边缘，应不翻倍。③ 走远后保存再读，视野外的箱子也必须还在（说明 Capture 也没漏）。
- 本轮没有启动游戏实测；失活枚举改动已由主工程编译通过验证 API 存在。

## v0.8.4 / 0.20.0 改了什么 — 补齐118种真实建筑实体；手动梯子/攀爬绳

### 1. 建筑实体从 51 补到 118 种
- `BuildingEntityPlacement.GetAll()` 现在包含从正式版 1.1.0 的 `RESOURCE_CATALOG.md` / resources.assets 整理的 **118 个根 BuildingEntity prefab**（无重复；全表可搜索），并保留原来的 51 条中文名/别名。
- 新补：`coil` 线圈、`spentfuel` 废弃燃料、`radbarrel` 核废料桶；以及 crystalbig/massive/medium/mini/small、beartrap、fan、jumppad、piston/pistonleft/pistonright、bouncecap、coldpuff、grate、cactus、leadbush、geyser/lavageyser、grabberplant/grabbershroom、heatfern、spaceheater、glowshroom、fungalibungali、glassshards、gunmine、icestalactite/stalactite、skullcrusher、techball、oilpipe、pussack、bloodsuckerden、sawblade、soundcannon、spikestabber、sidestabber/sidestabberflip、spicevine/spicevineceiling、lorenote、drillpod、highpowereddrillpod、scrapeater、tutorialcraftingbutton、商人与各类敌人/尸体等。完整条目直接 F5「建筑方块」页搜索，或看源码 BuildingEntityPlacement.cs。
- **Lift 校准**：新补的67条中39条能从 WorldGeneration.cs 的 DistributeEntities(..., spawnYOffset) 找到原版偏移，已按原版值填入（coil 2.0、spentfuel 1.875、radbarrel 1.5 等）；其余没有直接生成调用可借用的保留 0.5，可能要按实测微调。
- 新分类：**攀援**（ladder、climbingropeextended、spicevine、spicevineceiling），**敌人**（炮塔、守卫、洞穴蜱虫、棘背兽等），**危险品**（radbarrel、spentfuel），**环境**（geyser、lavageyser、oilpipe），**尸体**（corpse、animalcorpse）。线圈/废弃燃料/核废料桶的 Display 与别名可用「线圈 / 废弃燃料 / 核废料桶 / radbarrel / spentfuel」搜到。
- 仍走同一放置入口：F5 →「建筑方块」→ 搜索 → 左键选中 → 世界空气格**右键**重复放，PgDn 取消。每个 prefab 都须有 BuildingEntity 才会实例化，游戏资源找不到或缺组件会给 ConsoleManager 红字反馈。
- 这批是官方预制脚本本体，没有替它们写额外行为；**未逐个实机验证效果**，特别危险的敌人/机关请先隔离测试。

### 2. 梯子/攀爬绳现在可放，并修复「爬一下梯子消失」
- 根因审计：原版 `Body.HandleClimbing` / `Climbable` **没有**“用一下/爬一下后销毁”的耐久代码。Together 非 Host 客户端有 `LadderStream.SweepGhostLadders`：客户端本地放出的 ladder 若没有来自 Host 的放置包、tracker 的 `was_synced=false`，下一次 sweep 会 `Destroy` 成 ghost；所以旧 `SafeNewGO` 只挂 Tracker 不公告的路径不可靠。且旧表里没有 ladder/攀爬绳可选（51条），用 UI 根本不能放。
- 新 `PlaceAtCursor`：网络局里**仅 Host 可放置实体**（非 Host 给红字并拒绝，避免造本地 ghost）；梯子/攀爬绳在生成时：
  - **梯子 ladder**：以鼠标空气格下边为底，向上倒 `SpriteRenderer.size.y` 格（原版默认预览 29 格）；`climb.autoSet=false; localPoints=false; points={(x,bottom),(x,bottom+height)}; CalculateTotalLength()`。
  - **攀爬绳 climbingropeextended**：高 25 格（与原版 rope 生成一致），points 底→顶，子 Sprite 的 localScale.y = 25/25 = 1；之后通过 Together 的 TrackerClimbableEntity 走 **rope** 同步，不走 ladder stream。
  - 先让 `Climbable.Start()` 跑完一帧后，再 `SafeNewGO(go)` + 取得/添加 `TrackerClimbableEntity` + **立即 `Server_Announce()`**；这样不会在 Start 前重复把同一 Climbable 加入 allClimbables，也不会被客户端当 ghost 清掉。`MapSave.RebuildBuildings` 读档恢复攀爬物时也改成同样延迟注册（旧代码在 Start 前就 AddComponent）。
  - 日志：`放置实体 ladder: ... net=True climb=True climbH=29.0`，随后 `攀爬物网络公告 ladder: points=2 length=29.0 tracker=True`；攀爬绳类似。若仍异常，把这两行 + 后续日志发给理鱼。
- 未验证点：Together 的 LadderStream/Rope 同步与 `allClimbables` 行为只读了源码；本轮没启动游戏实测爬梯/远端客户端。**建议你先用 Host 单机/自己的 TEST 房按按钮放一把 ladder，爬几步看是否还在；再试攀爬绳；再考虑第二位 Together 原版客户端。**

### 3. 测试入口
1. 重启游戏（本轮已停游戏，只是部署了 DLL，下次启动加载）；F5 →「建筑方块」搜索 `线圈` / `废弃燃料` / `核废料桶` / `梯子` / `攀爬绳`，列表总数应为 **118**。
2. 选梯子，在建筑地图房间内从**底部空气格**右键：应站起一截 29 格梯，爬上去下来，梯子仍在。选攀爬绳：应出现 25 格垂直绳，且能爬。
3. 若曾用控制台/旧版 UI 生成 ladder，那些没有新 anchor/climb points 的旧对象不算修复范围：请先删掉重新用 F5 建筑实体页放。

## v0.8.3 / 0.19.0 改了什么 — 芯片掉档、读档残影、橡皮擦三联

### 1. 散落芯片读不出来
- 根因：Together 的 SyncInfoGameObjectTracker 会把同步过的 GameObject 改名成 `SyncInfo(item, id: 144, res: aichip)`；旧 CaptureItemTree 用 `it.name` 当 prefab id，于是读档时 `Resources.Load/Utils.Create("SyncInfo(item, …)") = null`，日志只显示 `创建 3/6 ... 失败 0`。
- v7 修复：CaptureItemTree 一律优先用真正的 `Item.id`；旧 v6 存档读入时 `NormalizeItemId()` 从 `res:<prefab>` 恢复 aichip / capacitorchip / kineticchip 等，再做预制体查找。缺失/失败现在计入“失败（缺失预制体 N）”，并单独列出缺失 id。
- 旧 v6 存档不必重截：加载时会打 `旧存档物品 id 修复: SyncInfo(…) → aichip`，随后应 `创建 6/6`（视你的物品数）。
- 新保存仍写容器树、溶液、condition、弹药、Super 不损坏等 v6 字段；`SaveData.version` 仅升到 7。

### 2. 加载存档后地上莫名多出掉落物
- 根因：旧 ClearWorldEntities 用 `be.health = -100f` 标成已死；BuildingEntity.health setter 会调用 `CheckDamage()`，触发 `itemsDropOnDestroy / alwaysDrop` 同步掉宝，而当时的物品清理循环已经跑过，所以掉出的新物品留在了世界里。
- 修复：清场改成直接 `Object.Destroy(be.gameObject)`（不写 health），并在清建筑后再扫一次物品根树/容器子树/DecorTag 与剩余 BuildingEntity，回收任何同步掉出的实体；日志 `清空世界实体: 物品子树+装饰 X（含二次清扫 Y），建筑 Z…未触发建筑销毁掉落`。没有重写游戏整体 Read/Write 规则。

### 3. 橡皮擦擦建筑实体和散落物品
- F5 →「建筑方块」→ 勾 **橡皮擦（方块 + 建筑实体 + 散落物品）**，右键拖动：刷子覆盖的 (2r−1)² 格内同时清掉世界方块、所有 `BuildingEntity` 实体、散落 `Item` 根树（含容器本体+容器内物品/溶液）。
- 用世界坐标在方块刷子范围内判定：实体判断 transform.position 是否落在 tile 对应范围；物品从每项向上找根 Item 后只 Destroy 根。
- **不误删**：玩家 `GetAllItems()+GetAllWearables()` 整个库存祖先链跳过（手持/穿戴/包内都保护）；DecorTag 幽灵装饰不归这个橡皮擦（继续用「装饰橡皮擦」）。
- 清理在 SetBlock 之后执行，所以 SetBlock→ChunkUpdated→CheckSeating 刚掉出来的物品也能被同一次扫描收走；红框上会显示 `橡皮擦：方块 / 原版建筑实体 / 散落物品（含容器内容）`。
- 日志：`[CU_ServerPilot] 橡皮擦 x,y 刷子r: 建筑实体 N 个、散落物品根树 M 棵`。

### 测试
1. 重启游戏进有旧 `building_map1.json` 的存档：应看到旧芯片 id 修复日志、物品重建 6/6（若原档是6），芯片可拿起/放回，无“预制体不存在”。
2. 在存档里丢了几个箱子/芯片/建筑和建筑掉出的物品后读同一个档：旧建筑消失、没有上一轮掉宝残影，原档所有已存物品/容器内容回来。
3. F5→建筑方块→勾橡皮擦→右键对着有方块+灯/植物+地上散落物的区域：三者同时消失；对着自己背包/手里物品试不应被删。红色框应带上述 caption。


## v0.8.2 / 0.18.0 改了什么 — 「其他建筑实体」放置模块

- 位置：F5 →「地图编辑」→ 上半「方块列表」下面、「背景装饰（幽灵装饰）」上面，标题 **其他建筑实体（原版 BuildingEntity）**。
- **不是 DecorSpawner 幽灵**：这是原版 `Resources` 里的 51 个真实预制体，保留原脚本、碰撞、光照。设备/箱子放下去是真的可交互箱子；地雷、铁丝网会正常生效。
- 分类：**照明** 3（照明灯 `lifepodlight`、发光水晶 `emissivecrystal`、发光蘑菇 `mushlight`）；**植被** 29（发光草 `glowplant`、地菱树 `geotree`（搜「地生树」也命中）、石生花、垂麦、水芦、香蕉草、棕蘑菇、猩红灌木、猩红树、枯灌木、冰笋、蘑菇树/平台/落盖菇、沙玫瑰、壁花、炮果草、石笋、7 种水晶、损坏钻探舱等）；**机关** 3（地雷 `landmine`、铁丝网 `barbedwirefence`、格栅 `grate`）；**设施** 16（物资箱 `containercrate`、医疗箱 `medcrate`、食物箱 `foodbox`、空投舱、维生舱箱子/加热器/淋浴器/泵、熔灯草、充电站、医疗站、终端、生物识别终端、加固门、舱门、电梯）。
- 搜索：支持中文名、原版 prefab id、类别、别名（例：地生树 / 树 / lamp / 灯 / mine / 水晶）。左键条目即选中（立刻互斥清掉幽灵装饰/刷子/魔法棒/液体填充等光标），**右键世界空气格放一个，按住拖动每 0.15 秒最多一次（同格去重）**，PgDn 退出。鼠标在面板内不会放置。
- **预览**：实体光标激活时，鼠标所在空气格会显示 **亮品红 3px 方格边框 + 名称/类别/「右键放置 / PgDn 取消」**（区别于普通刷子青色、橡皮擦红色、魔法棒金色）；纯本地 IMGUI，不发送客户端。
- 放置实现：`BuildingEntityPlacement.PlaceAtCursor`。要求光标格是空气；在周围 8 圈按近到远找一个实心格作 `BuildingEntity.blockPlacedOn`（找不到会拒绝，避免 `requireGround` 的 `CheckSeating` 下一帧把血设 0 自毁）。落点 `x=格.x+0.5−512`，`y=格.y−512+Lift`；Lift 沿用原版生成偏移（发光草 1.25、地菱树 3.0、地雷 0.4、铁丝网 4.8、照明灯 0.5 等）。`Instantiate(prefab, pos, prefab.transform.rotation)` 保留原朝向（LifePodLight 原生 Z=180° 朝下）。
- **客户端可见**：Host 用 `Together.NetObjectRegistry.SafeNewGO(go)` 注册原版预置，走 Together 的原版实体同步；理论上无需客户端装 CU_ServerPilot（未双客户端实测，只离线编译过）。日志 `[CU_ServerPilot] 放置实体 <prefab>: pos=... anchor=... net=True display=...`。
- 风险/边界：51 条里多数在原版资源目录里是 BuildingEntity，但仍未逐个实机验证行为；如果缺组件/资源会反馈「不存在 / 不是建筑实体」而不是生成。`climbingropeextended`/`ladder` 等 Climbable 类不加进此模块（它们需要额外 Tracker 逻辑，旧幽灵装饰仍可用但不等同真实实体）。改版只加放置模块，没改 MapSave：真实 BuildingEntity 仍由既有 `CaptureBuildings` 自动入档。不要拿地雷/铁丝网在自己脚下试；可先用空房间和发光草/机架类验证。
- 验证：主 DLL 编译 0 errors / 2 个既有 warnings（ModUI.hoverStyle、MpGifts._hooked）；`--building` Smoke 仍 `BUILDING OK rooms=19 ... lamps=91 ... loot=91`。

### 测试这个新模块
1. 重启游戏（F5 窗口仍是 680×860），进入地图（建筑地图或随机地图都可以）后按 F5 →「建筑方块」页。
2. 向下滚过「方块列表」，看到「其他建筑实体」标题、搜索框和 51 项列表；它位于「背景装饰」之上。
3. 点「[植被] 发光草 (glowplant)」或「[植被] 地菱树 (geotree)」— 鼠标回世界，在房间地板上方的空气格应出现亮品红一格框和说明。右键一次应出现原版植物；按住右键可拖动连续放（0.15秒/格）。
4. 试搜索「地生树」「lamp」「照明」「mine」，选照明灯放到天花板附近看是否朝下；选地雷放远一点检查它真的可触发；选铁丝网看它是否不再自毁。若日志 `net=True` 是 Host 已发原版同步；可让未装 CU_ServerPilot 的 Together 客户端看是否也能看见。
5. PgDn 退出实体模式；或切去选方块 / 幽灵装饰 / Spawn / 液体填充，实体模式应自动取消。预览只在本地。

## v0.8.1 / 0.17.0 改了什么

### 1. noclip 飞行时传送不再被拉回
- 根因：`ConsoleScript.Update` 在 noClip=true 时每帧执行 `noClipPos += ...; body.transform.position = noClipPos;`。之前只做了 ForceStand + `Server_TeleportCharacter(pos)`，没改 ConsoleScript 的缓存坐标，下一帧就会被旧 `noClipPos` 写回。
- 修复：`TeleportToRoom` 和 `EnsureTeams` 传送后调 `SynchronizeNoClipAfterTeleport(pl,pos)`。仅当 `ConsoleScript.instance != null && noClip` 时把 `noClipPos`、`body.rb.position` 和 transform 同步到目标点（不关飞行，不清状态）。
- 日志新增 `noclip=True/False`：`[RR] teleport ... standing=True->True noclip=True`、`[RR] team blue ... noclip=True`。
- 非 noclip 的步行/布娃娃 ForceStand 修复保持原样。

### 2. 建筑方块页：矩形填充（魔法棒）
- F5 →「建筑方块」→ 选一个方块 → 勾选 **「矩形填充（魔法棒）：左键点左上角 → 左键点右下角（对角）→ 用所选方块填满」**。
- 左键第 1 下选第一角（金框+橙色角标），移动鼠标实时显示选区与宽×高=格数，左键第 2 下立即按两角的矩形并集填充；先后点左上/右下或对角都行，坐标自动取 min/max。右键只取消当前矩形并保持魔法棒模式；PgDn 退出全部编辑。
- 在面板内部的点击不会选角/放方块；要先选方块，没选会反馈“请先在下方方块列表选一个方块”。可连续框选下一块。
- `MapEditor.FillRect` 直接写 `worldBlocks`（不走逐格 SetBlock，不会撞 Together 的 96 格队列上限），只刷新受影响的 64×64 chunk，并调用 `UpdateChunkVisibility`；Host 联机时把 `Together.WorldChunkSync.Server_ChunkHashes` 清成新数组让原版哈希同步重发。单次上限 500000 格；越界自动 clamp 到地图边界。
- 填充后不直接清空液体：方块按原版读取路径会随流体自行处理后续，未做快照/撤销。需要撤回可擦除或用存档。
- 原「刷子半径 1~8」普通放置/右键拖动擦除仍保留。切换方块/装饰/生成光标会互相关掉，避免同一次左键触发两个模式。

### 3. 世界格边框预览（纯本地）
- 在 F5 面板显示、鼠标在游戏世界中时，ModUI 每帧用 Camera.main 把世界格投回 IMGUI 屏幕坐标描边：
  - 普通放置：**亮青色框**，范围与刷子一致（bp ± (r−1)）。没选方块不画。
  - 橡皮擦：**红色框**。
  - 魔法棒：**金黄色框**；选了第一角后显示整块选区的半透明金色底 + 粗金框 + 橙色第一角小框 + 尺寸提示。未选角时仅框住鼠标当前格。
- 鼠标在面板矩形内时（`IsMouseOverModWindow`）不画世界预览，普通右键刷子也不会误触放置。
- 只改本地 IMGUI，不改地图/不同步客户端；隐藏面板、不在编辑模式、无世界时不会画。尚未实机核对像素级对齐（相机缩放/翻转如果偏差请告知）。

### 4. UI 尺寸与排版
- F5 窗口 500×640 → **680×860**；8 个页签从一行 6 个改为 **4 列 × 2 行等宽**，不再挤成一排；滚动区可用高度 560→748。
- 字体整体放大：正文 13→15、小字 11→13、按钮 12→14、标题 14→19，窗口 13→15；输入标签宽度 44→56。
- 滚动区加高：初始物资 250→280、Spawn 220、物品液体 110、建筑方块 220、装饰 150、Moodle 200、存档 190、选中目标 86。
- 其它旧功能未重写，只改了尺寸/布局相关参数。

## v0.8.0 / 0.16.0 改了什么

### 1. 两张地图都真正留在 Tutorial「沙盒模式」
- 不再调用 `TutorialHandler.EndCourse()`、不再禁用 TutorialHandler。原版多人 Tutorial 会自己进入 `SandboxCourse`；沙盒开场会先把角色移到 y≈−106、生成终端、再进入自由沙盒。
- `AfterWorldSetup` 之后用 `WaitForSandboxThenPlace` 等 `activeCourse is SandboxCourse` 且开场序列结束（终端已生成、armSpeed=1、handPos=0、无 grab/objectToCreate）才清零队伍索引并 `EnsureTeams`。等待期间不传送、不因为每次 Update 反复分队。
- 沙盒结束后把 `TutorialHandler.lastSpawnedObject`（终端）移到蓝出生房左边；之后用终端里的 `~` 控制台。TutorialHandler **保持 enabled**，SandboxCourse 保持 active，`activeCourse.GetType().Name == SandboxCourse`。
- 日志：`[RR] sandbox gate: active course=SandboxCourse...` → `sandbox opening sequence finished; TutorialHandler+SandboxCourse are kept alive (real sandbox mode).` → `team blue ... -> -474.0,-10.0` → `sandbox gate open; teams placed; TutorialHandler enabled=True; activeCourse=SandboxCourse` → `sandbox terminal moved to Blue spawn room...`，同时聊天发 `Sandbox ready...`。
- 如果 30 秒没有等到课程或序列没结束，会明确 warning 并临时继续（不会永远挂死）。若卡住把 `[RR] sandbox gate timeout...` 那行发给作者。

### 2. 传送被瞬间拉回：先站直，再传送
- 根因：Together `NetBody.SetBodyPosition(pos)` 在 `body.standing == false`（倒地/布娃娃）时只移动 `limbs[1].rb` 等肢体的 Rigidbody，不写 `body.transform`；物理约束马上把肢体拉回原位置，看起来像传送失败。
- 修复：`TeleportToRoom` 与 `EnsureTeams` 调用 `pl.Server_TeleportCharacter(pos)` 前，若 `!pl.body.standing` 先 `pl.body.ForceStand()`（Together 同步扩展，立刻 `standing = true`），并设 `forceWalk = false`；传送后日志带 `standing=旧->新`。例如之前倒地再点按钮会打 `standing=False->True`；若本来站立是 `True->True`。
- 沙盒开场/等待 gate 期间，按钮不会真的传送，只提示「沙盒正在初始化…」。等就绪再点。
- 如果传后仍然被拉回，把 `[RR] teleport ... standing=?` 与相邻 `cpuadv beat host ... player=...` 一起贴回；说明还不是 standing 这一因素。

### 3. Spawn 页：世界液体填充（与旧的“加入主手容器”并存）
- 位置：F5 → Spawn，最下面新增「世界液体填充（实体 liquid，Host；右键点世界一次 / PgDn 取消）」。上方旧的「液体（点击=加入主手容器）」没动。
- 7 种是游戏流体 byte：1 水、2 荧光藻、3 原油、4 树汁、5 污水、6 岩浆、7 猩红垢泥。默认当前是 **3 原油**。点液体名字即选中并自动开启 Floodfill；之后右键点空气一次，走原版 `FluidManager.main.StartFill(bp, id, 2048)` + `RenderFluids()`。只在空气且无液体处生效；原版 Floodfill 只向下和左右、不向上；找到超过 2048 格会整次放弃（反馈会提示）。液体随后由 Together 原本的 Host 权威模拟流动并原版同步给客户端，不需要手动搬 fluid。
- 两个模式是同一行的 toggle：
  - **Floodfill**：右键一次填一片（原版算法，max 2048）。
  - **单格（带物理）**：右键一次只 `SetLiquid(x,y,id)` 一格，然后 `RenderFluids()`，下一 tick 由原版液体物理自动下落/侧流。不是悬浮、不是静态贴图。
- 仅 Host（`Net.IsRunning && Net.IsServer`）能施放；右键只响应一次按下（不按住连发）。点其它放置模式、切换页签或 PgDn 会退出液体填充，避免双重输入。用旧列表往主手容器加液体仍是原功能。
- 原版液体 byte 和 75 个物品液体 key 是两套东西，此面板用的是上面的 byte 映射。

### 4. 装饰对无 mod 客户端是否可见？
- **当前 DecorSpawner 的「装饰」不能。** 它们只在房主本地 Instantiate 后 `ProcessAsDecor`（关碰撞/重力/交互 + `DecorTag`）；同步是聊天前缀 `[CUSP-DECOR]` 的 JSON，只有也装了 CU_ServerPilot 的 `DecorClient` 会重建。原版 Together 客户端只是把它当普通聊天消息忽略。多层自定义贴图/幽灵态装饰也不在原版实体缓存表里。
- **无 mod 唯一稳的路线是原版数据**：(a) 原版 0..42 方块写入 `worldBlocks` + `UpdateChunk` → Together `WorldChunkSync` 以原版 tile 同步给所有客户端；(b) 原版已有的 prefab（如 `lifepodlight`、树木、箱子等）由 Host `Together.NetObjectRegistry.SafeNewGO(go)` 注册→走原版实体同步，客户端会当作正常实体（会带原版碰撞/交互，不是幽灵装饰）。当前 RandomRooms 生成的灯/物资/梯子走的是 (b)（尚未真两客户端实测）。`DecorSpawner` 这轮没改，仍是双端插件方案。

## 仍然有效的 v0.7 规则
- 随机地图 5 层：RowFloor={90,260,430,600,770}，SpawnFloor=430（SpawnBand2），MinRouteIntermediateRooms=6，仅灯、不放旧内饰/物资。
- 五档 Small28×24 / Normal44×36 / Large64×52 / XL92×68 / XXL116×80；Walk/Barbed 高8–12，Crouch4，Crawl2；全金属包壳；水平通道≤130；竖井只连 Small、每房≤1根、宽5；通风支管宽3；VerifyBalance 左右公平。
- 建筑地图 19 间：2 出生点（id0 BlueSpawn / id1 RedSpawn）+ 1 观战区（id2 AuthorLounge）+ Small id3–6 / Normal id7–10 / Large id11–14 / XXL id15–18，各4间整齐排列。
- F5「建筑地图」一键生成，自动存 `BepInEx/plugins/CU_ServerPilot/saves/building_map_blank.json`（会覆盖同名）；manifest 写 `BepInEx/plugins/CU_ServerPilot/building_map_manifest.json`，design 另有 `building_map_v0.7.png/tsv/_manifest.json`。装修后请另存新名。
- 面板：F5 开关；F10 主菜单起本机 TEST 房（127.0.0.1:7790，随机 rr 密码在日志）；F9 请求 Tutorial 地图。

## 测试步骤（重启游戏后）
1. 完全退出再重启；确保加载 **CU_ServerPilot 0.20.0 / RandomRooms 0.8.4**。DLL 200704 B，SHA256 `54D13CC5141C28AEEAEA572B69EC1AC8387EB5021919278024BD3A9B807E294B`。
2. 主菜单 F10（或 F5→任一地图页一键）起 Host → F5 →「建筑地图」→生成（已有 Host 就「已有 Host：只请求建筑地图」）。等 10–30 秒。
3. 看日志确认真正沙盒：有 `active course=SandboxCourse`、`sandbox opening sequence finished`、`sandbox gate open ... TutorialHandler enabled=True; activeCourse=SandboxCourse`；然后才有 team 日志。进入后你应能在沙盒自由活动/用终端，地图空白房内可装修。
4. 点 16 个传送按钮跨房；日志看 `[RR] teleport ... standing=True->True`（或 False->True）。检查是否还拉回、是否在目标房。若仍回拉附日志。
5. F5→Spawn→最下面世界液体填充：选原油（自动 Floodfill）→在空地右键；看是否一片原油向下/侧流。点「单格（带物理）」→右键空气一格→看是否只放 1 格并开始受物理下落/侧流；PgDn 退出。对照上方旧「加入主手容器」仍正常。
6. 随机地图也可 F9 走同一沙盒入口；确认同样先沙盒后分队（不是旧版进地图即禁止 Tutorial）。
7. **noclip 传送**：在沙盒终端开飞行模式（noclip）→ F5→建筑地图→点任意房间按钮。应停在新房间不再下一帧回原位；日志 `[RR] teleport ... noclip=True`。再按原方式关掉 noclip 确认角色落地正常。
8. **魔法棒 fill**：F5→建筑方块→选「钢板」→勾选矩形填充→左键地图上一个格（变金框+橙角标）→移到另一角（金框框选整块）→左键确认。看整块填满、chunk 刷新完整；右键可取消当前选区，PgDn退出。再试不同方块（空气/玻璃）、反向从右下到左上、框到地图边界。日志会写矩形填充坐标和格数。
9. **边框预览**：普通模式移动鼠标看是否亮青框随刷子半径缩放；切橡皮擦看红框；魔法棒看金框/选区尺寸。面板上移动鼠标不应留下世界框/误放。若描边偏了请给截图与当前分辨率/相机缩放。
10. **UI**：F5 看窗口是否 680×860、8 页签是否4列2行；逐页检查文字无溢出/按钮可点。新 UI 没有实机截图，只能纸上确认。

### 日志
```powershell
Select-String -Path 'D:\Steam\steamapps\common\Casualties Unknown\BepInEx\LogOutput.log' -Pattern '\[RR\]' | Select-Object -Last 70
```

### 离线回归（本轮实际跑过）
```powershell
& 'C:\Program Files\dotnet\dotnet.exe' build 'D:\Projects\STEM_Fish_MOD\CU_ServerPilot\CU_ServerPilot.csproj' -c Release --no-restore -v:q
& 'C:\Program Files\dotnet\dotnet.exe' run --project 'D:\Projects\STEM_Fish_MOD\CU_ServerPilot\RandomRooms.Smoke' -c Release --no-build -- --building
```
编译 exit0，0 errors / 2 旧 warnings（ModUI.hoverStyle、MpGifts._hooked）。Smoke：`BUILDING OK rooms=19 ... lamps=91 ... loot=91`。

## MapSave（v6，0.15 已修，保留）
- 容器本体也是 Item（Item.Awake cont=GetComponent<Container>）；v6 CaptureItemTree 递归 parentIndex，连容器本体一起存，`parentIndex` 恢复树结构；Clear/Rebuild 按根容器清/建子树。
- 存/恢复：condition、favourited、WaterContainerItem.stack 每条液体、AmmoScript.rounds、枪械弹匣、BatteryItem.maxCharge、SuperItemTag（lockDurability/noGravity，容器本体/孩子都存）、Container.itemsVisible；强制附着兜底 `ForceAttachRestoredChild` 处理嵌套/重量拒收/距离限制。
- 玩家物品栏不存（按用户要求）；DecorTag 的液体/不损坏还没存；旧v5以前无容器本体不能补。
- 完整审计：[MAPSAVE_AUDIT.md](../MAPSAVE_AUDIT.md)。

## 待实机验证 / 风险
- 本轮没有启动游戏：沙盒等待条件、终端挪位、ForceStand 传送修复、FluidFillTool UI 都需要你在游戏里确认。
- 若 `sandbox gate timeout`：发那行 warning + 相邻 [RR] 日志。若 team 仍出现在沙盒脚本前或拉回，同样附日志。
- Floodfill 一块可能 2048 格，大量液体会卡一下，正常。单格是继续物理流动，不会停在原格。
- 装饰物无 mod 不可见的现状与限制见上，不宣称本轮已改成跨客户端。
- 旧 v0.6 的 ArenaDecor.cs 仍在仓库里，仅参考；当前随机地图只铺灯。

源码：`RandomRooms/RandomRoomsPlugin.cs`、`FluidFillTool.cs`、`ModUI.cs`、`MapSave.cs`、`BuildingMapGenerator.cs`。
