# Casualties Unknown v1.1.0 + Together 5.5.9 — 可用资源清单（只读调研）

> 调研日期：2026-12-19（Asia/Shanghai）　｜　目标：为后续房间内饰、物资布置预先摸清方块、液体、实体/建筑/物品 prefab。
> **范围与边界**：只读反编译产物和游戏资源文件；本报告是唯一新增文件，没有改代码、没有编译、没有启动/操作游戏窗口。以下均**不是实机验收结果**。

## 0. 读法、证据等级与先看结论

### 证据等级

- **【码】**：能直接从 v5.5.9 反编译源码读出（行号见各节）。注意「源码确认」只说明定义/逻辑存在，不等于联机路径已跑通。
- **【资】**：UnityPy 1.25.4 只读枚举 `CasualtiesUnknown_Data/globalgamemanagers` 的 `ResourceManager.m_Container`，并从 prefab GameObject 的组件 `m_Script` 读取脚本名。资源名与脚本绑定确认；用途/平衡/实际外观和联机表现**未实测**。
- **【推】**：由已有代码推断的使用方式，须实机验证。

### 六条速查

1. **方块只有 43 个有效 ID：`0..42`**。`WorldGeneration.GetBlockInfo(ushort)` 为 0..42 逐个 `return new BlockInfo`，其他值走 `_ => null`（【码】）。43..499 不是「可能存在」，而是调用就拿不到对象；不要写进 `worldBlocks` 当正常方块。没有找到另一个 BlockInfo 注册表或第 44 个有效分支。
2. **液体有两套完全不同的身份**：`Liquids.Registry` 是 75 个字符串键（供药瓶/注射/ `WaterContainerItem.AddLiquid` 用）；世界格子液面是 `FluidManager.main.fluid` 的 `byte[,]`，已知语义只覆盖 0..7。全项目反编译 grep **没有** `LiquidInfo` 类型，也没有 `world.liquids` 字段。
3. **`FluidManager` 的 byte 语义自相矛盾**：`LiquidName` 写 `1 => water`，但 `DrinkLiquid` 用 `Liquids.Registry["groundwater"]`；`WorldFluidToLiquidID[0] = "water"` 又把 0 当水。详见 §2.3，先别依赖自动取水入口。
4. **Resources 的 GameObject 共可枚举 568 个**：无目录前缀的根 prefab **455** 个、`special/` **100** 个、`structures/` **13** 个（【资】）。根 455 中按组件：带 `Item` 的 **303**（纯 Item 152）、带 `BuildingEntity` 的 **118**，剩余 **34** 个 helper/UI/无脚本对象；Item 与 BuildingEntity 无交集。
5. **使用预制体的最小入口就是原版 `Resources.Load<GameObject>(name)` + `Object.Instantiate`**。根 prefab 用裸名字（如 `"shotgun"`）；类原版 `BattleRoyale.cs:183-204` 先设 `world.generatingWorld=true`，批量放完再设回 `false`。Together 会用 `ItemMP.Start` / `BuildingEntity_Start_MultiplayerPatch` 在**条件满足**时自动 `NetObjectRegistry.NewGO`，不是无条件同步，也不是已实测。
6. **液体同步不是即时逐格包**。Together 5.5.9 只由 host 每约 0.035067s 从玩家附近的 3×3 个 32×32 子块中轮转**发一个 32×32 子块**（每秒约 28 块）；`world.generatingWorld==true` 时直接 return。世界留液体要么等结束后轮询自动送到，要么手动 `WorldChunkSync.Server_SendFluidChunk(...)`（签名见 §2.6，未实测）。

### 实查来源（均只读）

- 游戏：`D:\Steam\steamapps\common\Casualties Unknown`（v1.1.0），Unity 数据目录 `CasualtiesUnknown_Data`。
- 官方简中：`CasualtiesUnknown_Data/Lang/zh-CN.json` 的 `other` / `main` / `buildings`。本报告的中文名优先查这些 Lang 字典；400 个根 prefab 有同名官方文本，55 个没有，**没有替没有的编中文**。
- 反编译：`D:\Projects\STEM_Fish_MOD\.cache\recon\v559\game\`（Assembly-CSharp 等）和 `...\v559\mp\`（Together 5.5.9）。
- 资源：`globalgamemanagers` 的 2018 条 `m_Container` 条目（含重复 key，未去重统计）→ `resources.assets` 等。用 `UnityPy.load(CasualtiesUnknown_Data)` 读 `m_Container`、`PPtr` 和 `MonoBehaviour.m_Script` 得到下方清单；工具版本 1.25.4。**没有从游戏运行态询问 Resources**。
- 已有地图接口调查：`CU_ServerPilot/RANDOM_MAP_RECON.md`（本报告只引用它已确认的 world/chunk 事实，不重复铺开）。

## 1. 建筑方块（BlockInfo）：43 个有效 ID 全表【码】

### 1.1 定义与读取

- 入口：`WorldGeneration.GetBlockInfo(ushort block)`，位于 `.cache/recon/v559/game/WorldGeneration.cs:505` 起；**实例方法**，实际调用用 `world.GetBlockInfo(id)`（先保证 `world` 存在）。每个 ID 返回 `new BlockInfo`，`_ => null`。
- 字段类型（`.cache/recon/v559/game/BlockInfo.cs:1-22`）：`float health; string name; string hitsound; string stepsound; bool noVariation; bool metallic; float toxicity; bool slippery; bool hot; Body.SleepQuality sleep;`。
- 源码里 `name = Locale.GetOther(key)`；下表以官方 `zh-CN.json` 的 `other[key]` 为准。`hitsound/stepsound` 是字符串音效键，不是已解析的 AudioClip 路径。
- 未列在「非默认特性标记」里的布尔值都是类默认 `false`，`toxicity` 默认 `0`；`sleep` 每行都有赋值。`#40` 只是把 `noVariation` 显式写成 `false`，没有额外效果。
- `WorldGeneration.tiles` 是场景序列化的 `TileBase[]`（世界绘制用的瓦片调色板），`worldBlocks` 是 `ushort[,]`。通过合法的 `world.SetBlock(...)` / 现有地图流程用它；`GetBlockInfo` 自己**不放置**方块。批量写的队列上限与 sync 细节见 `RANDOM_MAP_RECON.md` §4。

### 1.2 全表

| ID | key | 官方简中 | HP | hitsound | stepsound | sleep | 非默认特性标记 |
|---:|---|---|---:|---|---|---|---|
| 0 | `air` | 空气 | 0 | — | Rock | Okay | — |
| 1 | `lightrock` | 轻质岩 | 100 | rock | Rock | Bad | — |
| 2 | `gravel` | 砾石 | 25 | dirt | Gravel | Okay | — |
| 3 | `scrappile` | 废料堆 | 60 | scrapmetal | Scrap | Mediocre | — |
| 4 | `trashpile` | 垃圾堆 | 20 | trash | Scrap | Mediocre | — |
| 5 | `concretetile` | 混凝土块 | 800 | concrete | Concrete | Mediocre | — |
| 6 | `steeltile` | 钢块 | 5000 | steel | Steel | Mediocre | metallic |
| 7 | `glass` | 玻璃 | 30 | glass | Glass | Mediocre | noVariation |
| 8 | `rubber` | 橡胶 | 60 | rubber | Rubber | Good | — |
| 9 | `plastic` | 塑料 | 150 | rubber | Plastic | Okay | — |
| 10 | `heatresistantalloy` | 耐热合金 | 15000 | steel | Steel | Mediocre | metallic |
| 11 | `wood` | 木材 | 150 | wood | Wood | Okay | noVariation |
| 12 | `sand` | 沙子 | 15 | sand | Sand | Good | — |
| 13 | `sandstone` | 砂岩 | 90 | rock | Rock | Bad | — |
| 14 | `infinirock` | 无限岩 | 420133760 | rock | Rock | Bad | — |
| 15 | `clay` | 黏土 | 25 | sand | Sand | Okay | — |
| 16 | `soil` | 土壤 | 32 | dirt | Gravel | Okay | — |
| 17 | `granite` | 花岗岩 | 200 | rock | Concrete | Bad | — |
| 18 | `marble` | 大理岩 | 150 | rock | Concrete | Bad | — |
| 19 | `limestone` | 石灰岩 | 135 | rock | Concrete | Bad | — |
| 20 | `bricks` | 砖块 | 650 | concrete | Concrete | Bad | noVariation |
| 21 | `scaffolding` | 脚手架 | 200 | steel | Steel | Mediocre | noVariation、metallic |
| 22 | `toxirock` | 辐蚀岩 | 250 | rock | Concrete | Bad | toxicity=2.5 |
| 23 | `grass` | 青翠植被 | 35 | rustle | Grass | Good | — |
| 24 | `log` | 原木 | 150 | wood | Wood | Mediocre | noVariation |
| 25 | `leaves` | 树叶 | 20 | rustle | Grass | Okay | — |
| 26 | `snow` | 雪 | 15 | sand | Snow | Good | — |
| 27 | `ice` | 冰 | 50 | glass | Ice | Mediocre | slippery |
| 28 | `thinice` | 薄冰 | 1 | glass | Ice | Mediocre | slippery |
| 29 | `powdersnow` | 粉雪 | 1 | sand | Snow | Good | — |
| 30 | `heavyrock` | 重质岩 | 200 | rock | Rock | Bad | — |
| 31 | `fungus` | 菌丝体 | 50 | gore2 | Grass | Okay | — |
| 32 | `mushroombody` | 蘑菇 | 80 | gore2 | Plastic | Okay | — |
| 33 | `mushroomcap` | 蘑菇 | 60 | gore2 | Plastic | Okay | — |
| 34 | `copper` | 锈铜矿 | 2000 | crystal | Rock | Bad | — |
| 35 | `ilmenite` | 钛铁矿 | 4000 | rock | Rock | Bad | — |
| 36 | `heatedrock` | 炽热岩 | 80 | rock | Rock | Bad | hot |
| 37 | `obsidian` | 黑曜石 | 50 | rock | Rock | Mediocre | — |
| 38 | `gabbro` | 辉长岩 | 125 | rock | Rock | Bad | — |
| 39 | `mantle` | 地幔 | 50000 | rock | Rock | Bad | noVariation、toxicity=0.4、hot |
| 40 | `crimsongrass` | 猩红草 | 35 | rustle | Grass | Good | noVariation=false（显式） |
| 41 | `mush` | 软糊块 | 15 | rustle | Rubber | Good | — |
| 42 | `indestructiblealloy` | 不坏合金 | 420133760 | steel | Steel | Mediocre | noVariation |

### 1.3 读表注意

- `0 air / 空气`：HP 0、sleep Okay、无 hit sound，是空位而不是建材；#0 也通常是 `worldBlocks` 的清空值。
- **超高耐久档**：#14 `infinirock` 无限岩 420,133,760；#42 `indestructiblealloy` 不坏合金 420,133,760；#39 `mantle` 地幔 50,000；#10 `heatresistantalloy` 耐热合金 15,000；#6 `steeltile` 钢块 5,000；#35 `ilmenite` 钛铁矿 4,000；#34 `copper` 锈铜矿 2,000。
- **标记密集的**：#20 砖块（noVariation）、#21 脚手架（noVariation + metallic，HP 200）、#22 辐蚀岩（toxicity 2.5）、#39 地幔（noVariation + toxicity 0.4 + hot）、#27 冰 / #28 薄冰（slippery；薄冰 HP 只有 1）、#36 炽热岩（hot，HP 80）、#42 不坏合金（noVariation，metallic）。
- **普通建材候选**（仅 HP 数值，不是强度实测）：混凝土块 800、砖块 650、钢块 5000、花岗岩 200、砂岩 90、木材 150、玻璃 30、橡胶 60、塑料 150。是否抗爆炸/抗钻/可承重尚未验证，不要从名字推断。
- `noVariation` 的真实渲染/取块含义、`toxicity`/`hot` 的实际伤害数值、`sleep` 的判定方法**没有继续追**；上表是字段原值，不是玩法结论。
- `WorldGeneration.tiles` 是 `TileBase[]`，不是 `BlockInfo[]`；这里只枚举方块 ID，不猜瓦片数组长度或 texture 名称。
- **ID 范围硬限制**：Together 的 block sync 把值按 `byte` 发（`RANDOM_MAP_RECON.md` §4）；而原版 `GetBlockInfo(43+)` 就是 `null`。因此本报告的可用建材只列 0..42；0 只作空位。

### 1.4 旧 `CU_ServerPilot/blocks.zh-CN.json` 的译名差异（别拿旧表当权威）

当前 mod 的 `blocks.zh-CN.json` 只有第 1..35 项的 key（缺 0 与 36..42）。按当前列出的顺序与官方 `Lang/other` 对照，有 9 处不同（只是指出旧表，不推荐继续用它）：

| ID | 官方简中（本报告采用） | 旧 blocks.zh-CN.json 用词 |
|---:|---|---|
| 5 | 混凝土块 | 混凝土 |
| 6 | 钢块 | 钢板 |
| 18 | 大理岩 | 大理石 |
| 22 | 辐蚀岩 | 毒蚀岩 |
| 26 | 雪 | 积雪 |
| 27 | 冰 | 冰层 |
| 32 | 蘑菇 | 蘑菇菌柄 |
| 33 | 蘑菇 | 蘑菇伞盖 |
| 34 | 锈铜矿 | 铜 |

> 上面只是把旧文件按顺序与官方表对照得出的差异；旧文件没有 ID 列，具体对应依据是该文件的列举顺序，**不把它当语义权威**。官方 Locale 里 #32 与 #33 确实都叫「蘑菇」，它们是两个不同方块（血量 80 / 60，stepsound 都是 Plastic）。

## 2. 液体：`Liquids.Registry`（75 个字符串键）与世界格子 byte 映射【码】

### 2.1 两个不要混用的层次

