# 武器矩阵地图探针

实测按探针指纹分组，见 [修订矩阵复验](../runs/20261227T070032Z-matrix-merge-7gukzxwm/report.md)。历史 [全量结果](../runs/20261227-full17-review/cases.csv) 的补丁侧有 114 行 BLOCKED，其中 65 行缺少正伤害，内含 47 行结尾仍有爆炸待处理。另有 11 行飞越挂点或时钟问题、31 行专项、4 行 PE2 工具、2 行电塔和 1 行质量投射器。新版的实际通过率须看重新生成的两侧日志。

## 接入与隔离

只通过 [QA 矩阵入口](../MATRIX.md) 调度。现有编译器取 `qa/LoadAudit.cs`、本目录的 `MatrixMap.cs`、`WeaponMatrixProbe.cs` 和排序后的 `Probe*.cs`，沿用 `targets` 嵌入资源和地图探针的引用。轨道、偏转盾及可选产品接口从当次实际加载的程序集查找。探针只装入 QA 临时模组。

- `MatrixMap.MapComponentUpdate` 在首图调用一次 `public static void WeaponMatrixProbe.Run(Verse.Map map)`。Run 返回时矩阵仍在运行。以 `QA matrix complete rows=N`、恰好 N 个有序结果和 QA 运行时审计为准。
- 读取 `UFHI_MATRIX_ROWS=/matrix.tsv`。无表头 UTF-8，每个物理行依次为 `id pack kind defName owner mode family scenario`，八列用实际制表符分隔，无引号。空 owner 保留，空 scenario 默认 `basic`。每个输入行只发一条 `UFHI_MATRIX_RESULT`，后接 `id scenario status evidence detail`，同样用实际制表符分隔，字段内控制字符清为空格。
- 矩阵要求 QA 启动器提供独立的只读挂载、临时 HOME 和存储目录。探针检查新游戏回调、当前 Game、单张启动图、headless、quicktest、`HOME=/work`、`-savedatafolder=/work/save` 和输入路径。禁止把环境变量当成沙箱。读档和隔离条件缺失的世界不接收订单。
- 每次尝试建一张新的地表临时据点图。清理射界、屋顶和雾，铺土，起始天气设为晴天。普通靶场 151×151，飞越和轨道 241×241，质量投射器本图射击 151×561。跨图另建落点图，启动图只作为保留图。收尾解开测试供电，注销试验建筑、移出试验射手与靶人，移除临时地图及其父对象。清理异常会阻断后续行。
- `MatrixClock` 在游戏组件更新中暂停常规帧驱动，每次最多调用 16 次原生 `TickManager.DoSingleTick()`，由 `GameComponentTick` 恢复本行流程。一次推进同时运行世界、地图、AI、姿态、弹体、爆炸、天降物和原生组件。等待连发、飞行、爆炸、订单结束及 5 个静默 tick。同步结束的纯近战、被直接拒绝的施射和立即结算的世界订单按实际终态取证。普通行预算 3600 tick，飞越、轨道和每次返射 7200，跨图 18000。上限 4096 个关联弹体、8192 个关联爆炸。预算耗尽记录具体阶段及未完成证据。
- 批内共享临时世界的时间、全局随机调用、研究进度、战斗日志和模组全局缓存。地图重建隔离地形、烟气及残弹，无法保证清空第三方静态状态。需要排除跨行影响时用 `--batch-size 1`。所有世界打击强制单行新进程。跨图、返射、舰炮也建议单行。

## QA 选批与超时

下表是首轮预算建议。先选单行从既有入口做成对验证，再按慢侧时间调整。当前 `qa/live.py` 矩阵进程上限为每侧 600 秒，包含加载和结束观察。超时或缺失完成标志由 QA 判为不完整。

| 用例 | 首轮每批行数 | 每侧建议秒数 |
| --- | ---: | ---: |
| 普通近战、四枪、空仓 | 2–4 | 90–150 |
| 延迟爆炸、护甲、盾带、手动炮、快子脆靶 | 1–2 | 150–240 |
| 飞越副挂点、舰炮、轨道弹幕、三次返射 | 1 | 240–420 |
| 跨图、世界打击 | 1 | 420–600 |

