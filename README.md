# 联合重工 × Combat Extended · RimWorld 1.7

**RimWorld 1.7 公开测试版 0.1.0** · 包 ID `rimdev.ufhi.ce17` · 五个模块随一个模组加载。游戏内名称仍为「联合重工 × CE · 1.7 开发版」。本版包含联合重工本体及两款可选拓展的针对性修复。

## 当前版实测与限制

2026-12-27，在 RimWorld 1.7.5041 rev1065 上用 `core11` 和 `full17` 做了专项复测。整包 SHA-256 为 `053e343197b5d38cb7f111dfcdae41a162340fd5eb645440e7c77fd415a613d1`。主探针去重后共 204 对基线与补丁用例，覆盖 63 个 Def。补丁侧 **170 通过、0 失败、34 阻塞**。阻塞项证据不足，涉及部分近战 EMP、践踏、多段爆炸和靶伤归属等。前轮 441 项全量测试使用另一版本，本版只复测了其中 135 个 `full17 basic` 用例，另 306 个未重跑。

独立诊断直接调用快子塔的真实附火方法，离图目标引发的空地图调用从 1 次降至 0 次，在图目标仍能附火。自然射击未复现该异常，地面起火也缺少实测证据。203 mm 肩炮保留原生每次指令发射 1 发的节奏，尽管 XML 配置为 2 发。实测四次指令耗弹 4→0，空仓拒射和重装通过。完整报告与日志仅保留在本地。

## 覆盖范围

| 内容 | 本包处理的范围 |
| --- | --- |
| 联合重工本体 UFHI | 指定手持武器、机体武器和炮塔的 CE 供弹或穿甲，装备与机械体防护、近战工具、区域盾和返射。部分武器继续使用原生供电或充能。 |
| 派系拓展 UFPC（可选） | 近战工具与范围攻击、AT 力场、农业发电机灯层兼容。缺少 UFLI 家具包时灯层使用 SRALib 组件，关机后仍可能显示。 |
| 龙骑兵拓展 MobileDragoon（可选） | 25 mm 机炮与能量剑的近战工具、PE2 核心近战组件、203 mm 肩炮的原生弹体继承。 |

接入 CE 供弹的武器共用 **CE 现有实物弹药和图标**，弹仓记录余量。四把激光枪共用 `Ammo_LaserChargePack`，发射时各用自己的 UFHI 原生弹体与光束效果。原生发射路径保留原有散布、特效和指定穿盾行为，部分武器没有 CE 射击模式或压制。两款拓展仅覆盖表中项目，其他武器的供弹、平衡和全场景兼容仍待验证。

## 安装和顺序

1. 从 `ycyc0421/UFHeavyIndustriesCEPatch` 的源码包解压后，**只把 [mod/](mod/) 整个文件夹复制到游戏本地 `Mods/`**。若将文件夹改名为 `UFHeavyIndustriesCEPatch`，应能找到 `Mods/UFHeavyIndustriesCEPatch/About/About.xml`。与 `About/` 并列的还有 `Assemblies/`、`Defs/` 和 `Patches/`。
2. **先停用旧版联合重工 CE 补丁。** 旧包 ID 与本包不同，游戏可能同时加载两份。启用「联合重工 × CE · 1.7 开发版」一次即可。[模组元数据](mod/About/About.xml)
3. 按下列顺序排列。联合重工和 SRALib 要求 Biotech。其余 DLC 按已启用项排列，历史实测同时启用了五个 DLC。

| 顺序 | 模组 |
| --- | --- |
| 1 | Harmony → Core → Royalty → Ideology → **Biotech** → Anomaly → Odyssey |
| 2 | SRALib（`DiZhuan.SRALib`）→ Combat Extended（`CETeam.CombatExtended`）→ 联合重工（`KindSeal.LOL`） |
| 3 | 如使用派系拓展，在此加载 UFPC |
| 4 | 如使用龙骑兵，按完整验证环境排列 Fortified Features Framework → Exosuit Framework → The Dead Man's Switch → The Dead Man's Switch - MobileDragoon → 联合重工龙骑兵拓展 |
| 5 | **联合重工 × CE · 1.7 开发版** |

`core11` 使用第 1、2、5 行和全部五个 DLC，`full17` 再加第 3、4 行。UFLI 家具包另行可选。测试探针仅供独立 QA 使用。

模块说明见下方 NativeArms 章节及 [Arms](docs/arms.md)、[Gear](docs/gear.md)、[Shields](docs/shields.md)、[Turrets](docs/turrets.md)。[覆盖清单](docs/coverage.md) 记录离线分析，[历史基线](docs/git-baseline.md) 留存旧包摘要。

## 整包构建与离线核验

从工程根目录执行。需要 Linux、Bash、Python 3.10+、.NET SDK 10、`xmllint` 和 `ilspycmd`。游戏程序集来自 `game/`，CE 和联合重工来自文末快照。Harmony 和 SRALib 1.7 默认取自 `~/.local/share/Steam/steamapps/workshop/content/294100/` 下的 2009463077 和 3565275325。Gear 默认编译器为 `/usr/share/dotnet/sdk/10.0.116/Roslyn/bincore/csc.dll`，可通过 `GEAR_CSC` 指定。