- **物品液体 id（Registry）**：`Liquids.cs:13` 的 `public static Dictionary<string, LiquidType> Registry`，共 **75** 个 key。`LiquidType`（`game/LiquidType.cs:4-28`）有 `localeName, color, valuePerLiter, onDrink, onHealthUse, healthUsable, injectable, localeFromItem, injectionSickness=1f, qualities`。
- 反编译全项目 grep 找过：**没有 `LiquidInfo` 类，也没有 `world.liquids` 字段**。实际世界格子是 `FluidManager.cs:9` 的 `public byte[,] fluid;`，通过 `FluidManager.main.fluid` 拿到（`Awake` 里赋 `main=this`）。`FluidManager.WorldFluidToLiquidID` 只是给 `WaterContainerItem` 用的反查字典，**不是**另一个注册表。
- 给瓶子/水壶装液体走 `WaterContainerItem.AddLiquid(string liquidId, float amount)`（§2.5）；世界格子走 `FluidManager.SetLiquid(...)`（§2.4）。两者必须分别看，不能直接把 Registry key 填到 byte。

### 2.2 `Liquids.Registry` 全表（75 个，定义顺序）

`H` = `healthUsable`，`Inj` = `injectable`（均为源码 bool 字段原值）；`Sick` = `injectionSickness`，未显式赋值用类初始值 `1` 并标（默认）。官方简中按 `LiquidType.localeName` 查 `Lang.other`，不是拿 Registry key 硬查。

| # | Registry key | 官方简中 | valuePerLiter | H | Inj | Sick |
|---:|---|---|---:|---|---|---:|
| 1 | `water` | 过滤水 | 14 | — | — | 0 |
| 2 | `carbonatedwater` | 碳酸水 | 17 | — | — | 0 |
| 3 | `lrdserum` | L.R.D.血清 | 120 | — | — | 0 |
| 4 | `morphine` | 吗啡 | 110 | — | ✓ | 0 |
| 5 | `biochem` | 生化流体 | 45 | — | ✓ | 2 |
| 6 | `opium` | 鸦片 | 100 | — | ✓ | 0 |
| 7 | `painkillers` | 止痛药 | 125 | — | — | 1（默认） |
| 8 | `heroin` | 海洛因 | 140 | — | ✓ | 0 |
| 9 | `naloxone` | 纳洛酮 | 80 | — | ✓ | 0 |
| 10 | `naltrexone` | 纳曲酮 | 100 | — | — | 1（默认） |
| 11 | `ceftriaxone` | 头孢曲松 | 170 | — | ✓ | 0 |
| 12 | `fentanyl` | 芬太尼 | 2000 | — | ✓ | 0 |
| 13 | `ketchup` | 番茄酱 | 18 | — | — | 1（默认） |
| 14 | `milk` | 牛奶 | 13 | — | — | 0.4 |
| 15 | `chloroform` | 氯仿 | 12 | — | ✓ | 0 |
| 16 | `highgradestimulant` | 医用级兴奋剂 | 32 | — | ✓ | 0 |
| 17 | `midgradestimulant` | 烈性兴奋剂 | 24 | — | ✓ | 0 |
| 18 | `lowgradestimulant` | 杂牌兴奋剂 | 20 | — | ✓ | 0 |
| 19 | `applejuice` | 苹果汁 | 14 | — | — | 0.4 |
| 20 | `orangejuice` | 橙汁 | 14 | — | — | 0.4 |
| 21 | `lemonade` | 柠檬水 | 14 | — | — | 0.4 |
| 22 | `urine` | 柠檬水 | 2 | — | — | 2 |
| 23 | `icetea` | 冰茶 | 12 | — | — | 0.4 |
| 24 | `soup` | 汤 | 20 | — | — | 0.6 |
| 25 | `chocolatemilk` | 巧克力牛奶 | 10 | — | — | 1 |
| 26 | `cereal` | 谷物粥 | 20 | — | — | 0.9 |
| 27 | `coffee` | 咖啡 | 14 | — | — | 0.7 |
| 28 | `energydrink` | 能量饮料 | 20 | — | — | 0.7 |
| 29 | `sportsdrink` | 运动饮料 | 20 | — | — | 0.4 |
| 30 | `oliveoil` | 橄榄油 | 14 | — | — | 1 |
| 31 | `hotsauce` | 辣酱 | 14 | — | — | 1 |
| 32 | `icecream` | 冰激凌 | 26 | — | — | 1 |
| 33 | `yogurt` | 酸奶 | 26 | — | — | 1 |
| 34 | `mold` | 霉菌 | 0 | — | — | 3 |
| 35 | `powderedmilk` | 奶粉 | 26 | — | — | 1 |
| 36 | `radwater` | 过滤水 | 10 | — | ✓ | 0 |
| 37 | `mercury` | 汞 | 8 | — | — | 10 |
| 38 | `soda` | 汽水 | 16 | — | — | 0.6 |
| 39 | `alcohol` | 酒精 | 12 | ✓ | — | 0.75 |
| 40 | `bleach` | 漂白剂 | 6 | ✓ | — | 5 |
| 41 | `reliefcream` | 镇痛膏 | 120 | ✓ | — | 0.75 |
| 42 | `localanesthetic` | 局部麻醉剂 | 120 | ✓ | ✓ | 0 |
| 43 | `woundglue` | 伤口粘合胶 | 150 | ✓ | — | 0.75 |
| 44 | `braingrow` | 增脑剂 | 500 | — | — | 1（默认） |
| 45 | `mindwipe` | 精神抹除剂 | 1333 | — | — | 1（默认） |
| 46 | `antidepressants` | 抗抑郁药 | 120 | — | — | 1（默认） |
| 47 | `antibiotics` | 抗生素 | 180 | — | — | 0.5 |
| 48 | `antivenom` | 抗毒血清 | 130 | — | ✓ | 0 |
| 49 | `antiserum` | 抗血清 | 160 | — | ✓ | 0 |
| 50 | `keratinbooster` | 角蛋白增强剂 | 150 | — | ✓ | 0 |
| 51 | `antirad` | 抗辐射药 | 120 | — | — | 1（默认） |
| 52 | `sleepingpills` | 安眠药 | 320 | — | — | 1（默认） |
| 53 | `procoagulant` | 促凝剂 | 250 | — | ✓ | 0 |
| 54 | `epinephrine` | 肾上腺素 | 80 | — | ✓ | 0 |
| 55 | `oxyline` | 氧脉素 | 80 | — | ✓ | 0 |
| 56 | `sodiumnitroprusside` | 硝普钠 | 150 | — | ✓ | 0 |
| 57 | `vasopressin` | 血管加压素 | 150 | — | ✓ | 0 |
| 58 | `amiodarone` | 胺碘酮 | 185 | — | ✓ | 0 |
| 59 | `streptokinase` | 链激酶 | 150 | — | ✓ | 0 |
| 60 | `saline` | 生理盐水 | 20 | — | ✓ | 0 |
| 61 | `ringersolution` | 林格氏液 | 24 | — | ✓ | 0 |
| 62 | `blood` | 血液 | 20 | — | ✓ | 0 |
| 63 | `redblood` | 红色血液 | 18 | — | ✓ | 0 |
| 64 | `alienblood` | 异种血液 | 20 | — | ✓ | 0 |
| 65 | `disinfectant` | 消毒剂 | 55 | ✓ | — | 1.25 |
| 66 | `groundwater` | 地下水 | 4 | — | — | 0.15 |
| 67 | `lumalgae` | 荧光藻 | 2 | — | — | 1.6 |
| 68 | `redsludge` | 猩红垢泥 | 0 | — | — | 3 |
| 69 | `oil` | 原油 | 1 | — | — | 5 |
| 70 | `sap` | 树汁 | 15 | — | — | 2 |
| 71 | `dirtywater` | 污水 | 0 | — | — | 2 |
| 72 | `fat` | 脂肪 | 14 | — | — | 2 |
| 73 | `soap` | 肥皂 | 14 | ✓ | — | 1.6 |
| 74 | `producejuice` | 粗制果汁 | 14 | — | — | 0.9 |
| 75 | `refinedjuice` | 精制果汁 | 18 | — | — | 0.7 |

- 合计 **75** 个；`healthUsable=true` 共 **7** 个：`alcohol, bleach, reliefcream, localanesthetic, woundglue, disinfectant, soap`。`injectable=true` 共 **28** 个（看上表 ✓）。
- `injectionSickness` 没有显式写值、吃默认 1 的 8 个：`painkillers, naltrexone, ketchup, braingrow, mindwipe, antidepressants, antirad, sleepingpills`。其余为源码显式数字（包括显式 `0`）；这两个在游戏里不是同一种含义。
- `Liquids.DangerList`（`Liquids.cs:7`）有 12 个 key：`mindwipe, bleach, braingrow, fentanyl, mercury, sleepingpills, mold, morphine, painkillers, antidepressants, oxyline, heroin`。本表没有展开 `onDrink/onHealthUse` 的具体效果、`qualities` 或配方；只枚举身份和字段。
- `localeName` 与 Registry key 不同的只有两条：`water → cleanwater`、`icetea → icedtea`。官方简中有两对重名，**是 Locale 原样**不是抄错：`water` 与 `radwater` 都显示「过滤水」；`lemonade` 与 `urine` 都显示「柠檬水」。要唯一指代必须用 key。

### 2.3 世界格子 `FluidManager.main.fluid` 的 byte 语义（只确认 0..7）

| byte | `LiquidName`/`WaterInfo` 的含义 | `WorldFluidToLiquidID[byte]` | 备注 |
|---:|---|---|---|
| 0 | 空（`GetLiquid==0`） | `water` | 这个字典把 0 填 `water`，但唯一的自动取水点还要求 `GetLiquid>0`，所以 0 实际不会被当水取；它仍是空格。 |
| 1 | `water`（名称为水） | `groundwater` | **冲突**：`DrinkLiquid` case 1 调的是 `Liquids.Registry["groundwater"].onDrink(200f, body)`；自动装瓶也映射 groundwater。 |
| 2 | `lumalgae` | `lumalgae` | — |
| 3 | `oil` | `oil` | — |
| 4 | `sap` | `sap` | — |
| 5 | `dirtywater` | `dirtywater` | `DrinkLiquid` 的 case5 不是走 Registry：直接 `body.Drink(12f)`、降温、`sicknessAmount += Random.Range(12,16)` 等。 |
| 6 | `magma` | `""`（空串） | **冲突**：显示名称是岩浆，但 `WorldFluidToLiquidID[6]` 是 `""`，`AddLiquid("", ...)` 会直接返回 0。`HasWetLiquid` 也把 6 排除（不算湿液）。 |
| 7 | `redsludge` | `redsludge` | — |

以上来自 `game/FluidManager.cs:35-45, 268-381` 与 `game/WaterContainerItem.cs:263`。`WorldFluidToLiquidID` 全项目只在 `WaterContainerItem.cs:263` 使用；它的 `[0]=water` 不会因为唯一调用点的 `GetLiquid>0` 守卫而实际发生。`LiquidName` 的 switch 只列 1..7，`WaterInfo` 也只有 1..7 的元组：**不要写 8 以上的 byte**，没有名字/粒子语义可依赖。

### 2.4 读写世界液体：签名、坐标、行为

- 字段：`FluidManager.main.fluid` 是 `public byte[,] fluid`，下标为地图的无符号 block 索引（与 `WorldGeneration.worldBlocks[x,y]` 同一套 block 坐标）。`world.WorldToBlockPos(Vector2 worldPos)` 由坐标转 block（见 `RANDOM_MAP_RECON.md` §1）；Vector2 重载内部会转。
- `public byte GetLiquid(int x, int y)` 与 `GetLiquid(Vector2 ps)`（`FluidManager.cs:347-356`）：先 clamp 到 `0..width-1` / `0..height-1`，**越界不会抛异常，而是钳到边界**。
- `public void SetLiquid(int x, int y, byte type)` 与 `SetLiquid(Vector2 ps, byte type)`（`:358-367`）：直接写 `fluid[x,y]=type`，也 clamp；**没有立即广播、没有立即刷新渲染/粒子，也没有邻格模拟**。`FixedUpdate()` 调 `SimulationStep()`（`:188-191`），之后液体会按原版规则流动，所以静水摆好后是否保持、何时同步要测。
- `public void StartFill(Vector2Int pos, byte fill, int max)`（`:158-171`）：清空静态 `fillPos`，从 pos 起用 `FloodFillDown` 搜索满足 `GetBlock==0`、`!HasLiquid`、未访问的连通空洞，最后若 `floodFillCount <= max` 才把 `fillPos` 全部写 `fill`；**连通区超过 max 就一个都不填**。递归只向 `(x+1,y)`、`(x-1,y)`、`(x,y-1)` 走（左右＋下，不向上），并要求 `x>=1 && x<width`、`y>=1 && y<height`——边界行/列不参与。填液 byte 不验证 Registry。
- 还有 `LiquidFiller` 场景组件：public `byte liquidId`（`game/LiquidFiller.cs:13-24`），`Start` 对它 localScale 的包围矩形里每格 `SetLiquid(i,j,liquidId)` 后 `Destroy`。它是**场景组件**（本次枚举的 455 个 root prefab 中没有它）；做运行时刷液不要误当通用 API。
- `WaterContainerItem.AddLiquid(string,float)` 是容器侧：见 §2.5；它不会调用 FluidManager。

### 2.5 把 Registry 液体装进物品容器（`WaterContainerItem`）

`game/WaterContainerItem.cs`：`public List<LiquidStack> stack`（:11）；`Capacity` 来自 `(item.Stats as LiquidItemInfo).capacity`（未抽取具体容量数字，不要猜）；`CurrentTotal`（:49）为 stack.amount 求和；`SpaceLeft => Mathf.Max(0, Capacity - CurrentTotal)`（:51）。

`public float AddLiquid(string liquidId, float amount)`（:98-120）的实际语义：空 id 直接 0；`num = min(SpaceLeft, amount)`，≤0 不再放；已有同 id 的 `LiquidStack` 就 `amount += num`，否则 `stack.Add(new LiquidStack(id, num))`；`UpdateCondition()`；返回实际加入量。**不校验 id 是否在 Registry**（所以要用表里 75 个 key，别传 byte 或乱写）。同类还有 `AmountOf/HasLiquid/Drain/Drink/ApplyToLimb/Inject` 等，未逐一实测。

