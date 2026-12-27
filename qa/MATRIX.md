# 实机回归矩阵

## 批量武器矩阵

实机门禁默认关闭。只有本会话 Lead 明确指定负责人、整包、组合、场景和弹药设置后，才可通过唯一入口执行对应范围。清单 active 是数据状态，候选场景是技术筛选，历史放行、离线计划、重跑清单和示例均无实机授权效力。

### 本轮离线核对与专项选择

`list`、`plan`、`prepare`、`run` 在选择时根据实际 XML 重算 JSON 和 MD，核对全部产品 XML 的逐文件哈希。冻结后再按副本重算，任何漂移都会阻断。旧日志按原审计版本回放。更新清单需在产品文件稳定后执行 `python3 -B qa/weapons/catalog.py`，再运行下列只读命令。

```sh
python3 -B qa/weapons/catalog.py --check
python3 -B qa/run.py matrix list --closeout fire
python3 -B qa/run.py matrix list --defName KTMD_Apparel_ShoulderCannon,UFC_Shotgunaxe_black
python3 -B qa/run.py matrix list --id dragoon.melee.KTMD_ENERGYSword.KTMD_Apparel_ENERGYSword.tool5 --scenario basic,deflect,riposte
```

第五式 basic 要求实装挥击、一次主靶直击、单次扇区爆炸、下一 tick 或更晚的次靶结算与两靶正伤。另选 deflect 让两名靶员实际穿戴星卫甲盔，分别检查直击和延时扇区在 CE 高锐甲层发生全偏转，核对剑归属、锐穿 55、返回 Blunt 和引用穿透值均为 34 MPa。riposte 为受控 CE DoParry 反击分支，预置实际可用第五式到选招缓存，要求 CE 取回同招、原生执行一次及双靶正伤。自然招架与反击概率仍待实测。两项专项须显式选取，常规 all 仍为五种场景。

### 上轮 23 条缺口复验

从 [上轮 active.csv](runs/20261227-full17-close-jBtnCuGD/active.csv) 取没有补丁通过记录的 23 个 ID。[选择器](closeout.py) 校验来源 SHA-256、441 个唯一 ID、现行目录状态与载体、工具、模式等身份。full17 共 43 个 ID 与场景组合，其中 23 条原缺口和 20 条独立对照。core11 共 23 组，其中 8 条原缺口和 15 条对照，另 20 组在 `profile_excluded` 列出。每个场景单独计分，保留同 ID 的历史结果和不同 seed 的全部失败。

```sh
python3 -B qa/run.py matrix list --closeout gaps
python3 -B qa/run.py matrix plan --profile full17 --closeout all --batch-size 12
python3 -B qa/run.py matrix plan --profile core11 --closeout all --batch-size 12
python3 -B qa/run.py matrix list --closeout gear --defName KT_Apparel_PE2_Core
python3 -B qa/run.py matrix list --closeout shield --scenario exposed
python3 -B qa/run.py matrix list --closeout emp --scenario emp2,emp3
python3 -B qa/run.py matrix prepare --profile full17 --closeout all --patch-sha256 "$PACKAGE_SHA256"
python3 -B qa/run.py matrix plan --retry "$RUN" --retry-only failed --patch-sha256 "$PACKAGE_SHA256"
```

`--closeout all` 可拆为 `gaps`、`controls`，或下表七组。可与现有精确过滤条件取交集。发电机是独立可选实例，使用 `--active` 会排除它。常规目录与五场景展开仍按原定义。离线 plan 和 prepare 默认读 integration-manifest.json 的 patch_fingerprint。新包实机命令须在本会话明确放行后由负责人将 prepare 换为 run，显式传授权的 64 位小写整包指纹。实机省略参数时只匹配旧版 bba14b5a…。新包严格要求旧 22 文件及 Gear/Dragoon.xml、Gear/UFPC.xml、Compatibility/UFPC_Power.xml 三个补丁、清单逐文件相等和冻结前后哈希一致。既有门禁、串行阶段、挂载和资源限制同下。每侧启动前另查磁盘余量。事件摘要限制样本数，保留原始日志。

