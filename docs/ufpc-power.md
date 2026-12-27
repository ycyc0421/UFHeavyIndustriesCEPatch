# UFPC 农业发电机的可选灯层兼容

2026-12-27，RimWorld 1.7.5041 rev1065。full17 启用了 UFPC 和 SRALib，缺少家具包 UFLI。[兼容补丁](../mod/Patches/Compatibility/UFPC_Power.xml) 只把 `UFC_Power` 的一个灯层组件从 `UFLIFB.CompProperties_BuildingDrawExtraFourRot` 改为 `SRA.CompProperties_BuildingDrawExtraFourRot`。启用本机 1.7 家具包时保留原生组件。

## 故障与加载顺序

已有 full17 日志的基线和当时的补丁侧均在第 292 行记录了 `Exception loading def from file UFC_Power.xml`。调用栈从 `DirectXmlToObjectNew.ResolveTypeForNode` 指向 `ThingDef` 的组件列表。缺失的类会让整个定义解析失败。[历史基线](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0004/baseline.log) · [历史补丁侧](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0004/patched.log)

按本机工坊 `294100/<工坊号>/About/About.xml`、[本包元数据](../mod/About/About.xml) 和 [full17 清单](../qa/matrix.py) 核对。位置从 1 起算。

| full17 位置 | 工坊号 | packageId | 相关依赖与顺序 |
| --- | --- | --- | --- |
| 8 | 3565275325 | `DiZhuan.SRALib` | 依赖 Harmony 和 Biotech，提供回退组件 |
| 9 | 2890901044 | `CETeam.CombatExtended` | 本包已有前置 |
| 10 | 3555662938 | `KindSeal.LOL` | 联合重工，依赖并排在 SRALib 之后 |
| 11 | 3698316804 | `Kindseal.UFPC` | 依赖并排在联合重工之后 |
| 17 | 本地 | `rimdev.ufhi.ce17` | 已排在 SRALib、CE、联合重工和 UFPC 之后 |
| 可选 | 3651799915 | `KindSeal.UFLI` | 依赖 Harmony，提供原生组件 |

1.7 的 `Verse.LoadedModManager` 先合并所有启用包的 Def XML，再按包顺序应用补丁，最后解析 Def。本包的 `loadAfter` 已包含 `Kindseal.UFPC`，启用 UFPC 时本包排在其后。UFPC 和 UFLI 均为可选包。本包对 UFLI 没有相对顺序要求。[整合配置检查](../tools/package_profiles.py) 会核对包 ID、硬依赖及加载顺序。

## 触发条件

1. `ModContentPack.LoadPatches` 经 `DirectXmlToObject.ListFromXml` 读取 `PatchOperationSequence.operations`。列表项的 `MayRequire="kindseal.ufpc,dizhuan.sralib"` 由 `AllModsActiveNoSuffix` 核对两个启用包 ID。缺任一包时序列为空，返回成功。
2. 外层 `PatchOperationConditional` 精确匹配 `ThingDef[defName="UFC_Power"]/comps/li` 上的旧全名。缺发电机、组件已删、上游已改类或重复应用时均跳过。
3. 内层条件在合并 XML 中查找 `UFLI_Stonegambel` 或 `UFLI_HiTechResearchBench`。两者分别来自 UFLI 的 `1.7/Defs/Buildings/UFLI_Power.xml:72` 和 `UFLI_Production.xml:305`，均随 1.7 主目录加载并使用原生类。任一存在即保留原生。两者都缺时才执行 `PatchOperationAttributeSet`，原位更新旧节点的 `Class`。

原版 `PatchOperationFindMod` 按启用模组的显示名精确匹配。这里用两个独立文件的常驻定义识别家具包，也兼容仓库的 XPath 组合检查器。XML 无法直接探测 CLR 类型。若其他补丁移除两个标记、其他包提供同名标记、DLL 加载失败，或未来上游直接提供同全名类型但沿用旧 XML，需重新核对条件。缺 SRALib 时此补丁跳过，UFHI 与本包自身仍要求 SRALib，单独缺两种组件提供者的 UFPC 仍会缺类。

## 字段和绘制实证

工坊 UFPC 的 `1.7/Defs/ThingDefs_Buildings/UFC_Power.xml:75–82` 使用 `graphicDataExtra`。四个子字段是 `graphicClass=Graphic_Single`、`shaderType=TransparentPostLight`、`texPath=Things/Building/UFC_Power_light`、`drawSize=(2.4,2.4)`。灯层和本体 PNG 均在 UFPC 的 `Textures/Things/Building/` 下。原版 Core 的 `Defs/Misc/ShaderTypeDefs/ShaderTypes.xml:87` 定义了该着色器。联合重工 `KT_Power.xml:76,162` 的两台发电机和 UFPC 自身 `UFC_Shield.xml:59` 已采用同结构的 SRA 组件。