可先按 `--profile full17 --active --scenario basic` 加单个 `--id` 或 `--defName` 排查，再分别选 `--scenario fragile`、`armor`、`shield`、`empty`。首轮建议含 KT_Pistol、KT_Bullet_Splitter_Gun 对应的 KT_Splitter_Gun、KT_Tesla_tower 两个 pulse、KT_FlyOver_Supportship_Attack 的 cast2 至 cast5、UFC_AirstrikeCaller_Attack、KT_FlyOver_Super_Destroyer_Attack、三个 reflect 和三种跨图炮。世界订单按 `mode` 单行核对。弹药开关由 QA 的 `--ammo on` 与 `--ammo off` 分进程控制。`generic` 仅记录 CE 当次设置，当前入口缺少通用弹药切换选项。

## 证据与行为判据

`PASS` 限于本行标明的行为。`FAIL` 表示观察到异常或明确违反断言。`BLOCKED` 表示夹具、前提、时间或行为证据不足，包含真实脱靶。`SKIP` 用于缺包和明显不适用的场景。阻塞保留 `reason`、最后证据阶段与已观察的计数。多次尝试逐次列在 `run1` 等字段内，任何一次失败或证据不足都会影响整行。成对审查还应看两侧原始结果与异常栈。

| 场景 | 通过条件与证据 |
| --- | --- |
| basic | 通过真实载体绑定指定动作。普通武器用 `TryStartCastOn`，观察实际 `TryCastShot`、主弹、子弹、命中和伤害。手动炮走 `OrderAttack`，同轴用原生目标准备及同轴发射函数，陷阱和电塔等走真实组件 tick。默认要求登记主靶正伤害。范围轰炸可用登记靶群正伤害，单列 `area-target-damage`。AOE 或 WG_HeavySweep 近战另需第二个靶受正伤害。 |
| fragile | 可破坏建筑使用 1 HP 木墙，须有主靶正伤害和销毁。快子每行独立建图三次，每次 60 次实际成功扫射、60 步、至少两个靶销毁、两次移除后点火检查、检查内实际点火调用、后续射击及人靶接触。另置自然充能盾带人靶，三轮中须记录真实附着 Fire 的父对象。补丁侧逐次统计 AttachBeamFire 入参、合法转交、受伤离图人靶被拒绝，保留 SRA 原有概率，地面火单列。核对 `fireAfterDestroy`、`postFireCalls`、`followUps`、`nullMap` 及异常。 |
| armor | 目标穿原生动力甲。跟踪 CE 护甲入口、具体物件的穿透检查和同次受击返回的正伤害 `plateDamage`。高于该层锐甲的锐穿被拒绝或全程无对应伤害报错。低穿只见偏转时保持阻塞。`has null verb, overriding AP` 记失败。 |
| shield | 原版盾带自然充能。逐次对照 active 时的输入、`CompShield.PostPreApplyDamage`、即时能耗和 absorbed。普通远程与爆炸要求吸收、扣能且当次无正伤害。原生 EMP 分支另验未吸收、能量归零且进入 Resetting。原生 ignoreShields 须无吸收、无耗能，并有绕盾伤害或麻醉效果。破盾后伤害单独看待。近战跳过。区域盾与返射不可由此推断。 |
| empty | 同一射手先核对装满后的可用性，再将实际 CE 弹匣置零并核对无备弹。检查可用性、施射、射击成功、发射、扣弹、缺弹动作及战术检查。没有可测 CE 弹匣时说明原因。只验证空仓门控，未证明 AI 拾弹、切枪或完整装填任务。 |