| 组 | 真实触发与判据 |
| --- | --- |
| gear | 选择佩戴或主武器的原生可用动作，走 Pawn_MeleeVerbs.TryMeleeAttack 并查实际 cast、按受害者单次结算和正伤害，范围攻击须击伤两靶。龙骑兵从模块物品经 Conversion 穿戴并登记，使用 EquipModuleWeapon。PE2 四工具分别验证绑定和卸下后解除。肩炮保留 XML 连发 2 和原生 ShotsPerBurst 1 的已知差异。basic 连下四道独立命令，每次换靶，验证 UsedOnce 扣一、唯一 203mm、一次半径 12 的 Bomb 与新靶正伤，再验空仓拒发和四个高级零部件重装恢复。 |
| shield | 三种控制器各跑启用 basic 和关闭 exposed，分别用原生爆矢、5.56、81mm 实射。核对内墙 HP、实际伤害、每次 SpendOnHit 前后余额和费用、接触、同弹身份与逆向位移。exposed 须内靶受正伤且零拦截。计分取三次最差。81mm 区分爆炸开始、Throw、计划大/小破片 16/25 和跨帧实际 Launch，跟踪至飞行结束。 |
| fire | 快子 basic 保留伤害判据。fragile 三张独立图在易燃地面验证实际 Fire 入图、移除后点火检查、后续射击和原有全部断言。三次合计还须自然触发带父对象的人靶附火，补丁侧须看到 AttachBeamFire 合法转交和受伤离图人靶拒绝，缺项见 *_beam_missing。bare 只向无人无靶木地板发射 60 步，记录 groundFlag 和地面火焰，缺火记 BLOCKED。 |
| power | full17 另测 qa.ufpc.UFC_Power.instance。双方按批记录缺类次数和首行，期望 1 → 0。实际建造检查绘制组件、无燃料零输出、吞掉一枚反粒子弹后真实 tick 输出 250000。实例证据独立于加载差分。 |
| emp | 主步行机机械师实控，basic 和两个固定独立种子 emp2、emp3，另有两型机体和 UFPC 切换枪。记录爆心、半径、到原瞄点距离、同靶 EMP 输入和正时长眩晕 tick。保持原弹道、命中率和靶位。 |
| salvo | 轰炸机和轨道重炮分别对照支援舰、通信塔。stageTotals 依次为配置、回调、生成、开始数。roundLoss 记录首六枚不完整弹的发射、受爆来源、伤害、销毁和分段数，保留首栈。缺阶段仍阻塞，错序仍失败。 |
| stomp | 三种机体用监督关系建立敌对靶，检查真实两发和两次爆炸、正伤害及 KTNONESOUND 报错。 |

CSV 的 `*_ce_bounds` 依据 CE BoundsInjector.BoundMap 栈标明破片、AI 等来源，`*_ufpc_load_errors` 为所在侧整批的缺类次数，同一批只统计一次。Bounds 异常仍判失败，异步未能归行的异常仍阻断阶段。按 `--retry` 回放同版本已审计配对，跨产品和跨探针结果分别保留。

### 离线选择

从仓库根目录调用。`list` 依次输出批号、八列探针参数、清单状态、名称和静态适用性。`plan` 另核对实际包 ID、依赖及顺序，给出筛选、排除计数、批次和选择指纹。

```sh
python3 -B qa/run.py status
python3 -B qa/run.py matrix list --active --pack ufpc,dragoon --kind ranged,mech
python3 -B qa/run.py matrix list --family UFC_GrenadeLauncher_hediff --scenario empty
python3 -B qa/run.py matrix plan --active --scenario basic --batch-size 12
python3 -B qa/run.py matrix plan --active --scenario empty --applicable --ammo off
python3 -B qa/run.py matrix plan --profile core11 --active --scenario all --applicable
python3 -B qa/run.py matrix plan --kind ranged --defName KT_Pistol,KT_SMG,KT_HSMG,KT_AR --scenario all
python3 -B qa/run.py matrix plan --id ufhi.ranged.KT_Pistol.verb1 --scenario armor,shield
```

- 同一条件重复或逗号分隔取并集，各条件间取交集，大小写精确。支持 `pack/kind/family/defName/id/status/scenario`。`--active` 等同 `--status active`。现有 full17 清单 441 个 active，4 个 optional，1 个 inactive。`--all` 显式选择组合内全部清单行，包括 optional、inactive。`core11` 的 active 同时要求入口与载体均属 UFHI。
- 场景默认 `basic`，另有 `fragile`、`armor`、`shield`、`empty`。`--scenario all` 展开五种。默认保留全部显式选择，包括预期阻塞。`--applicable` 可选静态筛选，basic 全保留，跨图、轨道、反射、飞越、组件、拦截和同轴等仅选 basic，empty 要求清单声明弹匣（当前 active 中 51 条），shield 排除近战，fragile 排除近战、能力及可识别的 EMP、麻醉等人靶专用模式。运行时自动适配、实际目标类型、命中及防具互动仍需实测。显式探索未知适用性时省去 `--applicable`。
- `--ammo on` 为默认，`--ammo off` 在双方独立临时配置里关闭 CE 实物弹药。一个命令使用一种设置，分别核对地图开头的实际 `ammo=True/False`。开关与弹仓容量、扣费、换弹各自采证。新旧设置分组，历史无开关字段按原 runner 的 on 回放。
- 按清单和场景顺序分批，每批 1–50 行，默认上限 12。`UFHICHE_WorldStrike*` 五个打击入口每条独占一个新世界，前后重新分批。历史记录按原固定分批校验。未知值、空集、重复 ID、非法 TSV 和草稿实测均拒绝。