用 `ilspycmd --disable-updatecheck -r game -t <全类名> <DLL>` 静态反编译工坊 `1.7/Assemblies/` 下的发行程序集，以 `game/Assembly-CSharp.dll` 核对原版类型。SHA-256 前 16 位分别为 `UFC_Power.xml` 的 `adbd33941ab3ce3c`、`SRALib.dll` 的 `3dcefd59598971b3`、`UFLIFB.dll` 的 `f1fabcb5ca49760e`。

- 两个命名空间的 `CompProperties_BuildingDrawExtraFourRot` 都有公开字段 `Verse.GraphicData graphicDataExtra`，构造函数把 `compClass` 指向各自的 `CompBuildingDrawExtraFourRot`。SRA 还调用 `ResolveReferencesSpecial()`，并将 `None` 或 `MapMeshOnly` 补为 `MapMeshAndRealTime`。发电机本身已指定后者。
- 两个 `PostDraw` 都按父物体方向取 `MeshAt`、`MatAt` 和 `DrawOffsetForRot`，在 `DrawPos + (0,1,0) + 方向偏移` 以 0° 绘制到第 0 层。原版 `CompProperties_DrawAdditionalGraphics` 使用 `graphics` 列表，绘制入口是 `Graphic.Draw`，无法直接接收这个字段。
- **关机时灯层可能仍显示。** 原版 `CompPowerPlant` 继承 `CompPowerTrader`。UFLI 找到电力组件时要求 `PowerOn`，SRA 的 `ShouldDrawExtra / RequiresPower` 只对 `PowerConsumption > 0` 的用电设备检查它。此机的 `basePowerConsumption=-250000`，因此两者在开机时绘制一致，关机时 SRA 仍可画贴图。`PowerOutput` 归零和 `PowerOn=false` 是不同条件。实际照明另由 `CompProperties_Glower` 管理。

## 离线验证

按 full17 加可选 UFLI 的加载目录扫描 2,531 份 Def XML 和 37 个模组 DLL。full17 中旧类引用只有 `UFC_Power` 一处，UFPC 的 `UFPC.dll` 与 `ClMapRuntime.dll` 均未定义该类。加入家具后由 `UFLIFB.dll` 提供。SRA 同名组件来自 `SRALib.dll`。

### 整合脚本复核

`python3 -B tools/check_package_xml.py --profile both --with-ufli` 通过。每个配置分别切换 Odyssey、MoeLotl 和 CE `genericAmmo`，共 3 × 8 = 24 个 XML 分支。`--with-ufli` 在常规 `full17` 之外再加载工坊家具包的真实 1.7 定义。

| 配置 | 包数 | 灯层检查结果 |
| --- | --- | --- |
| `core11` | 11 | `absent`，跳过 UFPC 操作，未引入发电机 |
| `full17` | 17 | `SRA`，仅替换灯层的 `Class` |
| `full17+UFLI` | 18 | `native`，保留原生 `UFLIFB` 组件 |

[XML 检查器](../tools/check_package_xml.py) 的 `enabled()` 按当前配置的包 ID 过滤顶层 Def 和 `PatchOperationSequence` 列表项。`MayRequire` 要求全部启用，`MayRequireAnyOf` 要求至少启用一个。脚本另核对本补丁的唯一 `MayRequire` 列表项恰好要求 `kindseal.ufpc` 和 `dizhuan.sralib`。

两个含 UFPC 的配置都执行 `check_power()`。它逐一核对两个家具标记与 UFLI 启用状态是否一致，将完整的 `UFC_Power` 与预期定义序列化比对，再单独重应用本补丁并重复比对。发电机的 6 个组件及次序、灯层数据、发电量、开关、反粒子弹头燃料、照明与爆炸参数均保留。[整包检查入口](../tools/integrate.py) 在 `--profile both --with-ufli` 下还会核对 `SRALib.dll` 和 `UFLIFB.dll` 中的两个组件类名。

### 补充边界用例

此前用 `xmllint --nonet` 检查语法和实际 XPath 命中数。用已安装 Def 在内存中按列表项过滤规则和仓库 `Composition` 模拟补丁，每例应用两遍，逐节点序列化比对，并放入另一个同类灯层的不同名建筑作为对照。15 例通过。

| 输入 | 首次写入 | 再次写入 |
| --- | --- | --- |
| UFPC、UFLI、SRALib 启用与缺席的 8 种组合 | 仅 UFPC + SRALib 且缺 UFLI 时改 1 个属性 | 0 |
| 两个家具标记各单独保留，2 例 | 0 | 0 |
| 已改 SRA、已改其他类、已移除灯层、缺发电机、其他包同名定义，5 例 | 0 | 0 |

独立的武器目录检查 `python3 -B qa/weapons/catalog.py --check` 仍报 `stale catalog.json`。本页验证范围为离线 XML 合成、程序集静态分析和历史日志，实际加载、画面与存档行为未实测。
