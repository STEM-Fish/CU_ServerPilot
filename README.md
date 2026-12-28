# CU_ServerPilot

**最新发行：CU_ServerPilot 0.27.29 / CU RandomRooms 0.9.5**（Casualties: Unknown 1.1.0，BepInEx 5，Together 5.5.11，CUCoreLib 1.2.1）

> **0.27.29 平衡调整**：AS VAL 连发射速提高（0.095→0.078s，约12.8发/秒）；M4CAR 射速降低（0.070→0.105s，约9.5发/秒）；增援推进复活间隔 15→60 秒；蓝/红 LP1 都配原版腹部装甲；枪械握持偏移采用第12套用户实测数据。

> **0.27.18–0.28 握持修复与迭代**：Gun Grip Lab v2 用实机角色底图 + 真实枪图 + 同游戏公式预览，可保存/导出 JSON；枪械偏移改由屏幕偏移 d 经右朝向槽基（反射基）逆变换为 InventorySlot localPosition，方向已由实机确认；期间导入用户十二轮微调数据，数值见 GUNGEAR_PACK.md。
> **0.27.20–0.27.22**：枪口改用贴图最右端像素的 gun-local 坐标；Host 校验并拒绝掩体后开枪，禁穿墙提示仅私聊本人。
> **0.27.10–0.27.11**：代理战争新增手动选择四模式、缩小随机地图、增援推进/控制模式；控制面板改版。**0.27.12**：Normal/Push/Control 开局播放队伍入场音乐；0.27.13 撤回库存图标试验并恢复拖动标题栏修复。

> 历史详细记录见下方各版本段；随机图说明见 [RandomRooms/README.md](RandomRooms/README.md)，武器/装备见 [GUNGEAR_PACK.md](GUNGEAR_PACK.md)，代理战争规则见 [PROXYWAR.md](PROXYWAR.md)，存档审计见 [MAPSAVE_AUDIT.md](MAPSAVE_AUDIT.md)。

## 0.27.22 第6套偏移 + 禁穿墙提示私聊

- 导入 `cu_gun_grip_offsets (6).json`：screenOffsets AK(-0.25,0.376)、AS(-0.148,0.58)、M4A1(-0.294,0.58)、M4CAR(-0.687,0.58) → 启动日志 local(0.272,0.361)/(0.182,0.570)/(0.328,0.562)/(0.720,0.538)。存档 `design/gun_grip_offsets_imported_2026-12-28_v6.json`。
- `GunFireSafety.cs`：本地临时收枪口只由Host自身开火执行（避免客机本地改枪口后Host看不到原枪口）；客机（装/不装插件）统一由Host `ServerValidateShootHit` Postfix 拒绝枪口被掩体挡住的整次射击（未命中同样拒绝）。
- 被拒时 `NotifyWallBlocked` 用 `Chat.Server_ChatAnnouncement("代理战争","",提示,仅该射手knetid的List)` 私聊发送富文本【禁穿墙】，1.2s节流；不公屏。Host本地触发也发仅给自己。
- Release0error2旧warn；DLL11249152B SHA256 6E9E7162518C9BFB879496F3D362D9F49CAD22B9E3DA4D429D00AD15B291DB9C；已启动验证日志。

## 0.27.20 第5套屏幕偏移、真实枪口与防穿墙

- 导入 `cu_gun_grip_offsets (4).json` 的 screenOffsets：AK(-1.197,-3.075)、AS(-1.532,-3.002)、M4A1(-1.4,-2.886)、M4CAR(-1.765,-2.624)；启动日志逆变换后的 local 四舍五入为 (1.013,-3.141)/(1.351,-3.088)/(1.226,-2.964)/(1.606,-2.724)。存档 `design/gun_grip_offsets_imported_2026-12-28.json`。
- 枪口改为最终贴图最右端像素位置（AK(221,13.5)、AS(209,22)、M4A1(221,29)、M4CAR(199,32)）按 PPU8 换算成 gun-root 子局部坐标（不再加旧世界偏移）：AK(13.63,2.19)、AS(12.88,1.50)、M4A1(13.63,1.50)、M4CAR(12.25,2.19)。
- `GunFireSafety.cs`：①本地持枪开火 Prefix 若上身→barrel 的物理线被 Ground 挡住，则本次开枪期间把 barrel.position 收回到墙前 0.12，Finalizer 还原（Together 的命中与上报均从安全点）；②Host 给 Together `ServerValidateShootHit` 的 return-true stub 加 Postfix：客户端上报命中却有 Ground 挡在 torso→muzzle 之间则拒绝该次伤害/中继。日志 `[GunFireSafety] installed localClamp=True, hostWallValidation=True, GroundMask=64`；命中时 `local muzzle clamped ...`、`REJECT wall-behind shot ...`。
- Release 0 error / 2旧warn；DLL 11248640B SHA256 53530439251052799436B95C2E7CE6AA7B132E49624898A6A099BF4B8893DA94。启动验证安装日志与偏移/枪口日志；防穿墙未实弹演练。

