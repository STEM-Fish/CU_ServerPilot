# GunGearPack — CU_ServerPilot 0.27.29 自定义枪械、服饰、耳塞与枪声

> **0.27.29**：AS VAL 射速 0.095→0.078s，M4CAR 0.070→0.105s；蓝/红 LP1 均配 bellyarmor；GunGrip 第12套 screenOffsets AK(0.442,-0.49) AS(0.369,-0.243) M4A1(0.252,-0.316) M4CAR(-0.243,-0.738)，由槽基逆变换为 local；握持/枪口/防穿墙保留。

> **0.27.20**：导入第5套 screenOffsets 经反射槽基逆变换；BarrelOffset改为最终像素枪嘴(PPU8)的gun-local坐标。新增 `GunFireSafety.cs`：本地枪口穿墙时临时夹到墙前，Host拒绝 torso→muzzle 被Ground遮挡的客户端命中。DLL SHA256 53530439…3DA94。

> **0.27.19 第四套屏幕偏移导入**：ak(-0.279,-2.842)、as(-0.4399,-2.682)、m4a1(-0.5558,-2.638)、m4car(-0.9507,-2.434)；经0.27.18反射槽基逆变换为local(0.110,-2.854)/(0.280,-2.703)/(0.398,-2.666)/(0.805,-2.486)。DLL SHA256 18FAC238…55BCF。
> **0.27.16 第三套校准**（2026-12-27T14:35:38.194Z，cu_gun_grip_offsets (2).json）：AK(-1.226,-1.648)、AS(-1.269,-1.502)、M4A1(-1.706,-1.328)、M4CAR(-1.735,-1.648)。仍为最终CustomItemInfo.VisualOffset，已直接替换ImportedVisualOffsets四值。DLL11243520B SHA25649AD8D6C…F6B37D1B2。
> 0.27.15旧值：AK(-0.512,-2.056)、AS(-0.789,-1.837)、M4A1(-0.847,-1.794)、M4CAR(-1.109,-2.114)。
> 0.27.14旧值：AK(-0.512,-1.488)、AS(-0.789,-1.313)、M4A1(-0.847,-1.197)、M4CAR(-1.109,-1.167)。

> **0.27.13 更正**：0.27.12的独立库存icon方案撤回（`Icon=invIcon`影响了世界掉落尺寸，已删4个inv_*.png；恢复`Icon=sp, InventoryIconScale=4.40`）。物品栏里枪图小就保持原样。所有握持/世界贴图仍用最终高清PNG。
> **当前Gun Grip Lab v2**：[tools/GunGripLab.html](tools/GunGripLab.html) 单文件、真实角色实机截图+枪图，可保存localStorage、导出/导入JSON（schema cu_serverpilot.gun_grip.v1）。旧0.27.12的白手示意图及说明作废。
> **0.27.12 入场音乐修复仍保留**：仅QuickTdm不播，Normal/增援推进/控制模式开局播。

> **0.27.12 新**：库存图标改用独立64×64斜置方图 `inv_{name}.png` + `InventoryIconScale=4.50`（只库存，世界SDF不变）；入场音乐扩到 Normal/Push/Control（仅QuickTdm不放）；`tools/GunGripLab.html` 单文件对位器。最新DLL 11255296B SHA256 0807542E…4582D2；详见 README 0.27.12节。

> 适用 Casualties: Unknown 1.1.0 + Together 5.5.11 + CUCoreLib 1.2.1。**0.27.8 更新握持/库存图标/枪声音量、Host监听全部枪声与正常模式入场队歌**；未实机验收。
> 构建：CU_ServerPilot 0.27.8 / RandomRooms 0.9.4。Release 0错误、2条旧warning（ModUI.hoverStyle CS0169、MpGifts._hooked CS0414）。
> 部署 DLL：D:/Steam/steamapps/common/Casualties Unknown/BepInEx/plugins/CU_ServerPilot.dll，11221504 B，SHA256 9E9F4BA8A79E957AF13406F17FA1D130EF07625E7FF64A7B13F1E8239F7E8305。
> 预览图为0.27.5旧版：[design/gun_gear_v0275_showcase.png](design/gun_gear_v0275_showcase.png)。

