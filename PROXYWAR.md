# Proxy War — 代理战争正式联机模式（CU_ServerPilot 0.27.29）

> **0.27.29**：增援推进 PushReviveInterval 15→60 秒；蓝/红 LP1 都发原版腹部装甲 bellyarmor。

> **0.27.12**：`HostStartMatch` 入场音乐从仅Normal改为 `_mode != QuickTdm`（Normal/增援推进/控制模式都播，QuickTdm跳过）；`EntranceMusic`日志改`match-mode lucky`；库存图标/握持/Grip Lab见 [GUNGEAR_PACK.md](GUNGEAR_PACK.md)。

> 适用：Casualties Unknown 1.1.0 / Together 5.5.x / CUCoreLib 1.2.1。
> 入口：**正式随机地图**（F5→随机地图→生成）。建筑地图仍只是装修沙盒，不进入代理战争。
> 状态：已编译并部署到游戏 plugins；**未实机验收**。若游戏在更新前已打开，必须完全退出重开才会加载 0.27.8。

## 0.27.11 控制面板 UI 改版（最新）

- F5 面板扩宽到 760×900，改用蓝黑渐变、青蓝高亮、顶部版本徽章与分隔线；9 页签排成 5+4 两行。
- 代理战争页全量接入 ModUI 统一 Primary/Secondary 按钮与 SectionTitle：顶部独立入口、阶段状态、模式选择、手动管理、队伍与战绩分区。
- 选中模式加实心圆点+青色填充；控制模式下票数/倒计时/归属单列；队员行标签限宽，→蓝/→红按钮不再被挤出。
- 仅 UI 与样式修改，不改代理战争规则；已验证顶部入口可点击进图，0.27.10 玩法实机检验状态保持不变。DLL 11243008 B / SHA256 F9D349CD3E2F2E7B1BB8FDBE0A5D5F60773F37701284D1ED07E8E1928E51C1A9。

## 0.27.10 手动模式、增援推进、控制模式（最新，未实机）

- 房主在 F5→代理战争顶部选择模式后点开始：**正常对战**（原规则）、**快速团竞**（原≤6人的立即重生更名；任何人数都可手动选，不再按人数自动选）、**增援推进**、**控制模式**。仅Lobby可切换模式。
- 增援推进：每15s各队复活1名失能/GG者（最早DownAt），回己方出生点、Heal、技能20、清装重发LP（沿用_lpPrefs）；若一方0个可行动者=>对方胜；any active进入对方出生房=>该队胜。`_nextPushReviveAt`在HUD/状态中给出。
- 控制模式：点=全部Tier为Large或XL的房。每5s结算：Red每控制房+2，Blue每控制房+1；未占房某一队独占立即占；已占房敌方进入=>停票并ContestedUntil=now+8；到点只在仅敌方留房时翻转，否则若双方在续8s，否则清争夺。红占点公播 `深度=1024-Floor m`、`横向=(roomCenterX-blueCenterX)/(redCenterX-blueCenterX)`；蓝占点公播房名。击杀：Blue杀Red `_blueTickets+=4`，Red杀Blue `_redTickets+=2`（CreditKill，含普通枪战死亡/GG触发的credited kill）。自动以3票复活一队最早DownAt者，每1.5s条件检查，票不足/出生被压制则不复活。目标60票胜。全员失能且无票/被压制=>对方胜。敌方活人进出生房→该队出生压制直到离开后5s解除；压制期间禁止票复活。票/计时由HostUpdate驱动，不依赖客机插件。
- 控制/推进中新加入：RefreshRoster按`_mode!=Normal`走自动分队并`RespawnReinforcement`立即发装传送。GG在QuickTdm立即重生，在Push/Control视作失能等自动复活。`RE`仅对可行动且处于己方出生房者（防免费复活）。
- 地图缩小：ZoneLeft224 ZoneRight800（有效576宽，原768）；Blue X0=124..X1=220，Red804..900（原蓝28..124/红900..996，均内收96）。保持Size1024/world offset512。竖井可连房从Small三档扩到Small三档+Normal三档（仍5宽全包壳、每房≤1根）；Smoke --bpmanyrooms 100/300全过（avgRetained95.7%, all templates used, no zero/low room）。
- 一键入口: `BeginModeSequence`现在等1.2s且等本地ScavPlayer进ClientIdToPlayerDict，再RequestTutorialArena；`_autoConfirmGate`每0.2s重试SetLocalReady。新F5 ProxyWar tab按钮 `RequestFromProxyWarTab`独立入口，日志 `[RR] ENTRY ProxyWarTab/random-generate-enter clicked`；RandomMap one-click日志新增`[RR] ENTRY RandomMapTab one-click`。
- 闪退：0.27.9实机复现尝试F10→等→F9连续两次成功；旧F5一键路径只重现角色选择Wait竞态不是硬崩。原崩日志无托管异常/WER/dump，根因未确证；若再遇请保留两份log并看入口日志。
- 版本 CU_ServerPilot0.27.10 / RandomRooms0.9.5。DLL11239936B SHA256 E93EE56C5A7C5C5727C5007D508BB7A2712FC6CDC7AB8B9A1E113C5B05BA02FF已部署，未实机。