> 历史版本：CU_ServerPilot 0.27.22 / RandomRooms 0.9.5
> 基于 Casualties: Unknown 1.1.0、BepInEx 5、Together 5.5.11、CUCoreLib 1.2.1 的联机服务器管理 + 随机房间 + Proxy War 代理战争模式。
> 已部署到游戏的 BepInEx/plugins/CU_ServerPilot.dll。0.27.11 的控制面板改版已在实机看板预览过；0.27.10 的玩法改动未完成全量实机验收。

## 0.27.19 导入第4套 Gun Grip Lab 数据（屏幕轴已验证）

- `cu_gun_grip_offsets (3).json`（exportedAt 2026-12-27T15:24:40.698Z，v4存档）导入 `GunGearPack.ImportedScreenOffsets`。
- screenOffsets：ak101skp(-0.279,-2.842)、as_val(-0.4399,-2.682)、m4a1(-0.5558,-2.638)、m4car(-0.9507,-2.434)。
- 0.27.18方向修复保留：屏幕偏移经右朝向槽基 R(-3.4°)*MirrorX 逆变换为 localPosition；启动日志四把 local 与 JSON visualOffsets 一致：AK(0.110,-2.854)、AS(0.280,-2.703)、M4A1(0.398,-2.666)、M4CAR(0.805,-2.486)。
- 0.27.19 Release 0 error / 2旧warn，DLL11244544B SHA256 18FAC2385FCA20EF90091D8F2B3001DCE9CF655ECA9CAC1BFB28FAEED6355BCF，已部署；启动日志已确认新偏移加载。

## 0.27.16 导入第三套 Gun Grip Lab 校准（整体向左）

- 来源 `<用户下载目录>/cu_gun_grip_offsets (2).json`，exportedAt 2026-12-27T14:35:38.194Z，存档 [design/gun_grip_offsets_imported_2026-12-27_v3.json](design/gun_grip_offsets_imported_2026-12-27_v3.json)。
- 最终 VisualOffset：ak101skp(-1.226,-1.648)、as_val(-1.269,-1.502)、m4a1(-1.706,-1.328)、m4car(-1.735,-1.648)。
- 只替换 GunGearPack.ImportedVisualOffsets四值，其它不改。Release0error2旧warn；DLL11243520B SHA25649AD8D6CF0088CC0CF84B9BF08333C2131A237966BB460DA6FCD6B5F6B37D1B2，已部署并ilspy确认新值。游戏未运行/未实机。
## 0.27.15 导入第二套 Gun Grip Lab 校准（Y 再下调）

- 来源 `<用户下载目录>/cu_gun_grip_offsets (1).json`，exportedAt 2026-12-27T14:17:38.683Z，存档 [design/gun_grip_offsets_imported_2026-12-27_v2.json](design/gun_grip_offsets_imported_2026-12-27_v2.json)。X不变，仅最终 VisualOffset.y 更低：ak101skp(-0.512,-2.056)、as_val(-0.789,-1.837)、m4a1(-0.847,-1.794)、m4car(-1.109,-2.114)。
- GunGearPack.ImportedVisualOffsets四值直接替换；其它数值不改。Release0error2旧warn，DLL11243520B SHA25674158D8190878D79F5EF94DFFE74415D2388A715B603E4C6C931EF4C463D7155，已部署并ilspy确认新值。游戏未运行/未实机。
## 0.27.14 导入用户 Gun Grip Lab 校准偏移

- 来源：`<用户下载目录>/cu_gun_grip_offsets.json`，`schema=cu_serverpilot.gun_grip.v1`，`exportedAt=2026-12-27T14:11:54.159Z`（本地22:11:54），原文件存档于 [design/gun_grip_offsets_imported_2026-12-27.json](design/gun_grip_offsets_imported_2026-12-27.json)。
- `GunGearPack.cs` 新增 `ImportedVisualOffsets`（最终VisualOffset，已包含握把像素补偿+HandArtOffset，不再二次加）。`RegisterGun`优先用它覆盖公式算出的gripOffset，然后照旧存入`_heldOffsets`并设`CustomItemInfo.VisualOffset`；`Body.PickUpItem`后ProxyWar显式写`localPosition`继续使用`TryGetHeldOffset`，所以对局发枪自动采用。
- 最终导入值：`ak101skp (-0.512, -1.488)`；`as_val (-0.789, -1.313)`；`m4a1 (-0.847, -1.197)`；`m4car (-1.109, -1.167)`。相对0.27.12默认小改，未改worldW、图片、库存Icon(已回滚成sp)、后坐力、伤害、声音或枪口局部offset。
- 部署 DLL 11243520B SHA256 2C0AC4E92739175FBD97CF86DD9970D8BE86FF59809B3061B3C4E8B02722F210 (与bin hash match)。Release0error2旧warning；ilspycmd已确认DLL里四个Vector2与override分支都在。未启动游戏/未实机。

## 0.27.13 修正面板拖动 / 撤回库存图标 / Gun Grip Lab v2