- `seed` 由 ID、场景和重复序号生成。生成射手、施射与各世界 tick 使用有界随机状态，固定射距与射向。大炮诊断版可在开火前平移整条射道，保留完整占地与视线检查。普通人射手设 26 岁、男性、基线人倾向、射击和近战 20，记录 `fixture`、视力、操作能力、坐标与距离。保留机械体和指定载体原有能力。地图种子、时段、物件 ID、第三方随机源和原生命中判定仍会带来差异。
- 真实 CE 弹匣通过 `CompAmmoUser.LoadAmmo` 装填，`loaded` 为调用数。检查 `ammoOn`、`generic`、`useAmmo`、`mag`、`cost`、`paid`、`payments`、`charges`、`fuel` 与 `coax`。三包均查询加载中的 AmmoSet 和实际组件。扩展武器无 CE 供弹时，基础通过只覆盖其原生动作。供电用独立测试电网。持续射击记录 `sustainedTicks`，没有模拟跨弹匣长期战斗。
- `inputs` 摘录前五次本行伤害输入。四枪核对原生 Verb、弹体、连发、命中、特效和实时伤害，补丁侧默认锐穿按 60、60、75、90 检查。`targetDamage` 为主靶、`damage` 为全部登记靶的 DamageResult 汇总，嵌套作用可分别返回结果，不能据此推定净生命损失。
- `ProbePayload.cs` 对照 22 个已知分裂父弹的子弹 Def 和数量，按每个实例跟踪实际子弹链。普通多段爆炸按母弹核对阶段序列、爆炸生成和真实启动。五个多爆光束额外核对中心格及配置要求的每个额外格。观察到执行函数只证明进入该阶段，普通伤害行仍须有真实正伤害。
- 近战按本次工具、容量、主伤与可执行附伤识别效果。CE 常规附伤的 EMP 使用战争女皇机体，主靶被先杀、无输入、未眩晕分别阻塞。次靶 EMP 单独计数。Exosuit 第五式自建 Stun 与 Cut，工具声明的 EMP 单列为未执行路径。UFC_SA_cut 需在每个受击者上观察到同工具的 CE 护甲入口。第五式和肩炮专项见 [矩阵说明](../MATRIX.md)。
- 恐惧检查新 Terror，麻醉检查受击者 Anesthetic 增量，EMP 机体检查 EMP 输入和眩晕，烟雾检查爆炸与 BlindSmoke 密度，灭火检查预置火消失及灭火泡沫。跳跃和冲刺要看到本人的飞行器及实际落在指定新格。涡喷通过原生战斗开关携带链锯剑，另需 `ApplyToolDamage` 与工具作用域内的正伤害。
- 飞越按 `cast`、`cast2` 等实际挂点实例分行。只给所选挂点及其载荷后代记伤害。其他挂点照常运行，可能争抢目标。舰炮追踪 `ExecuteVolley`、`KT_Orbital_FirePower_Incoming`、实际 Impact 与 `KTBlueBomb_50P`。至少一个完整轮次对应的 10 次齐射，每次三枚，核对全部已生成天降物的落地计数及指定靶群正伤害。

## 31 条专项的证据边界

| 数量 | 原生入口和判据 |
| ---: | --- |
| 3 | 跨图使用 `Comp_HNGT_GlobalBallisticAttack.TryStartRemoteFire`。本地展示弹仅在 SRA 展示发射函数内计数。追踪同发射者的世界对象 Arrived、源和目标地块、目标地图 ID、落点、HighOrbitAttack 和目标图实际再入弹。510 mm、质量投射器、三联分别要求 3、1、18 枚及靶群正伤害。 |
| 17 | 通讯建筑或脑植入授予的轨道来源，按实际 Strikes、选择弹头和研究前提调用原生 TryOrder。检查冷却和重复调用资格、相同来源的 salvo、发射数量、天降命中或真实弹体链。精准打击另验锁定目标数与时间。毒气、麻醉、焚心分别检查 ToxGas、Anesthetic、KT_PsychicKiller。 |
| 5 | 世界订单只允许全新、独占单行、隔离的临时世界。以原生 Collect 确认目标区和额外一圈没有其他地图及世界对象，再建无地图临时据点。提交前二次校验，结算后检查据点移除、作用区 Scarlands、来源和其余世界对象仍在。涉及全局地形和外交副作用，整个世界必须丢弃。没有覆盖摧毁已加载殖民地、伤亡及外交数值。 |
| 2 | 自由电子激光走真实 Gizmo、地图菜单和原生两次验证回调，检查 20 格路径、100 tick 配置、7200 tick 冷却、实际熔岩与光柱伤害，补丁侧 AP 1.5。未覆盖鼠标输入与渲染。 |
| 3 | 分体偏转盾、本体 AT、UFPC AT 各在三张独立靶场上自然启动，分别由敌方爆矢枪、CE 步枪、CE 81 mm 高爆迫击炮真实施射。迫击炮使用真实操作员在交互格调用 ManForATick 后直接施射，未覆盖搬运和持续操作工作。观察网络接触、返射计划、同弹改变方向及逆向位移，补丁 CE 另验 ReturnedBy。基线 CE 实际穿越或盾内落地另记 `baseline-ce-crossing`。没有覆盖友军防空旧锁清除、存读档或返射后的必然杀伤。 |
| 1 | 延迟舰炮按上文飞越标准计分。 |

PE2 的四个近战工具必须在已穿戴模块上找到由该角色持有且可用的实际 Verb。若框架仅提供 tools，记录组件和绑定缺口。可选 `UFC_Mugirl_Charge` 的独立 Job_Charge、缺载体或未激活的 Def 保持明确阻塞或跳过。SRA 个人屏障、涡喷护盾、步行机区域盾及其他区域盾没有加入通用 shield 行。最终判断以独立 QA 实机复测为准。
