# MapSave 存档模块审计（CU_ServerPilot 0.24.0 / MapSave v7）

> 方法：反编译游戏 / Together 源码核对 + 主工程编译通过（0 errors / 2 个旧 warning）。**没有启动游戏做实机存档/读档测试。**

## v0.24.0 — 分房存档物品坐标二次平移修复

- `MapSave.CaptureItems` 本身能正常抓到全部散落物（47条，其中44件在房间内）；真正错误的是 `RoomBlueprintRuntime.CaptureRoom` 写 room_blueprints 时漏把 `BlueprintItem.x/y` 转成相对内框坐标，套模板 `BlueprintLibrary.ShiftItem` 再加回时二次平移。已在 CaptureRoom 补 `+=512−IX0 / +=512−Floor`，并修已保存的15个房间文件；修后44件坐标与旧 building_map1 完全一致。
- `MapSave.SaveMap` 末尾：当前若在建筑地图，自动 `SaveAllRoomBlueprints()` 把整图保存同步到逐房文件（`SaveRoom→CaptureAllNow`，无递归）。日志 `整图保存后已同步分房模板: N/19`。
- 旧 `saves/building_map_blank.json` 中被二次平移的47条 items 未回写修改（已备份 `.cache/recon/v559/pre_item_relative_fix/building_map_blank.before_item_fix.json`）。

## v0.23.0 — 撤回快照（同 MapSave v7，不改文件格式）

- 新增 `UndoManager`：每个世界最多 8 个内存快照，通过 `MapSave.CaptureAllNow()` 取同 v7 全量载荷；操作前入栈，Ctrl+Z/按钮调 `MapSave.ApplySnapshot(data)`，不写存档文件。连续鼠标拖动一次只入栈一次；换世界/读档清空。
- `ApplySnapshot` 顺序：worldBlocks 写回→RefreshChunks→失效 Together 区块 hash→RestoreFluids→ClearWorldEntities→RebuildItems→RebuildDecorations→RebuildBuildings。`CaptureAllNow` 是全量 Capture，含方块/流体/建筑/物品(容器树)/装饰。玩家物品栏仍按既有规则跳过。
- 挂钩：MapEditor 放块/擦掉/矩形填、BuildingEntityPlacement 放实体、DecorSpawner 装饰生成/擦除、FluidFillTool 填液、ConsoleManager 生成物品。未实机验证 Ctrl+Z 焦点、`ApplySnapshot` 是否完整产生预期撤销。
- 新增房间级存档 `room_blueprints/<name>.json`：只读内框相对坐标，截取自 `CaptureAllNow`；建筑按 anchor blockX/Y 归房；物品按根中心归房并保留 parentIndex 子树；液体 slices 进 fluidsBase64。

## v0.21.0（CU_ServerPilot 0.21.0）失活对象清理/捕获

- **根因**：Together `CullWorld.Flip` 会把离开视野的实体 `SetActive(false)` 停放。旧 MapSave 的 CaptureBuildings / CaptureDecorations / DestroyLooseMapObjects / ClearWorldEntities 使用 `Object.FindObjectsOfType<T>()`（仅激活对象），于是 inactive 的物资箱/建筑/装饰不会被清，每次加载重建又一份。
- **修复**：`AllSceneComponents<T>()` 用 `Resources.FindObjectsOfTypeAll<T>()` 再过滤 scene.IsValid && isLoaded（排除预制体资产）；`AllSceneItems()` 合并 allItems + 场景 inactive。Capture/清场全部改用它，未改玩家库存规则。日志新增 `含失活 N`。
- **验证**：编译通过；未实机。

## v0.20.0（CU_ServerPilot 0.20.0）重新公告攀爬物