### 离线自检

```sh
python3 -B qa/run.py matrix selftest
python3 -B qa/run.py matrix prepare --active --scenario empty --applicable --ammo off
```

两者占用原全机锁。`selftest` 使用合成日志、无害进程及模拟模组路径，调用隔离 Python 校验开关配置。`prepare` 冻结当前输入、编译探针、生成批次，再在双方 Bubblewrap 中校验首批 TSV、只读挂载与配置。上述阶段均为离线操作。

### 多批合并和回放

```sh
python3 -B qa/run.py matrix merge qa/runs/20261227-full17-review
python3 -B qa/run.py matrix merge qa/runs/20261227-full17-review --format defs
python3 -B qa/run.py matrix merge qa/runs/20261227-full17-review "$NEW_RUN" --save
python3 -B qa/run.py matrix merge "$RUN_A" "$RUN_B" --format attempts
python3 -B qa/run.py matrix analyze "$RUN" --format csv
```

`RUN` 等变量代表 `qa/runs/` 下已有实测目录。`analyze` 重读单次原始运行，也可传自检目录查看合成报告。`merge` 接受一至多个实测目录、含 `runs.txt` 的汇总目录或索引文件。索引每行是角色和同级原始运行目录名。只读解析原始 summary、冻结快照、manifest、TSV、双方日志和控制台，校验哈希、模组顺序、实际探针及标记。历史 CSV 和脚本无需执行。重复目录、越界路径、被替换的来源和身份冲突会报错。

按 profile、CE 开关、游戏版本、清单、整包、游戏与依赖指纹、探针 DLL SHA-256 分组。每组取所有冻结选择的 `id + scenario` 并集，即使完全未启动也保留。只使用同一批的完整配对，同组已有完整结果时优先保留失败，其次采用 main 主批，再按输入顺序。不同重复结果标记 conflict，原始每次尝试均保留。组间互相独立。未选择的 active basic 在相同清单下另列，缺失结果为 INCOMPLETE。历史中断在来源列表保留，后续完整配对可补齐相同组的未完成请求。

默认只输出 stdout。`--format md/csv/attempts/defs` 分别输出汇总、组内去重用例、全请求、按 Def 聚合。`--save` 在 `qa/runs/` 新建唯一目录，路径写到 stderr，保存 `review.md`、`results.csv`、`attempts.csv`、`defs.csv`、`summary.json` 和 `runs.txt`。原始日志按相对路径及行号追溯。合并目录可再次用于 merge 和精确重跑。

### 精确重跑与实机范围

```sh
python3 -B qa/run.py matrix plan --retry qa/runs/20261227-full17-review --group ce2689a0ccd61a00 --retry-only failed
python3 -B qa/run.py matrix plan --retry qa/runs/20261227-full17-review --group ce2689a0ccd61a00 --retry-only regression --batch-size 1
python3 -B qa/run.py matrix plan --retry "$RUN" --retry-only review --scenario armor
```

`--retry` 从实测或合并目录重新验算。多个分组用 `--group` 唯一前缀选择，组合、开关沿用源组，清单指纹必须一致。默认 `unresolved`，可用 `--retry-only failed` 选任一侧 FAIL，`regression` 选 PASS→FAIL，`review` 选证据变化待复查，`blocked` 选 BLOCKED 或 SKIP，`incomplete` 选未完成。可继续交集筛选和重新分批，保留精确二元组。重跑不套用静态适用性过滤，新运行重新冻结并记录实际版本。

仅在再次明确放行后，将获准的 `matrix plan` 命令改为 `matrix run`，保留授权范围内的参数。每次实机调用均需独立通过门禁。以下仅展示参数形式。

```sh
python3 -B qa/run.py matrix run --profile full17 --active --defName KT_TurretGun_Tachyon_Lances --scenario fragile --batch-size 1 --ammo on
python3 -B qa/run.py matrix run --profile core11 --active --scenario empty --applicable --ammo off
python3 -B qa/run.py matrix run --retry "$RUN" --retry-only failed --batch-size 4
```