- **控制面板恢复拖动**：0.27.11重写WindowFunc后漏掉GUI.DragWindow；现在在WindowFunc末尾对整个面板加上 `GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 130f, 62f))`，只抓住标题/副标题区域，不会抢标签/按钮的点击。窗口原点仍会被`Draw`按屏幕边界clamp。
- **撤回0.27.12的库存图标方案**：`CustomItemInfo.Icon` 不是仅物品栏用，换成64×64斜置图后世界掉落/手持表现也被影响，落地枪巨大。已删除四个 `inv_*.png`；`RegisterGun` 恢复 `Icon=sp`、`InventoryIconScale=4.40f` 与 `iconScale=4.4` 日志；世界图/世界宽/声音/重量/后坐力不动。物品栏横向枪图显示得小是原版UI高度限制，接受；不再尝试这个会影响世界贴图的改法。
- **Gun Grip Lab v2**：旧网页是白手示意图且把红叉放在手中心+再加HandArtOffset=双重偏移，和游戏不符。新版 `tools/GunGripLab.html`（455KB左右）用真实0.27.11无枪大厅角色截图（朝右）作660×360画布底图；按Unity槽局部坐标准确渲染：anchor=手槽原点，屏幕坐标`anchor + (VisualOffset.x, -VisualOffset.y)*23.73px/world`，按worldW画原枪像素图（朝右）。默认值为0.27.12代码各枪最终VisualOffset（由 (W/2-gripX)*worldW/W 与 (gripY-H/2)*worldW/W + HandArtOffset(-1.4,-1.744) 算出），角色手套中心=anchor+A。
- **v2 控件**：选枪、VisualOffset x/y 滑杆+数字框+画布中直接拖动；实时显示默认值、差值、握把像素/屏幕点。按钮：保存（localStorage，重开自动读取）、读取已保存、复制导出JSON、导出本枪JSON、导出全部4把JSON、导入JSON、恢复默认/全部恢复默认。导出schema `cu_serverpilot.gun_grip.v1`，`visualOffsets[id]={x,y,deltaFromDefault}`及预览几何信息。CDP已实测：四按钮存在、滑杆改x=-0.123→保存写入localStorage→exportObject返回更新值→reset恢复; 下载JSON已生成。它是静态对位，不模拟动画/后坐力；导出后把JSON给维护者写进代码。
- **未做**：本轮只修C#两处+工具；未实机验证拖动与新工具视觉。编译0error、2旧warning；DLL11243520B SHA256 012E0423F04F6B707C687DB56672AAA30318A20C003301508B3EAB79D0471B28，已复制部署plugins(核对hash)。无运行进程。

## 0.27.12 枪械库存图标 / 入场音乐 / Gun Grip Lab（库存图标方案已被0.27.13撤回）

- **物品栏枪图小**：之前 `Icon` 直接复用世界横图（224×62），`InventoryIconScale=4.4` 后仍是 31×9 的细条。现在 `Assets/GunArt/inv_{ak101skp,as_val,m4a1,m4car}.png` 是独立 64×64 方形库存缩略图（世界图旋转38°，62×54~58 内容），`Icon=invIcon`、`InventoryIconScale=4.50`；世界握持/掉落仍用原 `sp`，`SpriteScaleDimensions` 不变。
- **入场音乐检查**：旧代码 `HostStartMatch` 只在 `_mode == Normal` 才调用 `StartEntranceMusicForNormalMatch`，快速团竞故意跳过。现改名 `StartEntranceMusicForMatch`，条件改为 `_mode != QuickTdm`：正常对战、增援推进、控制模式都会在成功发装后各队随机一名幸运儿位置播本队音乐（Host 3D Sound.Play + QueueMusicRelay 原生语音帧给所有客机）；快速团竞仍不播。日志 `[ProxyWar] entrance music requested mode=…` / `entrance music skipped: QuickTdm`，EntranceMusic 详细行改为 `match-mode lucky …`。
- **自听特殊枪声**：同插件客机射手本地 `FirePostfix` 已直接 `Sound.Play(clip,...,2D=true)`；Host 的 `OnHello` 心跳串 `client <id> has the gun-audio pack.` 可确认客机有音频包。原版无插件客机无嵌入clip/无代码，只能由 Host 的 `ServerMain.Server_AnnounceSound("rifleshot", only shooter)` 兜底听原版声；要听专属枪声需安装本插件。
- **独立握持预览器**：[tools/GunGripLab.html](tools/GunGripLab.html) 是单文件、离线、内嵌四把枪PNG的网页小程序（双击浏览器打开）。按与C#相同公式 `(W/2-gripX)*worldW/W`, `(gripY-H/2)*worldW/W` + `HandArtOffset` 画：红色准星=手部锚点，橙色虚线到贴图中心；滑块调 HandArtOffset.x/y、缩放，`[`/`]`切枪，方向键微调，显示对应 `handX/handY` 可直接抄回 GunGearPack.cs。它是静态对位器，不模拟动画/后坐力，需实机复核。预览 `design/gun_grip_lab_preview.png`。
- 编译：Release 0error，2旧warning；DLL 11255296B，SHA256 0807542E…4582D2；未实机，本轮只做了无头浏览器截图验证 Grip Lab。

## 0.27.11 控制面板排版与美术