## 0.27.9 蓝队 LP1(LD1)  AS VAL 发装修复

- **根因已由实机日志确认**：蓝LP1先发两个水晶，旧`PutInBag`调用`body.FirstEmptySlot()`，第一个空槽正是主手槽`body.handSlot=0`。两个水晶占住手槽后，`body.PickUpItem(as_val, 0, true)`的`!HoldingItem(slot)`不满足而静默返回（void），AS VAL留在世界里、父节点为null。AK套没有水晶所以正常；从AK改LP1重发时水晶又先占槽，所以再次失败。实机日志`grip as_val ... parent=null slot=-1`与`grip ak101skp ... parent=InvSlot(3) slot=0`吻合，物品列表一直含`as_valx1`但不代表已入槽。
- **修复**：新`PutOnPerson`遍历`body.slots`，跳过`body.handSlot`及`sl.isHand`的手槽，只把水晶放进普通随身槽；找不到空闲普通槽则警告并不占手槽。随后AS VAL正常PickUpItem到0号主手并应用握持偏移。
- **诊断**：若仍拾枪失败，日志新增`[ProxyWar] pickup failed <gun> ... gunSlot= handSlot= isHand= canPickUp= slotOccupied= holdingThis= onlyHold=`。
- **构建**：CU_ServerPilot 0.27.9；Release 0 error，仅原有2警告；DLL 11222528 B；SHA256 `5DB7410BA3B8466D3B4B47212B1F9F69EDD6F3D94C08A4EE850102DC411CBB6A`。已复制部署，未启动游戏。

## 0.27.8 本轮（m10068 八项）

