# PVP 管理模块 — 侦察报告（纯分析，未动代码）

> 反汇编对象：KrokMP（KrokoshaCasualtiesMP.dll）+ 游戏本体 Assembly-CSharp.dll
> 结论先行：**PVP/队伍/出生点的所有核心开关都在 KrokMP 的 `KrokoshaScavMultiplayer.rules`（静态 GameRules 结构）里，直接改字段即可生效并被 delta 同步到客户端。**

---

## 1. 核心数据结构：KrokoshaMultiplayerGameRules

`KrokoshaScavMultiplayer.rules`（static 字段，ValueType 结构体实例）承载全部服务器规则：

### PVP / 队伍相关字段（本模块目标）
| 字段 | 类型 | 含义 |
|---|---|---|
| `Teams` | bool | 队伍系统开关 |
| `PVP` | bool | PVP 总开关 |
| `PVPCombatDismember` | bool | PVP 可断肢 |
| `PVPMoodDebuff` | float | 击杀队友/玩家心情惩罚 |
| `PVPDamageMultiplier` | float | PVP 伤害倍率 |

### 出生/复活相关字段
| 字段 | 含义 |
|---|---|
| `Permadeath` | 永久死亡 |
| `ReviveOnNextLevel` / `ReviveFromTrader` | 下一层复活 / 商人复活 |
| `RespawnKeepInventory` / `RespawnKeepSkills` | 重生保留物品/技能 |
| `LateJoinAllowed` / `LateJoinSpectate` | 迟到加入/观战 |
| `LayerFinishKeepXOffset` | 层级切换保持 X 偏移（出生点） |
| `SavePlayerState/Inventory/Position` | 存档范围 |

**关键机制**：GameRules 自带 `Write(NetDataWriter, List, IDeltaPacketBase)` / `Read(NetDataReader, BitArray)` 网络同步 + `ConvertToSerializableDict` 序列化 —— **运行时改字段会自动 delta 同步到所有客户端**。

---

## 2. 队伍系统真相：队伍 = 玩家颜色

- `NetPlayer.plrcolor`（`Color24` 结构）就是**队伍标识**
- `NetPlayer.IsInSameTeamAs(NetPlayer other)` 的全部逻辑就一行：**`plrcolor == other.plrcolor`**
- 相关静态资源：
  - `NetPlayer.DEFAULT_TEAMS`（Color[] 默认队伍色板）
  - `NetPlayer.NAMETAG_DEFAULT_COLORS` / `NAMETAG_DEFAULT_COLORS_RANDOMIZED`
  - `NetPlayer.SERVER_NAMETAG_COLOR_PICKER_COUNTER`（服务器分配颜色的游标）

### 颜色的产生与同步链
- 写入：`NetPlayer..ctor` / `Net.CreatePlayer`（stfld）
- 服务器↔客户端握手：`NetPlayer.Server__ResponsePlayerName` / `ClientReceiver__PlayerNameResponse`、`CharSync.Client_ReadData2`
- 主菜单选色：`UIMainMenu._GUI___DirectConnect_DoColorPickerThingy`（**Teams 开启时才显示选色器**）
- 持久化：`PlayerSavedState..ctor / .Apply`（颜色随玩家存档）

**可动工点**：
- ✅ 分队工具：服务器端改指定玩家的 `plrcolor` = 换队（需触发名字/颜色重同步，可走 `ApplyNameAndColor` 或握手重发；实现难度中等，需联机实测同步效果）
- ✅ 队伍面板：按 `plrcolor` 分组显示所有在线玩家 + 队伍色（`DEFAULT_TEAMS` 取色名），零风险
- ⚠️ 强制开局自动分队（进服时按人数均分颜色，patch 颜色分配点）

---

## 3. PVP 伤害判定：NetBody.CanAttackThisGuy（总闸）

KrokMP patch 的玩家攻击判定，完整逻辑（反汇编 IL 确认）：

```
CanAttackThisGuy(Component other):
  1. other 是我背着的人 / 背着我的人        → 不可攻击
  2. other 不存活（尸体）                    → 可攻击
  3. rules.PVP == false                      → 不可攻击（PVP 总闸）
  4. other == 自己                           → 不可攻击
  5. other 是玩家 且 levelPlayTime < 1 秒     → 不可攻击（★ 新生保护：进图 1 秒内免打）
  6. rules.Teams 开 且 双方 plrcolor 相等     → 不可攻击（★ 队友保护）
  7. 其余                                    → 可攻击
```

### PVP 伤害结算点（KrokMP 自己的 patch，倍率在这里生效）
| Patch 类 | 作用 | 使用的规则字段 |
|---|---|---|
| `Body_Attack_MultiplayerPatch.DoPVPMeleeDamage` | 近战 PVP 伤害 | PVPDamageMultiplier / PVPMoodDebuff / PVPCombatDismember |
| `TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb` | 炮塔打玩家 | 同上 |
| `KrokoshaGunScriptTrackerComponent.SlowUpdate` | 枪械 PVP 状态跟踪 | PVP |
| `BattleRoyale.SetMainMenuRules` | 主菜单规则应用 | PVP |