统一构建前先等各模块停止写入，确认源码、模块自带 XML 和引用快照属于同一轮修订。`core11` 使用本体依赖，`full17` 另需上表第 3、4 行的工坊包，依次为 `3698316804`、`3498575851`、`3352894993`、`3819799478`、`3377130226`、`3569644276`。`--with-ufli` 额外要求 `3651799915`。验证器从 QA 源码读取包序声明，从安装目录读取元数据和 Def。游戏、本地依赖、QA 运行记录及含本机绝对路径的清单由开发者在本地准备。

```sh
python3 -B tools/integrate.py plan --full-mod
tools/build.sh --all
python3 -B tools/integrate.py check --full-mod
python3 -B tools/integrate.py manifest --full-mod
```

- `plan` 核对工具、依赖、模块和 QA 入口路径，打印构建命令。`plan`、`build`、`check` 及独立 XML 检查默认使用 `--profile both`，分别核对 `core11` 和 `full17`。本体环境可显式指定 `--profile core11`。缺少所选组合的依赖时检查失败。
- `tools/build.sh --all` 等价于 `python3 -B tools/integrate.py build --full-mod`。入口持有工程目录互斥锁，按下表顺序串行构建五份独立 DLL，最后执行整包静态检查。遇错即停，保留此前成功模块的产物。单独构建需与整包构建错开。省略 `--all` 只构建 NativeArms。
- `check` 复核现有产物的包结构、DLL 类型、Harmony 回调、NativeArms 和 Arms 生成结果、跨模块 XML 写入位置、供弹关系和肩炮发射链。Arms 生成 XML 由模块维护。源码与 DLL 的逐方法一致性需通过统一重编确保。
- `manifest` 只枚举 `mod/`，向标准输出打印挂载计划、逐文件 SHA-256 和整包指纹。遇到符号链接、缺件或清单外文件会失败。通过构建与检查后再将输出保存到本地 `integration-manifest.json`，交由 QA 固定对应版本。公开分发只需 `mod/`。

只装本体依赖时，可用下列命令检查 XML 和构建五个模块。

```sh
python3 -B tools/check_package_xml.py --profile core11
tools/build.sh --all --profile core11
```

备齐拓展与 UFLI 后，可单独验证拓展 XML，或对现有产物完成三组环境的离线检查。

```sh
python3 -B tools/check_package_xml.py --profile full17 --with-ufli
python3 -B tools/integrate.py check --full-mod --profile both --with-ufli
```

XML 检查切换 Odyssey、MoeLotl 条件和 CE `genericAmmo`，含 UFPC 时再切换 Anomaly，核对喷火器工具随依赖启用。上面的 `--profile both --with-ufli` 共检查 80 组。三种安装环境分别占 8、16、16 组，另有 40 组在内存中单开龙骑兵或单开 UFPC。UFPC 分别验证缺少 UFLI 时使用 SRALib 灯层和装有 UFLI 时保留原生灯层。这些数字只计指定上游定义和本包补丁的离线合成，游戏加载、Harmony 实际登记和战斗行为由独立 QA 核验。

| 模块 | 构建命令 | `mod/Assemblies/` | `mod/Defs/` | `mod/Patches/` |
| --- | --- | --- | --- | --- |
| NativeArms | `tools/build.sh` | `UFHICE.NativeArms.dll` | `UFHICE_NativeAmmo.xml` | `Laser.xml`、`UFHICE_NativeArms.xml` |
| Arms | `bash modules/Arms/build.sh` | `UFHI.Arms.dll` | `Arms/Ammo.xml` | `Arms/Projectiles.xml`、`Arms/Support.xml`、`Arms/Weapons.xml` |
| Gear | `bash modules/Gear/build.sh` | `UFHI.Gear.dll` | — | `Gear/Apparel.xml`、`Gear/AreaManeuvers.xml`、`Gear/Dragoon.xml`、`Gear/UFPC.xml`、`Gear/Mechanoids.xml`、`Gear/Melee.xml`、`Gear/WeaponTools.xml` |
| Shields | `dotnet build modules/Shields/UFHI.Shields.csproj -c Release -warnaserror` | `UFHI.Shields.dll` | — | `Shields/ATField.xml` |
| Turrets | `python3 -B modules/Turrets/build.py` | `UFHI.Turrets.dll` | `Turrets/AmmoSets.xml` | `Turrets/Feeds.xml`、`Turrets/Projectiles.xml` |

另含 [UFPC 发电机兼容补丁](mod/Patches/Compatibility/UFPC_Power.xml)。三个拓展专用 XML 文件均随整包分发，按启用内容生效。当前清单共 25 个文件，包括 5 个 DLL、3 个 Def XML、16 个 Patch XML 和 1 个 About XML。

## 历史实测版 `bba14b5ac6779e33`