- 窗口 680×860 → 760×900，蓝黑纵向渐变底；顶栏用青色侧条 + 大标题 + 英文副标 + 右上版本徽章；底部有 1px 分隔线和快捷键提示。
- 9 个页签从 4+4+1 的零散三行改成 5+4 两行等宽排布，当前页用更亮的青色底，其余深灰；悬停提亮。字体层级统一为主标题25 / 分节16 / 内容15 / 辅文12–13。
- 代理战争页改用统一控件：`ModUI.PrimaryButton / SecondaryButton / SectionTitle / Caption`，独立入口、开始对局、模式选择、管理按钮和战绩分区；模式选中加 ● 和青色实底；控制模式的蓝/红票数、出生点压制倒计时、控制房归属各自独立一行；队员标签限宽避免右侧「→红」被挤出。
- 所有旧页签仍用原控件，自动继承新的窗口底、标题区和按钮配色；未改动任何玩法逻辑、按钮回调或数据。
- 0.27.11 实机仅检查主菜单 F5 面板与 ProxyWar 页在新样式下的显示（并验证页内独立入口点击能加载随机图）；未对子玩家、全部页签和缩图后的每张地图重做实机验收。
- 最终 DLL：11243008 B，SHA256 F9D349CD3E2F2E7B1BB8FDBE0A5D5F60773F37701284D1ED07E8E1928E51C1A9。

## 0.27.10 手动模式 / 小地图 / 增援推进 / 控制模式 / 闪退排查

- **模式由房主手动选**：F5→代理战争中可选「正常对战 / 快速团竞 / 增援推进 / 控制模式」，不再按人数自动换算。`_selectedMode`只在等待大厅可改，开始后`_mode=_selectedMode`。
- **旧复活模式改名「快速团竞」**：失能/GG立即在己方出生点回满重发；新玩家自动分队立刻入场；不因团灭结束。
- **新增「增援推进」**：每15秒蓝、红各自动复活1人（优先最早倒地者）；一方全员失去战斗能力即败；任何活着的玩家进入对方出生点房间也立刻判该队胜。
- **新增「控制模式」**：占点对象为全部 Large/XL 房。红方每房每5秒+2票、蓝方每房每5秒+1票。未占房有人进入立即占据；敌方进入已占房后该房停票8秒，时间到若只剩敌方则翻转归属，若双方都在则续争8秒；离开不会立即丢归属。红夺房公屏报深度与横向位置（0=蓝出生，1=红出生）。蓝杀红+4票、红杀蓝+2票；每3票自动复活1人（优先最早倒地）；先到60票胜。全员失能且无足够票/出生点被压制则判负；敌人在出生房持续压制，离开后再保持5秒取消。票数、压制秒数、目标票都是可调常量。
- **RE限制**：只在可行动状态且本人在己方出生房间内可RE；阵亡/失能状态不能免费RE。LP/LD仍任何阶段只记偏好，到下次发装才生效。
- **缩窄地图**：保持1024画布/world offset512；有效room zone 128..896→**224..800**（576宽）。蓝出生`X0=124..X1=220`、红出生`X0=804..X1=900`（各内收96，仍左右对称）。
- **竖井放宽**：缩窄后Small-only竖井候选不足（100种子在seed38断连），现 `IsRopeTier` 允许 Small 三档 + Normal 三档连完全包壳5宽绳井（仍每房最多1根、平衡规则保留），大房/XL不连。--bpmanyrooms **100/300种子均全过**，retried99/294，avgRetained95.6/95.7%，zero/low/clipped=0，所有19模板均被使用。日志 D:\Projects\STEM_Fish_MOD\.cache\bpm100_wideRope.log、bpm300_wideRope.log。
- **一键启动竞态**：0.27.9的StartTestHost同帧RequestTutorialArena会在本地玩家未进入ClientIdToPlayerDict时调用SetLocalReady失败而卡角色选择；现在 `_autoTutorialNotBefore=now+1.2`，等待本机玩家进入ClientIdToPlayerDict再请求，并每0.2s重试SetLocalReady直到Waiting结束/本地确认。
- **新独立入口**：F5→代理战争顶部「随机生成地图并进入（ProxyWar 独立入口）」→`RandomRoomsPlugin.RequestFromProxyWarTab()`，日志 `[RR] ENTRY ProxyWarTab/random-generate-enter clicked.`；原随机地图tab一键日志 `[RR] ENTRY RandomMapTab one-click.`，便于下一次闪退定位入口。
- **闪退排查**：备份在 `.cache/recon/v559/crash10650/`。0.27.9 BepInEx日志止于场景SampleScene就绪已泵179670帧，Player.log止于UnloadedAssets，无托管异常/无新WER/无CrashDump；本机用0.27.9 F10→F9连续两图均成功，不能稳定复现，**根因未确认**。已修一键入口竞态并加入口日志/重入保护；若再现请留当时两份log。
- 构建：CU_ServerPilot 0.27.10 / RandomRooms0.9.5，Release 0 error仅2旧warning（ModUI.hoverStyle CS0169、MpGifts._hooked CS0414）。DLL 11239936 B，SHA256 E93EE56C5A7C5C5727C5007D508BB7A2712FC6CDC7AB8B9A1E113C5B05BA02FF，已部署到 Steam plugins；未启动实机（仅0.27.9旧版做过复现尝试）。