现有 `CU_ServerPilot/LiquidManager.cs` 的 `AddToHandContainer(string,float)` 已经封装了主手：`body.GetItem(0).GetComponent<WaterContainerItem>()` → `min(amount, SpaceLeft)` → `AddLiquid`；`GetLiquidList` 用反射取 `Liquids.Registry`。这是当前 mod 已验证过的入口方向，但具体容量/消耗还没测。**54** 个带 `WaterContainerItem` 的 prefab 名单见附录 B（51 个 `Item,WaterContainerItem` + 3 个 custom）。

### 2.6 液体的联机同步（Together 5.5.9）

- 开关与节拍：`WorldChunkSync._FLUID_SYNC_ENABLED=true`（`WorldChunkSync.cs:20`）；`TilemapFluidSyncFrequency=0.035067f`（:28）；`LateUpdate` 用 `ClientMain.AdaptiveSyncTimerDelta` 累加 `timer_TilemapFluidSync`，到点调 `FluidTilemapSyncUpdate()`（:146-156）。**约 28 次/秒**，一次只发一个子块。
- 自动发送只由 host：`FluidTilemapSyncUpdate`（:236-307）开头若 `!Net.IsRunning || !_FLUID_SYNC_ENABLED || world==null || world.generatingWorld || FluidManager.main==null || fluid==null || Net.IsClient` 就直接 return。它遍历的是 `ScavPlayer.AllPlayers` 中 **非本机、body 非空且 alive** 的玩家；以 `pos - (32,32)` 转 block 为基，加入其 3×3 个 `32×32` 同步子块（坐标 `(block.x/32, block.y/32)`，再加 `k,i∈{0,1,2}`，clamp 0..31）；若玩家不在水中等额外条件，还把 `val + (0,-64)` 的另一个 3×3 加入 HashSet。最后从 HashSet 轮流取 1 个（`_fluid_chunksync_counter`）用 **Unreliable** 发给 `AllClientIdsExceptHost`。
- 因此：**没有逐格 setter 的网络包，也不是变更触发**。只是 host 把自己当前 `fluid` 的 32×32 块按轮转连续发给客户端；没有看到类似 block 的 hash 校验纠错。没有存活客户端在附近时，远离玩家的液体不会自动进入候选；即使不修改，也会重复发同样的块。`world.generatingWorld==true` 时自动循环整体直接 return。
- **手动公开入口**：`public static void WorldChunkSync.Server_SendFluidChunk(Vector2UInt8 syncchunk_coordinate, ScavPlayer plr, bool reliable = false)`（`WorldChunkSync.cs:230-234`）。它调用 `_Server_PackFluidChunk(in syncchunk_coordinate)` 把 32×32 的 `fluid` 打包（Deflate），然后按 `reliable ? ReliableUnordered : Unreliable` 只发给 `plr.playerId`。`syncchunk_coordinate` 是同步子块坐标（block/32，0..31），不是 block 坐标。方法本身没有再次检查 generatingWorld/net server，调用方应只在 host 使用。接收端是 `[ClientReceiver(191,true)] ClientReceiver_WorldFluidTilemapChunk(knetid _, NetDataReader reader)`（:465-489），会解压并直接写客户端的 fluid。
- **推断的用法（未实测）**：等 `world.generatingWorld` 结束并由 host 对每个受影响子块调 `Server_SendFluidChunk(new Vector2UInt8(x/32,y/32), plr, reliable:true)`（对每个相关 plr 逐个发），或者依靠自动轮询在玩家附近慢慢补；发送后要不要额外留意解压/渲染刷新，本报告没验证。不要在 `generatingWorld` 阶段指望自动循环。与 block 同步的差异见 `RANDOM_MAP_RECON.md` §4。

## 3. 实体 / 建筑 / 物品 / 内饰 prefab：455 个根 GameObject

### 3.1 枚举口径、资源树和证据等级【码＋资】

用 UnityPy 1.25.4 读 `CasualtiesUnknown_Data/globalgamemanagers` 的 `ResourceManager`：`m_Container` 共 **2018** 条 key（含重复/多类型同前缀）。按 key 的路径前缀统计（去重前）：`sounds/` 661、裸 root key 545、`sprites/` 446、`moodles/` 172、`special/` 141、`biomeicon/` 28、`structures/` 13、`fonts & materials/` 8、`itemicon/` 2、`sprite assets/` 1、`style sheets/` 1。

- `root` 的 545 条里 **455 条是 GameObject prefab**（其余为 44 个瓦片 MonoBehaviour/ScriptableObject、21 Texture2D、21 Sprite、2 PhysicsMaterial2D、2 TextAsset）。**`special/` 100 个 GameObject**；**`structures/` 13 个 GameObject**；即 568 个 GameObject 资源条目。`Resources.Load<GameObject>(key)` 只能加载 GameObject 条目，不能把瓦片 SO、贴图、音频当 prefab。
- Root 资源 key 是**不带斜杠的裸名字**（如 `shotgun`）；路径资源用 `special/...` / `structures/...`（实际 m_Container 枚举为小写）。原版 C# 里写 `Resources.Load<GameObject>("Structures/ChipSite")`、`Resources.Load("Special/HitFlash")`（`WorldGeneration.cs:490,1946`）；大小写是否敏感本调研未测，建议优先使用原版写法/先实测。
- 455 root 的组件分类是读每个 GameObject 的 `m_Component`、再读 MonoBehaviour 的 `m_Script` 类名（`AssetRipper`/IL2CPP 反编译名）得到的；正文所用 `名字（类别）` 只是资源枚举级确认，**全部未在本轮实机 Instantiate**。`zhmap` 取官方简中 `Lang/{zh-CN}.json`（`buildings`→`main`→`other` 优先），**400/455 有官方译名，55 个无对应 key 只写 `—`，不是漏了或我编了别的名**。
- 主要组件计数（可重复计）：`Item` 303、`BuildingEntity` 118、`WaterContainerItem` 54、`Container` 25、`BatteryItem` 19、`LightItem` 17、`Wearable` 14、`WearableSpriteSwap` 7、`Climbable` 4、`UsableObject` 20、`Openable` 5、`Light2D` 29、`CustomItemBehaviour` 30。Item 与 BuildingEntity 不重叠。余下 34 个是 helper（18 个无脚本、16 个 UI/特效/生成器等）。

### 3.2 优先的内饰候选（按 prefab/组件选的候选，不是实测「推荐榜」）

| 用途 | 可 `Resources.Load<GameObject>` 的根 key | 依据 / 提醒 |
|---|---|---|
| 灯/发光 | `lifepodlight`、`emissivecrystal`、`mushlight`、`glowplant`、`glowshroom`、`fungalibungali`、`spentfuel`、`heatfern` | 前六为 BuildingEntity；`emissivecrystal` 带 Light2D；`lifepodlight` 带 LampScript+Light2D；`heatfern` 还带 Heater+Light2D；后三种发光菇/废燃料带 RadioactiveObject，先测是否辐射。也可用物品 `lantern`、`emergencylight`、`roselight` 等（见 §3.3）。 |
| 热源/暖炉 | `lifepodheater`、`lavalamp`、`heatfern` | 都带 `Heater`；`spaceheater` 也带 Heater 但还有 RadioactiveObject，谨慎。 |
| 植物/自然装饰 | `glowplant`、`stoneplant`、`ceilingrye`、`geotree`、`hydreed`、`leadbush`、`cactus`、`sandrose`、`drybush`、`brownshroom`、`stalagmite`、`stalagmitedark`、`bananaplant`、`mushroomtree`、`mushroomplatform`、`mushroomdropper`、`crimsonbush`、`crimsontree`、`frigiant`、`icestalagmite`、`wallflower` | 都在 BuildingEntity 组；`leadbush`、`cactus`、`grabberplant`、`oilpipe`、`coil` 各有额外脚本（可能主动作），别当静态贴图。`browncap`、`rosepod`、`roselight` 是 Item 不是 BuildingEntity，现有 DecorSpawner 白名单也收了这 3 个。 |
| 攀爬/通道 | `climbingropeextended`、`ladder`、`spicevine`、`spicevineceiling`；`reinforceddoor`、`shuttledoor`、`grate`、`shuttleelevator` | 前四 `BuildingEntity+Climbable`；后四纯 BuildingEntity。门可开关与否要实测。 |
| 容器/设备/科技 | `containercrate`、`foodbox`、`medcrate`、`lifepodchest`、`dropcapsule`、`rechargingstation`、`medicalstation`、`terminal`、`bioterminal`、`drillpod`、`highpowereddrillpod`、`scrapeater`、`trader1`、`trader2`、`trader3`、`lorenote`、`lifepodpump`、`lifepodshower`、`tutorialcraftingbutton` | 4 个有 `UsableObject` 的箱类（含 dropcapsule），多带 Talker/原版交互脚本；交互/存档/网络副作用未知，当装饰要禁用交互或换静态 prefab。 |
| 水源/风险点缀 | `geyser`、`lavageyser` | 纯 BuildingEntity；喷发机制未测，别当纯水龙头。`oilpipe`、`pussack`、`bloodsuckerden`、`grabberplant` 有主动行为。 |
| 只建议先试的纯 BuildingEntity（未实测） | `bananaplant`、`bloodcrystal`、`brownshroom`、`ceilingrye`、`corecrystal`、`crimsonbush`、`crimsontree`、`digestioncrystal`、`drillpodbroken`、`drybush`、`frigiant`、`geotree`、`geyser`、`glowplant`、`grate`、`highpowereddrillpodbroken`、`hydreed`、`icestalagmite`、`lavageyser`、`mushlight`、`mushroomdropper`、`mushroomplatform`、`mushroomtree`、`oxygencrystal`、`pop`、`reinforceddoor`、`reliefcrystal`、`sandrose`、`shuttledoor`、`shuttleelevator`、`soothingcrystal`、`stalagmite`、`stalagmitedark`、`stoneplant`、`turbulentcrystal`、`wallflower` | 这 36 个只带 `BuildingEntity`，没有危险/可交互组件名；这是筛出来的安静候选，不代表它们完全静态。 |
| special/ 里可看过的额外装饰 | `special/crystalbackground`、`special/marblebackground`、`special/holidaytree`、`special/jackolantern`、`special/defibrack`、`special/veinbottom`、`special/veintop`、`special/veinloop`、`special/mushroomrope`、`special/mushroomropeend`、`special/sandvinerope`、`special/sandvinehook`、`special/crystalfire`、`special/sleepingbaguse`、`special/hitflash` | 前 5/vein/rope 多为 BuildingEntity（`holidaytree`、`jackolantern`、`crystalbackground`、`marblebackground`、`defibrack` 等）；`crystalfire` 带 CampfireAnimation+Light2D；`mushroomrope`、`veinloop`、`sandvinerope` 带 Climbable。这些不是 root 裸名，必须带 `special/` 前缀。 |

- 现有 `CU_ServerPilot/DecorSpawner.cs:101-111` 的白名单 `DecorNames` 共 20 个：`glowplant, stoneplant, ceilingrye, geotree, hydreed, leadbush, cactus, sandrose, drybush, brownshroom, stalagmite, oilpipe, spentfuel, coil, grabberplant, bananaplant, browncap, rosepod, roselight, stalactite`。其中 **17 个是 BuildingEntity**；`browncap`、`rosepod` 是纯 Item，`roselight` 是 `CustomItemBehaviour,Item,Light2D,LightItem`；`stalactite` 带 DamagingCrate+StalactiteDropper 会掉伤害。该白名单只是现成模组用的候选，不代表都已实测安全。
- 现有 DecorSpawner 流程（只读源码）：`Resources.Load<GameObject>(e.Name)` → `Object.Instantiate` → `ProcessAsDecor` 禁交互（禁用除 Light2D/Animator/SpriteRenderer 之外的 MonoBehaviour、禁用 Collider2D、`Rigidbody2D.simulated=false`）并加 `DecorTag` → 聊天 `[CUSP-DECOR]` 广播 + 10s 同步。这是**目前 mod 已有的客户端同步路径**；本报告没有验证多了新 prefab（尤其 special/structures）也能无问题被这套流程处理。
- 危险/会动的 BuildingEntity（别盲扫）：有 `landmine, gunmine, turret, ceilingturret, ceilingturretslim, laserdrone, guard, sawblade, fan, beartrap, barbedwirefence, glassshards, spikestabber, sidestabber, sidestabberflip, skullcrusher, techball, soundcannon, coldpuff, bouncecap, jumppad, piston, pistonleft, pistonright, bloodsuckerden, crystalenemy, thornbackelder, overgrowntick, shadecrawler, snowstrider, thornbackyoung, wallbiter, cavetick, grabberplant, grabbershroom` 等。判定以附录 C 实际 scripts 为准：含 `SpiderHandler/LookTarget/TurretScript/DamagingCrate/SpikeStabberScript/PistonScript` 等就不要当静态。
- 枚举中**没有**查到名为 table/chair/bed 的专用 root prefab；`sleepingbag` 是 Item，`sleepingbaguse` 是 special/。如果日后需要桌椅，只能用别的 prefab 代替或加自定义资源（TODO，未做）。
- special/ 的 100 个 GameObject 大多数是粒子/UI/minigame（如 `aedminigame`、`bandageminigame`、`cargominigame`、`settingsmenu` 等），**不适合**当世界内饰；全部 100 项及脚本见附录 D / 在 `rr3.stdout.text` 可复核。`structures/` 13 个不是可随意 Instantiate 的装饰 prefab：原版是 `GetComponent<Tilemap>()` 的结构印章（原版 `WorldGeneration.cs:1946` 附近 Load 后 Read/Save Tilemap 到 `WorldGeneration.worldBlocks`），清单见附录 D，不建议本轮用。

### 3.3 物品 prefab：物资 / 光 / 容器 / 穿戴 / 工具

`Item` 相关 303 个，全部 root 裸名、都可作为 `Resources.Load<GameObject>(name)` 的候选。**精确完整名单见附录 B**（按脚本签名分组，附中文）。以下给选货的类目示例；名字均来自枚举，未逐件实测数值：