### 组合、隔离和证据

`full17` 只取实际 ModsConfig 的 activeMods 包 ID 核序。顺序为 Harmony、Core、Royalty、Ideology、Biotech、Anomaly、Odyssey、SRALib、CE、UFHI（3555662938）、UFPC（3698316804）、Aoba Framework（3498575851）、Exosuit Framework（3352894993）、Dead Man's Switch Core（3819799478）、Mobile Dragoon（3377130226）、联合龙骑兵（3569644276）、开发整包。`core11` 取前十项加开发整包，只选入口和载体均属 ufhi 的行。跨包授予按入口 pack 筛选，CSV 用 ownerPack 记录载体归属。每批先省去开发整包做基线，再加载五模块，双方末尾额外附同一个 QA 探针。实测须核对实际包序、DLL MVID、Harmony 登记总数和指定挂接各一次。core11 共 22 条，含 NativeImpacts.BeamFire。full17 共 26 条，另含 UFPC AreaArmor 和 DragoonSweep 的 DoSweep、GetDeflectDamageInfo、DoParry。新增五项逐一核对原方法签名、类型、Hook 名和归属。

锁覆盖冻结、编译、每批两侧、回收及报告。校验 manifest、五 DLL、Def、Patch、依赖、清单和探针副本。每侧用独立临时配置与存档，游戏、模组、探针和 `UFHI_MATRIX_ROWS=/matrix.tsv` 只读。TSV 为无表头 UTF-8，按 id、pack、kind、defName、owner、mode、family、scenario 以制表符分隔。仅矩阵地图回调调用 `WeaponMatrixProbe.Run(map)`。矩阵每侧限 600 秒、4 个 CPU、进程树 RSS 5 GiB，日志和控制台分别限 64 MiB。发现冲突拒绝启动或停止本轮自有进程树。收回全部自有后代、确认退出并清理后才能继续。

矩阵开始、完成、实际弹药开关、TSV 顺序、证据及运行审计须完整。基线致命、未归属错误、未知加载异常、夹具失效、丢行、重复、哈希漂移、异常退出和清理失败阻断补丁。UFPC 发电机缺类型、CE GPU 和无头图形错误分别计数，新增阶段错误或 GPU 错误增加仍阻断。

仅在开始与完成之间且栈明确含 Trial 的动作及受控世界 tick ERROR 归至按 TSV 顺序紧随的结果。记录错误行号、原文、原始探针状态、实际退出码和双方动作错误差分。首条错误占位、截断和 ErrorOnce 漏计不影响归账。动作错误强制该行 FAIL，保留同批其它行并允许后续批次，最终返回非零。无明确 Trial 栈的世界 tick 异常按阶段错误处理。清理错误与系统级故障仍阻断。

CSV 用 `run_mode` 表示运行模式，`weapon_mode` 表示武器槽位。`baseline_raw/patched_raw` 保存探针原始结果。仅空仓基线明确因没有远程 CE 弹匣而阻塞时记 N/A，补丁须实际 dry-rejection 且无警告才记 PATCH_ONLY_PASS，免重跑。双方 PASS 计入观察交集，坐标等量平移记 PASS_CHANGED，其余观测差异（含伤害、输入穿透、警告、受击、资源或结果证据类型变化）记 REVIEW，列出复查字段。REVIEW 也包括预期增益和自然波动，不能据此断定产品回归。PASS→FAIL 为 REGRESSION。单侧失败、缺证、需复查或中止均保留，FINDINGS / INCOMPLETE 返回 1，进程冲突返回 75，成功返回 0。

## 历史专项记录

**2026-12-27 本轮仅离线准备。** 首轮加载遇到 UFHI.Turrets.Bootstrap 初始化异常，后续旧包 55450262 的三阶段实测记录见[上轮复核](runs/20261226T172806Z-suite-ri0wf5cq/review.md)。新整包和下列新增样本均待本会话 Lead 再次明确放行。

## 最后一轮新增地图样本，全部待实机

复用每侧已有的地图与 FamilyProbe。首帧收集母弹和子弹，第二次地图更新运行独立夹具。地图两侧均保留 CE、UFHI 和 SRALib。原生基线省去本开发整包。各样本使用独立弹体、Pawn 或通电盾网。摘要 `late_cases` 给出分项数据，`late_failures`、`probe_failures` 和原始标记可定位采集缺口。合成日志只验证判定逻辑。