## 0.27.8 本轮（m10068 握持/图标/声音）

- **握持再往左**：`HandArtOffset` 从0.27.7的(-1.155,-1.744)改为**(-1.400,-1.744)**；最终 VisualOffset：AK≈(-.279,-1.606)、AS≈(-.440,-1.494)、M4A1≈(-.556,-1.357)、M4CAR≈(-.951,-1.281)。muzzle/BarrelOffset亦同步偏移x：AK(2.712,-1.187)、AS(2.401,-1.152)、M4A1(2.436,-1.046)、M4CAR(1.699,-.832)。其余握持机制沿用0.27.7（写 body.handSlot 后无条件写localPosition；isHand字段不可信）。
- **库存图标**：`InventoryIconScale` 2.50→**4.40**。仅库存/掉落图标，worldW与射击坐标不变。
- **四枪声音更大**：嵌入四段单发48k mono f32重新提高整体RMS：AK .2302、AS .1256、M4A1 .2137、M4CAR .2088；峰值≈.995；FireVolume四把仍1.00。原本地2D立即播，他人走原生语音；0.27.8改为**Host监测所有人的开枪**（Postfix `Together.GunScript_Fire_MultiplayerPatch.PlayerBodyShoot_VisualsTypeShit`）并对射击者id排队原生语音帧（Host自己由GunScript.Fire Postfix同路）；不再依赖客机射手自行上报。无插件射手由Host给自身 `Server_AnnounceSound("rifleshot")` 兜底自听；其他Together客机可听Host中继的嵌入声。
- **正常模式入场队歌**：新 `EntranceMusic.cs` 嵌入 `Assets/EntranceMusic/blue_music.f32`(24.917s,623 Opus帧)与`red_music.f32`(28.907s,723帧)，48k mono,80ms淡入,末2s渐出；仅正常模式(!reinforcement)成功开局后各队随机一名幸运儿作为声音位置；Host本地定位播+通过GunSoundNet.QueueMusicRelay向全员原生语音帧播放；增援模式不播。同speaker开火会替换Ta剩余音乐帧。
- **Host监听枪声所需**：Host需要收到Together原版PlayerBodyShoot网络事件；配套仍为Together5.5.11。客机不需本插件也可被Host听到（Host本地播）并收到原生语音中继；无插件射手自身只能听原版rifleshot兜底。

## 0.27.7 握持实际生效修复（m09925/026/09993）
- 0.27.6日志 `isHand=False before=(0.00,0.00)` 证明 CUCoreLib 的 `ApplyCustomHeldOffset` 和有条件 localPosition 都未运行。`InventorySlot.isHand` 在真实手槽上是 false，不是判断依据；活动手槽用 `body.handSlot`。GiveLoadout 现在拾枪到 `body.handSlot`，随后无条件写 localPosition，日志含 `slot/handSlot/isHand/applied`。
- 0.27.6 的 `HandArtOffsetX=+0.80` 已删除。用 1080p AS VAL 实机截图测得从 '贴图中心=手槽锚点' 到可见手套中心的公共修正：`HandArtOffset=(-1.155,-1.744) world`（左/下）。四枪最终 VisualOffset：AK(-.034,-1.606)、AS(-.195,-1.494)、M4A1(-.312,-1.357)、M4CAR(-.706,-1.281)；同时把相同向量加到每枪枪口坐标：AK(2.957,-1.187)、AS(2.646,-1.152)、M4A1(2.681,-1.046)、M4CAR(1.944,-.832)。
- 下表'枪口局部坐标'已按0.27.7更新。校准方法：每枪先用自身像素握把中心算基础向量的反向，再加同一个 HandArtOffset；因此四把都按同样手槽/前臂美术偏移对齐。world宽度、库存图标2.50、重量、声音、数值均未改。