- **医疗/消耗（纯 Item 示例）**：`bandage, adhesivebandage, plasticbandage, sterilizedbandage, splint, tourniquet, antisepticmush, analgesicgauze, alginate, bruisekit, autoinjector, bloodsac, icepack, medicalsuture, rippeddressing, tweezers, chestdrain, clottingmush`。药水类则是 51 个 `Item,WaterContainerItem`（如 `alcohol, bleach, disinfectant, painkillers, antibiotics, morphine, saline, ringersolution` 等；精确完整清单见附录 B）。注意 `antivenom` 只在 `Liquids.Registry` 液体表里有，**没有**同名 root prefab；不要拿 Registry key 当 prefab 名。
- **食物（纯 Item 示例）**：`banana, bread, browncap, cactusflesh, cake, candybar, cereal, chips, chocolatebar, cookies, cookedanimalflesh, dogfood, hardcandy, popcorn, pancake`；另有带 WaterContainerItem 的 `bowlofcereal, coffee, chocolatemilk, energydrink, icetea, lemonade, milk, sodabottle, sodacan, soup, waterbottle, waterjug`。精确清单见附录 B。
- **建材/工具/武器（纯 Item 示例）**：`woodcube, woodpanel, woodscraps, scrapmetal, scrappanel, scraptube, scrapcube, string, rope, reinforcedrope, nails, circuitboard, rawcopper, processedcopper, ilmenitechunk`；工具 `pickaxe, shovel, machete, sledgehammer, wrench, rake, sickle, trowel`。武器与弹药另列：`GunScript,Item` 为 `makeshiftrifle, rifle, shotgun`，`pistol` 是 `CustomItemBehaviour,GunScript,Item`；`AmmoScript,Item` 6 个 `12gauge, 556round, 9mmround, boxof12gauge, riflemagazine, smallmagazine`。
- **穿戴 14 个 `Wearable`**：`armwarmers`、`bandolier`、`climbingclaws`、`hoodie`、`kneepads`、`latexgloves`、`limbwraps`、`scubadivinggear`、`sneakers`、`striderpelt`、`tacticalboots`、`tacticalgloves`、`tornshirt`、`woodsandals`；另有 `balaclava`、`holidayhat`（WearableSpriteSwap）、`scubadivinggear`、`hoodie`、`bandolier` 等复合组件，见附录。
- **容器 25 个 `Container`**：`bandolier`、`belt`、`bigpack`、`box`、`brokenbag`、`bucketofnochicken`、`duffelbag`、`fannypack`、`foliagebag`、`gravbag`、`hoodie`、`jetpack`、`legpouch`、`materialpouch`、`medkit`、`minifleshrebuilder`、`nopopcorn`、`plasticbag`、`pouch`、`purse`、`slingbag`、`smallpack`、`toolbox`、`trashbag`、`traumarig`。其中 20 个是 `Container,Item` 基础背包箱袋；`bandolier, hoodie` 还带 Wearable；`gravbag, jetpack, minifleshrebuilder` 带 CustomItemBehaviour（不是普通容器）。
- **电池设备 19 个 `BatteryItem`**：`aed`、`autopump`、`autozoomgoggles`、`epda`、`flashlight`、`geigercounter`、`grapplinghook`、`gravbag`、`handcrank`、`headlamp`、`heavydrill`、`lightbulb`、`manualdefibrillator`、`minilaserdrill`、`mp3player`、`plasmacutter`、`rangefinder`、`terrainscanner`、`watch`。
- **发光/照明物品 17 个 `LightItem`**：`aichip`、`capacitorchip`、`emergencylight`、`emissivecrystalshard`、`flare`、`flashlight`、`glowplantfruit`、`headlamp`、`kineticchip`、`lantern`、`lightbulb`、`makeshiftheadlamp`、`minifleshrebuilder`、`regenerationchip`、`rejuvenationchip`、`roselight`、`swapchip`。
- **液体容器 54 个 `WaterContainerItem`**：51 个基础 `Item,WaterContainerItem`（`alcohol, amiodarone, antibiotics, antidepressants, antirad, antiserum, applejuice, bleach, bloodbag, bloodbaghuman, bloodcoagulant, bowlofcereal, braingrow, canteen, ceftriaxone, chocolatemilk, coffee, combatpen, disinfectant, energydrink, fentanyl, heroin, icetea, keratinbooster, ketchup, lemonade, lrd, makeshiftlrd, milk, mindwipe, minibarrel, morphine, naloxone, naltrexone, opium, paincream, painkillers, ringersolution, saline, sleepingpills, sodabottle, sodacan, sodiumnitroprusside, soup, spraybottle, streptokinase, syringe, vasopressin, waterbottle, waterjug, woundglue`）＋3 个自定义 `craftingbottle, liquidcentrifuge, liquidpouch`。它们能装液，但**不一定初始有液体**，容量未抽取（TODO）。
- **可吃/可种/其它独特物品**：`geofruit, glowplantfruit, aquapple, popfruit, frigiantfruit, mushpear, musharm, mushtail`；`blueprint`（BlueprintScript）、`nanotechscanner`、`nondescriptcan`、`plushie`、`present`、`campfire` 等。`campfire` 是 `CustomItemBehaviour,Heater,Item`；`torch` 是 `CustomItemBehaviour,Item`；`emergencylight` 带 LightItem，`flashlight/headlamp` 带 BatteryItem+LightItem。
- **不要照我上面的类别名当作脚本事实**：举例有省略或用 `…` 的行不是完整名单；一切拼写以附录 B 的由 prefData 自动生成表为准。未在文中给出具体数值的（伤害、容量、是否可放置、是否持久化存档）都属未测/待确认。

## 4. 生成与联机同步入口（已从代码确认；调用时机/是否适配仍需实测）

### 4.1 `Resources.Load<GameObject>` → `Instantiate` 是原版入口

```csharp
var prefab = Resources.Load<GameObject>("shotgun");
var go = Object.Instantiate(prefab, worldPos, Quaternion.identity);
```

- 第一行来自原版 `BattleRoyale.cs:183-198` 的同款：`Resources.Load("shotgun")`、`"rifle"`、`"pistol"`、`"machete"`、`"sledgehammer"`、`"bandage"`、`"combatpen"`、`"hoodie"`、`"riflemagazine"`、`"smallmagazine"`、`"boxof12gauge"`、`"scaffoldingpack"`，返回值转为 `GameObject` 后交给 `DistributeEntities_But_for_items_and_load_ammo(...)` 做随机落点等处理（不是直接手写 `Instantiate`，但 prefab 加载方式就是如此）。第二行是标准 Unity 实例化写法（本报告没有写/编译/运行它）。
- Root 资源直接 `Resources.Load<GameObject>("名字")`；`special/`、`structures/` 要带前缀。**不是所有资源 key 都是 GameObject**（§3.1）。组件实例化后是普通 `GameObject`，需要拿 `Item`、`BuildingEntity` 等组件时用 `GetComponent<T>()`；它不是 C# 构造新对象。
- 原版通过 `world.generatingWorld` 包住一段生成（`BattleRoyale.cs:183` 设 `true`，`:204` 在 try/catch 之后顺序设 `false`）。这段期间 mod 的某些自动同步按代码会跳过：`WorldChunkSync` 液体的自动循环在 `world.generatingWorld` 为 true 时直接 return（§2.6）。`BuildingEntity_Start_MultiplayerPatch` 也要求 `!world.generatingWorld` 才注册（见 §4.2）。**所以不要只把「设 generatingWorld=true」当万能步骤：在它仍为 true 的同一帧 Instantiate 一个 BuildingEntity，如果其 Start 立刻执行会错过注册；何时清 false / 是否重试需测。**

### 4.2 Together 5.5.9 自动注册：ItemMP 与 BuildingEntity patch 的条件

- **物品 `ItemMP.Start`**（`.cache/recon/v559/mp/Together/ItemMP.cs:16-37`）：`item.id == "campfire"` 时补 `HeaterMultiplayerRewrite`；随后若 `Multiplayer.IsNetworkActiveAndIsWorldGenerated()` 且 `ScavPlayer.GetDistanceToNearestLivingPlayer(item.transform.position).Item2 < 4096f`，调 `NetObjectRegistry.NewGO(item.gameObject)`。它没有仅因为多人模式就无条件注册；`Start` 只在组件生命期跑一次。
- **建筑 `BuildingEntity_Start_MultiplayerPatch`**（`.cache/recon/v559/mp/Together/BuildingEntity_Start_MultiplayerPatch.cs:115-117`）：条件为 world 存在、`!world.generatingWorld`、`activeInHierarchy`、`ObjectShouldBeSynced`、`SharedMain.WorldInSimRange(pos)`；通过才 `NetObjectRegistry.NewGO(...)`。也就是说：**远离模拟范围、生成阶段、或此 patch 未挂上的对象不能指望自动同步**。
- **世界生成事件**：`WorldMP.cs:162` 有 `public static event Action OnWorldgenFinish;`，`:1389` 处 Invoke。原版 `BattleRoyale.cs:67` 订阅；其 `OnWorldgenFinish()`（:207）启动 `GameStartSequence`，倒计时到 `:534` 才 `SpawnWeapons()`。这证明该事件可作为「世界生成完成后」的时序参考；不证明所有实体/液体那一刻一定可用，事件顺序仍要实测。
- 现有 `CU_ServerPilot` 的 `DecorSpawner` 已使用 `Resources.Load<GameObject>` + `Instantiate` + `[CUSP-DECOR]` Chat 广播/10 秒同步，而不是 `NetObjectRegistry`；该路径适合现成 20 个白名单，但新 prefab（尤其带非静态脚本者）要测试。
- 建议后续（只是计划，不在本报告实施）：先用现成 `DecorSpawner` 白名单/纯 BuildingEntity 单选一个新 key 做 host 生成 + 客户端在场验证；再考虑批量。任何新增方块/液体网络方案都别直接宣称同步，先核 §2.6 与 `RANDOM_MAP_RECON.md` 的 block 同步前提。

## 5. 未确认事项 / TODO（不要当已验证）

- **TODO（实机）**：逐个 Instantiate 455 root 中提议的候选；确认是否报错、会否掉出地图、会否保存后重建、旧存档读档是否保留、客户端是否看到、是否有光影/粒子/交互副作用。本报告是静态反编译+资源枚举，不是实机验收。
- **TODO（BuildingEntity 自动注册）**：在 `generatingWorld` 前后实例化时的 Start 顺序，尤其「生成阶段建筑能否注册」；若不想改代码，先看 `ObjectShouldBeSynced`/SharedMain.WorldInSimRange 的实际值再试。
- **TODO（液体内存语义冲突）**：byte 1 名称 water 但饮用/取液映射 groundwater；byte 6 magma 但 `WorldFluidToLiquidID[6]=""`。本报告没有实机确认「放 byte 1 后喝下算不算滤过的水」、「6 号岩浆是否灼伤/冒烟」、`SetLiquid` 后渲染何时刷新。保守做法：容器装液只用 Registry 字符串 `AddLiquid`；格子先测 1..7 的可见效果。
- **TODO（流动）**：`SetLiquid` 不立刻广播也不立刻刷新；`FixedUpdate→SimulationStep` 会流动。小水坑/瀑布/封闭池是否稳定、摆放顺序是否重要、怎么在生成后等一帧再手动 send，都未实测。`StartFill` 只向左/右/下填、边界行列排除、连通区超过 `max` 全不填——这三个限制在源码有，但是否符合你的房间结构要算。
- **TODO（容量/消耗）**：`WaterContainerItem.Capacity`、初始 stack、每口消耗、`AddLiquid` 的 clamp 实机值没有完整枚举；不要猜瓶容量。`AddLiquid` 不检查 Registry id；传错 id 仍可能进 stack，饮用/显示时可能异常。
- **TODO（大小写）**：`Resources.Load<GameObject>("special/crystalbackground")` 与 `"Special/CrystalBackground"` 哪个能拿到，未测；本报告沿用 m_Container 小写 key；原版自己的写法是首字母大写。
- **TODO（可放置性）**：`Item` prefab 能不能直接扔地上/存包/被 Item.GlobalItems 持久化取决于 Item 注册和 Spawn 流程；本报告只枚举 prefab 名，不声称所有 303 个 Item 都能通过 `Resources.Load` 后直接得到完整可拾取物。现有 `ItemCatalog` 的 `Item.GlobalItems`/`ItemLootPool.pool` 与 prefab 全集不是同一集合，要分开看。
- **TODO（中文名）**：55 个 root prefab 无官方 zh key（写了 `—`）；旧 `blocks.zh-CN.json` 有旧译名，不要覆盖官方 Lang。`special/` 与 `structures/` 未逐一查官方中文名，只列 key。
- **TODO（危险确认）**：危险脚本名单是根据组件名和源码分类的静态筛选；无脚本不等于安全（例如特效/动画、触发型碰撞仍可能）。装饰用之前请按 §3.2 的组件检查或沿用 `DecorSpawner` 的白名单。

---

## 附录 A — 455 个 root GameObject 全表（name / 官方简中名 / 脚本）

说明：按名字升序；`—` 表示 Locale 没有同名 key（未编造译名）；`脚本=—` 表示该 prefab 没有可识别的 MonoBehaviour（可能是特效/UI/占位）。整个表只是 prefab 组件分类，不是可用性测试。