## 0.27.9 蓝队 LP1(LD1)  AS VAL 发装修复

- **根因已由实机日志确认**：蓝LP1先发两个水晶，旧`PutInBag`调用`body.FirstEmptySlot()`，第一个空槽正是主手槽`body.handSlot=0`。两个水晶占住手槽后，`body.PickUpItem(as_val, 0, true)`的`!HoldingItem(slot)`不满足而静默返回（void），AS VAL留在世界里、父节点为null。AK套没有水晶所以正常；从AK改LP1重发时水晶又先占槽，所以再次失败。实机日志`grip as_val ... parent=null slot=-1`与`grip ak101skp ... parent=InvSlot(3) slot=0`吻合，物品列表一直含`as_valx1`但不代表已入槽。
- **修复**：新`PutOnPerson`遍历`body.slots`，跳过`body.handSlot`及`sl.isHand`的手槽，只把水晶放进普通随身槽；找不到空闲普通槽则警告并不占手槽。随后AS VAL正常PickUpItem到0号主手并应用握持偏移。
- **诊断**：若仍拾枪失败，日志新增`[ProxyWar] pickup failed <gun> ... gunSlot= handSlot= isHand= canPickUp= slotOccupied= holdingThis= onlyHold=`。
- **构建**：CU_ServerPilot 0.27.9；Release 0 error，仅原有2警告；DLL 11222528 B；SHA256 `5DB7410BA3B8466D3B4B47212B1F9F69EDD6F3D94C08A4EE850102DC411CBB6A`。已复制部署，未启动游戏。

## 0.27.8 本轮（m10068 八项）

- **全枪声服务器监测**：GunSoundNet 新增 Harmony Postfix `Together.GunScript_Fire_MultiplayerPatch.PlayerBodyShoot_VisualsTypeShit`。Host收到任何玩家开枪后按其枪/枪口坐标在主机本地播放并排队原生语音中继（以开枪者为speaker），不再依赖射手客户端自行上报。Host自己的枪由 `GunScript.Fire` postfix 同路广播；带插件射手本地听嵌入单发，没插件射手由Host用 `ServerMain.Server_AnnounceSound(...,"rifleshot",仅射手)` 给原版步枪声兜底（客机无需装MOD即可被别人听见）。
- **蓝 LD1 没发 AS VAL / 传送失败**：0.27.7日志里部分玩家开局时 `[ProxyWar] grip ... parent=null slot=-1 before=(-6.5,420.24)`，说明他们还没真正进图就发了装备/传送。0.27.8：`RefreshRoster` 只纳入 `IsFullyInArena`（body非空，arenaReadyAt+0.8s 后，本机或客机 `ServerPlayerState.is_loaded_in`）的玩家；`RespawnReinforcement` 也检查。**START 有未加载玩家时不发装，置 `_startPending` 私聊房主“等待加载”，HostUpdate 每帧重试，全部就绪自动开局；20秒仍未好则取消并提示重试。** 新进增援玩家要加载完才分队发装；普通模式进图未就绪者先不进名单，就绪后仍按局中观战处理。
- **传送重试**：`Teleport` 后若与原位距离>2.5，登记 `_pendingTp`，每0.3秒重试最多8秒并记录 `teleport retry/confirmed/unconfirmed`，只重试传送不清装重发（防止掉观战区/默认出生点墙边）。
- **RE 整备**：对局中、在己方出生房间内、尚在战斗的玩家聊天发 `RE` → `ReviveCharacter→Heal→InitSkills20→ClearInventory→GiveLoadout→SafeNewGO`；回满生命并按当前LP整套重发，`Deaths`不变、不算阵亡。非出生房/阵亡/观战/增援等待中私聊拒绝并说明。`LP1/LP2/LD1/LD2/GG/START/HELP/RE` 均由服务器原生聊天入口捕获、不再公播；LD/LP仍任何阶段只记偏好不立刻发装。
- **握持再左移**：`HandArtOffset=(-1.400,-1.744)`（旧-1.155左移0.245 world）；四枪 VisualOffset≈AK(-.279,-1.606)、AS(-.440,-1.494)、M4A1(-.556,-1.357)、M4CAR(-.951,-1.281)。muzzle同步同减0.245x：AK(2.712,-1.187)、AS(2.401,-1.152)、M4A1(2.436,-1.046)、M4CAR(1.699,-.832)。0.27.7已验证 `VisualOffset` 真被写到手槽；本轮只微调左移。
- **库存枪图放大**：`InventoryIconScale 2.50→4.40`（仅库存/地表图标，世界宽度和枪口不变）；PNG本身无异常透明边，仅2px padding。
- **四把枪声整体更响**：四个嵌入单发 f32 重新提高RMS到约 AK .2302 / AS .1256 / M4A1 .2137 / M4CAR .2088（峰值≈.995，限幅防爆音；AS仍最轻）；`FireVolume=1.00` 不变。
- **正常模式入场音乐**：仅在 `!_reinforcement`（蓝+红>6）成功开局发装后，蓝/红各随机1名“幸运儿”，以其位置为音源播放对应队歌（运行时 Opus 分帧，原生语音通道）。红队 `Assets/EntranceMusic/red_music.f32` 28.907s/723帧、蓝队 `blue_music.f32` 24.917s/623帧；48k mono，80ms淡入、末2秒fade-out。Host本地也按位置听到；原版Together客机可听，受语音规则/听距/收听音量约束。`QueueHostRelay`同speaker新枪声会替换Ta剩余音乐帧（例如幸运儿立即开枪）。增援模式不播。
- **构建**：Release 0错误，仅2旧warning（ModUI.hoverStyle CS0169、MpGifts._hooked CS0414）。DLL **11221504 B**，SHA256 `9E9F4BA8A79E957AF13406F17FA1D130EF07625E7FF64A7B13F1E8239F7E8305`，已部署到 Steam plugins；无游戏进程、未实机。