2026-12-27（北京时间），RimWorld 1.7.5041 rev1065。独立 QA 在同一份冻结输入上完成纯加载、实物弹开启地图和实物弹关闭地图三组配对回归。该版本使用 `core11` 顺序，探针 `rimdev.ufhi.test` 排在最后。以下实测数字只适用于当时的产物。本次公开测试版的专项复测范围见[当前版实测与限制](#当前版实测与限制)。

当时整包构建与独立静态检查均通过。22 个文件包括 5 个 DLL、3 个 Def XML、13 个 Patch XML 和 `mod/About/About.xml`。对 Odyssey、MoeLotl、CE `genericAmmo` 各自开关做了 8 种 XML 组合检查，分别涉及 243–274 个 Def 和 46–47 个弹组。Arms 与 Gear 共写 33 个 Def，NativeArms 与 Gear 共写 13 个，检查范围内写入字段互斥。

### 历史 QA 实机回归

实机唯一入口为 [qa/run.py](qa/run.py)，每次运行需另行放行。`suite` 冻结依赖、整包、清单和探针源码，按 `load → map → map-off` 串行执行，每阶段先基线后补丁。两侧使用独立配置和存档目录。**本轮基线**加载 `core11` 中的前置依赖与探针，本包 DLL 和注册数均为 0。**补丁侧**在探针之前只读挂载完整 `mod/` 快照到 `/game/Mods/mod4`。2026-12-26 的旧对照只检查四枪原生路径，基线与当时开发版都没有四枪 CE 弹仓，历史记录单列于文末。[QA 说明](qa/README.md) · 冻结输入（整包 `snapshot.json`）

本轮 `patch_fingerprint` 为 `bba14b5ac6779e33498fabc40889ac459ef10574e1beb6751e4afe38288c1a46`。当时的 22 项与 QA 留存清单逐文件一致。完整报告和日志保存在开发机本地 `qa/runs/`，整包目录为 `20261226T180230Z-suite-6lhaqr_1/`，区域盾专项目录为 `20261226T182046Z-map-o00e5b0q/`。各目录的 `review.md` 记录测试范围和限制。下文使用相对这些目录的文件名。

复核新包时，将下列示例的 `<run>` 换成同一指纹的本地配对报告目录。该命令离线比对包序、文件摘要和完成状态，并执行整包静态检查。旧版 22 项摘要无法用于当前清单。

```sh
python3 -B tools/integrate.py check --full-mod --qa-summary 'qa/runs/<run>/summary.json'
```

### 加载与日志

- 最终六次加载均完成并清理。三个补丁侧各加载五份 DLL，SHA-256 和 MVID 与冻结产物相符。每个补丁侧记录本包 99 条 Harmony 注册，指定的 21 个挂接点各登记一次。加载摘要（整包 `load/summary.json`）
- 最终六次各有 1210 条既有 ERROR（936 条 AsyncGPUReadback、166 条 bodyGraphicData、108 条 graphicData），FATAL 为 0。按错误首行和次数比较，三组均无新增 ERROR 或异常。WARN 分别为 7→7、23→7、9→8。关弹药补丁图有一条新增的 `ScatterRuinsSimple` 找格警告，发生在随机建图阶段。
- 首次运行在未挂本包的开弹药基线图中断，无图形环境下 CE 破片与植被碰撞时读取纹理失败。QA 调整试验区和破片采集后从加载阶段完整复跑，两次输入快照仅 `qa/DomeProbe.cs` 有变化。破片实发记录截至首次 Tick。首次中断与复跑（整包 `review.md`）

### 地图实测范围

每种实物弹设置下，基线和补丁各生成一张独立新图。四张图各完成 19 组检查（含两组观察器），原工具地图完成标记各一次。下表为补丁侧受控样本，涉及基线时单独标明。实物弹开（整包 `map/summary.json`） · 实物弹关（整包 `map-off/summary.json`）

| 对象 | 本轮观察 |
| --- | --- |
| NativeArms 四枪 | 定向命中、落空和装备主 Verb 连发，检查原光束与 Effecter 调用、射程边界、七档单层护甲计算。补丁侧核对逐发扣数、两发余弹截断、空仓拒射。实物弹开时无备弹拒装，给足后换满，关时免实物换满。 |
| 电浆与磁轨 | 6 种便携武器首发、8 种定向弹体。观察到分裂弹 8 枚、重电浆榴弹子弹 3 枚、光晕 1 次。用 BCG-4 实发爆炸记录对新靶调用伤害 worker，4 次选部位、4 次 CE 护甲、0 次原版护甲，受控偏转钝穿 160。 |
| Arms | `KT_101Rifle` 空仓尝试开火，战术管理器与 `CompReload` 各一次，零发，弹仓 0→8。PA-22 第二 Verb 发射 `Proj_plasmabullet`，`Launch` 和 `UsedOnce` 各一次，充能 8→7，基线仅查类型与初始充能。追迹者二模式重复应用伤害 ×2、穿透 ×0.5 后恢复原值。 |
| Gear 与机械体 | 链锯单体与黄弧切换、近战判定、混合武器余弹、重盾锐甲 60 和钝甲 110 过层及磨损。三种主战机体落图，两项技能的定义与授予检查共 24/24。 |
| Turrets | 检查 5 种炮塔实例。`KTMACHINEGUN` 通电后首射 1 发，扣弹 1，余量 2→1，置空拒射。EMP 迫击炮仓容 15，关闭实物弹时仍为 `UseAmmo=True`，仅检查配置。 |
| Shields 与近防 | 受控 81 mm 高度引信弹在 AT 和分体盾顶各吸收一次，分别扣 1238，零爆炸、零破片。分体盾内地面 HE 开启防爆时只扣主爆 156。敌方 HE 经本方分体盾返射一次后，风灵解锁，武装背包在途拦截弹失锁销毁，补射和误拦均为 0。 |

**四投影分体盾**开启反射时，5.56 FMJ 扣 14，81 mm HE 扣 1000。上游运行时将倍率下限设为 1。[Shields 文档](docs/shields.md) 中按 XML 的 0.2 推算的 2.8 和 200 仅为旧估算。实测明细（整包 `review.md`）

### 过载子弹与护盾

**步行机区域盾**（`KT_Main_battlewalker`）的地面拦截半径为 6 格。专项开启了实物弹。基线与补丁各追踪 48 枚母弹生成的 `KT_Bullet_shield_overloader`。每侧各有 9 枚在盾激活时从盾外穿入盾内（飞行段起点距盾心 > 6 格，终点 < 6 格），两侧均 **9/9 被拦截并触发过载**。每次扣盾 640（6400→5760），盾组件写入 **900 tick** 的 EMP 停机计时，机体眩晕计时仍为 0。两侧合计另有 7 枚在盾已停机时穿界，均未重复扣能。步行机区域盾与过载弹专项报告（专项 `review.md`）

P-35 和 PLAS-6 通过原生 Verb **直接瞄准机体**时，每侧两枚母弹都被拦截，派生的 4 枚子弹均未穿界，未触发过载。改瞄盾缘外的钢墙时，基线 3/12、补丁 4/12 枚子弹触发。另行直接发射过载子弹瞄准机体，两侧各穿界触发一次。这些样本只验证触发条件，不能据此推算常规战斗触发率。逐弹记录（专项 `flights.csv`）

此前整包回归在两种实物弹设置下各跑基线和补丁，四次从 10 格外直射**个人盾带**，盾能均为 1.65→1.65。四图共 36 枚过载子弹（含 4 枚直发弹）均未发起爆炸或同步调用 `TakeDamage`。直接对另一条盾带施加 640 EMP 的正控为 1.65→0。步行机专项同场复验，过载子弹直射个人盾带仍未观察到额外作用。母弹自身的 EMP 50 单独计数。个人盾带记录（整包 `review.md`）

### 已知限制与待验项

- 本轮使用无图形独立新图。手动推进预热、Verb 和装填驱动，步数仅记录受控过程。自然 AI 选敌、空仓切副武器、拾弹、自然换弹耗时、长期交战、性能、画面与音效仍待实测。`KT_101Rifle` 的战术调用计数只适用于该样本。
- 单层护甲、伤害 worker、直接调用护盾组件和预置弹道末段各有独立取证范围。多层装备最终伤情、破片末端、跨盾多次返射与落点、叠盾仍需另验。
- 步行机过载专项逐弹手动推进，仅记录拦截时写入的停机计时。完整恢复周期、延迟伤害与群体停机、关闭实物弹时的步行机盾效及其他区域盾仍待验证。
- 其余待验项包括全炮塔连发补给与断电暖机、迫击炮实射、其余口径和近战扇区、技能释放、其他倍率及设置持久化、存读档、旧档迁移与玩家配置。[QA 矩阵](qa/MATRIX.md) · 报告中的验证上限（整包 `review.md`）

## NativeArms 单模块

```sh
tools/build.sh
python3 -B tools/check_lasers.py --il
tools/build.sh --probe
```

- 正式构建显式编译 `Source/NativeArms/` 下的 `NativeArms.cs`、`Penetration.cs`、`Impacts.cs`。Roslyn 开启确定性编译和警告即错误。生成和检查在工程内临时目录完成，成功后仅替换下列三个产物。参数源在 `tools/native_arms.py`。
- 集成时使用 `mod/Assemblies/UFHICE.NativeArms.dll`、`mod/Defs/UFHICE_NativeAmmo.xml`、`mod/Patches/UFHICE_NativeArms.xml`。沿用共用的 `mod/About/About.xml` 以及原有四条只读断言 `mod/Patches/Laser.xml`。三个产物需要同版配套。
- `--probe` 仅编译 `tools/Probe.cs`、`tools/MapProbe.cs` 和 `tools/FamilyProbe.cs`，默认退出时清除临时 DLL。正式包不依赖探针。独立 QA 在每个配对阶段为基线和整包使用同一份探针。
- 离线检查核对了 SRALib、Assembly-CSharp、CombatExtended、KT_Weapon_Adjustment、ElectromagneticCannon 五个 SHA-256，以及 Workshop 中 `DiZhuan.SRALib` 和 `brrainz.harmony` 的 1.7 支持、包 ID、依赖与加载顺序。内存应用本模块的 97 条 XPath，每条唯一命中。覆盖 19 个武器 Def、18 个独立主弹、10 个 CE 弹组、8 个电浆物理阶段和两个分裂子弹，逐项比较分裂、EMP、偏移、制导、扫掠与炮塔供给。
- `--il` 使用 `ilspycmd` 离线核对 SRALib、ECT 的方法和发射参数，以及产物中的 CE 调用点。当前 SRA 部位方法只有一处原版护甲调用，NativeArms 编译产物中有一处直接调用 CE 护甲，未发现直接调用发射、爆炸或 TakeDamage。静态调用点计数无法证明运行次数。五模块历史加载与地图证据见上文实测版记录。

## 首批四把激光

采用 [激光数值草案](docs/laser-balance-v1.md)。下表为普通品质、联合重工默认倍率的基础配置。预热、冷却、精度、质量和连射间隔沿用原定义。每发使用一单位 `Ammo_LaserChargePack`。

| 武器 | 伤害 / 锐穿 / 钝穿 | 射程 | 容量 / 换弹秒 / Bulk | 质量 kg | 预热 / 冷却秒 | 发数 / 间隔 tick |
| --- | --- | ---: | --- | ---: | --- | --- |
| P-3 · KT_Pistol | 14 / 60 / 14 | 26 | 60 / 3 / 2 | 1 | 0.2 / 1 | 3 / 3 |
| SMG-99 · KT_SMG | 10 / 60 / 14 | 32 | 90 / 3.5 / 3 | 2 | 0.4 / 0.6 | 5 / 3 |
| 09P · KT_HSMG | 19 / 75 / 20 | 34 | 75 / 4 / 4 | 3 | 0.6 / 0.7 | 3 / 3 |
| AR-210 · KT_AR | 21 / 90 / 18 | 55 | 90 / 4 / 6 | 5 | 0.8 / 1 | 3 / 3 |

四枪沿用 `Verb_Shoot` 和 `SRA.Projectile_BeamWithEffect`。游戏的 `RimWorld.Beam.Launch` 生成光束并立即进入 `Projectile.ImpactSomething`。SRALib 的 `Impact` 先调用 `Bullet.Impact` 处理命中，再按 `Props.impactEffecter` 在落点触发效果，落空也保留该步骤。起点偏移为 0.5。09P 使用 `KT_Beamflashlight_heavy` 和 `KT_Laserhit_large`，其余使用 `KT_Beamflashlight` 和 `KT_Laserhit`。

`KT_Beamflashlight` 保留 Sharp、BeamWound、多层伤害及 `ignoreShields=true`。历史版 `bba14b5ac6779e33` 的两张补丁图均记录四枪穿过 `BulletShieldPsychic` 伤到钢墙，CE 5.56 FMJ 对照各被拦截一次、墙损 0。`Apparel_ShieldBelt` 的普通弹正控将能量从 1.65 降至 1.617，随后光束命中佩戴者，能量仍为 1.617。适用范围限于这些具体盾型。射线选点、落空、遮挡和光束效果均由原生路径负责，未接入 CE 射击模式、压制或 CE 弹道重算。

## 电浆和磁轨

保留原作伤害、射程、速度、预热、连发、偏移、持续射击、弹体类、爆炸和子弹结构。**本工程的暂定平衡值**包括这两族的弹种、容量、装填、Bulk 及钝穿。锐穿按原有效穿甲 ×100 取值，多爆优先取 KTBLUEBomb 阶段的原值。CE 将 Bomb 归为 Blunt，原穿甲 10 的重穿甲弹使用钝穿 1000。数值仍待地图标定。表内 CE 弹种省略 `Ammo_` 前缀。

| 武器或炮塔 | 主伤 / 锐穿 / 钝穿 | 供给 | 容量 / 换弹秒 / Bulk | 原生机制 |
| --- | --- | --- | --- | --- |
| P-35 · KT_Plasma_Pistol | 60 / 100 / 60 | PlasmaCellPistol | 12 / 3 / 4 | 主爆、EMP、2 枚过载弹 |
| PLAS-6 · KT_Plasmagun | 40 / 140 / 40 | PlasmaCellRifle | 24 / 4 / 8 | 每发主爆、EMP、2 枚过载弹 |
| 分裂炮 · KT_Splitter_Gun | 120 / 150 / 120 | PlasmaCellHeavy | 4 / 5 / 12 | 8 枚分裂弹，各自 80 伤、120 锐穿及 EMP |
| 重型电浆 · KT_HPLASMA | 22 / 85 / 24 | PlasmaCellRifle | 90 / 5 / 16 | SRA 持续射击、命中光环 |
| 榴弹形态 · KT_HPLASMA_Grenade | 80 / 120 / 80 | PlasmaCellHeavy | 6 / 5 / 16 | 3 枚子弹，各自 50 伤、80 锐穿及 EMP |
| 巨镰重磁轨 · KT_SealRailgun | 300 / 0 / 1000 | 8mmRailgun_Sabot | 6 / 5 / 18 | ECT 扫掠、击退、换形 |
| 达因斯尼夫 · KT_Analnail | 1200 / 0 / 1000 | 原一次性武器 | — / — / 24 | Verb_ShootOneUse，与电磁炮共用弹体 |
| BCG-3 · KT_BIO_CATGIRL_Grenadelauncher | 90 / 120 / 90 | 原机体 | — / — / 12 | 电浆双阶段、拖尾 |
| BCG-4 · KT_BIO_CATGIRL_Railgun | 160 / 200 / 160 | 原机体 | — / — / 14 | ECT 制导 |
| 40 mm · Gun_KTPLASMAAC | 30 / 95 / 32 | 原供电 | — | 持续射击、偏移、命中光环 |
| 180 mm · Gun_KTPLASMACANNON | 160 / 100 / 160 | 原供电 | — | 偏移、拖尾、双阶段、4 枚过载弹 |
| 80 mm · Gun_KTRAILAUTOGUN | 65 / 150 / 260 | Steel | — | SRA 穿透及分段爆炸 |
| 120 mm · Gun_KTRAILGUN | 300 / 200 / 400 | Steel | — | ECT 制导 |
| 480 mm · Gun_KTMEGARAILCANNON | 800 / 0 / 1000 | ComponentSpacer | — | ECT 扫掠、击退 |
| 三联装电磁炮 · Gun_ElectromagneticCannon | 1200 / 0 / 1000 | ComponentSpacer | — | ECT 转速、三连发、扫掠、击退 |

- 炮塔继续使用原建筑、内置枪、供电与燃料链。机械体内置武器保留原供给。巨镰仅适配重磁轨形态。近战、巨镰机枪、装甲内置肩炮、101% 命中率步枪和其他武器不在本模块范围内。
- SRALib 按 `MultiExplosiveExtension.multiexplosions` 触发阶段，另由 `bulletLaunches` 发射子弹。两种子弹在原 `projectile` 上添加 CE 锐穿和钝穿，物理爆炸用 KTBLUEBomb 阶段穿甲。分裂炮与质子鱼雷各发射 8 枚同一子弹，初始锐穿为 1.2 × 100 = 120 mm，钝穿暂取 80 MPa。重型电浆榴弹的 3 枚子弹为 80 mm / 50 MPa。子弹的 EMP 弹体参数、EMP 阶段、敌我过滤和 CE 电烧伤沿用原流程。
- 80 mm 的爆伤与穿甲回退到原弹体取值。120 mm 和 BCG-4 的引导角字段为 45°。巨镰、480 mm、三联装电磁炮的重穿甲扩展均为 10°，每目标最大命中数依次为 3、2、3，击退距离为 7、6、15。以 DLL 和 XML 实际字段为准。扫掠与终爆分别计数。

## 适配机制和边界

以下说明 NativeArms 源码和配置中的处理路径。各项实测范围见地图记录。

1. 在原弹体的 `projectile` 上扩展 CE 数据。十把可重装手持武器使用独立 AmmoSet，各自将现有 CE 弹药映射到原弹体。CE 的 UsedAmmoCallbacks 负责补充登记非交易武器所需的弹药。弹药开启时按库存换弹，关闭时仍用弹仓与 CE 装填任务，免实物消耗。代码为缺少弹种的单弹种枪补齐弹种身份，弹数取 CE 保存值。旧档迁移仍待验证。
2. 仅同时匹配本模块弹体、弹仓和装备主 Verb 的 Pawn 进入供弹逻辑。原生或 SRA 的 TryCastShot 前调用 TryPrepareShot，成功后调用一次 Notify_ShotFired。最后一发打空后，主武器仍在手且未处于战术、装填、拾弹或换装任务时，由 CE TryStartReload 处理装填或缺弹动作。SRA 换形销毁原武器前，经过 CE TryUnload 退回实物余弹。
3. 直接 Bullet 锐伤在 CE 偏转时按单一主 Verb 和伤害类型识别原弹。爆炸在 `DamageWorker.ExplosionDamageThing` 期间按受害者、发起者、武器、伤害类型与实际弹体匹配，嵌套结束后恢复上一层。CE 护甲计算临时使用该弹体，返回时恢复原武器归属，保留 CE 部分穿透产生的空来源钝伤。质子鱼雷的共享子弹由 Turrets 处理。动力甲 `Proj_plasmabullet` 归 Arms。CE 爆炸信息卡可能按伤害推导钝穿，实战核对以阶段和护甲记录为准。
4. BCG-4 的 ECT 终爆使用 `KTBomb_EMPTY_20P`。在 `SRA.DamageWorker_AddInjury_NoDamageFactor.ApplyDamageToPart` 内，只有匹配猫娘磁轨弹的护甲调用分支进入 CE，按 CE 的伤害类型、命中部位、余伤和吸收结果交回 SRA。原有分片、伤害因子、伤情和效果由 SRA 处理。每次符合条件的部位判定应进入 CE 一次。其他伤害保留原调用点供独立模块接入。
5. CE DangerTracker 按未被拦截的 Bullet 落点、ECT 每次扫掠命中和原生杀伤爆炸分别通知。普通爆炸与 SRA 独立实现的 StartExplosion 分别挂接。靠近地图边缘或半径超界时使用带边界检查的中心点通知。EMP、眩晕和无杀伤阶段跳过。危险通知只写 CE 的危险区域。
6. UFHI 的 `KT_Setting.SimpleClass+Ado.Doing` 调整武器基础数值。桥接层同步锐穿、钝穿及主子弹的 KTBLUEBomb 伤害、穿甲和半径，每次从初始值计算。冷却、预热由上游设置管理。

### 战术接敌与空仓（2026-12-27 离线复核）

十把供弹武器在 CE 注入的 `CheckReload` 返回后、原生预热前检查。NativeArms 的 `NativeShot` 和 `Magazine` 与 Arms 的 `NativeRound` 分开匹配。原检查拒绝时直接退出。普通接敌时将原目标及目的地交给 `TryStartCastChecks`，CE 已接手时停止本次发射。编译产物中该调用只有一处。

空仓时，普通 AI 只有在可装填、关闭实物耗弹或 CE 能找到可用副武器时才可选用此 Verb 进入检查。CE 允许有余弹或有备弹的副枪，跳过空仓且断供的副枪，也会检查可装备的近战武器。完全断供且无替代装备时，直接尝试开火保留 CE 的缺弹反馈与拾弹路径。机会攻击任务自行装填并在退出时恢复原武器，期间空仓返回不可用，装填、拾弹、换枪和连射截断期间避免重复派工。

### 过载弹的原生盾效（静态路径）

步行机专项确认盾效发生在原生拦截回调。两侧共 98 枚过载子弹（含两枚独立直发弹）各进入一次 SRA `Impact` 和 `Explode`，额外爆炸请求和实际启动均为 0。以下其他盾型仅列静态路径。

P-35、PLAS-6、180 mm 母弹先执行 KTBLUEBomb 和仅敌对目标的 EMP 50 阶段，再从母弹所在格发射 2、2、4 枚 `KT_Bullet_shield_overloader`，传递原发射者与装备。SRALib 将距离 1 的方向分量向零取整，目标常在原格，随后 Verse 在目标格中心加小幅随机偏移。飞行段很短，能否跨过盾边界需按实际坐标判断。

- `Verse.Projectile.TickInterval → CheckForFreeInterceptBetween → CompProjectileInterceptor.CheckIntercept` 在 Impact 前检查地面拦截、敌我和跨界。符合条件时按盾配置调用 `BreakShieldEmp`，有正剩余盾值时扣除 `Projectile.DamageAmount`。步行机盾的 `StunHandler` 收到 EMP 输入 30（900 / 30）。专项中每次成功过载均记录一次 CE Electrical 输入 30，同步实伤为 0，未观察到新增电烧伤。
- `KTShieldGeneratorBullets` 拦地面弹，默认盾值 −1、EMP 停机参数 0。`KTShieldGeneratorMortar` 仅拦高空弹。UFHI 的 AT 与分体盾走 `ProjectileInterception.DamageForShield`，按 EMP 的 `harmsHealth=false` 推算，该路径直接盾伤为 0，返射另按原生条件判断。
- 普通落点和原版拦截后的 `SRA.Projectile_MultiExplosive.Impact → Explode` 只遍历扩展列表。该子弹两个列表均空，随后销毁。EMP 640、半径 1 没有通往额外爆炸的调用。五个产品模块均未按名称接管该弹。NativeArms 的设置扫描在子弹缺少 NativeShot 标记时跳过。

## NativeArms 历史地图回归范围（`bba14b5ac6779e33`）

两张补丁图均以装备主 Verb 验证四枪连发。另行定向发射原弹体，在 12 格射线上命中钢墙为 `LIHDBE`、落空为 `LIMBE`（顺序见下文历史记录），各生成 1 个光束对象。射程通过 `CanHitTargetFrom` 检查边界格和外一格。装填步数来自探针手动推进 `DriverTick`。开弹药日志（整包 `map/patched.log`） · 关弹药日志（整包 `map-off/patched.log`）

| 武器 | 本轮基线 → 补丁射程 | 满仓首轮逐发余量 | 换满驱动步数（开 / 关） |
| --- | --- | --- | --- |
| P-3 | 20 → 26 | 59、58、57 | 200 / 240 |
| SMG-99 | 20 → 32 | 89、88、87、86、85 | 234 / 280 |
| 09P | 22 → 34 | 74、73、72 | 267 / 320 |
| AR-210 | 37 → 55 | 89、88、87 | 267 / 320 |

- 四枪另设余弹 2，逐发降至 1、0。开实物弹且完全断供时，两次被动查询均未触发缺弹动作，主动空扣记录一次缺弹动作、一次提示并收枪。探针取回同一把枪继续测试。自然换枪和拾弹仍待验证。
- 单层夹具复用定向命中的 `DamageInfo`，按 0、20、28、60、80、100、125 七档锐甲调用 CE 方法，检查余伤、偏转和磨损。P-3 入射 14 伤 / 60 穿，20 甲剩锐伤约 9.33，60 甲剩锐伤 0、偏转钝穿 14。这些数值仅表示单层计算结果。
- 两张补丁图中，按 BCG-4、分裂炮主弹与子弹、重电浆榴弹主弹与子弹的顺序，受控偏转钝穿依次为 160、120、80、80、50。真实多靶扫掠、击退、移动目标制导、持续射击换目标、换形退弹和极限距离自然命中仍待另验。

## 接入前的历史证据

以下为 2026-12-26 保留的原生发射和穿盾对照，仅用于追溯四枪接入 CE 供弹前的行为。

### 2026-12-26 加载结果

纯加载和建图两轮对比中，基线与开发版均解析为四个原生 `Verb_Shoot`、四个对应的 SRA 弹体，均无 CE 弹药组件。每次启动都记录到 936 条 CE GPU 读回错误和 274 条其他错误，按错误首行与次数比较，新增和减少均为 0。地图基线的 274 条涉及 `graphicData` 和 `lifeStages[0].bodyGraphicData`。

### 2026-12-26 隔离地图结果

- 在 12 格射线上直接发射原弹体。命中钢墙的记录为 `LIHDBE`，依次对应 Beam 发射、ImpactSomething、SRA 命中、目标 TakeDamage、Bullet.Impact 返回和原 Effecter 在目标格触发。指定相邻空格并禁用命中标志得到 `LIMBE`，M 表示空目标，钢墙零伤害。两种情况每发都只新增一个原光束对象，弹体随即销毁。
- 装备原枪，调用 `TryStartCastOn`，手动完成预热并推进 `VerbTick`。按表中顺序一次连发分别为 3、5、3、3 发，逐发核对调用顺序和光束总数。
- 区域盾使用激活的 `BulletShieldPsychic`。四种光束都伤到盾内钢墙。同位置的 CE `Bullet_556x45mmNATO_FMJ` 对照弹逐次推进飞行，每次均被该盾拦截一次，墙体损失为零。
- 个人盾使用充能后的 `Apparel_ShieldBelt`。先用 1 点普通子弹伤害验证能量下降，随后四种原光束命中均造成正伤害，盾能量没有继续下降。伤害按目标的 `DamageResult` 记录，多层伤害量与入口调用次数分别统计。

以下为当时仅含原弹检查的开发版组单次采样。两组分别随机建图，检查伤害是否发生及调用次数，具体伤害数值会随命中部位和舍入变化。

| 枪械 | 区域盾内钢墙受伤 | CE 对照弹拦截次数 / 墙损 | 个人盾佩戴者受伤 | 盾能量（充能后 → 对照后 → 光束后） |
| --- | ---: | ---: | ---: | --- |
| KT_Pistol | 15 | 1 / 0 | 10 | 1.65 → 1.617 → 1.617 |
| KT_SMG | 11 | 1 / 0 | 14 | 1.65 → 1.617 → 1.617 |
| KT_HSMG | 22 | 1 / 0 | 30 | 1.65 → 1.617 → 1.617 |
| KT_AR | 23 | 1 / 0 | 30 | 1.65 → 1.617 → 1.617 |

## 本地快照

| 本地目录 | 来源 | 更新与标识 |
| --- | --- | --- |
| game | 本机 Steam 游戏链接，随更新变化 | 1.7.5041 rev1065 |
| upstream/UFHI | [联合重工](https://steamcommunity.com/sharedfiles/filedetails/?id=3555662938) KindSeal.LOL，SteamCMD 独立安装 | manifest 6437791065126281388 |
| upstream/CombatExtended | [CE](https://steamcommunity.com/sharedfiles/filedetails/?id=2890901044) CETeam.CombatExtended，Steam 副本 | manifest 399720842670100330，modVersion 17.8.0.0 |
| upstream/CE-source | [CE 正式版源码](https://github.com/CombatExtended-Continued/CombatExtended/releases/tag/v1.7.8.0.0) | v1.7.8.0.0，cd924e57daeeee010a5658998fad3f6963572d20 |

联合重工按 LoadFolders.xml 加载 1.7/Odyssey（仅启用 Odyssey 时）、1.7 和根目录。本轮 QA 从 `upstream/UFHI` 指向的 SteamCMD 独立副本冻结联合重工。

## 按需查看代码

在本目录执行，默认只向终端输出。CE 优先查对应标签源码，游戏或模组 DLL 仅按类型反编译。

```sh
ilspycmd --disable-updatecheck -r game -t RimWorld.Beam game/Assembly-CSharp.dll
ilspycmd --disable-updatecheck -r game -t RimWorld.Bullet game/Assembly-CSharp.dll
ilspycmd --disable-updatecheck -r game -t SRA.Projectile_BeamWithEffect ~/.local/share/Steam/steamapps/workshop/content/294100/3565275325/1.7/Assemblies/SRALib.dll
```