| prefab key | 官方简中 | MonoBehaviour 脚本（按 prefData 顺序） |
|---|---|---|
| `12gauge` | 12号鹿弹 | AmmoScript, Item |
| `556round` | 5.56毫米子弹 | AmmoScript, Item |
| `9mmround` | 9毫米子弹 | AmmoScript, Item |
| `adhesivebandage` | 创可贴 | Item |
| `aed` | 自动体外除颤仪 | BatteryItem, Item |
| `aichip` | 微型AI芯片 | Item, Light2D, LightItem |
| `alcohol` | 酒精瓶 | Item, WaterContainerItem |
| `alginate` | 藻酸盐绷带 | Item |
| `amiodarone` | 胺碘酮瓶 | Item, WaterContainerItem |
| `analgesicgauze` | 医用绷带 | Item |
| `animalcorpse` | 动物尸体 | BuildingEntity, CorpseScript |
| `animalflesh` | 动物肉块 | Item |
| `antibiotics` | 抗生素药瓶 | Item, WaterContainerItem |
| `antidepressants` | 抗抑郁药瓶 | Item, WaterContainerItem |
| `antirad` | 抗辐射剂药瓶 | Item, WaterContainerItem |
| `antisepticmush` | 抗菌糊剂 | Item |
| `antiserum` | 抗血清注射器 | Item, WaterContainerItem |
| `applejuice` | 苹果汁盒 | Item, WaterContainerItem |
| `aquapple` | 水芦果 | Item |
| `armwarmers` | 护臂套 | Item, Wearable, WearableSpriteSwap |
| `autoinjector` | 自动注射器 | Item |
| `autopump` | 自动泵 | AutoPump, BatteryItem, Item |
| `autozoomgoggles` | 自动变焦护目镜 | BatteryItem, CustomItemBehaviour, Item |
| `balaclava` | 巴拉克拉瓦头套 | CustomItemBehaviour, Item, WearableSpriteSwap |
| `banana` | 香蕉 | Item |
| `bananaplant` | 香蕉草 | BuildingEntity |
| `bandage` | 绷带 | Item |
| `bandolier` | 子弹带 | Container, Item, Wearable |
| `barbedwirefence` | 铁丝网 | BarbedFence, BuildingEntity |
| `basebuilding` | — | — |
| `beartrap` | 老旧机械 | BearTrap, BuildingEntity |
| `bellyarmor` | 腹部装甲 | Item |
| `belt` | 皮带 | Container, Item |
| `bigpack` | 双肩背包 | Container, Item |
| `bikehelmet` | 自行车头盔 | Item |
| `biocontainer` | — | — |
| `bioterminal` | 生物识别终端 | BioTerminalScript, BuildingEntity, UsableObject |
| `bleach` | 漂白剂瓶 | Item, WaterContainerItem |
| `bleedparticle` | — | BleedParticle |
| `blindfold` | 眼罩 | CustomItemBehaviour, Item |
| `blobflesh` | 胶质肉块 | Item |
| `blockbreakparticle` | — | — |
| `bloodbag` | 血袋 | Item, WaterContainerItem |
| `bloodbaghuman` | 红血袋 | Item, WaterContainerItem |
| `bloodcoagulant` | 促凝剂注射器 | Item, WaterContainerItem |
| `bloodcrystal` | — | BuildingEntity |
| `bloodcrystalshard` | 生血晶碎片 | CustomItemBehaviour, Item |
| `bloodexplosion` | — | BleedParticle |
| `bloodsac` | 血囊 | Item |
| `bloodsuckerden` | — | BloodSuckerScript, BuildingEntity |
| `blueheart` | — | BlueHeart, Light2D, LookTarget |
| `blueprint` | 蓝图 | BlueprintScript, Item |
| `boneweldingtool` | 骨骼焊接器 | Item |
| `bouncecap` | 弹力菇 | BounceShroom, BuildingEntity |
| `bowlofcereal` | 谷物碗 | Item, WaterContainerItem |
| `box` | 纸箱 | Container, Item |
| `boxof12gauge` | 12号霰弹盒 | AmmoScript, Item |
| `braingrow` | 增脑剂瓶 | Item, WaterContainerItem |
| `bread` | 面包 | Item |
| `brokenbag` | 破损的书包 | Container, Item |
| `browncap` | 棕菌盖 | Item |
| `brownshroom` | 棕蘑菇 | BuildingEntity |
| `bruisekit` | 瘀伤治疗包 | Item |
| `bucketofchicken` | 桶装炸鸡 | Item |
| `bucketofnochicken` | 空炸鸡桶 | Container, Item |
| `buildingbreakparticle` | — | — |
| `bulbskin` | 炮果皮 | Item |
| `bunchunk` | 凝血菇块 | Item |
| `bundleofwires` | 一捆导线 | Item |
| `burger` | 汉堡 | Item |
| `cactus` | 仙人掌 | BuildingEntity, CactusScript |
| `cactusflesh` | 仙人掌肉 | Item |
| `cake` | 蛋糕 | Item |
| `campfire` | 营火 | CustomItemBehaviour, Heater, Item |
| `candybar` | 糖果棒 | Item |
| `canteen` | 水壶 | Item, WaterContainerItem |
| `canvas` | 帆布 | Item |
| `capacitorchip` | 微单体电容器 | Item, Light2D, LightItem |
| `carapace` | 壳状护甲 | Item |
| `carcass` | 硬化虫尸 | Item |
| `carcasssplint` | 虫尸夹板 | Item |
| `casing` | 弹壳 | Item |
| `cavetick` | 洞穴蜱虫 | BuildingEntity, SpiderHandler |
| `caveticks` | — | CaveTickSpawner |
| `ceftriaxone` | 头孢曲松注射器 | Item, WaterContainerItem |
| `ceilingrye` | 垂麦 | BuildingEntity |
| `ceilingturret` | 顶置炮塔 | BuildingEntity, CeilingTurret |
| `ceilingturretslim` | — | BuildingEntity, CeilingTurret |
| `cereal` | 谷物片 | Item |
| `charcoal` | 炭条 | Item |
| `chestdrain` | 胸腔引流器 | Item |
| `chips` | 薯片 | Item |
| `chocolatebar` | 巧克力棒 | Item |
| `chocolatemilk` | 巧克力奶瓶 | Item, WaterContainerItem |
| `circuitboard` | 电路板 | Item |
| `clawanim` | — | — |
| `clawanimslow` | — | — |
| `claws` | 爪套 | Item |
| `climbingclaws` | 攀爬爪 | Item, Wearable |
| `climbingrope` | 攀爬绳 | Item |
| `climbingropeextended` | 攀爬绳 | BuildingEntity, Climbable |
| `clottingmush` | 凝血糊剂 | Item |
| `coffee` | 咖啡杯 | Item, WaterContainerItem |
| `coil` | 线圈 | BuildingEntity, CoilScript, Light2D, LookTarget |
| `coldpuff` | 霜囊菌 | BuildingEntity, ColdPuffScript |
| `combatpen` | 战斗注射笔 | Item, WaterContainerItem |
| `containercrate` | 物资箱 | BuildingEntity, DamagingCrate, Openable, UsableObject |
| `containeritem` | — | Image, InvButton, UITooltip |
| `cookedanimalflesh` | 烤熟的动物肉块 | Item |
| `cookies` | 饼干盒 | Item |
| `corecrystal` | 水晶 | BuildingEntity |
| `corpse` | ？？？ | BuildingEntity, CorpseScript |
| `craftingbottle` | 临时瓶子 | CustomItemBehaviour, Item, WaterContainerItem |
| `crimsonbush` | 猩红灌木 | BuildingEntity |
| `crimsontree` | 猩红树 | BuildingEntity |
| `crudecleaver` | 粗制菜刀 | Item |
| `cryogeniccore` | 冷冻核心 | CustomItemBehaviour, Item |
| `crystalbig` | 水晶 | BuildingEntity, CrystalBehaviour, Light2D, UsableObject |
| `crystalenemy` | 显现体 | BuildingEntity, CrystalEnemy, Light2D |
| `crystalmassive` | 水晶 | BuildingEntity, CrystalBehaviour, Light2D, UsableObject |
| `crystalmedium` | 水晶 | BuildingEntity, CrystalBehaviour, Light2D, UsableObject |
| `crystalmini` | 水晶 | BuildingEntity, CrystalBehaviour, Light2D |
| `crystalsmall` | 水晶 | BuildingEntity, CrystalBehaviour, Light2D, UsableObject |
| `damagetext` | — | DamageNumberScript, TextMeshPro |
| `debuguicanvas` | — | CanvasScaler, DebugUIHandlerCanvas, GraphicRaycaster |
| `debuguipersistentcanvas` | — | CanvasScaler, DebugUIHandlerPersistentCanvas, GraphicRaycaster |
| `digestioncrystal` | — | BuildingEntity |
| `digestioncrystalshard` | 消化晶碎片 | CustomItemBehaviour, Item |
| `disinfectant` | 消毒剂瓶 | Item, WaterContainerItem |
| `dogfood` | 狗粮 | Item |
| `doorway` | — | CosmeticDoor |
| `drillpod` | 钻探舱 | BuildingEntity, DrillPod, UsableObject |
| `drillpodbroken` | 损毁的钻探舱 | BuildingEntity |
| `drillrepairkit` | 钻探舱维修工具包 | Item |
| `dropcapsule` | 空投舱 | BuildingEntity, Heater, LookTarget, Openable, UsableObject |
| `droppings` | 屎 | Item |
| `drybush` | 枯灌木 | BuildingEntity |
| `dryfoliage` | 干燥植物纤维 | Item |
| `duffelbag` | 帆布背包 | Container, Item |
| `dustbig` | — | — |
| `dustmask` | 防尘面罩 | Item |
| `dustmini` | — | — |
| `dustsmall` | — | — |
| `dynamite` | 炸药棒 | CustomItemBehaviour, Item |
| `earmuffs` | 耳罩 | Item |
| `emergencylight` | 应急手电筒 | CustomItemBehaviour, Item, LightItem |
| `emissivecrystal` | — | BuildingEntity, Light2D |
| `emissivecrystalshard` | 夜明晶碎片 | CustomItemBehaviour, Item, Light2D, LightItem |
| `energydrink` | 能量饮料罐 | Item, WaterContainerItem |
| `epda` | 电子个人数字助理 | BatteryItem, EPdaScript, Item |
| `experimentflesh` | 黄色肉块 | Item |
| `exposedcore` | 暴露的核心 | CustomItemBehaviour, Item |
| `fan` | 老旧机械 | BuildingEntity, FanTrap |
| `fannypack` | 腰包 | Container, Item |
| `fentanyl` | 芬太尼注射器 | Item, WaterContainerItem |
| `filterstraw` | 过滤吸管 | Item |
| `firestarter` | 引火器 | Item |
| `flammablepowder` | 易燃粉末 | Item |
| `flare` | 应急信号弹 | FlareScript, Item, Light2D, LightItem |
| `flashlight` | 手电筒 | BatteryItem, CustomItemBehaviour, Item, LightItem |
| `fleshchunk` | 巨大肉块 | Item |
| `flexiglass` | 柔性玻璃 | Item |
| `flimsyknife` | 脆弱小刀 | Item |
| `foliage` | 植物纤维 | Item |
| `foliagebag` | 植物纤维袋 | Container, Item |
| `foliagemeal` | 叶片餐 | Item |
| `foodbox` | 食物箱 | BuildingEntity, DamagingCrate, Openable, UsableObject |
| `frigiant` | 寒霜草 | BuildingEntity |
| `frigiantfruit` | 寒霜果 | Item |
| `fungalibungali` | 辐菌丛 | BuildingEntity, RadioactiveObject |
| `funguschunk` | 菌类块 | Item |
| `geigercounter` | 盖革计数器 | BatteryItem, GeigerCounterAudio, Item |
| `geofruit` | 地菱果 | Item |
| `geotree` | 地菱树 | BuildingEntity |
| `geyser` | 间歇泉 | BuildingEntity |
| `glassshards` | 玻璃碎片 | BuildingEntity, GroundGlass |
| `glowplant` | 发光草 | BuildingEntity |
| `glowplantfruit` | 发光果 | Item, Light2D, LightItem |
| `glowshroom` | 辐光菇 | BuildingEntity, RadioactiveObject |
| `grabberplant` | 抓缠草 | BuildingEntity, GrabberPlant, IKHandle |
| `grabbershroom` | 抓缠菇 | BuildingEntity, GrabberPlant, IKHandle |
| `graphicweardropbutton` | — | Image, InvButton, UITooltip |
| `grapplinghook` | 抓钩枪 | BatteryItem, GrapplingHook, Item |
| `grate` | 格栅 | BuildingEntity |
| `gravbag` | 重力袋 | BatteryItem, Container, CustomItemBehaviour, Item |
| `guard` | 员工 | BuildingEntity, GuardScript |
| `guardspawner` | — | GuardSpawner |
| `gunmine` | 枪地雷 | BuildingEntity, GunmineScript, LookTarget |
| `handcrank` | 手摇式充电器 | BatteryItem, Item |
| `hardcandy` | 硬糖 | Item |
| `headlamp` | 头灯 | BatteryItem, CustomItemBehaviour, Item, LightItem |
| `heatfern` | 热蕨 | BuildingEntity, Heater, Light2D, XalorisScript |
| `heatfernsponge` | 热蕨孢囊 | Item |
| `heavydrill` | 重型钻机 | BatteryItem, CustomItemBehaviour, Item |
| `helluce` | 紫辛药 | Item |
| `heroin` | 海洛因注射器 | Item, WaterContainerItem |
| `highpowereddrillpod` | 大功率钻探舱 | BuildingEntity, CargoDrillPod, UsableObject |
| `highpowereddrillpodbroken` | 损毁的舱体 | BuildingEntity |
| `holidayhat` | 节日帽 | Item, WearableSpriteSwap |
| `hoodie` | 连帽衫 | Container, Item, Wearable, WearableSpriteSwap |
| `hook` | — | HookPoint |
| `humanblood` | — | BleedParticle |
| `hydreed` | 水芦 | BuildingEntity |
| `icepack` | 冰敷包 | Item |
| `icestalactite` | 冰锥 | BuildingEntity, DamagingCrate, StalactiteDropper |
| `icestalagmite` | 冰笋 | BuildingEntity |
| `icetea` | 冰茶瓶 | Item, WaterContainerItem |
| `ilmenitechunk` | 钛铁矿块 | Item |
| `internalorgans` | 内脏团 | Item |
| `itembreakparticle` | — | — |
| `jetpack` | 喷气背包 | Container, CustomItemBehaviour, Item |
| `jumppad` | 老旧机械 | BuildingEntity, JumpPadScript, Light2D |
| `keratinbooster` | 角蛋白增强剂瓶 | Item, WaterContainerItem |
| `ketchup` | 番茄酱瓶 | Item, WaterContainerItem |
| `kineticchip` | 动量耦合芯片 | Item, Light2D, LightItem |
| `kneepads` | 护膝 | Item, Wearable |
| `ladder` | 梯子 | BuildingEntity, Climbable |
| `landmine` | 地雷 | BuildingEntity, MineScript |
| `lantern` | 提灯 | Item, Light2D, LightItem |
| `largebattery` | 大型电池 | Item |
| `largecarcass` | 大型虫尸 | Item |
| `laseranim` | — | — |
| `laserdrone` | 物资箱 | BuildingEntity, LaserDroneScript, LookTarget |
| `latexgloves` | 乳胶手套 | Item, Wearable, WearableSpriteSwap |
| `lavageyser` | 间歇泉 | BuildingEntity |
| `lavalamp` | 熔灯草 | BuildingEntity, Heater |
| `lcdscreen` | 液晶显示屏 | Item |
| `leadbush` | 铅灌丛 | BuildingEntity, LeadbushScript |
| `legpouch` | 腿包 | Container, Item |
| `lemonade` | 柠檬水罐 | Item, WaterContainerItem |
| `lifepod` | — | — |
| `lifepodchest` | 维生舱箱子 | BuildingEntity, Openable, UsableObject |
| `lifepodcollapsed` | — | — |
| `lifepodheater` | 维生舱加热器 | BuildingEntity, Heater |
| `lifepodlight` | — | BuildingEntity, LampScript, Light2D |
| `lifepodpump` | 维生舱泵 | BuildingEntity, LifepodPump |
| `lifepodshower` | 维生舱淋浴器 | BuildingEntity, LifepodShower |
| `lifepodstart` | — | — |
| `lightbulb` | 灯泡 | BatteryItem, CustomItemBehaviour, Item, Light2D, LightItem |
| `lighter` | 打火机 | Item |
| `limbwraps` | 缠布 | Item, Wearable |
| `liquidcentrifuge` | 液体离心机 | CustomItemBehaviour, Item, WaterContainerItem |
| `liquidpouch` | 随身水包 | CustomItemBehaviour, Item, WaterContainerItem |
| `lockpickingkit` | 开锁工具包 | Item |
| `lorenote` | — | BuildingEntity, SurvivorNote, UsableObject |
| `lrd` | 局部复苏装置 | Item, WaterContainerItem |
| `machete` | 砍刀 | Item |
| `magazinebase` | 弹匣基底 | Item |
| `makeshiftdiggingtool` | 简易挖掘工具 | Item |
| `makeshiftheadlamp` | 简易头灯 | Item, Light2D, LightItem |
| `makeshifthelmet` | 简易头盔 | Item |
| `makeshiftlrd` | 简易局部复苏装置 | Item, WaterContainerItem |
| `makeshiftrifle` | 简易步枪 | GunScript, Item |
| `makeshiftwrench` | 简易扳手 | Item |
| `manualdefibrillator` | 手动除颤仪 | BatteryItem, Item |
| `materialpouch` | 材料包 | Container, Item |
| `medcrate` | 医疗物资箱 | BuildingEntity, DamagingCrate, Openable, UsableObject |
| `medicalstation` | — | BuildingEntity, MedStationScript, Talker |
| `medicalsuture` | 医用缝合线 | Item |
| `mediumbattery` | 中型电池 | Item |
| `medkit` | 医疗箱 | Container, Item |
| `mercscarf` | 雇佣兵围巾 | Item |
| `milk` | 牛奶盒 | Item, WaterContainerItem |
| `mindwipe` | 精神抹除剂瓶 | Item, WaterContainerItem |
| `minibarrel` | 迷你桶 | Item, WaterContainerItem |
| `minifleshrebuilder` | 迷你血肉重建仪 | Container, CustomItemBehaviour, Item, Light2D, LightItem |
| `minilaserdrill` | 微型激光钻 | BatteryItem, Item |
| `morphine` | 吗啡注射器 | Item, WaterContainerItem |
| `mp3player` | MP3播放器 | BatteryItem, Item |
| `musharm` | 水芦藤 | Item |
| `mushlight` | 发光蘑菇 | BuildingEntity |
| `mushpear` | 水芦莓 | Item |
| `mushroomdropper` | 落盖菇 | BuildingEntity |
| `mushroomplatform` | 蘑菇平台 | BuildingEntity |
| `mushroomtree` | 蘑菇树 | BuildingEntity |
| `mushtail` | 安眠尾 | Item |
| `nails` | 铁钉 | Item |
| `naloxone` | 纳洛酮注射器 | Item, WaterContainerItem |
| `naltrexone` | 纳曲酮药瓶 | Item, WaterContainerItem |
| `nanotechscanner` | 纳米科技扫描仪 | Item, NanoTechScanner, Talker |
| `neuralbooster` | 神经增强剂 | Item |
| `nondescriptcan` | 无标识罐头 | Item, NonDescriptCan |
| `nopopcorn` | 空爆米花桶 | Container, Item |
| `nutrientbar` | 营养棒 | Item |
| `oilpipe` | 废液管 | BuildingEntity, OilPipeScript |
| `opium` | 鸦片注射器 | Item, WaterContainerItem |
| `overgrowntick` | 巨型蜱虫 | BuildingEntity, LookTarget, SpiderHandler |
| `oxygencrystal` | — | BuildingEntity |
| `oxygencrystalshard` | 富氧晶碎片 | CustomItemBehaviour, Item |
| `paincream` | 镇痛膏瓶 | Item, WaterContainerItem |
| `painkillers` | 止痛药瓶 | Item, WaterContainerItem |
| `pancake` | 煎饼 | Item |
| `paprikash` | 红椒炖鱼 | Item |
| `peglimb` | 木制假肢 | Item |
| `pemmican` | 干肉饼 | Item |
| `peo` | 操作增强型假肢 | Item |
| `pickaxe` | 十字镐 | Item |
| `pistol` | 手枪 | CustomItemBehaviour, GunScript, Item |
| `piston` | 老旧机械 | BuildingEntity, PistonScript |
| `pistonleft` | — | BuildingEntity, PistonScript |
| `pistonright` | — | BuildingEntity, PistonScript |
| `pitchfork` | 金属干草叉 | Item |
| `pizzaslice` | 披萨片 | Item |
| `plasmacutter` | 等离子切割器 | BatteryItem, Item |
| `plasticbag` | 塑料袋 | Container, Item |
| `plasticbandage` | 塑料绷带 | Item |
| `plasticchunk` | 塑料块 | Item |
| `plushie` | 毛绒玩偶 | Item, PlushScript |
| `pop` | 炮果草 | BuildingEntity |
| `popcorn` | 爆米花 | Item |
| `popfruit` | 炮果 | GeigeFruitScript, Item |
| `pouch` | 小袋 | Container, Item |
| `present` | 礼物 | Item |
| `primitivediggingtool` | 金属挖掘工具 | Item |
| `processedcopper` | 加工铜 | Item |
| `purse` | 手提包 | Container, Item |
| `pussack` | 脓血袋 | BuildingEntity, PusSackScript |
| `radbarrel` | 桶 | BuildingEntity, DamagingCrate, RadioactiveObject |
| `rag` | 旧布条 | Item |
| `rake` | 耙子 | Item |
| `rangefinder` | 测距仪 | BatteryItem, CustomItemBehaviour, Item, Talker |
| `rawcopper` | 锈铜矿块 | Item |
| `rechargingstation` | 充电站 | BatteryRecharger, BuildingEntity, Talker, UsableObject |
| `redfoliage` | 赤色纤维 | Item |
| `regenerationchip` | REL-超再生增幅芯片 | Item, Light2D, LightItem |
| `reinforceddoor` | 加固门 | BuildingEntity |
| `reinforcedrope` | — | Item |
| `rejuvenationchip` | 0.0.7-紧急再生芯片 | Item, Light2D, LightItem |
| `reliefcrystal` | — | BuildingEntity |
| `reliefcrystalshard` | 镇痛晶碎片 | CustomItemBehaviour, Item |
| `rifle` | 步枪 | GunScript, Item |
| `riflemagazine` | 步枪弹匣 | AmmoScript, Item |
| `ringersolution` | 小型静脉输液袋 | Item, WaterContainerItem |
| `riothelmet` | 防暴头盔 | Item |
| `rippeddressing` | 撕裂的绷带 | Item |
| `rope` | 纤维绳 | Item |
| `roselight` | 发光玫瑰 | CustomItemBehaviour, Item, Light2D, LightItem |
| `rosepod` | 发光玫瑰荚 | Item |
| `ryebulb` | 垂麦球囊 | Item |
| `ryeflour` | 垂麦粉 | Item |
| `safetyglasses` | 护目镜 | Item |
| `saline` | 静脉输液袋 | Item, WaterContainerItem |
| `sandrose` | 沙玫瑰 | BuildingEntity |
| `sawblade` | 圆锯片 | BuildingEntity, SawbladeScript |
| `scaffoldingpack` | 脚手架组件包 | Item |
| `scarf` | 围巾 | Item |
| `scrapcube` | 废料块 | Item |
| `scrapeater` | 废料吞噬者 | BuildingEntity, ScrapEaterScript, UsableObject |
| `scrapmetal` | 金属废料 | Item |
| `scrappanel` | 废料板 | Item |
| `scraptube` | 废料管 | Item |
| `scubadivinggear` | 高级潜水装备 | CustomItemBehaviour, Item, Wearable |
| `shadecrawler` | 暗影爬行者 | BuildingEntity, LookTarget, SpiderHandler |
| `shotgun` | 泵动霰弹枪 | GunScript, Item |
| `shovel` | 金属铲 | Item |
| `shuttledoor` | 舱门 | BuildingEntity |
| `shuttleelevator` | 电梯 | BuildingEntity |
| `sickle` | 金属镰刀 | Item |
| `sidestabber` | 穿刺菇 | BuildingEntity, SpikeStabberScript |
| `sidestabberflip` | — | BuildingEntity, SpikeStabberScript |
| `skullcrusher` | 碎颅者 | BuildingEntity, DamagingCrate, Light2D, StalactiteDropper |
| `sledgehammer` | 大锤 | Item |
| `sleepingbag` | 睡袋 | Item |
| `sleepingpills` | 安眠药盒 | Item, WaterContainerItem |
| `slingbag` | 植物纤维挎包 | Container, Item |
| `smallbattery` | 小型电池 | Item |
| `smallmagazine` | 手枪弹匣 | AmmoScript, Item |
| `smallpack` | 小型背包 | Container, Item |
| `sneakers` | 运动鞋 | Item, Wearable |
| `snowstrider` | 雪行者 | BuildingEntity, LookTarget, SpiderHandler |
| `sodabottle` | 汽水瓶 | Item, WaterContainerItem |
| `sodacan` | 汽水罐 | Item, WaterContainerItem |
| `sodiumnitroprusside` | 硝普钠瓶 | Item, WaterContainerItem |
| `soothingcrystal` | — | BuildingEntity |
| `soothingcrystalshard` | 宁神晶碎片 | CustomItemBehaviour, Item |
| `soundcannon` | 音波炮 | BuildingEntity, SoundCannon |
| `soup` | 汤碗 | Item, WaterContainerItem |
| `spacedrain` | 空间排水器 | Item |
| `spaceheater` | 离子加热器 | BuildingEntity, Heater, RadioactiveObject |
| `spentfuel` | 废弃燃料 | BuildingEntity, RadioactiveObject |
| `spicevine` | 辛香藤 | BuildingEntity, Climbable |
| `spicevineceiling` | — | BuildingEntity, Climbable |
| `spicevineleaf` | 辛香叶 | Item |
| `spikestabber` | 老旧机械 | BuildingEntity, Light2D, LookTarget, SpikeStabberScript |
| `splint` | 夹板 | Item |
| `spraybottle` | 喷雾瓶 | Item, WaterContainerItem |
| `stalactite` | 钟乳石 | BuildingEntity, DamagingCrate, StalactiteDropper |
| `stalagmite` | 石笋 | BuildingEntity |
| `stalagmitedark` | 石笋 | BuildingEntity |
| `steak` | 肉排 | Item |
| `steelprosthesis` | 钢制假肢 | Item |
| `sterilizedbandage` | 消毒绷带 | Item |
| `stick` | 木棍 | Item |
| `stonefruitclosed` | 闭合石果 | Item |
| `stonefruitopen` | 石果 | Item |
| `stoneplant` | 石生花 | BuildingEntity |
| `streptokinase` | 链激酶注射器 | Item, WaterContainerItem |
| `striderpelt` | 雪行者毛皮 | Item, Wearable |
| `string` | 细绳 | Item |
| `swapchip` | 0.2.9-意识转移芯片 | Item, Light2D, LightItem |
| `swinganim` | — | — |
| `syringe` | 注射器 | Item, WaterContainerItem |
| `tacticalboots` | 战术靴 | Item, Wearable |
| `tacticalgloves` | 战术手套 | Item, Wearable, WearableSpriteSwap |
| `techball` | 球舱 | BuildingEntity, DamagingCrate, Light2D, TechballScript |
| `terminal` | 终端 | BuildingEntity, TerminalScript, UsableObject |
| `terrainscanner` | 地形扫描仪 | BatteryItem, Item |
| `thornbackelder` | 棘背兽长老 | BuildingEntity, ElderThornbackBehaviour, LookTarget, SpiderHandlerTBE |
| `thornbackyoung` | 棘背兽 | BuildingEntity, LookTarget, SpiderHandler |
| `titaniummachete` | 钛合金砍刀 | Item |
| `titaniummultitool` | 钛合金多功能工具 | Item |
| `titaniumpickaxe` | 钛镐 | Item |
| `titaniumrod` | 钛棒 | Item |
| `titaniumsheet` | 钛板 | Item |
| `titaniumslab` | 厚钛板 | Item |
| `toolbox` | 工具箱 | Container, Item |
| `torch` | 火把 | CustomItemBehaviour, Item |
| `tornshirt` | 破衬衫 | Item, Wearable, WearableSpriteSwap |
| `tourniquet` | 止血带 | Item |
| `trader1` | — | BuildingEntity, TraderScript, UsableObject |
| `trader2` | — | BuildingEntity, TraderScript, UsableObject |
| `trader3` | — | BuildingEntity, TraderScript, UsableObject |
| `trashbag` | 垃圾袋 | Container, Item |
| `traumarig` | 战术胸挂 | Container, Item |
| `trowel` | 园艺铲 | Item |
| `turbulentcrystal` | — | BuildingEntity |
| `turbulentcrystalshard` | 激荡晶碎片 | CustomItemBehaviour, Item |
| `turret` | 炮塔 | BuildingEntity, LookTarget, TurretScript |
| `tutorialcraftingbutton` | 重置按钮 | BuildingEntity, UsableObject |
| `tweezers` | 镊子 | Item |
| `vasopressin` | 血管加压素瓶 | Item, WaterContainerItem |
| `venomgland` | 毒腺 | Item |
| `vomitbloodparticle` | — | BleedParticle |
| `vomitparticle` | — | BleedParticle |
| `wallbiter` | 沙行兽 | BuildingEntity, LookTarget, SpiderHandler |
| `wallblood` | — | — |
| `wallbloodhuman` | — | — |
| `wallflower` | — | BuildingEntity |
| `wallvomit` | — | — |
| `watch` | 电子表 | BatteryItem, Item, Talker, WatchScript |
| `waterbottle` | 水瓶 | Item, WaterContainerItem |
| `waterjug` | 水罐 | Item, WaterContainerItem |
| `weardropbutton` | — | Button, Image, UnWearer |
| `woodcube` | 木块 | Item |
| `wooddiggingtool` | 木质挖掘工具 | Item |
| `woodpanel` | 木板 | Item |
| `woodpickaxe` | 木镐 | Item |
| `woodpitchfork` | 木制干草叉 | Item |
| `woodsandals` | 木屐 | Item, Wearable |
| `woodscraps` | 木屑 | Item |
| `woodshovel` | 木铲 | Item |
| `woodsickle` | 木镰刀 | Item |
| `woodtrowel` | 木制园艺铲 | Item |
| `woundglue` | 伤口粘合胶瓶 | Item, WaterContainerItem |
| `wrench` | 扳手 | Item |