## 0.27.6 握持二次修正（m09290）

- 0.27.5的VisualOffset确实已经按握把像素中心计算，但实测看起来手仍靠弹匣。0.27.6在 RegisterGun 的 `gripOffset.x` 再加 `HandArtOffsetX=0.80f` world（估计手部手套美术中心在slot锚右侧），再把最终值存入 `_heldOffsets`；`GunGearPack.TryGetHeldOffset(id,out Vector2)`供ProxyWar使用。
- ProxyWar.GiveLoadout 在 `body.PickUpItem(gunItem,...,true)` 后取 `gunItem.transform.parent.GetComponent<InventorySlot>().isHand`，若是手就显式 `gunItem.transform.localPosition=new Vector3(held.x,held.y,before.z)`，不让CUCoreLib的旧偏移值留在屏幕上。日志 `[ProxyWar] grip ... parent= isHand= before=(x,y) set=(x,y) parentLossy=` 用来验证是否生效/父槽是否有缩放。
- 新的最终VisualOffset.x：AK1.921、AS1.760、M4A1 1.644、M4CAR1.249（y与0.27.5相同）；BarrelOffset/MuzzleOffset仍用表值。枪图/world宽/库存图标2.50均不变。

## 0.27.5 八项反馈改动

1. **握持/尺寸**：按最终贴图像素测得握把中心，用 `CustomItemInfo.VisualOffset` 让手落在握把而不是弹匣上（pivot 仍居中以兼容原版客机同步）；`BarrelOffset`/`MuzzleOffset` 同步加握把偏移。四枪世界宽 AK 6.20 / AS 5.90 / M4A1 6.20 / M4CAR 5.50；`InventoryIconScale=2.50`。
2. **恢复原版拉栓声**：`CustomRack=null`、`CustomUnrack=null`；每发开火仍由 `FireSound=_silentCycle` 静音原版开火并交 `GunSoundNet.FirePostfix` 每发只响一次自己的嵌入单发。
3. **聊天命令不公播**：Harmony Prefix 在服务器入口 `Chat.Server_PlayerChatMessageSend` 读取后识别 LP1/LP2/LD1/LD2/GG/START/HELP，交 Host 处理并 `return false`；不触发 `OnPlayerChatMessage` 公屏广播，也不会事件双触发。server_mute_tc 仍尊重。
4. **命令回执仅令者可见**：LP1/LP2 成功只用 Private 私聊发令者；GG 确认、START 的阶段错误等也 Private；开局/分队/倒地/恢复/阵亡/胜负/MVP等全局战报仍 Public。
5. **技能20**：入场、Host重开大厅、全员重置、开局发装等 InitSkills 把 STR/RES/INT 均设20（原15）；相关按钮/公告文案同步。
6. **四套装备核对**：修复 LP2 光瞄套误带 `plasmacutter` —— 现在仅 LP1 突击套带皮带里的等离子切割器。蓝LP1两枚水晶不损坏不重力；红LP1注射器灌满 `highgradestimulant`100；LP2带多备弹/光瞄/医疗；详见 PROXYWAR.md。发放日志新增 `items=[逐项xN]`。
7. **黑色双肩包**：Assets/GearArt/blackpack.png 改为原版 bigPack Sprite 的24×24原轮廓/alpha/织纹折痕，仅按亮度重着色成炭黑（不再用手绘16×16）。原版图未改。
8. **MOD新物品减重**：tachelmet 0.6、platecarrier 1.8、fishcoat 0.7、fishpants 0.55、fishboots 0.6、blackpack 0.6、liner_full 0.4 kg；earmuffs(.25)与 tacticalboots 原版不动；枪重量见下表。