- **梯子/攀爬绳重建顺序**：旧 `RebuildBuildings` 在 `Instantiate` 同帧就 `SafeNewGO`+`AddComponent<TrackerClimbableEntity>`，会在 `Climbable.Start` 之前把对象加入 `Climbable.allClimbables`，随后 Start 又加一次（重复/残留引用）。现改为先让 Start 跑完一帧，再 `SafeNewGO`→`TrackerClimbableEntity.Server_Announce()`（`RegisterRebuiltClimbableNextFrame` 协程）。与 `BuildingEntityPlacement.PlaceAtCursor` 新放置路径一致。
- 存档字段没有新增（仍 v7）；BlockX/Y anchor 与 Climbable 重载数据仍照 v5 保存/恢复。

## v7（CU_ServerPilot 0.19.0）修复

- **芯片丢失根因**：Together 的 SyncInfoGameObjectTracker 把已同步 GameObject 的 name 改成 `SyncInfo(item, id: 144, res: aichip)`；旧 CaptureItemTree 用 `it.name` 当 id。现改用真实 `Item.id`，并加 `NormalizeItemId()` 让旧 v6 存档从 `res:` 段恢复真实 prefab；缺失预制体计入失败并单独打日志。实测证据来自 `saves/building_map1.json`（3 个 SyncInfo 名字的 chips，旧日志创建 3/6 且失败0）。
- **读档掉宝根因**：旧 ClearWorldEntities 设 `be.health=-100f` 触发 BuildingEntity`CheckDamage()` → 同步 Instantiate `itemsDropOnDestroy / alwaysDrop`；旧物品清理循环已经跑完，所以读档后地上多出掉落物。现直接 Destroy GameObject（绝不写 health），并在之后二次 `DestroyLooseMapObjects`+建筑扫描回收同步掉落；玩家栏与 DecorTag 不碰。
- **橡皮擦**：`MapEditor.EraseAtCursor` 先循环 `world.SetBlock(...,0)`，再在同一个 (2r−1)² 刷子世界矩形内销毁 `BuildingEntity` 与 `Item` 根树（根+容器内容），使用 `MapSave.IsInventoryOrDecorItem` 跳过玩家库存祖先链和 DecorTag。取根后按 GameObject instanceID 去重，不重复 Destroy。
- 新写 `SaveData.version=7`（v4/v5/v6 旧存档读入可兼容，v6 的 SyncInfo id 会自动修复）；v6 原有容器/溶液/condition/Super 等字段不变。

## 结论

v6 修复了「地图散落容器及内容不入档」的根因，并保留 v5 的修地灯/梯子/方块同步等修复。

### v6：容器树、液体、不损坏状态

- **根因纠正**：`Item.container != null` 是「这个 Item 自带 Container 组件」（容器本体），不是「它在容器里」。旧 CaptureItems 用这个条件跳过，结果漏掉所有容器本体，还把容器里的子物品当作地面根物品单独存。旧审计说「容器内物品不入档」是误读，已作废。
- **判断父容器**：用 `Item.ParentContainer()` / `TryGetParentContainer(out Container)`（看 transform.parent 上的 Container 组件）。
- **CaptureItems 改为递归树**：地面容器本体是根，沿 `transform.childCount/GetChild` 递归所有子 Item（可嵌套）；每条 ItemSave 新增 `int? parentIndex`（指向同一 items 数组的父项），`bool? containerItemsVisible`；v6 JSON 的父永远排在孩子前。
- **每个节点（包括容器本体）都保存**：id,x,y,rot、condition、favourited、AmmoScript.rounds、GunScript 字段、BatteryItem.maxCharge、WaterContainerItem.stack（liquidId+amount）、isSuper/superLockDurability/superNoGravity（**不损坏/无重力状态**）。因此放在箱子里的瓶子液体、弹药和超级物品标记都能保存。
- **玩家物品栏不存**：对每个 Body 取 `GetAllItems()` + `GetAllWearables()` 得根集合；任意 Item 沿 transform.parent 祖先链若碰到集合中的 Item（或自己就是）就跳过整棵玩家物品树。手持、穿戴、背包里的都在范围内；另外用祖先 DecorTag 检查跳过装饰。
- **ClearWorldEntities 同步改**：不再用 `it.container != null`；玩家物品树与装饰不碰；地图容器本体及其孩子整树清掉（Destroy 根对象，孩子随根销毁）。旧代码会留下旧容器本体。
- **RebuildItems 三阶段**：
  1. 逐个 Utils.Create 所有 ItemSave（容器本体+孩子）并恢复各自 condition/Super/液体/弹药/电量，容器则先恢复 itemsVisible。
  2. 按 parentIndex 把子物品装回父 Container。正常顶层容器直接调原版 `Container.LoadItem(child)`（也走 Together 的 Harmony prefix）；对嵌套容器（正常玩法不能装的有内容容器）或 LoadItem 拒收的，回退到 `ForceAttachRestoredChild`，等价复制 LoadItem 的状态变换（SetParent / rb.simulated=false / SpriteRenderer.enabled/sortingOrder / localEulerAngles / Wearable.ClearSprites / Container.UpdateItemLight）。
  3. 父子完成后，Host 时对**每个创建的物品**（根+孩子）调 `NetObjectRegistry.SafeNewGO(go)`，模拟 Together 服务器 LoadItem 后对被装入物品的注册；离线不调用。