| 样本 | 采集与判定 | 证据边界 |
| --- | --- | --- |
| overload | 复用电浆炮、手枪、步枪母弹的 EMP 50。按 LaunchAdditionalBullets 上下文、发射装备、母子弹 ID 核对 4+2+2。逐发记录 Impact、Explode、分段、爆炸请求、两种 StartExplosion 和同步 TakeDamage。另发一枚 EMP 640/R1 子弹定向击中充能盾带，独立盾带直送 640 EMP 需吸收掉能。比较两侧分来源事件及靶盾能量差。 | 上游空扩展未见回退起爆。两侧相同且无爆炸、伤害或掉能应记录为未观察到子弹效果。母弹 EMP 单列。尚未涵盖延迟伤害、其它盾和群体停机。 |
| airAT、airSplit | AT 集成盾、四投影分体盾分别测 81 mm HE_HFuzed，反射和落地防爆关闭。设已武装，9→7 米，核对 CE 插值的 8 米中心格。基线主爆与 Throw 各一次，大、小破片申请 23/38，首批 Launch 3/4。补丁 HitDome、完全吸收各一次，Smoke 主伤 0，扣 23×34+38×12=1238，Impact、爆炸、投片及实发均零。补丁普通 HE 对照扣 156+16×34+25×12=1000。 | 受控末段与真实引信方法，未测自然武装、全程弹道、其它口径和异步后续批次。 |
| ground | 分体盾内另用两枚 81 mm HE 直接进入地面 Impact。防爆开启的补丁侧 StartExplosionCE 原方法被跳过、爆炸销毁，防爆仅扣主爆 156，投片和实发均零。防爆关闭及基线两种开关都应执行主爆、申请 16/25、首批实发 2/3，盾能不变。 | 单独验证已进入 Impact 后的配对破片。未测弹药堆、殉爆、跨盾波前。 |
| defense | 己方和敌方同型 HE 并存。基线两套近防忽略 CE 弹。补丁风灵锁敌，武装背包只发一枚，观察已追踪并在飞。分体盾扣 1000 后同 ID、原射手返射一次，验证反向推进、仅本方 ReturnedBy 为真。风灵解除、不重锁，拦截弹下一步销毁，重扫清除记录且无补射，己方弹和返射弹皆存活。 | 手推真实扫描、照射和飞行入口。未测冷却轮询、最终落点、跨阵营再次返射和读档。上游 ReflectionDamageMultiplier 取 max(1, XML 值)，本机 XML 为 0.2，按 1 校验。 |
| tactical | KT_101Rifle 对 12 格钢墙空仓 TryStartCastOn。补丁要求战术管理器和 CompReload 各一次，拒射、零发，组件返回时已建立同人同枪换弹任务。推驱动至满匣 8，实物弹开时 8→0，关时 0→0。基线核对无 CE 弹仓。 | 外部发起施射，未测 AI 自主选敌、换枪决策和自然耗时。 |
| settings | 普通品质追迹者，内存调整伤害 ×2、穿透 ×0.5，调用原设置应用入口两次，finally 复原。主模式伤害 200→400→400→200 作为两侧正控。二模式发射后读取弹体伤害和穿甲，原生 400/2，补丁 400/155/85→800/77.5/42.5，重复无累乘并恢复。 | 定向 Launch，未测 UI 切换、弹体命中伤害、持久化或其它倍率。 |
| walkers | 父型、autogun 和 gatling 三种 PawnKind 各生成并落图。逐项比较 KT_FlyOver_AX_Attack、KT_doommissile 的解析声明、直接授予及 AllAbilitiesForReading，核对持有人、缺失和重复。两侧差异、丢失已声明技能或重复均失败。 | 上游同一 PawnKind 有两处 abilities。若两侧同缺，摘要 missing 明列，both_granted 为假。技能施放与 AI 使用待测。 |

交接依据为 [Gear](../docs/gear.md)、[Arms](../docs/arms.md)、[Turrets](../docs/turrets.md)、[Shields](../docs/shields.md)、[合并清单](../docs/coverage.md) 和 NativeArms 当前三份工具探针。各模块的静态核对与本轮运行记录分开留证。

每项均先基线、再补丁。每对使用相同依赖和探针快照，独立临时配置及地图。记录开关、武器和弹体 Def、发射次数、命中部位、弹量、伤害与拦截事件。随机建图只比较事件路径和次数。比较具体伤害时，固定距离、部位、品质和目标防护，并记录随机条件。所有存读档专项仅用沙箱内新建的合成样本。