## 附录 B — 303 个 Item 系 prefab，按精确 MonoBehaviour 签名分组

同一行脚本签名 = 本次从 A 表抽出的 `m_Script` 名集合；同组内按字母序。官方中文名见附录 A。

### 152 个 — `Item`

`adhesivebandage`、`alginate`、`analgesicgauze`、`animalflesh`、`antisepticmush`、`aquapple`、`autoinjector`、`banana`、`bandage`、`bellyarmor`、`bikehelmet`、`blobflesh`、`bloodsac`、`boneweldingtool`、`bread`、`browncap`、`bruisekit`、`bucketofchicken`、`bulbskin`、`bunchunk`、`bundleofwires`、`burger`、`cactusflesh`、`cake`、`candybar`、`canvas`、`carapace`、`carcass`、`carcasssplint`、`casing`、`cereal`、`charcoal`、`chestdrain`、`chips`、`chocolatebar`、`circuitboard`、`claws`、`climbingrope`、`clottingmush`、`cookedanimalflesh`、`cookies`、`crudecleaver`、`dogfood`、`drillrepairkit`、`droppings`、`dryfoliage`、`dustmask`、`earmuffs`、`experimentflesh`、`filterstraw`、`firestarter`、`flammablepowder`、`fleshchunk`、`flexiglass`、`flimsyknife`、`foliage`、`foliagemeal`、`frigiantfruit`、`funguschunk`、`geofruit`、`hardcandy`、`heatfernsponge`、`helluce`、`icepack`、`ilmenitechunk`、`internalorgans`、`largebattery`、`largecarcass`、`lcdscreen`、`lighter`、`lockpickingkit`、`machete`、`magazinebase`、`makeshiftdiggingtool`、`makeshifthelmet`、`makeshiftwrench`、`medicalsuture`、`mediumbattery`、`mercscarf`、`musharm`、`mushpear`、`mushtail`、`nails`、`neuralbooster`、`nutrientbar`、`pancake`、`paprikash`、`peglimb`、`pemmican`、`peo`、`pickaxe`、`pitchfork`、`pizzaslice`、`plasticbandage`、`plasticchunk`、`popcorn`、`present`、`primitivediggingtool`、`processedcopper`、`rag`、`rake`、`rawcopper`、`redfoliage`、`reinforcedrope`、`riothelmet`、`rippeddressing`、`rope`、`rosepod`、`ryebulb`、`ryeflour`、`safetyglasses`、`scaffoldingpack`、`scarf`、`scrapcube`、`scrapmetal`、`scrappanel`、`scraptube`、`shovel`、`sickle`、`sledgehammer`、`sleepingbag`、`smallbattery`、`spacedrain`、`spicevineleaf`、`splint`、`steak`、`steelprosthesis`、`sterilizedbandage`、`stick`、`stonefruitclosed`、`stonefruitopen`、`string`、`titaniummachete`、`titaniummultitool`、`titaniumpickaxe`、`titaniumrod`、`titaniumsheet`、`titaniumslab`、`tourniquet`、`trowel`、`tweezers`、`venomgland`、`woodcube`、`wooddiggingtool`、`woodpanel`、`woodpickaxe`、`woodpitchfork`、`woodscraps`、`woodshovel`、`woodsickle`、`woodtrowel`、`wrench`