- **兼容**：SaveMap 写 version=6；v4/v5 旧 JSON 没有 parentIndex 时按根物品走原逻辑。若读旧存档的 Containers 是旧 bug 保存的（没有容器本体），当然无法凭空补回。
- 日志新增：`[CU_ServerPilot] 捕获物品树: N 条（容器内子树 M 条）` 与 `物品树重建: 创建 x/y，容器内子树 linked，强制附着 forced，失败 failed，联网注册 n`。

## v5 的修复仍有效（简明）

1. BuildingEntity.blockPlacedOn 锚点保存/恢复（灯、箱、梯子、requireGround 不再读档自毁）。
2. Climbable.points/autoSet/localPoints/totalLength/scale，梯子/绳索形状保留；Host 再 TrackerClimbableEntity.Server_Announce。
3. world.realTimeElapsed 恢复。
4. RestoreFluids 后立即 FluidManager.main.RenderFluids()。
5. RefreshChunks 后 Together.WorldChunkSync.Server_ChunkHashes = new uint[32,32] 让客户端下次上报重新哈希补块。
6. 重建后 Together.SafeNewGO（v6 扩展为全部物品节点）。

## 仍未覆盖 / 使用边界

- **不作完整玩家快照**：玩家栏/装备/手持按用户要求不保存；读档不会移除玩家现有栏内物品。地图上的一些物件若是从玩家背包取出再存盘，只保存当时的 Item 状态。
-  decorations / DecorTag 仍只有 id,x,y,rot；ProcessAsDecor 禁用 Container/SuperItem 等组件。需要液体/不损坏状态的容器请按普通地图物品摆放，不要 DecorTag 化。
- 部分脚本内部计时、穿戴外观、武器改装附件细节、尸体/粒子等不保证。
- 地形液体按整块 byte 数组存/恢复并立即重绘；Together 客户端按常规流体同步循环补发，未做大规模液体稳定性实测。
- 本轮未实机验证：以下优先测：1) 普通箱里放物品+液体瓶(有水/混合液)+Super 容器/孩子，保存后改东西再读；2) 嵌套容器及空容器；3) 玩家背包/手持读档保持不丢；4) Host+客户端看新重建容器及内容是否同步显示；5) 旧 v5 存档兼容。

## 源码入口

- MapSave.cs: SaveData.version=6；ItemSave.parentIndex/containerItemsVisible；CaptureItemTree / CaptureItems / GetPlayerInventoryRoots / IsInventoryOrDecorItem；ClearWorldEntities；RebuildItems；ForceAttachRestoredChild；v5 的 BuildingSave/Climbable/RestoreFluids/InvalidateServerChunkHashes。
- Item.cs: Awake 设置 cont=GetComponent<Container>()，ParentContainer()/TryGetParentContainer；Container.cs: LoadItem/itemsVisible/UpdateItemLight；Body.cs: GetAllItems/GetAllWearables/GetAllItemsThorough；Together item sync prefix: Container_LoadItem_MultiplayerPatch。