**可动工点**：
- ✅ 运行时开关：改 `rules.PVP / PVPDamageMultiplier / PVPCombatDismember / PVPMoodDebuff`（UI 滑条/开关），改完自动同步客户端
- ⚠️ 自定义保护规则（如管理员免伤、白名单互免、保护期延长）：patch `NetBody.CanAttackThisGuy` postfix——注意与 KrokMP 的同方法 patch 共存（我们 postfix 在其后运行，只读不抢）
- ✅ PVP 击杀播报（聊天广播"X 击杀了 Y"）：hook `DoPVPMeleeDamage` 或玩家死亡事件

---

## 4. 玩家出生点系统

### 出生位置注入点（已存在，直接可用）
`Body_PlaceBody_MultiplayerPatch`（KrokMP patch 游戏的 `Body.PlaceBody`）：
- **static 字段 `spawnlocation`（Vector2）+ `has_spawn_location`（bool）** —— 注入自定义出生位置的现成入口
- Prefix 逻辑：网络运行时记录原相机/身体位置；当 `rules.LayerFinishKeepXOffset` 且本机玩家存活时，用 `Util.PlaceBody_FindSpawnLocation(layer_transition_x_offset)` 找落点并 `SetBodyPosition`

### 落点查找
`Util.PlaceBody_FindSpawnLocation(float xOffset)`：在 `(xOffset, world.halfHeight)` 附近用 `Physics2D.OverlapBox(Ground 层)` 找无碰撞空位。

### 出生锚点选择（队伍逻辑所在）
`ServerMain.GetPlayerBodyHostOrAnyoneAlive(NetPlayer me, ...)`：
1. 优先主机玩家 body
2. 否则遍历 `NetPlayer.BodyToPlayerDict`，筛：存活 + 在世界中 + `did_give_spawn_location` + `is_loaded_in` + 非自己
3. **`rules.Teams` 开启时：只接受 `IsInSameTeamAs(me)` 的玩家（同色队友）** ← 新玩家出生在队友旁边的机制

### 重生流程
`NetPlayer.Server_RespawnCharacter(Vector2 pos, Boolean ...)`：
```
CreateCharacter(pos)
→ rules.RespawnKeepInventory ? 保留 : Server_DropAllInventory()
→ rules.RespawnKeepSkills   ? 保留 : Util_BodyExtensions.ResetMind(body)
→ Server_ReviveCharacter()
```

### 相关方法一览
| 方法 | 作用 |
|---|---|
| `ServerMain.LateSpawnLocation(NetBody)` | 给迟到的身体设出生位置（找队友锚点 → SetBodyPosition，含辐射线检查） |
| `ServerMain.HeyPlayerJustJoinedGiveHimASpawnLocationOkay(knetid)` | 玩家刚进服 → 协程给出生点 |
| `NetPlayer.AllDeadPlayers` | 死亡玩家列表（复活菜单数据源） |
| `Server_SelectMostSuitablePlayerToRespawn()` | 复活菜单选"最合适"的玩家 |

**可动工点**：
- ✅ 出生点管理 UI：设置自定义出生锚点（写 `spawnlocation`/`has_spawn_location`）
- ✅ 指定位置复活玩家：直接调 `Server_RespawnCharacter(pos, ...)`（管理员选目标+位置）
- ✅ "传送到队友/出生点"快捷操作（复用 LateSpawnLocation 逻辑）
- ✅ 重生保留规则 UI：`RespawnKeepInventory/KeepSkills` 开关（改 rules 即生效）

---

## 5. 建议实现清单（按风险从低到高）

| 批次 | 功能 | 依据 |
|---|---|---|
| A（零风险） | PVP 开关 + 伤害倍率/心情惩罚/断肢 UI（直接改 rules，自动同步） | rules 字段 + delta sync |
| A | 队伍面板（按 plrcolor 分组显示玩家，显示队伍色） | NetPlayer.plrcolor / DEFAULT_TEAMS |
| A | 重生保留物品/技能开关 UI | rules.RespawnKeep* |
| B（中） | 出生点设置：自定义锚点注入 + 指定位置复活玩家 | Body_PlaceBody_MultiplayerPatch.spawnlocation / Server_RespawnCharacter |
| B | PVP 击杀播报（聊天广播） | hook DoPVPMeleeDamage |
| C（实验） | 分队工具：改玩家 plrcolor 换队（需实测颜色同步） | ApplyNameAndColor / 握手链 |
| C | 自定义攻击保护（patch CanAttackThisGuy postfix：管理员免伤/白名单） | 与 KrokMP patch 共存，需实测优先级 |