- **等所有玩家进图才开局**：0.27.7日志多位玩家 `grip ... parent=null slot=-1 before=(-6.5,420.24)`，是加载未完成就发装导致枪挂在观战区/没发到。0.27.8 `RefreshRoster`只收`IsFullyInArena`（`body != null`、`arenaReadyAt+0.8s`后、本地或`ServerPlayerState.is_loaded_in`）；`RespawnReinforcement`同样要求就绪。房主START若还有在线玩家未就绪：设置 `_startPending`、私聊房主【等待加载】、**暂不发装不传送**；HostUpdate 每帧重试，全部加载完成自动执行开局；20秒仍不全则取消并私聊房主重试。
- **传送重试**：`Teleport`后若距离>2.5 world，入`_pendingTp`；每0.3s重试、最多8秒、确认2.5内移除；日志 `teleport confirmed after retry`/`still unconfirmed`，只重试传送、不重发装备。
- **RE**：对局中（Playing）且在自己出生房间内、队伍有效、非GG/未阵亡的玩家输入`RE` → `Server_ReviveCharacter→Heal→InitSkills(20/20/20)→ClearInventory→GiveLoadout→SafeNewGO`。回满并重发当前LP整套装备；Deaths不加，不记阵亡；其他阶段/地点私聊说明。`RE`加入原生命令表。LD/LP仍只在下次发装生效；增援模式死亡复活与GG交由既有流程。
- **握持**：`HandArtOffset` x 从-1.155到**-1.400**（y -1.744），即全体再左 .245 world；muzzle/BarrelOffset同步x减.245：AK(2.712,-1.187)、AS(2.401,-1.152)、M4A1(2.436,-1.046)、M4CAR(1.699,-.832)。世界宽度不变。
- **库存图标**：`InventoryIconScale` 2.50→**4.40**。
- **枪声**：①Host新增对`Together.GunScript_Fire_MultiplayerPatch.PlayerBodyShoot_VisualsTypeShit`的Postfix：任何客户端开枪→Host本地播放该枪嵌入声、并按开枪者id用原生语音帧广播给其他人；不再靠客户端自行报。Host自身FirePostfix同路。②带插件射手仍本地立刻播自己枪声；原版无插件射手由Host `ServerMain.Server_AnnounceSound(..., rifleshot, 仅该射手)` 兜底自听。③4个f32重新提高RMS（约AK.2302 AS.1256 M4A1.2137 M4CAR.2088，峰值.995）；FireVolume全1.0。
- **正常模式队歌**：仅`!_reinforcement`正常模式成功开局后，各队随机1名幸运儿作扬声器位置：蓝播blue_music（24.917s/623帧）、红播red_music（28.907s/723帧），Opus帧经原生语音中继，Host也本地定位播；80ms淡入、末2s淡出；语音规则/听距/音量照旧；同speaker后开火会替换其剩余歌曲帧；增援模式不播。文件在Assets/EntranceMusic并嵌入DLL。
- **构建**：0.27.8；DLL 11221504 B，SHA256 9E9F4BA8A79E957AF13406F17FA1D130EF07625E7FF64A7B13F1E8239F7E8305，已部署；无游戏进程，未实机。

## 0.27.7 握持修复

- 0.27.6 日志 `isHand=False before=(0.00,0.00)`：`InventorySlot.isHand` 实为 false，CUCoreLib 与我们的 if 都没把偏移写入。现在改按真实活动手槽 `body.handSlot` 拾枪并**无条件**写 `localPosition`；同时用实机截图测得公共 `HandArtOffset=(-1.155,-1.744)`（手槽锚点→可见手套中心，左/下），四枪 `VisualOffset` 已在逐枪基础对准后统一加该向量，枪口/MuzzleFlash偏移同步修改。新日志字段 `slot/handSlot/isHand/applied`。仅枪的握持参数变化，其它模式规则沿用0.27.6。构建876544B SHA256 3FFE271039DA8BE22FE50C6452FED4F50444580DE2D2E53DD5BB327D8F2F9D10，已部署、未实机。

## 0.27.6 本次改动（m09290 八项）

- 握持：额外 `HandArtOffsetX=0.80f` + PickUpItem后显式localPosition；日志 `[ProxyWar] grip` 可看before/set/isHand/parentLossy。见GUNGEAR_PACK.md。
- 营养：HostUpdate每1s→MaintainVitals()：LivePlayers的body.hunger/thirst低于100补回，反射 `Together.MedicalSync.SendHealth(pl.netBody,false,ServerMain.AllClientIdsExceptHost,false)` 同步原版客机；state里带vitals。
- 闪退：原日志无root证据。新增 GunSoundNet.Update 的inWorld门，离开世界/进菜单就不pump语音帧并清pending/relay缓存；另加未实机组。若再闪退请保存BepInEx/LogOutput.log与LocalLow Player.log。
- 红LP1加 bellyarmor（腹甲）与 dynamite（黑背包内）；其它四套明细未变。
- 增援模式：开局时蓝+红<=6自动启用。不会自动团灭结束；失能或GG→己方出生点复活：Revive+Heal+InitSkills20+ClearInventory→按LP偏好GiveLoadout→SafeNewGO→传送；新加入自动分队立即出生发装参战。>6人为正常团灭模式。
- LD/LP1/LP2（LD1/LD2）在Lobby/Playing/Ending任何时候都能输入，只记 `_lpPrefs`（跨图保留），不即刻发装；增援复活/下一局开局才发。
- 关键自动消息用少量 `<color><b>` 富文本；F5状态区分 增援模式·对战中 / 正常模式·对战中。
- SendGuide仅当 `IsFullyInArena`：arenaReadyAt+0.8s 后且 IsLocal或ServerPlayerState.is_loaded_in。
- 未实机；构建876032B SHA256 AC9C28239F0BBA41DEF8460989772376CD195ACEBF9ABB14CF41FEC398A6C608。