### 51 个 — `Item,WaterContainerItem`

`alcohol`、`amiodarone`、`antibiotics`、`antidepressants`、`antirad`、`antiserum`、`applejuice`、`bleach`、`bloodbag`、`bloodbaghuman`、`bloodcoagulant`、`bowlofcereal`、`braingrow`、`canteen`、`ceftriaxone`、`chocolatemilk`、`coffee`、`combatpen`、`disinfectant`、`energydrink`、`fentanyl`、`heroin`、`icetea`、`keratinbooster`、`ketchup`、`lemonade`、`lrd`、`makeshiftlrd`、`milk`、`mindwipe`、`minibarrel`、`morphine`、`naloxone`、`naltrexone`、`opium`、`paincream`、`painkillers`、`ringersolution`、`saline`、`sleepingpills`、`sodabottle`、`sodacan`、`sodiumnitroprusside`、`soup`、`spraybottle`、`streptokinase`、`syringe`、`vasopressin`、`waterbottle`、`waterjug`、`woundglue`

### 20 个 — `Container,Item`

`belt`、`bigpack`、`box`、`brokenbag`、`bucketofnochicken`、`duffelbag`、`fannypack`、`foliagebag`、`legpouch`、`materialpouch`、`medkit`、`nopopcorn`、`plasticbag`、`pouch`、`purse`、`slingbag`、`smallpack`、`toolbox`、`trashbag`、`traumarig`

### 11 个 — `CustomItemBehaviour,Item`

`blindfold`、`bloodcrystalshard`、`cryogeniccore`、`digestioncrystalshard`、`dynamite`、`exposedcore`、`oxygencrystalshard`、`reliefcrystalshard`、`soothingcrystalshard`、`torch`、`turbulentcrystalshard`

### 9 个 — `Item,Light2D,LightItem`

`aichip`、`capacitorchip`、`glowplantfruit`、`kineticchip`、`lantern`、`makeshiftheadlamp`、`regenerationchip`、`rejuvenationchip`、`swapchip`

### 7 个 — `BatteryItem,Item`

`aed`、`handcrank`、`manualdefibrillator`、`minilaserdrill`、`mp3player`、`plasmacutter`、`terrainscanner`

### 7 个 — `Item,Wearable`

`climbingclaws`、`kneepads`、`limbwraps`、`sneakers`、`striderpelt`、`tacticalboots`、`woodsandals`

### 6 个 — `AmmoScript,Item`

`12gauge`、`556round`、`9mmround`、`boxof12gauge`、`riflemagazine`、`smallmagazine`

### 4 个 — `Item,Wearable,WearableSpriteSwap`

`armwarmers`、`latexgloves`、`tacticalgloves`、`tornshirt`

### 3 个 — `CustomItemBehaviour,Item,WaterContainerItem`

`craftingbottle`、`liquidcentrifuge`、`liquidpouch`

### 3 个 — `GunScript,Item`

`makeshiftrifle`、`rifle`、`shotgun`

### 2 个 — `BatteryItem,CustomItemBehaviour,Item`

`autozoomgoggles`、`heavydrill`

### 2 个 — `BatteryItem,CustomItemBehaviour,Item,LightItem`

`flashlight`、`headlamp`

### 2 个 — `CustomItemBehaviour,Item,Light2D,LightItem`

`emissivecrystalshard`、`roselight`

### 1 个 — `AutoPump,BatteryItem,Item`

`autopump`

### 1 个 — `BatteryItem,Container,CustomItemBehaviour,Item`

`gravbag`

### 1 个 — `BatteryItem,CustomItemBehaviour,Item,Light2D,LightItem`

`lightbulb`

### 1 个 — `BatteryItem,CustomItemBehaviour,Item,Talker`

`rangefinder`

### 1 个 — `BatteryItem,EPdaScript,Item`

`epda`

### 1 个 — `BatteryItem,GeigerCounterAudio,Item`

`geigercounter`

### 1 个 — `BatteryItem,GrapplingHook,Item`

`grapplinghook`

### 1 个 — `BatteryItem,Item,Talker,WatchScript`

`watch`

### 1 个 — `BlueprintScript,Item`

`blueprint`

### 1 个 — `Container,CustomItemBehaviour,Item`

`jetpack`

### 1 个 — `Container,CustomItemBehaviour,Item,Light2D,LightItem`

`minifleshrebuilder`

### 1 个 — `Container,Item,Wearable`

`bandolier`

### 1 个 — `Container,Item,Wearable,WearableSpriteSwap`

`hoodie`

### 1 个 — `CustomItemBehaviour,GunScript,Item`

`pistol`

### 1 个 — `CustomItemBehaviour,Heater,Item`

`campfire`

### 1 个 — `CustomItemBehaviour,Item,LightItem`

`emergencylight`

### 1 个 — `CustomItemBehaviour,Item,Wearable`

`scubadivinggear`

### 1 个 — `CustomItemBehaviour,Item,WearableSpriteSwap`

`balaclava`

### 1 个 — `FlareScript,Item,Light2D,LightItem`

`flare`

### 1 个 — `GeigeFruitScript,Item`

`popfruit`

### 1 个 — `Item,NanoTechScanner,Talker`

`nanotechscanner`

### 1 个 — `Item,NonDescriptCan`

`nondescriptcan`

### 1 个 — `Item,PlushScript`

`plushie`

### 1 个 — `Item,WearableSpriteSwap`

`holidayhat`

## 附录 C — 118 个 BuildingEntity prefab，按精确 MonoBehaviour 签名分组

全部 `prefData` 中含 `BuildingEntity` 的 root，按其余脚本分组；官方中文见附录 A。危险与否请直接看签名。

### 36 个 — `BuildingEntity`

`bananaplant`、`bloodcrystal`、`brownshroom`、`ceilingrye`、`corecrystal`、`crimsonbush`、`crimsontree`、`digestioncrystal`、`drillpodbroken`、`drybush`、`frigiant`、`geotree`、`geyser`、`glowplant`、`grate`、`highpowereddrillpodbroken`、`hydreed`、`icestalagmite`、`lavageyser`、`mushlight`、`mushroomdropper`、`mushroomplatform`、`mushroomtree`、`oxygencrystal`、`pop`、`reinforceddoor`、`reliefcrystal`、`sandrose`、`shuttledoor`、`shuttleelevator`、`soothingcrystal`、`stalagmite`、`stalagmitedark`、`stoneplant`、`turbulentcrystal`、`wallflower`

### 5 个 — `BuildingEntity,LookTarget,SpiderHandler`

`overgrowntick`、`shadecrawler`、`snowstrider`、`thornbackyoung`、`wallbiter`

### 4 个 — `BuildingEntity,Climbable`

`climbingropeextended`、`ladder`、`spicevine`、`spicevineceiling`

### 4 个 — `BuildingEntity,CrystalBehaviour,Light2D,UsableObject`

`crystalbig`、`crystalmassive`、`crystalmedium`、`crystalsmall`

### 3 个 — `BuildingEntity,DamagingCrate,Openable,UsableObject`

`containercrate`、`foodbox`、`medcrate`

### 3 个 — `BuildingEntity,PistonScript`

`piston`、`pistonleft`、`pistonright`

### 3 个 — `BuildingEntity,RadioactiveObject`

`fungalibungali`、`glowshroom`、`spentfuel`

### 3 个 — `BuildingEntity,TraderScript,UsableObject`

`trader1`、`trader2`、`trader3`

### 2 个 — `BuildingEntity,CeilingTurret`

`ceilingturret`、`ceilingturretslim`

### 2 个 — `BuildingEntity,CorpseScript`

`animalcorpse`、`corpse`

### 2 个 — `BuildingEntity,DamagingCrate,StalactiteDropper`

`icestalactite`、`stalactite`

### 2 个 — `BuildingEntity,GrabberPlant,IKHandle`

`grabberplant`、`grabbershroom`

### 2 个 — `BuildingEntity,Heater`

`lavalamp`、`lifepodheater`

### 2 个 — `BuildingEntity,SpikeStabberScript`

`sidestabber`、`sidestabberflip`

### 1 个 — `BarbedFence,BuildingEntity`

`barbedwirefence`

### 1 个 — `BatteryRecharger,BuildingEntity,Talker,UsableObject`

`rechargingstation`

### 1 个 — `BearTrap,BuildingEntity`

`beartrap`

### 1 个 — `BioTerminalScript,BuildingEntity,UsableObject`

`bioterminal`

### 1 个 — `BloodSuckerScript,BuildingEntity`

`bloodsuckerden`

### 1 个 — `BounceShroom,BuildingEntity`

`bouncecap`

### 1 个 — `BuildingEntity,CactusScript`

`cactus`

### 1 个 — `BuildingEntity,CargoDrillPod,UsableObject`

`highpowereddrillpod`

### 1 个 — `BuildingEntity,CoilScript,Light2D,LookTarget`

`coil`

### 1 个 — `BuildingEntity,ColdPuffScript`

`coldpuff`