## 0.27.7 握持实机校准（m09925/m09926/m09993）

- **根因从日志确认**：0.27.6 的 `[ProxyWar] grip … parent=InvSlot isHand=False before=(0.00,0.00) set=(1.76,0.25)` 说明 `InventorySlot.isHand` 在实际手槽上是 false（这个字段在 prefab 序列化中没设），CUCoreLib 的 `ApplyCustomHeldOffset` 与我们 `if(isHand)` 的显式赋值都没执行。0.27.5 同样未生效；截图实际是“贴图中心=手槽原点”的零偏移，worldW 又变大使握把跟着变大、看起来离手更远。
- **真正实际的手槽是 `body.handSlot`**（PlayerCamera 也用它）。GiveLoadout 现在把枪 `PickUpItem` 到 `body.handSlot`，拾枪后 **无条件** 写 `gunItem.transform.localPosition = (held.x, held.y, before.z)`，不再读 `isHand`。日志新增 `slot=… handSlot=… applied=(实际写回的x,y) …`。
- **公共手部艺术偏移**：用用户 1920×1080 实机 AS VAL 截图量：枪图中心=手槽锚点≈screen(994,479)，白手套/前臂亮区中心≈(967,520)，像素/世界≈23.56。把逐枪握把向量(`-gripOffset`，0.27.5 的量测)加上统一的 `HandArtOffset=(-1.155,-1.744) world`。四枪最终 VisualOffset：AK101SKP≈(-.034,-1.606)，AS VAL≈(-.195,-1.494)，M4A1≈(-.312,-1.357)，M4CAR≈(-.706,-1.281)。对照0.27.6的零偏移：枪整体向左约0–27px、向下约30–52px（AS 约左4px/下35px，正是图中所需）。
- **枪口同步**：`BarrelOffset`/`MuzzleOffset` 同时加 `HandArtOffset`：AK(2.957,-1.187)、AS(2.646,-1.152)、M4A1(2.681,-1.046)、M4CAR(1.944,-.832)。如果不改枪口，实际枪口/特效会随贴图偏移错位；现改由 RegisterGun 统一计算并写进日志。worldW/stock icon2.50/重量/后坐力/枪声等0.27.6的值都没有动。
- **构建**：CU_ServerPilot 0.27.7，Release 0错误仅2旧warning；DLL 876544 B SHA256 `3FFE271039DA8BE22FE50C6452FED4F50444580DE2D2E53DD5BB327D8F2F9D10`，已部署；未启动游戏实机。实测请重启后发 `[ProxyWar] grip` 新日志看 `applied=` 是否等于新偏移。

## 0.27.6 本次改动（m09290 八项反馈）