## 0.27.5 本次改动（m08987 八项）

- 初始/重置技能 STR/RES/INT 15→20；F5按钮与公告文案同步。
- Host不再把命令转公屏：Harmony Prefix 挂 `Chat.Server_PlayerChatMessageSend`，识别LP1/LP2/LD1/LD2/GG/START/HELP后自行HandleCommand并return false；普通聊天照旧。LP选择确认/GG确认/START阶段错误只私聊发令者，全局战报仍公开。
- 装备核对修复：plasmacutter只有突击LP1的belt里有；LP2只带皮带+flimsyknife+望远护目镜。发装日志输出 items=[逐项计数] 便于核对四套。Red LP1 syringe已灌满100 highgradestimulant；蓝LP1两枚水晶set不损坏noGravity。
- 枪械配套：握把对齐VisualOffset；四枪加大至6.20/5.90/6.20/5.50并使用库存图标scale2.50；CustomRack/CustomUnrack恢复原版声，开火嵌入单发仍GunSoundNet/原生语音；MOD新衣物与枪减重，黑背包用原版bigPack改炭黑。详见 GUNGEAR_PACK.md。

## 0.27.4 本次改动（观战区内饰）

- 正式随机图进入时观战区会直接带上作者在 building_map1 / `room_blueprints/AuthorLounge.json` 里做的内饰（34 个建筑 + 4 个物品；当前模板是灯、设备等）。之前的 `BlueprintPlacer.Apply` 只遍历网格房并单独处理蓝红出生点，完全跳过了 Hall，并不是模板留存/空房校验把它剔除了。
- `ArenaGenerator.VerifyContent` 新增：library 提供 Lounge 模板时，若观战区没有被套用就拒绝该次生成并重试。随机图其它布局/模板/Proxy War 规则未变。
- 30 个种子回归：`TUSE AuthorLounge=30`，全部通过，`bpRooms=77..81`（比旧版固定 +1 个观战区套用），其它房间留存统计一致。

## 0.27.3 本次改动

- 修入图不自动观战的根因：0.27.2 的 `EnsureInstalled` 把源码里不存在的 `DamagePostfix` 反射给 Harmony，抛 `ArgumentNullException` (parameter name: method)，导致 `OnArenaReady` 后续的名单/大厅初始化没有完成。0.27.3 已真正实现 `DamagePostfix`（由 Together 的 `Stolen_ShootApplyDamageLimb` 后置挂钩统计 PvP 伤害和最后攻击者），并且只有安装全成功才置 `_installed=true`；异常时不再中断 `OnArenaReady`，每帧 `HostUpdate` 会补全名单。
- 正式图每次 OnArenaReady 后进入 Lobby：每帧 `RefreshRoster` 会把房主和新进玩家自动分队、清理旧装备、`Heal()`、STR/RES/INT 各20、传送到观战区；新进玩家收到一条简短 HELP 指引。安装成功时应看到 `[ProxyWar] installed: ... damageHook=True`，随后出现 `[ProxyWar] assign ... lobby`。
- **F5→代理战争 页只给房主(Host)使用**，不再向客户端显示控制 UI。原生客机默认不装这个 MOD，靠聊天框指令即可；就算客户端装了，该页也只显示“仅房主可用”，没有开始/分队/治疗按钮。
- 新增房主手动管理：①开始对局；②**停止当前对局/重置大厅**：所有在线玩家（含观战、倒地）回复活并 `Heal()`、技能20、清空装备、传送回观战区、阶段回Lobby、默认LP1；③重新均衡分队（蓝/红交替）；④大厅逐人“→蓝/→红”改队（恢复LP1）；⑤全体可行动玩家回满生命/状态+技能20；⑥给全员重发简短指导；⑦对局中房主手动判蓝队胜/红队胜；⑧结算时立即可返回主菜单。
- **允许1人单人调试**：只有一队/只有1名玩家也能开。单队调试时 `_singleTeamDebug=true`，不会因对方为空自动判团灭胜；可用“停止对局/重置大厅”或房主手动判胜来结束。
- 消息精简：进图公告和 HELP 私聊只留指令的简单用法，不再反复发送背景故事、装备全文、长规则；背景留在F5页脚和服务器描述。发送装备时仍保留 MVP 围巾提示、倒地/恢复/GG/结算等必要播报。