| 编号 | 范围与场景 | 观察与判据 | 覆盖 |
| --- | --- | --- | --- |
| L1 | Harmony、Core、五个 DLC、SRALib、CE、UFHI、测试模组 | 检查 UFHI、CE 启动标记，补丁激活依次 False、True，34 行完整且顺序正确，19 组枪弹检查和 23 条 resolved。无 FATAL、探针失败或护盾桥不可用警告。拒绝新增非 GPU 错误首行或次数、GPU 错误增加。 | 加载、地图 |
| L2 | 五模块实时 Harmony 登记 | 用 GetAllPatchedMethods 和 GetPatchInfo 核验 owner、程序集、原方法、挂钩类型及补丁方法。NativeArms 3、Arms 3、Gear 4、Shields 4、Turrets 7 条各一次。NativeShot 要求 Available、BeforeCastShot、Fired、RemoteFuel、ShotgunCost 挂在对应目标。基线本包登记为零。 | 新门禁已回放首轮日志，检出 NativeShot 缺 5 条。当前版本待测 |
| W1 | Pistol、SMG、HSMG、AR | 下表数值，保留原 Verb、SRA Beam 类链、原伤害类型、BeamWound、音效、枪口、光束与落点特效引用。核对 Ammo_LaserChargePack 唯一弹体映射。 | 加载 |
| W2 | 四枪 12 格钢墙命中、强制定向打空、实际 Verb 连发 | 命中 LIHDBE，落空 LIMBE。每发生成一个光束、一个落点效果，命中仅一次入口扣伤，落空零伤。补丁侧通过 CE 换弹任务装满，每次扣弹通知后余量减一，整轮 3、5、3、3 发。 | 地图，两种弹药设置 |
| W3 | LMG、HMG、SealRailgun、Tranquilizer | 两挺机枪都指向 Bullet_KT_HMG。核对原生弹体、弹药链接、连发参数和伤害类型。扫射换靶、麻醉累积、共享弹体的独立弹量待测。 | 加载，行为专项 |
| W4 | CE 弹药开、关各一对，满仓、余两发、空仓、有无备弹 | 两侧核实开关和射程内外一格。补丁侧记录每次 CheckEmpty 成功返回后的实物数、余量、UseAmmo 和换弹驱动状态。开启时先无备弹拒绝、再投放恰好一匣。关闭时零实物发起装填。两种设置均手推驱动 1–1999 次，检查满匣且无备弹。整轮余弹逐发递减，另设两发后为 1、0，末次空匣再拒绝。 | 地图。驱动步数与实际游戏耗时分开。CE 同一 tick 去重，跨 tick 自动续装、取消预热、打断和开关迁移待测 |
| E1 | PA-22、星际卫士、两种头盔、重盾、武装涡喷背包 | 检查穿戴层、覆盖部位、锐防与钝防、负重字段。逐件穿上再脱下，核验穿戴列表。重盾检查 statBases 和 equippedStatOffsets 中重复的护甲项。 | 加载、地图 |
| E2 | 锐防 0、20、28、60、80、100、125 | 补丁侧使用实际命中的 DamageInfo 调用 CE 单层计算，记录剩余锐伤、转钝和耐久。专项复核实际穿甲靶、命中部位、穿戴冲突、组合负重、跳跃、技能授予和移除。 | 地图，实际穿戴靶专项 |
| E3 | 黄弧范围近战 | 两侧实装链锯。北侧主靶、东北敌方副靶、西北友军、南侧扇区外敌人，均穿普通品质星际卫士甲和盔。惊袭挥一次，选区与弧光各一次，候选只含副靶。主副各一次 SRA 命中判定、战报创建、Cut 入口和返回，友军和背后目标零次。补丁侧另要求主副各一次 CE 回调，当前目标正确，回调退出恢复主目标和 LastAttackVerb。 | 地图。可见战报、自然命中率、闪避、反击、无阵营、半径边界、超过上限随机抽样及其余扇区待测 |
| E4 | 转钝与实际损伤 | 记录进入 TakeDamage 的武器、伤害、AP、高度、指定部位，CE 护甲回调的部位和出入值，主伤返回的实际损伤。补丁侧在真实攻击上下文内复制伤害，另用有效锐穿加 1 挡停，校验 CE 转钝类型、武器和当前 Verb 的有效钝穿。两次黄弧命中、单切和混合枪切击共 4 次受控计算。自然转换按实际回调另列部位、部分穿透及有效钝穿。 | 地图。受控计算不向目标施伤。自然转换次数可为零，此时实战转钝仍缺证。固定部位、多层耐久和全护甲曲线待测 |
| E5 | 链锯形态和附伤 | 调原生 SwitchToWeapon，单体→范围→单体。核对旧武器销毁、唯一主武器、无库存副本、唯一 Hediff、普通品质、实际工具、基础穿透和冷却。黄弧主副各一次 EMP。切回后的补丁单切仅主靶一次 Cut、EMP、Stun。受击者死亡导致未派发的黄弧 EMP 单列缺证。 | 地图。基线普通切工具缺 CE 字段，仅检查切回和工具。切换按钮、读档、其余品质、麻醉爪刀及巨镰附伤待测 |
| E6 | 7 个机械体、10 件机载枪、3 件混合武器 | 生成 Pawn 核对实际身体形状、护甲、生成主武器记录和 VerbTracker 工具。Ghost 应有继承咬、撞和头撞，猫娘两型无徒手工具，坦克、步行机践踏威力和冷却为 300/6、500/2。逐件装备机载枪和 SPEAR、LaserArraygun、101Rifle，核对远程主 Verb、默认弹体、近战动作及补丁 ToolCE 锐钝穿。101Rifle 补丁侧实切一次，验证余弹 2→2 和远程主 Verb 身份。 | 地图。机械体生成后在未落图状态核验。真实 AI 选招、机载枪实际挂载和开火、两种践踏伤害、SPEAR 和阵列枪切换待测 |
| T1 | 机枪、激光、多束炮、轨道炮、EMP 迫击炮 | 沿 building.turretGunDef 到 Verb 和弹体，实例化独立炮塔枪并检查主 Verb 类。机枪和 EMP 迫击炮核对补丁侧建筑供弹组件、枪内唯一弹仓、容量 400/15、换弹 4 秒、弹种和弹体。记录 UseAmmo。 | 加载、地图。建筑注册、实际装填待测 |
| T2 | 实际建筑通电、断电、锁敌、越界、耗尽、装填和拆装 | 核对预热冷却、原生偏移和弹道、副弹种切换、炮塔仅一份弹量、库存守恒、断电停火、重建注册清理。合成旧燃料快照迁移一次，复读不补弹。 | 专项 |
| A1 | SPEAR、Splitter、Plasma Pistol、101Rifle、Analnail | 逐件生成、装备并检查主 Verb、原弹体及适用的弹药链接。一次性武器单列。 | 加载、地图 |
| A2 | 分裂、连锁爆炸、EMP、制导、一次性射击、背包导弹、轰炸 | 加载核对导弹和轰炸能力，核对 PA-22 的双输出引用。专项逐段记录母弹、子弹、伤害类型、次数、半径、阵营过滤与特效，检查落空、失去目标和取消时的消耗。 | 加载，行为专项 |
| A3 | 8 种定向发射及 6 种便携首发 | FamilyProbe 核对原生主弹唯一、子弹数量、适用的 KTBLUEBomb → EMP 次序、光晕、磁轨撞击、ECT 终爆次数和销毁。补丁侧六款便携武器核对换弹与首发消耗。 | 地图。定向组直接发射弹体，跳过建筑和机体开火控制。掠射允许出图无终爆 |
| S1 | BulletShieldPsychic 与 Apparel_ShieldBelt | 每枪先验证盾有效。区域盾拦截 CE 5.56 FMJ 一次、墙损为零。个人盾先用普通子弹验证掉能，再看原生光束对佩戴者伤害和盾能。两侧分别记录原生穿盾。 | 地图 |
| S2 | KTShieldGeneratorBullets 与 KTShieldGeneratorMortar | 半径 25，分别核对地面和高抛标志。专项从盾外向内、由内向外、沿边界和盾内发射，加入断电或 EMP 失效与恢复。有效拦截须盾后目标零伤，记录能量和弹体销毁。 | 加载，行为专项 |
| S3 | 偏转控制器、发生器、投影器和 AT 力场 | 加载核对四个定义和 AT 集成类。专项搭建有效网络，实测 CE 普通弹、爆炸弹、高抛落点、瞬时射线、ignoreShields、友敌方向及断网。核对表面或穹顶回调次数、能耗、拦截点和盾后伤害。 | 加载，行为专项 |
| S4 | 6 种 SRA 屏障、3 种涡喷盾 | 背包穿戴者和 7 个机械体核验 6 种实际 Hediff、起始屏障量。三款涡喷背包征召后激活。组件分别接收 40 点 Bullet 和 KT_Beamflashlight，记录前后能量、SRA 余伤、涡喷吸收标志。普通弹两侧吸收掉能，穿盾弹基线吸收掉能、补丁侧保留伤害且不掉能。涡喷零伤两侧不掉能，补丁侧吸收标志为假。 | 地图组件直调。整条受伤分派、叠盾先后、过载、EMP、涟漪、重置和其余两种 ignoreShields 伤害待测 |
| X1 | 自然散布、真实时间、AI、存读档、可选依赖、画面声音 | 核对持续战斗、换弹任务、旧物品迁移、跨图打击、可选内容缺失和视觉听觉表现。当前 headless 只观察对象及回调。 | 专项 |