- **握持二次修正**：在0.27.5按像素握把中心的VisualOffset上额外加 `HandArtOffsetX = 0.80f`（world），并在拾枪后显式把同一 `GunGearPack.TryGetHeldOffset` 值写到 `gunItem.transform.localPosition`；新日志 `[ProxyWar] grip <gun> ... before=(...) set=(...) parentLossy=...` 可核对是否真的覆盖了旧值。枪世界宽仍6.20/5.90/6.20/5.50，库存图标仍2.50。
- **营养维持**：Host每1秒将在线存活玩家 `body.hunger<100`/`thirst<100`补到100（不压高值）；通过反射调用 `Together.MedicalSync.SendHealth(netBody,false,ServerMain.AllClientIdsExceptHost,false)` 发原版同步包给全部客机；同插件客户端的状态广播带 `vitals`。
- **疑似闪退的防护**：检查完整BepInEx/Player日志与Windows事件：第一局结束到主菜单正常，下一局日志断在加载后、无托管异常栈、无新crash dump，不能确认原生崩溃根因。已给 `GunSoundNet.Update` 加 `Util.IsInWorld() && WorldGeneration.world != null` 门：离开世界/换图时立即清 `_pendingVoiceGun`、旧relay的mod client缓存及hello，不再在菜单继续pump上一局语音帧。另在0.27.6把离开世界后的状态收敛；仍需实机验证连续两局。
- **红队 LP1 增强**：装备里加原版 `bellyarmor` 腹甲（DownTorso，与胸挂/内衬并存）并把一个原版 `dynamite` 炸药放进黑背包；其它四套物品与0.27.5一致，LP2仍不带等离子切割器。
- **增援模式**：房主开始一局时若蓝+红人数 `<=6` 自动 `_reinforcement=true`。此模式不会因一方全失能自动 EndMatch（房主仍可F5手动判胜/停止）；任何蓝/红队员失能（不满足 alive/conscious/blood>=20）或输入GG，都立刻在自己队伍出生点 `Server_ReviveCharacter+Heal+InitSkills20+ClearInventory` → 按当前LP偏好重发整套装备 → 传送。新加入的玩家均衡自动分队后同样立刻出生发装参战，不留观战区。`>6` 人为原正常团灭胜负模式。
- **LD/LP 任意时刻可输**：Lobby/Playing/Ending均接受LP1/LP2(及LD1/LD2别名)，只改 `_lpPrefs[id]`/现值，绝不立即发装；偏好跨地图保留，正常下一局开局或增援复活时才按偏好给装。普通模式对局中输入则下一局发装生效。
- **富文本自动反馈**：开局/增援模式/增援复活/倒地/恢复/阵亡/对局结束/房主重置/分队等少量关键消息使用 `<color=#..><b>…</b></color>`（Unity rich text）；F5面板 `_row` 已richText=true，动态显示增援/正常规则和阶段。
- **进服提示等完全进图**：私有操作指导SendGuide只在 `IsFullyInArena(pl)` 成立后发：已过 `_arenaReadyAt+0.8s` 且 `pl.IsLocal` 或 `pl.ServerPlayerState.is_loaded_in`。`_guided`防重发；房主手动重发按钮仍可随时发。
- **构建**：Release 0错误、仅2旧warning；DLL 876032 B，SHA256 `AC9C28239F0BBA41DEF8460989772376CD195ACEBF9ABB14CF41FEC398A6C608`，已复制到 Steam/BepInEx/plugins，本轮未启动游戏。之前0.27.5六项枪械/命令/减重修复仍保留。

## 0.27.5 本次改动（m08987 八项反馈）

- 握持与尺寸：按最终像素图量握把中心，设置 CUCoreLib VisualOffset让手落在握把（AK/AS/M4A1/M4CAR）；pivot仍中心保原版客机同步，BarrelOffset/MuzzleOffset同步加偏移。world宽再提到6.20/5.90/6.20/5.50；InventoryIconScale=2.50。
- 原版拉栓声恢复：CustomRack/CustomUnrack=null；开火仍FireSound静音+每发GunSoundNet嵌入单发（0.27.2原生语音，射手本地立即一次，其他人按语音规则，失败才旧relay）。
- 聊天命令不再公播：Harmony Prefix在Chat.Server_PlayerChatMessageSend服务器入口识别LP1/LP2/LD1/LD2/GG/START/HELP，直接交Host HandleCommand后return false；不触发OnPlayerChatMessage广播也不双触发，server_mute_tc仍遵守。
- 命令自动回执改私聊：LP1/LP2锁定、GG确认、START阶段错误仅Private给发令者；开局/分队/失能/阵亡/胜负/MVP全局播报保留。
- 开局/重置技能 STR/RES/INT 从15改20（InitSkills及对应文案）。
- 装备核对：修LP2误带plasmacutter（仅LP1有）；其余四套按清单不变；发装日志新增 items=[逐项计数]。
- 黑色双肩包：GearArt/blackpack.png换成原版bigPack 24x24轮廓/alpha/织纹，重着色炭黑；不再手绘小图。
- 减重：tachelmet0.6、platecarrier1.8、fishcoat0.7、fishpants0.55、fishboots0.6、blackpack0.6、liner_full0.4 kg；earmuffs/tacticalboots原版未动；四枪2.6/2.1/2.2/1.9 kg。
- 构建：DLL 867328 B，SHA256 659E00BA2DB988230911996A70825F9ED87207E33511E8CE88BF9F092E1D5D96；Release 0错误仅2旧warning；已部署，未启动实机。表与说明见 GUNGEAR_PACK.md / PROXYWAR.md。

## 0.27.4 本次改动：正式随机图也加载观战区内饰

- 正式随机图现在会把作者的 `AuthorLounge` 房间蓝图（含 34 个建筑、4 个物品）一并印到观战区；之前 `BlueprintPlacer.Apply` 只处理了网格房、蓝/红出生点，Hall 被跳过，所以进图观战区是空的。
- 不是“空房排除机制”把它滤掉了：AuthorLounge 模板有内容，只是套用流程根本没把它列入房间清单。
- 追加覆盖校验：只要 library 里有 Lounge 模板而最终没有为 `p.Hall` 记录 blueprint use，生成会被拒绝并重新尝试，防止回归。
- 观战区仍与竞技区域隔离（无门/通道/绳/通风口），里面是用户自己的作者内饰；本轮只增加观战区套用逻辑，未改其它模板、数值与 Proxy War 流程。

## 0.27.3 本次改动：修入图初始化、Host手动控制台、单人调试