## 四把枪（0.27.0 数值，0.27.5 仅减重/握持/图标）

全部：全自动、`AmmoType.Rifle`、`FeedType.Mag`、MagCapacity 30、ShotsPerFire 1、ConditionLossPerShot 0、destroyAtZeroCondition=false、`JamChanceMultiplier=0`，备弹/弹药使用原版 `riflemagazine`，可装超30。

| 枪 | 结构/动物伤害 | gas秒 | 散布 | 后坐力knock | 响度 | 重量kg | 价值 | 卡壳 | 世界宽 | 握把像素 | 枪口局部坐标 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|
| AK101SKP `ak101skp` | 140 / 105 | .100 | .030 | .48 | 1.35 | 2.6 | 420 | 0% | 6.20 | (71.5,36.0) | (2.712,-1.187) |
| AS VAL `as_val` | 152 / 132 | .095 | .015 | .28 | .28 | 2.1 | 460 | 1.5% | 5.90 | (71.5,43.0) | (2.401,-1.152) |
| M4A1 `m4a1` | 124 / 86 | .082 | .013 | .32 | 1.25 | 2.2 | 380 | 0% | 6.20 | (81.5,55.0) | (2.436,-1.046) |
| M4CAR `m4car` | 112 / 78 | .070 | .038 | .20 | 1.40 | 1.9 | 340 | 0% | 5.50 | (84.5,66.5) | (1.699,-.832) |

枪图：224×62 / 212×68 / 224×82 / 202×99 透明PNG（2x高清量），彩色pixel-art约96色，轮廓为统一暖铜色内1px `(170,134,84)` + 外1px深色 `(9,13,17)`，不是原图残留白边。`SpriteScaleDimensions.Width=worldW*8`；`InventoryIconScale=2.50`；`VisualOffset` 计算 `(texture.width*0.5-gripX, gripY-texture.height*0.5) * worldW/texture.width`，**0.27.7最终** AK约(-.034,-1.606)，AS约(-.195,-1.494)，M4A1约(-.312,-1.357)，M4CAR约(-.706,-1.281)（逐枪 -grip + HandArtOffset(-1.155,-1.744)）。

## 枪声（0.27.2 原生语音管线，0.27.5 保留）

- 每把枪嵌入 `Assets/GunAudio/*.f32`（48kHz mono floatLE，单发截取：AK .62s / AS .60s / M4A1 .82s / M4CAR .72s），峰值约0.995；`FireVolume` 四把均1.00。
- 射手本地：`GunSoundNet.FirePostfix`（Harmony Postfix on `GunScript.Fire`）立即 `Sound.Play(ourClip, barrel, true, ...)` 2D播一次自己嵌入单发。
- 其他人：同一段 PCM 重采样24kHz，切40ms/960样本 Opus 帧，通过 Together 原生 `OffMain.QueueVoice → Voicechat.EncodeOffThread → SERVER_VoiceChatBlob → Host Voicechat规则 → CLIENT_VoiceChatBlobRelay → vc_output`，按射手位置3D、触发嘴形；原版 Together 客机也能听。
- 回退：仅当 MultiplayerBridge 可用但语音管线不可用（VCRULE_enabled关闭或 voiceQueue 找不到）时，走旧 `cusp.gungear.fire/play` relay（仅Host/同插件客户端），不会双响。
- 原生语音规则限制：server_mute_vc、my_listener_volume=0、超出 max_hear_distance、听觉受损、speech impaired 等可能听不到原生声道；同时开麦/枪声共用队列可能排队。详见 PROXYWAR.md 第八节。
- 拉栓声已恢复为原版 `gunrack/gununrack`；自定义的静音clip不再用于 CustomRack/CustomUnrack。

## 可穿戴（自定义7件 + 原版耳塞1个id）