## 一、怎么开始

1. F10开TEST房（或正常 Together Host）→ F5「随机地图」生成正式图。
2. 进图后所有人自动在**观战区**（不是旧蓝/红出生房）；Host 完成分队，全员 Heal、STR/RES/INT=20、清空临时物品。
3. 新进者收到一条短私聊：聊天输入 **HELP** 看指令；**LP1 / LP2** 选装备（开局前可改，默认LP1）；**GG** 放弃并观战；房主用 **START** 或 F5面板 开始/管理。
4. 大厅中按当前在线玩家均衡分队：进入/断开时按蓝/红人数少的一边补；Host 可手动重新均衡或逐人改队。
5. Host 点「开始对局」或聊天输入 START。0.27.3起至少1名玩家即可开始，单人/单队属调试局。
6. 开局：清空临时物品→回满血/状态→技能重置20→按 Team+LP 发整套装备→蓝回蓝出生点、红回红出生点→进入 Playing。
7. 结束：打印胜方/MVP/全员战绩，5秒后 Host 与客户端回主菜单；可重新生成正式图再开一局。

## 二、聊天指令（大小写均可，原生聊天发送）

| 指令 | 作用 |
|---|---|
| LP1 / LP2 | 大厅中选本局装备；开局后锁定 |
| START | 仅 Host 可用，开始当前大厅 |
| GG | 对局中放弃并立即转观战区（满血、清装、传送观战） |
| HELP | 私聊一条简短指令说明 |

Host 订阅 Together 原生 `Chat.OnPlayerChatMessage` 服务端事件，不拦截/不吞聊天输入；指令会像普通公聊显示。识别去空白、大小写不敏感，兼容 LD1→LP1、LD2→LP2。Host 自己的聊天也走服务器事件，F5的Host按钮用 `Chat.SendChatMessage` 同一入口。原0.27.0的旧桥接命令仍兼容过渡。

## 三、装备表（0.27.0 起的数值，0.27.3未改）

通用基础：tachelmet 战术头盔（穿戴槽 helm，避免占原版耳塞的 hat）、platecarrier 弹挂甲、blackpack 黑色双肩包、fishcoat/pants/boots可选的旧衣服、liner_full 抗冲击全身内衬、tacticalboots 战术鞋、earmuffs 原版耳塞；belt 皮带（强制容器容量≥10/单件≥4）里放 flimsyknife 脆弱小刀、plasmacutter 等离子切割器。

- 内衬 liner_full 一件生效：胸.18 / 腹.18 / 臂.12 / 腿脚.14 / 其余非头.10，不计头；不扣耐久；可和外套/弹挂甲叠穿。
- 枪：hasMag=true、roundsInMag=30、roundInChamber=Round（弹匣30+膛1已上膛）、racked=false、safe=false；四把自定义枪。

| 阵营/配装 | 主枪 | 弹挂甲内备弹 | 黑背包内 | 额外 |
|---|---|---|---|---|
| 蓝·守 Terra LP1 突击 | AS VAL | 4个满步枪弹匣 | 止血带1、布洛芬1、消毒绷带1、战斗兴奋剂1 | 激荡晶碎片×1+氧脉晶碎片×1（SuperItem锁耐久，贴身）；皮带小刀+等离子切割器 |
| 蓝·守 Terra LP2 光瞄 | AK101SKP | 8个满步枪弹匣 | 止血带2、布洛芬2、消毒绷带2、满L.R.D.×1、黄血袋×1 | 望远护目镜 autozoomgoggles；皮带小刀+等离子切割器 |
| 红·攻 CIA LP1 突击 | M4CAR | 4个满步枪弹匣 | 止血带1、吗啡1、消毒绷带1、战斗兴奋剂1、注射器×1 | 注射器装满100 highgradestimulant 医用兴奋剂；皮带小刀+等离子切割器 |
| 红·攻 CIA LP2 光瞄 | M4A1 | 8个满步枪弹匣 | 止血带2、吗啡2、消毒绷带2、满L.R.D.×1、黄血袋×1 | 望远护目镜 autozoomgoggles；皮带小刀+等离子切割器 |

