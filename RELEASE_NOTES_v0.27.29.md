# CU ServerPilot v0.27.29

Casualties: Unknown 1.1.0 · BepInEx 5 · Together 5.5.11 · CUCoreLib 1.2.1

这是重新公开发布的完整整合包：**CU_ServerPilot 0.27.29** + **CU RandomRooms 0.9.5**，合并于同一个 DLL。压缩包包含运行所需的 DLL、中文名 JSON、建筑图清单与室内蓝图模板，**不包含源代码**。

## 本次版本（0.27.29）调整
- AS VAL 射速提高：0.095→0.078 秒/发（约 12.8 发/秒）。
- M4CAR 射速降低：0.070→0.105 秒/发（约 9.5 发/秒）。
- 增援推进模式复活间隔：15→60 秒。
- 蓝队 LP1、红队 LP1 都配发腹部装甲 bellyarmor。
- 枪械握持采用第 12 轮 Gun Grip Lab 实测偏移（屏幕偏移经反射槽基逆变换到 InventorySlot 局部坐标）。

## 主要功能
- **代理战争 Proxy War**：正常对战 / 快速团竞 / 增援推进 / 控制模式；自动分队、LP1/LP2 装备偏好、聊天指令、倒地/失能/GG、票数、占据大型房间、出生点压制、MVP、战绩与结算。
- **随机房间地图**：每种子生成成体系的房间/走廊/竖井/通风管，并按档位套用作者创作的室内蓝图；另有空建筑地图给作者搭内饰。
- **建筑与存档工具**：F5 控制面板、地图编辑、保存/加载/导出/导入、撤销、方块/液体/物品/建筑实体/蓝图保存。
- **自定义装备**：四把像素风步枪（AK101SKP、AS VAL、M4A1、M4CAR）、旧 DLC 服饰、黑背包、全身内衬、原版耳塞；每把枪有独立嵌入枪声，动态通过 Together 语音管线同步。
- **其他**：枪口被掩体阻挡时拒绝穿墙射击（提示仅私聊）、营养维持、物品修补、初始物资、出生指导、开局队歌（Normal / 增援推进 / 控制）等。

## 已知说明
- 不安装本插件的原版 Together 客机可参加基础玩法；F5 控制界面、客户端战报、客机本地特殊枪声等附加 UI/音效仍需要本插件。
- 公开前最后一轮改动做了 Release 编译与静态检查，未做完整多轮实机回归；若遇到问题请带 BepInEx\LogOutput.log 反馈。
- **不要**把 BepInEx\plugins\CU_ServerPilot\saves 里的用户存档发布或提交。

## 安装
详见包内 INSTALL.txt。解压后应落在 BepInEx/plugins/CU_ServerPilot.dll 与 BepInEx/plugins/CU_ServerPilot/。

## 校验
- CU_ServerPilot.dll 大小：11249152 字节
- SHA256：C74009144B021F3D5D252B62D50BB6094A408511D4233951D10144BFB4657228
- License：MIT（见 LICENSE）