- 修根因：0.27.2 的 ProxyWar.EnsureInstalled 把不存在的 DamagePostfix 反射成 HarmonyMethod，抛 ArgumentNullException("method")；异常又让 OnArenaReady 的后续房间/名单初始化没跑完，所以房主进图后不会立刻被送观战区/Heal/技能20。现已真正补上伤害后钩子（伤害与最后攻击者统计也就能用了），安装改成所有步骤成功才置_installed、失败仍继续初始化并由Update重试。
- 正式图每次 OnArenaReady 后立即进大厅：已安装的回调每帧 RefreshRoster，房主和每个新进玩家都会自动分队、清装、Heal、STR/RES/INT=20、传送观战区。
- F5 第9页签改为 **仅房主(Host)用的管理控制台**。原生客机默认没有这个MOD，只靠聊天框输入指令；非Host就算装了也看不到管理按钮，只显示提示。
- 房主管理按钮：开始对局（单人/单队也可调试）；停止当前对局/重置大厅（所有在线玩家→观战区、Server_ReviveCharacter、Heal、技能20、清包、默认LP1）；重新均衡分队；每个玩家→蓝/→红（改队恢复LP1）；全员回满生命/状态+技能20；给全员重发操作指导；房主手动判蓝/红胜；立即返回主菜单。
- 单人调试：大厅只有一队甚至只有1人也能点开始；_singleTeamDebug=true时不会因对方为空自动判团灭，仍可用房主“停止对局/重置”结束或房主手动判胜。
- 消息精简：进图公告、HELP私聊只留指令用法，不再反复贴背景/装备全文/规则长文；背景留在F5页脚和服务器描述里。开局只播短公告。


## 0.27.2 本次改动：枪声走原生语音管线

- 四把自定义枪每次真实开火：射手本地仍立即 2D 播自己的嵌入单发；**其他玩家**由 GunSoundNet 把同一段 PCM 重采样为 24k/40ms 的 Opus 帧，经 Together 原生 OffMain.QueueVoice → SERVER_VoiceChatBlob → Host 原版语音规则（sender vc_output、听觉增益、max_hear_distance、失能等）→ vc_output 解码。原版 Together 客机也能听到，不需要安装本插件。
- 语音规则关闭或找不到 voiceQueue 时自动回退 0.26 的 MultiplayerBridge relay（此回退需要 Host/其他客户端装插件）。
- 本机开火立即声不变；远端枪声有头部位置/衰减并会触发说话嘴形。原生语音管线的限制（不开语音、server_mute_vc、听距外、my_listener_volume=0、同时开麦占缓冲等）见 [PROXYWAR.md](PROXYWAR.md) 第八节。
- 没有改 Proxy War 状态机、LP 指令、发装或计分。详细文档：[PROXYWAR.md](PROXYWAR.md)、[GUNGEAR_PACK.md](GUNGEAR_PACK.md)、[RandomRooms/README.md](RandomRooms/README.md)。

## 0.27.1：原生聊天框指令

Host 订阅 Together 原生 Chat.OnPlayerChatMessage，聊天框发送 **LP1 / LP2 / GG / START / HELP** 即可（兼容 LD1、LD2 笔误）。任何客户端（包括原版客机）可发，指令作为普通公聊显示，Host 自动处理。F5 第 9 页签「代理战争」的按钮也走同一个 Chat.SendChatMessage 入口。

## Proxy War 代理战争（0.27.0 起的正式模式）

- 所有玩家进入地图先在观战区出生；Host 在 F5 第 9 页签（仅 Host 可见的管理面板）点击开始。新玩家自动均衡分队（蓝守方 / 红攻方），技能全 15 并治疗满状态。
- 分队后可在聊天框选择 LP1 / LP2：蓝队 Terra 突击用 AS VAL、蓝队 Terra 光瞄用 AK101SKP；红队 CIA 突击用 M4CAR、红队 CIA 光瞄用 M4A1。LP2 多备弹和光瞄镜，LP1 多等离子切割器；实际发装表与数值见 [PROXYWAR.md](PROXYWAR.md)。
- 所有人就绪后 Host 发 START：清掉临时装、按 LP 发整套装备（步枪内置一个满弹匣，备用弹匣装在弹挂甲里），传送到各队出生房。之后才进入战斗。
- 血量内部量 bloodVolume = 2.5 + amount*0.025；<2L（bloodVolume<-20）彻底死亡并回观战区；bloodVolume<20 或昏迷 consciousness<=30 为丧失行动能力，可聊天 GG 放弃。一个阵营全员丧失行动能力即被歼灭，另一队胜。
- 胜利后服务器公屏打印胜方、MVP、所有人战绩；5 秒后自动回主菜单，可重新随机图开下一局。上一把 MVP 仍在下一把时额外发放雇佣兵围巾。
- 其余配套：新玩家私聊操作指导、F5 第 9 页签控制、战况同步、原生聊天 LP/GG 指令、伤害/击杀统计。
- 对原生客机：Host 的传送/治疗/发装/计分/结算/聊天指令全部服务端执行，不需要客机装插件。0.27.3 起 F5 代理战争页仅 Host 管理用，不再提供客户端控制界面；自定义四枪的原生语音管线枪声原版客机也能听（受Together语音规则限制）。

## 其他功能（既有）

| 页签 | 用途 |