## 上轮地图用例，保留复验

| 分组 | 要求的实机证据 | 仍缺的证据 |
| --- | --- | --- |
| heavy | 普通品质 SH-12 单穿。对同一躯干，用 40 伤、300 穿的 Bullet 与 Blunt 分别调用 CE GetAfterArmorDamage。裸身先采天然层，穿戴后 TryPenetrateArmor 必须恰好一次来自该装备，实值 60 或 110，随后天然层与裸身一致。核对穿脱前后锐钝热防偏移，记录余伤和磨损。 | 受控计算，未施加最终伤害。低穿、转钝后的合法二次过层、头部及叠穿待专项 |
| shoulder | 补丁侧穿上 PA-22，实际启动第二个静态 Verb。检查 Proj_plasmabullet 原生 Projectile_Explosive、发射者与装备来源，Launch 与 UsedOnce 各一次，共享充能 8→7。基线只核对实例和初始充能，跳过 CE 类强制转换风险。 | 此组在发射后移除弹体。第一枚实射、落点爆炸、钢材补充和玩家命令队列待测 |
| turret | 生成 KTMACHINEGUN 实际建筑，独立供电，以 AttackVerb 向 12 格钢墙发射首弹。补丁侧核对唯一弹仓关联、Notify_ShotFired 一次、2→1、空匣 Available 拒绝及 UseAmmo。基线核对原生燃料组件和首发。 | 测试直接设定弹量并在首发后重置连发。AI 锁敌、终点伤害、完整连发、库存补给见 T2 |
| field | 同一面钢墙和有效 KTShieldGeneratorBullets，盾外先发 CE 5.56 FMJ，要求拦截一次、墙零伤。随后 KT_Pistol 原生光束造成墙损且拦截总数仍为一。 | 高抛、停盾、EMP 和友军方向见 S2 |
| split | 分体控制器与四个投影器，严格模式和反射开启。测试供电并独立推进网络 650 次。实发 CE 5.56，基线跨过边界，补丁侧 HitSurface、TryReturn 成功和 Redirect 成功各一次，同一弹 ID 和发射者，下一步实际反向移动。记录储能，低于阈值允许零耗。 | 当前只推进弹体，未推进全局时钟。返射最终伤害、多次反射上限、存读档、AT 及穹顶另测 |
| 原工具 FamilyProbe | 复用猫娘磁轨定向发射的实际爆炸记录，对新靶调用原爆炸伤害 worker，要求选部位次数与 CE 护甲调用次数相等且大于零，原版调用零，受控转钝 AP 160。 | 机械体 AI 自主开火与自然转钝待测 |