物品 ID：布洛芬→painkillers、战斗兴奋剂→combatpen、医用兴奋剂→syringe+highgradestimulant、望远护目镜→autozoomgoggles、氧脉晶→oxygencrystalshard。

| 枪 | 0.27.0 平衡 |
|---|---|
| AS VAL | gasTime .110→.095；JamChanceOverride 0→.015（约1.5%卡壳） |
| AK101SKP | spread .020→.030；knock .42→.48 |
| M4CAR | spread .028→.038 |
| M4A1 | structure 132→124，animal 92→86 |

其余：AK 140/105 knock.48；AS 152/132 knock.28；M4A1 124/86 gas.082 knock.32；M4CAR112/78 gas.070 knock.20；四把全自动、步枪弹匣30、震屏/后坐力已0.26.1大降（.42/.28/.32/.20），枪图高清暖铜边、库存图标×2、枪声嵌入+原生语音管线。详见 GUNGEAR_PACK.md。

## 四、失能 / 死亡 / 胜负

- 原版 Body.bloodVolume：升数=2.5 + bloodVolume×0.025。
- 可行动：alive && conscious && bloodVolume≥20（≥3.0L）。
- 失能：bloodVolume<20 或 conscious==false，可等救援或聊天GG。
- 彻底死亡：bloodVolume<-20（<2L）或 alive==false，传送观战区。
- GG：对局中直接放弃，回满、清装、转观战。
- 每帧 HostUpdate 按玩家身体状态更新 WasActive/Deaths 等；某队无任何可行动且未GG/未死/在线成员 ⇒ 对方胜。_singleTeamDebug 时跳过自动判胜，由Host手动结束。
- 伤害/最后攻击者：0.27.3 补齐的 `DamagePostfix` 挂在 Together PvP 实际伤害例程后，仅累计不同队、在线、本局曾参战者；kills由最后攻击者归属。MVP=damage+kills×250，最高者。
- 上局MVP的playerId保存在静态字段；下一局仍在Host大厅，则领装备后额外发 mercscarf 雇佣兵围巾。
- 结束→5秒后 Host `PlayerCamera.main.ToMainMenu()`；Together同时通知客户端回主菜单。返回后旧地图、名单、活跃状态清空。

## 五、F5→代理战争（仅Host）

- 非Host/未联网：只显示“此页仅房主可用；客户端无需装MOD”的提示，不显示管理按钮。
- Host界面：阶段、Seed、上局MVP；当前蓝/红/观战人数；当前LP。
- Lobby按钮：开始对局（单人/单队允许）。每个玩家条目右侧有→蓝/→红按钮（改队默认LP1）。
- 任意阶段：**停止当前对局/重置大厅**大字按钮；重新均衡分队（Lobby）；全员回满生命/状态+技能20；给全员重发操作指导；结算立即回主菜单；对局中手动判蓝/红胜。
- 只有聊天指令和/或Host面板按钮；不再有客户端控制面板/客户端F5管理按钮。原生客户端用聊天 LP1/LP2/HELP/GG 即可。

## 六、实现落点与排查日志

- ProxyWar.cs：状态机/原生聊天/安装钩子/DamagePostfix/物品发放/战后统计/结算/Host控制台。
- Plugin.cs Awake→ProxyWar.Init；Update→ProxyWar.Update；ModUI第9页签→ProxyWar.DrawTab。
- RandomRoomsPlugin.AfterWorldSetup：只是正式随机图（非建筑地图）调用 `CU_ServerPilot.ProxyWar.OnArenaReady(p,w)`。
- TutorialHandler：OnArenaReady和Update(0.35s)禁 enabled、EndCourse、forcePlayerAlive=false，防止旧沙盒课程控制正式对局。
- 关键日志（Select-String 过滤 [ProxyWar]）：
  - `installed: nativeChat=OnPlayerChatMessage, damageHook=True, state=cusp.proxy.state, legacyCommand=cusp.proxy.command`
  - `assign <name> id=<id> team=<1蓝/2红> lobby`
  - `native chat command: <name> id=<id> cmd=LP1`
  - `HOST reset to lobby: players=N blue=B red=R` / `HOST rebalance teams: blue=B red=R` / `HOST set team Name id=X -> team`
  - `spawn ... lp=... pos=... items=...`；`down ...`；`END winner=... mvp=...`；`warn/error`