| id | 名称 | slot / 肢体 | 防护 | iso | hitLoss | weight | value | 备注 |
|---|---|---|---:|---:|---:|---:|---:|---|
| tachelmet | 战术头盔 | helm / Head | 2.333 | .35 | .30 | .6 | 280 | 原旧DLC外观，正常耐久，destroyAtZero=true |
| platecarrier | 战术弹挂甲 | outertorso / UpTorso | 2.333 | .28 | .45 | 1.8 | 320 | jump−.06；Container5格、单件2kg、减负.5 |
| blackpack | 黑色双肩包 | back / UpTorso | .20 | .10 | 0 | .6 | 70 | Container16格、单件4kg、EncumbranceReduction1；原版bigPack24×24转炭黑；Icon/WornSprite同图 |
| fishcoat | 灰色冲锋衣 | coat / UpTorso | .20 | .30 | 0 | .7 | 120 | 可叠穿弹挂甲；旧DLC图 |
| fishpants | 灰黑复合长裤 | legs / ThighF | .20 | .25 | 0 | .55 | 110 | 旧DLC图 |
| fishboots | 黑色硬胶靴 | feet / FootF | .10 | .20 | 0 | .6 | 90 | jump+.04；旧DLC图 |
| liner_full | 抗冲击全身内衬 | liner_full / UpTorso | .18主 + Harmony补 | 0 | 0 | .4 | 180 | 见图标说明；不扣耐久 |
| earmuffs | 耳塞 | 原版hat槽 / Head | .125 | .2 | .1 | .25 | 18 | 原版物品，只把显示名注册为“耳塞”；防听损 `HasHearingProtection` 认id earmuffs |

`liner_full`：原来10件部位内衬已全部不再注册，合并为单件。原版只计UpTorso .18（防躯干主槽）；`GunGearPack.LinerArmor_Postfix` on `Limb.GetArmorReduction`：若穿着 `liner_full`，UpTorso跳过（已计），DownTorso +.18，臂 +.12，腿/脚 isLegLimb +.14，其余非头肢 +.10，头不保护。穿在冲锋衣、弹挂甲内可叠；旧10内衬id的存档物品可能变成缺失定义，需重新给装。

`blackpack` 贴图来源：游戏 resources.assets `Sprite bigPack path_id2443` 与 `Texture2D bigPack path_id435` 24×24、pivot(.5,.5)、PPU8；alpha bbox(0,7,14,24)。重着色：L=.2126R+.7152G+.0722B，t=clip((L−126)/55)，dark=20+48*t^1.15，RGB=(dark,dark*1.015+1,dark*1.035+2)，保原alpha。仍用自定义id `blackpack`，不是覆盖原版id `bigpack`。

## 测试与日志

- 重启游戏（更新前打开游戏必须完全退出）→ F5→Spawn 搜 `AK101SKP` / `AS VAL` / `M4A1` / `M4CAR` / `黑色双肩包` / `抗冲击全身内衬` / `耳塞`。
- 看 `BepInEx/LogOutput.log` 搜 `[CU_ServerPilot] gun `：应有 `worldW=`、`grip=(...)`、`visual=(...)`、`muzzle=(...)`、`iconScale=2.5`、`audio=True`；`GunGearPack in Item.GlobalItems: guns=4/4, gear=8/8`。
- 看 `[ProxyWar] loadout ... items=[...]` 可核对蓝LP1/红LP1/蓝LP2/红LP2实际发放；LP2不应再有 plasmacutter。
- `GunSoundNet installed ... voiceQueue=True` 后首枪应出现 `native voice path active`；如果射击仍听拉栓、手仍握弹匣、黑背包不是黑色大包，请看日志并把 `[CU_ServerPilot] gun`/`[ProxyWar] loadout` 行贴回。
- 声音：远端需要Together语音规则启用；没有安装插件的原版客机走Host转发原生语音，也能听（受同语音限制）。
- 静态验证：本轮已 Release 编译成功0错误，仅2旧warning；未启动游戏，未实机验收。