## 数值核对口径

四枪补丁预期取自开发中的 NativeArms 配置和数值草案，作为待复核的测试假设。上游伤害和原生穿甲与补丁的 CE 锐穿、钝穿使用各自的量纲。测试目标变化时先复核清单与断言。

| 枪械 | 原伤害 / 原穿甲 | 补丁伤害 / 锐穿 / 钝穿 | 射程 | 容量 / 换弹秒 | 连发 / 间隔 tick |
| --- | --- | --- | --- | --- | --- |
| KT_Pistol | 10 / 0.4 | 14 / 60 / 14 | 26 | 60 / 3 | 3 / 3 |
| KT_SMG | 7 / 0.4 | 10 / 60 / 14 | 32 | 90 / 3.5 | 5 / 3 |
| KT_HSMG | 15 / 0.5 | 19 / 75 / 20 | 34 | 75 / 4 | 3 / 3 |
| KT_AR | 15 / 0.75 | 21 / 90 / 18 | 55 | 90 / 4 | 3 / 3 |

装备抽样的补丁锐防 / 钝防预期为 PA-22 100 / 190、对应头盔 90 / 165、星际卫士及头盔 125 / 250、重盾自身与背包各 60 / 110。

S1 采用当前交接中的原生穿盾预期。区域正对照实际发射 CE 5.56 FMJ，盾带正对照直接送入 1 点 Bullet，四枪以原生光束发射。S4 只隔离组件规则。S2 和 S3 的盾网拦截仍需各自有效的正对照。PA-22 的 Proj_120mm 与 Proj_plasmabullet 在首轮补丁侧均解析为 Verse.Projectile_Explosive，实际发射兼容性留待专项确认。