- 若之前0.27.2反复出 `install failed System.ArgumentNullException... Parameter name: method`，这是本版修掉的损坏路径：0.27.3不应再有，会看到 `damageHook=True`。

## 七、测试步骤建议（未实机）

1. 完全退出旧进程重开→F10等Host HUD→F5随机地图→生成。等日志：`[ProxyWar] installed ... damageHook=True` → `[ProxyWar] assign <你> id=... team=1 lobby` → 角色在观战区，STR/RES/INT=20，血量/状态已满。
2. 单人调试：聊天 LP2 → HELP 应只有简洁一行说明 → Host面板点开始对局（或聊天 START）。确认单人可开局，不自动判负；面板可「停止对局/重置大厅」，回Lobby回观战区回满技能20；再试房主手动判蓝胜。
3. 双人：第二个原生Together客户端进图会自动红队/跳观战区；聊天 LP1/LP2可改；Host可手动→蓝/→红、重新均衡。开局后各回队出生点，发装/备弹/药品正常。
4. 对局中试低血/昏迷/GG、团灭、MVP、5秒回主菜单、下一局MVP围巾；看日志。
5. 若 `ProxyWar UI:`/`Update:`/`damage postfix:` 报错，把日志行发回。

## 八、远程枪声：Together原生语音管线（0.27.2起）

射手本地仍先 2D 播一次自己的嵌入单发；其他玩家由 GunSoundNet 把同一嵌入PCM重采样24k切40ms(960样本)帧，经 OffMain.QueueVoice→EncodeOffThread→SERVER_VoiceChatBlob→Host原版Voicechat规则→vc_output解码播放。因此远端枪声带射手头部位置/语音听距/听觉规则并触发张嘴；原版Together客机也听（受语音设置）。
- 语音规则关闭或 voiceQueue 缺失时自动回退旧 MultiplayerBridge relay（需 Host/同插件客户端）；成功走语音就不发旧relay，不双声。
- 限制：VCRULE_enabled 必须开；射手server_mute_vc → 无声不回退；超出max_hear_distance或my_listener_volume≤0听不到；听力受损可能丢帧；同时开麦与枪声共用队列/ vc_output可能排队。
- 首枪成功日志 `GunSoundNet: native voice path active; frames=... sampleRate=24000 frameSize=960`；失败查 `GunSoundNet installed voiceQueue=`。
- 0.27.2 枪声原实现保留；0.27.3未改 GunSoundNet/GunGearPack 素材或值（只修ProxyWar）.

## 九、本次构建

- 版本 CU_ServerPilot **0.27.5** / RandomRooms **0.9.4**（csproj/Plugin/BepInPlugin/VersionCheck一致）。本轮是GunGear/ProxyWar反馈修复；地图生成代码未改，0.27.4观战区模板修复保留。
- Release 编译0错误，仅2条旧warning：ModUI.hoverStyle CS0169、MpGifts._hooked CS0414。
- 部署：D:/Steam/steamapps/common/Casualties Unknown/BepInEx/plugins/CU_ServerPilot.dll，**867328 B**，SHA256 **659E00BA2DB988230911996A70825F9ED87207E33511E8CE88BF9F092E1D5D96**（与工程bin一致）。构建/部署时游戏未运行。
- 未实机验证（本轮只Release编译0错误；无离线地图代码改动）。请重启后F5→Spawn搜新枪/黑背包/全身内衬/耳塞，在代理战争发装日志搜 items=[...] 并试原版拉栓声/握持位置。旧0.27.4观战区回归见下。
- 旧版本历史：0.27.2原生语音枪声（860672B）；0.27.1原生聊天指令；0.27.0 Proxy War 上线。文档下一层可有先前摘要，但行为以本0.27.5为准。0.27.4观战区模板修复保留；0.27.4构建(864256B)与0.27.3(863744B)为历史补丁。