### 1 个 — `BuildingEntity,CrystalBehaviour,Light2D`

`crystalmini`

### 1 个 — `BuildingEntity,CrystalEnemy,Light2D`

`crystalenemy`

### 1 个 — `BuildingEntity,DamagingCrate,Light2D,StalactiteDropper`

`skullcrusher`

### 1 个 — `BuildingEntity,DamagingCrate,Light2D,TechballScript`

`techball`

### 1 个 — `BuildingEntity,DamagingCrate,RadioactiveObject`

`radbarrel`

### 1 个 — `BuildingEntity,DrillPod,UsableObject`

`drillpod`

### 1 个 — `BuildingEntity,ElderThornbackBehaviour,LookTarget,SpiderHandlerTBE`

`thornbackelder`

### 1 个 — `BuildingEntity,FanTrap`

`fan`

### 1 个 — `BuildingEntity,GroundGlass`

`glassshards`

### 1 个 — `BuildingEntity,GuardScript`

`guard`

### 1 个 — `BuildingEntity,GunmineScript,LookTarget`

`gunmine`

### 1 个 — `BuildingEntity,Heater,Light2D,XalorisScript`

`heatfern`

### 1 个 — `BuildingEntity,Heater,LookTarget,Openable,UsableObject`

`dropcapsule`

### 1 个 — `BuildingEntity,Heater,RadioactiveObject`

`spaceheater`

### 1 个 — `BuildingEntity,JumpPadScript,Light2D`

`jumppad`

### 1 个 — `BuildingEntity,LampScript,Light2D`

`lifepodlight`

### 1 个 — `BuildingEntity,LaserDroneScript,LookTarget`

`laserdrone`

### 1 个 — `BuildingEntity,LeadbushScript`

`leadbush`

### 1 个 — `BuildingEntity,LifepodPump`

`lifepodpump`

### 1 个 — `BuildingEntity,LifepodShower`

`lifepodshower`

### 1 个 — `BuildingEntity,Light2D`

`emissivecrystal`

### 1 个 — `BuildingEntity,Light2D,LookTarget,SpikeStabberScript`

`spikestabber`

### 1 个 — `BuildingEntity,LookTarget,TurretScript`

`turret`

### 1 个 — `BuildingEntity,MedStationScript,Talker`

`medicalstation`

### 1 个 — `BuildingEntity,MineScript`

`landmine`

### 1 个 — `BuildingEntity,OilPipeScript`

`oilpipe`

### 1 个 — `BuildingEntity,Openable,UsableObject`

`lifepodchest`

### 1 个 — `BuildingEntity,PusSackScript`

`pussack`

### 1 个 — `BuildingEntity,SawbladeScript`

`sawblade`

### 1 个 — `BuildingEntity,ScrapEaterScript,UsableObject`

`scrapeater`

### 1 个 — `BuildingEntity,SoundCannon`

`soundcannon`

### 1 个 — `BuildingEntity,SpiderHandler`

`cavetick`

### 1 个 — `BuildingEntity,SurvivorNote,UsableObject`

`lorenote`

### 1 个 — `BuildingEntity,TerminalScript,UsableObject`

`terminal`

### 1 个 — `BuildingEntity,UsableObject`

`tutorialcraftingbutton`

## 附录 D — `special/` 100 个与 `structures/` 13 个 GameObject 的原始枚举

来源：UnityPy 从 `globalgamemanagers` 的 ResourceManager 解析 `m_Container` 后，拿对应 GameObject 的组件解析。`scripts=-` 为没有 MonoBehaviour 类名可读。`comps` 是组件类名（含 Transform/RectTransform 等）。仅这些是 **GameObject**；同前缀下的贴图/材质不是。

```text
special/aedminigame | scripts=- | comps=RectTransform
special/algaeparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/amputationminigame | scripts=- | comps=AudioSource,RectTransform
special/bandageminigame | scripts=- | comps=RectTransform
special/blastmark | scripts=- | comps=SpriteRenderer,Transform
special/blockblood | scripts=- | comps=SpriteRenderer,Transform
special/blockbloodhuman | scripts=- | comps=SpriteRenderer,Transform
special/blockvomit | scripts=- | comps=SpriteRenderer,Transform
special/bonusmoodleimage | scripts=BonusMoodleShowScript,Image | comps=CanvasRenderer,RectTransform
special/cargominigame | scripts=- | comps=AudioSource,RectTransform
special/characters/dune | scripts=- | comps=Transform
special/characters/experiment | scripts=- | comps=Transform
special/characters/milky | scripts=- | comps=Transform
special/clickabletext | scripts=Button,Image,Mask,ScrollableText | comps=AudioSource,CanvasRenderer,RectTransform
special/coldpuffparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/console | scripts=ConsoleScript | comps=Transform
special/crystalbackground | scripts=BuildingEntity | comps=Transform
special/crystalbreakparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/crystaldistort | scripts=- | comps=SpriteRenderer,Transform
special/crystalfire | scripts=CampfireAnimation,Light2D | comps=SpriteRenderer,Transform
special/crystalring | scripts=- | comps=SpriteRenderer,Transform
special/defibrack | scripts=BuildingEntity | comps=SpriteRenderer,Transform
special/dirtwaterparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/dislocationminigame | scripts=- | comps=RectTransform
special/dronecryoline | scripts=- | comps=LineRenderer,Transform
special/dunetalktext | scripts=TextMeshPro,UnifontForce | comps=MeshRenderer,RectTransform
special/endlab | scripts=- | comps=Grid,Transform
special/explosionparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/exptalktext | scripts=TextMeshPro,UnifontForce | comps=MeshRenderer,RectTransform
special/fireparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/furexplode | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/gamesettingbool | scripts=Image | comps=CanvasRenderer,RectTransform
special/gamesettingdropdown | scripts=Image | comps=CanvasRenderer,RectTransform
special/gamesettingfloat | scripts=Image | comps=CanvasRenderer,RectTransform
special/gamesettinginput | scripts=Image | comps=CanvasRenderer,RectTransform
special/gamesettingint | scripts=Image | comps=CanvasRenderer,RectTransform
special/gamesettinglanguage | scripts=Button,Image | comps=CanvasRenderer,RectTransform
special/globaldark | scripts=CanvasScaler,GlobalDark,GraphicRaycaster | comps=Canvas,RectTransform
special/handcrankminigame | scripts=- | comps=AudioSource,RectTransform
special/hitflash | scripts=HitFlash | comps=SpriteRenderer,Transform
special/holidaytree | scripts=BuildingEntity | comps=SpriteRenderer,Transform
special/itemlabel | scripts=Image,ItemLabel,UITooltip | comps=CanvasRenderer,RectTransform
special/itemoutlineparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/jackolantern | scripts=BuildingEntity | comps=SpriteRenderer,Transform
special/lifepodminigame | scripts=- | comps=RectTransform
special/limbarmornum | scripts=TextMeshProUGUI | comps=CanvasRenderer,RectTransform
special/liquidtransfer | scripts=Image,LiquidTransfer | comps=CanvasRenderer,RectTransform
special/lockpickminigame | scripts=- | comps=AudioSource,RectTransform
special/magmaparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/manualdefibminigame | scripts=- | comps=RectTransform
special/marblebackground | scripts=BuildingEntity | comps=SpriteRenderer,Transform
special/miltalktext | scripts=TextMeshPro,UnifontForce | comps=MeshRenderer,RectTransform
special/mindwipevignette | scripts=Image | comps=CanvasRenderer,RectTransform
special/movementcoursespawn | scripts=- | comps=Tilemap,TilemapRenderer,Transform
special/mp3songselect | scripts=Image,MP3Menu | comps=CanvasRenderer,RectTransform
special/mushroomrope | scripts=BuildingEntity,Climbable | comps=BoxCollider2D,SpriteRenderer,Transform
special/mushroomropeend | scripts=BuildingEntity,Light2D | comps=SpriteRenderer,Transform
special/muzzleparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/oilparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/pickupline | scripts=- | comps=Animator,LineRenderer,Transform
special/prosthesisrepairscreen | scripts=- | comps=RectTransform
special/rangefindertext | scripts=TextMeshPro,UnifontForce | comps=MeshRenderer,RectTransform
special/recipebox | scripts=Button,Image | comps=CanvasRenderer,RectTransform
special/recipecontainerpreview | scripts=Image | comps=CanvasRenderer,RectTransform
special/recipeitempreview | scripts=Image | comps=CanvasRenderer,RectTransform
special/redsludgeparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/runsettingbool | scripts=Image | comps=CanvasRenderer,RectTransform
special/runsettingdivider | scripts=Image | comps=CanvasRenderer,RectTransform
special/runsettingdropdown | scripts=Image | comps=CanvasRenderer,RectTransform
special/runsettingfloat | scripts=Image | comps=CanvasRenderer,RectTransform
special/sandvinehook | scripts=BuildingEntity | comps=SpriteRenderer,Transform
special/sandvinerope | scripts=BuildingEntity,Climbable | comps=BoxCollider2D,SpriteRenderer,Transform
special/sapparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/savedrunview | scripts=Button,Image | comps=CanvasRenderer,RectTransform
special/savedrunviewcorrupted | scripts=Button,Image | comps=CanvasRenderer,RectTransform
special/scannertext | scripts=TextMeshPro,UnifontForce | comps=MeshRenderer,RectTransform
special/scannerui | scripts=Image,ScannerScript | comps=CanvasRenderer,RectTransform
special/selfharmminigame | scripts=- | comps=RectTransform
special/settingsmenu | scripts=Image,SettingsMenu | comps=CanvasRenderer,RectTransform
special/shrapnelminigame | scripts=- | comps=AudioSource,RectTransform
special/sleepingbaguse | scripts=SleepingBagUse | comps=SpriteRenderer,Transform
special/syringeminigame | scripts=- | comps=AudioSource,RectTransform
special/terrainscandot | scripts=Image | comps=CanvasRenderer,RectTransform
special/tesla | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/teslamini | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/traderinvsplit | scripts=Image,UITooltip | comps=CanvasRenderer,RectTransform
special/traderitempanel | scripts=Image | comps=CanvasRenderer,RectTransform
special/turretline | scripts=- | comps=LineRenderer,Transform
special/tutorialstructure | scripts=- | comps=Grid,Transform
special/tutwatchtext | scripts=TextMeshPro,UnifontForce | comps=MeshRenderer,RectTransform
special/underwaterbleedparticle | scripts=BleedParticle | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/veinbottom | scripts=BuildingEntity | comps=SpriteRenderer,Transform
special/veinloop | scripts=BuildingEntity,Climbable | comps=BoxCollider2D,SpriteRenderer,Transform
special/veintop | scripts=BuildingEntity | comps=SpriteRenderer,Transform
special/volumewarning | scripts=TextMeshProUGUI | comps=CanvasRenderer,RectTransform
special/wallholes | scripts=- | comps=AudioSource,SpriteRenderer,Transform
special/watchtext | scripts=TextMeshPro,UnifontForce | comps=MeshRenderer,RectTransform
special/waterdrip | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/waterparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
special/xalorisparticle | scripts=- | comps=ParticleSystem,ParticleSystemRenderer,Transform
structures/blueheartcont | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/brickloot | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/chipsite | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/cratepod | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/crystalspawnplatform | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/longcorridor | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/medicalbuilding | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/minipod | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/restspot | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/steelbridge | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/steelthing | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/woodcross | scripts=- | comps=Tilemap,TilemapRenderer,Transform
structures/woodhorizontal | scripts=- | comps=Tilemap,TilemapRenderer,Transform
```

提醒：`structures/*` 13 个全部是 Tilemap 结构预制体（`scripts=-` 只表示没有 MonoBehaviour，不代表是普通静态装饰）；原版通过 `GetComponent<Tilemap>()` 拷贝图块到世界，不适合直接用 §4 的普通 Instantiate 流程当房间装饰（推断，未试）。

## 附录 E — 核对入口（供后续复核）

- 方块：`.cache/recon/v559/game/WorldGeneration.cs` 的 `GetBlockInfo(ushort)`（switch 从约 :505 起，case 0..42，`_ => null`）；结构字段 `.cache/recon/v559/game/BlockInfo.cs`；中文名取游戏 `CasualtiesUnknown_Data/Lang/zh-CN.json` 的 `other`。旧 `CU_ServerPilot/blocks.zh-CN.json` 只是旧译，不是权威。
- 液体：`.cache/recon/v559/game/Liquids.cs:13`（Registry 75 个）；`.cache/recon/v559/game/LiquidType.cs:26`（injectionSickness 默认 1）；`.cache/recon/v559/game/FluidManager.cs:9,35-45,158-186,268-381`；`.cache/recon/v559/game/WaterContainerItem.cs:11-51,98-120,263`；`.cache/recon/v559/game/LiquidStack.cs`。
- 液体同步：`.cache/recon/v559/mp/Together/WorldChunkSync.cs:20,28,146-156,200-307,465-489`；map 的 block 同步见 `CU_ServerPilot/RANDOM_MAP_RECON.md`。
- prefab 生成时机：`.cache/recon/v559/mp/CasualtiesMultiplayerAPI/BattleRoyale.cs:67,133,183-207,534`；`.cache/recon/v559/mp/Together/WorldMP.cs:162,1389`；`.cache/recon/v559/mp/Together/ItemMP.cs:16-37`；`.cache/recon/v559/mp/Together/BuildingEntity_Start_MultiplayerPatch.cs:115-117`；`.cache/recon/v559/game/WorldGeneration.cs:490,1946,1974`。
- prefab 名字：UnityPy 1.25.4 读游戏 `CasualtiesUnknown_Data/globalgamemanagers` 的 `ResourceManager`（2018 条 m_Container）；455 root GO 名字和各组件类型用 UnityPy 读取；中文名经 `Lang/zh-CN.json`。没有新的第三方名录/网络数据；无 API key 或凭据。
- 一致性口径：报告中标【码】= 反编译 C# 直接可见的静态代码；【资】= Unity 资源枚举/官方 Lang 数据；两者不等同实机验证。任何「适合」均是基于组件的候选分层，仍需按 §5 TODO 实测。

— 完 —
