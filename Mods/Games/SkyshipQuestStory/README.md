# 飞空艇探险物语适配

Steam AppID：`4424950`。工具箱版本为 **v1.1 Beta 3（1.1.3）**，模组按发布日期和 SHA256 管理。

## 兼容范围

目标为 Build 23540688，x86 IL2CPP、Unity 2022.3.62f2。`app.info` 日文半角标题经规范化后为 `飛空艇クエスト島`。安装及加载均校验 `definition.json` 中的游戏代码和元数据指纹，使用固定 BepInEx 6.0.0-be.788 x86 组件与本构建的互操作程序集。

程序集 `KairoMods.SkyshipQuestStory`、插件 GUID `snowcup.kairomods.skyshipqueststory`、安装路径 `BepInEx/plugins/KairoMods.SkyshipQuestStory/KairoMods.SkyshipQuestStory.dll` 保持稳定，可通过工具箱从早期探针更新。

## 功能与边界

共 4 项独立开关，无保存配置时全部关闭、倍率为 1。支持 0／1／50 倍：0 倍返还实际减少量；1／50 倍使本次操作净增加实际减少量的 1／50 倍。正常获得不放大，余额不足时仍需满足游戏操作条件。计算目标数量时以游戏上限封顶，超过上限的增量不写入；接近上限时实际净增加量可能小于所选倍率。

| 分类 | 控制范围 |
| --- | --- |
| 金钱 | `game.Player.Point` 的金钱分支；原函数不使用资源库存上限，按非负 Int64 范围防溢出 |
| 资源 | 食物、燃油、材料、奖牌；从 `TYPE_*` 读取 ID，使用各自 `valueMax_` 上限 |
| 设施库存 | 船内 `ShipInChipModel`、岛内 `WharfChipModel` |
| 道具库存 | 道具 `ItemData`、装备 `EquipData`、能力 `AbilityData`、小型艇 `SkyVehicleData`、部件 `SkyVehicleEquipData`、双六道具 `SugorokuItem` |

库存按原生运行时类型识别，覆盖这些类型的所有 ID，不仅限于探针见过的物品。道具的强化食品、战斗或其他用途无需按名称逐个硬编码。未知类型不修改；没有可靠上限的开罗点数、俘虏数量、战斗 HP／SP、行动体力和船员劳动量等不纳入上述功能。

库存减少包含使用、装备、放置、出售等行为，**装备或能力装上后离开库存也会返还**；卸下、回收和购买获得属于正常收入。因此返还功能可能使装备、放置再回收后的库存增加，这是库存控制的含义，不是总持有数量锁定。各类库存使用自身虚拟 `MaxNum`，保留分类上限。合并后同一分类的开关和倍率统一生效；旧配置中已移除的功能 ID 会忽略，新分类默认关闭，请在新工具箱核对并重新保存配置。

操作在 Unity 主线程执行，等待原生 `main.AppData.apdat_` 就绪后安装钩子，不强制初始化游戏单例。按原生对象地址和资源类别合并嵌套调用，原调用抛错时不返还且保留异常。初始化、新游戏和存档读写范围内不结算；加载保护结束后，首次真实消费即可结算，绝对赋值按前后实际减少量识别消费。非主线程调用跳过，绕过已接入入口的直接写入不保证覆盖。

工具箱设置即时生效；点击“保存”后写入 `BepInEx/config/KairoMods.4424950.json`，下次启动由模组独立加载。关闭开关不回滚此前已增加或保存的数值。无游戏内热键。

## 资料与日志

参考：[道具表](https://wikiwiki.jp/kairoparknew/airship/07)、[装备表](https://wikiwiki.jp/kairoparknew/airship/05)、[设施表](https://wikiwiki.jp/kairoparknew/airship/06)、[攻略说明](https://wikiwiki.jp/kairoparknew/airship/01)。道具、装备和设施分类参考上述资料；同类库存按游戏类型处理，不逐个硬编码物品名称或 ID。

由用户手动更新后启动游戏。工具箱显示本地化的“模组已就绪”提示；资源最终结果使用 `ResourceResult` 并按当前语言翻译。常规开关确认、触顶及周期计数不再输出，已知运行组件启动消息不在工具箱显示；警告、错误和未知诊断保留，磁盘日志不由界面过滤删除。日志队列上限 500、每帧最多 20 条。

## 构建与更新

```powershell
.\Scripts\BuildGameMod.ps1 -GameFolder SkyshipQuestStory -GameDirectory <游戏目录> -RuntimeDirectory <已校验的x86运行组件目录>
```

`TestSkyshipSignatures.ps1` 核对 `Source/control.json` 中的修改入口、读写方法、上限及资源类型访问器，构建后核对 DLL 内嵌计划。构建只更新仓库载荷及哈希，再按[构建规范](../../../Docs/Release.md)生成同版本 EXE／ZIP。

**每次模组更新均由用户在新工具箱中手动点击“安装／更新”应用**，Agent 不直接部署或操作游戏。构建覆盖及缓存清理按[构建规范](../../../Docs/Release.md)执行。其他共用要求见[模组开发规范](../../../Docs/ModDevelopment.md)。
