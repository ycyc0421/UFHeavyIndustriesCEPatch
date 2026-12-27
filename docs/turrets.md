# 联合重工 1.7 × CE 炮塔

2026-12-27。依据工作区 UFHI 1.7、Combat Extended 17.8.0.0 及对应 CE-source、游戏 1.7.5041 rev1065 和 SRALib 1.7。已做源码与程序集静态核对、独立编译和离线 XML 验证。下文矩阵数据来自修复前的现有记录，新版挂接和实战待独立复测。

## 主枪供弹

下表 15 座建筑共用 13 个专用 AmmoSet。14 座沿用原主仓容量，霰弹仓按整次齐射扩至 84。口径映射和 CE 装填时间为本次适配的选择。每组只接受表内一种 CE 实物，通用弹药模式通过 CE 的 genericAmmo 设置选择相应通用物品。各组链接原 UFHI 默认弹体。100 mm 和火箭的载荷选择仍由 SRA 保存和执行，CE 口径面板显示默认弹体。

| 建筑 | 内置枪 | CE 弹药 | 容量 | 装填秒 |
| --- | --- | --- | ---: | ---: |
| KT20MMACTurret | Gun_20MMAC | Ammo_50BMG_FMJ | 2000 | 6 |
| KTMACHINEGUN、KTMACHINEGUN_Missile | Gun_KTMACHINEGUN、Gun_KTMACHINEGUN_Missile | Ammo_50BMG_FMJ | 400 | 4 |
| KT_Bunker | Gun_KT_Bunker | Ammo_762x51mmNATO_FMJ | 800 | 4 |
| KTMGX94D | Gun_KTMGX94D | Ammo_556x45mmNATO_FMJ | 400 | 4 |
| KT_Sniper_turret | Gun_KT_Sniper_turret | Ammo_50BMG_AP | 60 | 3 |
| KT_LARGEAUTOCANNON、KT_LARGEAUTOCANNON_origin | Gun_KT_LARGEAUTOCANNON、Gun_KT_LARGEAUTOCANNON_origin | Ammo_25x137mmNATO_AP | 2500 | 6 |
| KTGRANTAUTOCANNON | Gun_KTGRANTAUTOCANNON | Ammo_30x173mmNATO_AP | 4000 | 8 |
| KTSHOTGUN | Gun_KTSHOTGUN | Ammo_12Gauge_Buck | 84 | 3 |
| KT57MMCANNON | Gun_KT57MMCANNON | Ammo_57x438mmBofors_HE | 120 | 5 |
| KT100MMCANNON | Gun_KT100MMCANNON | Ammo_100x695mmRCannonShell_HE | 100 | 6 |
| KTROCKETTurret | Gun_KTROCKET | Ammo_57mmRocket_HE | 120 | 6 |
| KTEMPMORTAR | Gun_KTEMPMORTAR | Shell_EMP | 15 | 4 |
| KT_FirefigherTurret | Gun_KT_Firefigher | Shell_Firefoam | 90 | 4 |

建筑上的 CompTurretFeed 替换主仓 CompRefuelable，枪上的 CompAmmoUser 持有唯一主仓。建筑在 SpawnSetup 完成后连接 CE TurretTracker，按组件实例为 CE TurretRegistry 提供枪、弹仓和装填状态。CE 的 WorkGiver_ReloadTurret 和 JobDriver_ReloadTurret 负责搬运、等待、补弹和中断清理。拆解时调用 TryUnload。玩家基地新造主仓空仓，外地图或非玩家新炮塔按 CE 惯例满仓。旧存档第一次生成时将原 fuel 的整数部分按容量上限迁移，随后使用 CE 枪内存档。重新放置沿用原余量。

关闭 CE 实物弹药后，常规主仓通过 CE 无实物装填工作补充。EMP 与灭火两组沿用 CE 迫击炮弹药规则，仍需对应炮弹。通用模式下 .50、步枪、中间威力步枪、机炮、霰弹与轻重炮分别使用 CE 对应类别，火箭和两种迫击炮弹继续使用表中物品。

SRA 的 Verb_ShootWithOffset 和 Verb_ShootSustained 执行原射击。可用性检查与 TryPrepareShot 通过后才允许原方法执行，原方法成功返回才调用 Notify_ShotFired。耗量直接取自 SRA 的 GetAmmoConsumptionCount。霰弹定义为额外 5 枚、perProjectile，故一次齐射扣 6 个 CE 库存单位，三次齐射扣 18。原定义缺少 consumeFuelPerShot，原生钢材主仓与这一声明有差异。霰弹炮的 CE 单次耗量提示显示当前弹种与数量。

满仓 84 可齐射 14 次。旧档 80 发按原数保留，部分装填或存档余下 1–5 发时，面板仍显示实数，装填优先级按不足一发处理。15 座塔的 CE 工作优先级在断电、关闭开关或 SRA 判为未启用时取 1，可用且主仓不足一次射击时取 9。CE 防御者的最近炮塔查询会把结果强转为 Building_TurretGunCE。原查询未给出任务且存在需补弹的本模块炮塔时，补查 100 格内可达的启用炮塔及 CE 炮塔，复用 CE 半仓阈值、紧急 CanReload 和 MakeReloadJob。

哨兵导弹型保留 12 发副仓，每钢材补 1。蟒蛇导弹型保留 60 发副仓，每零部件补 30。两者继续走 SRA 的同轴开火、独立停火、补给任务、枪口偏移和 NorthArc 制导。主仓缺弹或正装填时保留 SRA 的目标与转向，在索敌返回时清掉主炮预热，同时拦住零预热或旧档预热结束的 BeginBurst。原版蟒蛇只有主仓。

## 其余炮塔与原生机制

另外 15 座带内置枪的炮塔使用 UFHI 原供能或特殊装填。下表覆盖其中 12 座，其余 3 座见洲际部分。

| 建筑 | 供给与攻击路径 |
| --- | --- |
| KT203MMCANNON、KT381MMCANNON | 高级零部件分别补 4、2，保留普通弹、燃烧弹、强制偏移标记、分段爆炸及眩晕 |
| KTDOOMCANNON | 每发 2 个高级零部件，保留替代模式及两级子弹体 |
| KTLM | 钢材倍率 0.4，巡飞、再寻敌及分裂弹 |
| KT_missile、KT_Doom_missile | 零部件、高级零部件分别每件补 4，保留锁定、轨迹、尾迹及湮灭导弹子弹 |
| KT_protontorpedo | 电力，保留敌我判定、EMP 和 8 枚分裂弹 |
| KTNarcotic_MORTAR | 精神叶倍率 0.8，沿用麻醉气体 |
| KTTranquilizerTurret | 每钢材补 2，保留 BulletTranquilizer 伤害逻辑，接入落点危险度 |
| KTBEAMCANNON、KTLASERTURRET | 电力，沿用 Beam、SRA 多重光束、原穿盾标记与附加爆炸 |
| KT_Turret_Tachyon_Lances | KT_TurretGun_Tachyon_Lances 的原持续光束、路径伤害、敌我判定和采矿，锐穿 800 |

还有三种走建筑组件的防御设施。KT_Tesla 和 KT_Tesla_tower 将原生电极爆炸报告给 CE DangerTracker，器官和 EMP 效果由 SRA 处理。KT_LaserADSTurret 对地照射报告危险度。对空通过扩展 CompLaserADS 两个方法的弹体局部变量，让 SRA 同时筛选 Verse.Projectile 和未落地的 ProjectileCE。SRA 负责索敌、转向、每刻照射量、光束、火花、声音和冷却。原管理器按 Verse.Projectile 存储进度，CE 目标另用真实弹体的弱引用累计多塔照射量，达阈值后调用 CE 的 InterceptProjectile 完全销毁。该进度和原管理器一样只存在于内存中。

风灵的 CE 高抛目标以主伤害、二次爆炸和破片声明总伤害相加估算威胁。燃烧伤害乘爆炸半径（至少 1），毒气和死灵尘释放物取至少 20。上述权重为适配选择，仅供原生最低伤害门槛使用。纯烟雾、泡沫、照明弹在门槛为 0 时也排除。按本地 XML 名义值，81 / 120 / 155 mm 空爆得分为 1238 / 2850 / 2320，60 / 81 mm 燃烧为 27 / 72。实际拦截还依赖飞行时间、转向和 25 刻照射。

ProjectileCE_HeightFuse.Tick 在 base.Tick 返回后仍会检查引信。风灵调用 CE 完全拦截后，仅在确认该高度引信弹已销毁时清除 armed，并把 LastPos 收到 ExactPosition。CE 已将 landed 设为真，后续位置重合，上一高度大于起爆高度和当前高度小于等于起爆高度两个条件互斥。这样风灵可独立处理销毁后的残余检查，整包中 HeightFuseAirBurst 由 Shields 挂接。未照满的弹体仍由 CE 判定自然空爆。

### “Solar Flare” 快子光矛附火

玩家 17 项环境 Player.log 第 1627、1652、1675 行分别记录 Fire52155、Fire52682、Fire52706 传入空地图，堆栈覆盖首发和后续扫射。UFHI 1.7 的 KT_Turret_Tachyon_Lances 使用 KT_TurretGun_Tachyon_Lances 和 SRA.Verb_SRAShootBeam。原定义每轮 60 步，每步伤害 4000，附火和地面起火概率各 0.85，火势 0.55–0.85。

SRALib 1.7 的 HitCell 在伤害前检查 Spawned。ApplyDamage 在 IL_00ff 结算主伤、IL_0118 结算附伤，随后 IL_011f 仍用原目标调用 TryApplyBeamFire。Pawn.Kill 可在此期间让 Pawn 离图并转入尸体容器，原 Pawn 的 Map 为空，Destroyed 仍可为假。原版 CanEverAttachFire 允许这类可燃对象通过。TryAttachFire 先 AttachTo，再用目标自身的 Map 调 GenSpawn.Spawn。日志能确认空地图进入该调用，具体目标和离图原因未记录。

NativeImpacts.BeamFire 仅替换 TryApplyBeamFire 内 IL_005f 的 TryAttachFire 调用。SRA 已抽取附火概率和火势，传入的施放者为 caster。仅当施放者为 KT_Turret_Tachyon_Lances 且目标已离图或 Map 为空时返回。合法附火按原参数调用 FireUtility.TryAttachFire。地面分支用 caster.Map，仍可在墙体摧毁后点火。采矿分支在附火前返回。

修复前的 [脆靶基线](../qa/runs/20261227T070250Z-matrix-run-dvdxttd_/batch-0001/baseline.log#L25435) 和 [补丁记录](../qa/runs/20261227T070250Z-matrix-run-dvdxttd_/batch-0001/patched.log#L26757) 各 3 次完成 60 步、命中人靶、销毁 5 靶。每次都有 5 次移除后点火检查，postFireCalls 与 groundCalls 均为 3–5，六次的 detachedCalls 和 nullMap 均为 0。玩家报错的离图附火路径仍需专项覆盖。

## 洲际攻击

三座炮均保留 Comp_HNGT_GlobalBallisticAttack、WorldObject_GlobalAttackDevice、HighOrbitAttack 及其 TryLaunchRealProjectile。跨图按钮、选图、起射表现、飞行、落点和终端弹由 SRA 驱动。以下数字取自 UFHI XML。

| 建筑 | 远程起射次数 / 目标落点数 | 冷却秒 | 终端弹 |
| --- | ---: | ---: | --- |
| KT_510MMCannon | 3 / 3 | 60 | Bullet_KT_510MMCannon_II |
| KT_Massdriver | 1 / 1 | 120 | Bullet_KT_Massdriver_II |
| Turret_TripletTurbolasers | 18 / 18 | 20 | Bullet_TripletTurbolasers_II |

510 mm 主仓 60，每高级零部件补 2。SRA 会先查齐射总量，远程每发又自行扣 1，Verse.Verb.TryCastNextBurstShot 成功后还会按 consumeFuelPerShot 扣 1。桥接仅在该炮的单发耗量为 1 时取消 SRA 逐发扣量，保留 SRA 整轮检查及 Verse 的逐发检查、成功扣量。质量投射器主仓 10，每高级零部件补 1，远程由 SRA 扣 1。本地最小射程 499、最大 500，沿用上游限制。涡轮激光炮按 UFHI 洲际激光炮归类，电力供能，本地三发。其弹体含 PlasmaBlast，本模块仅接收原爆炸危险度，弹体、伤害值和电浆伤害定义均沿用上游。

质量投射器的上游说明限定跨图使用，Gun_KT_Massdriver 未设置 consumeFuelPerShot，Verse 默认值为 0。本图 BaseTryCastShot 以 requireLoadedAmmo=false 调用 TryConsumeEquipmentShots，跳过远程燃料组件。跨图 TryCastRemoteArtilleryFakeShot 传入 1、true，SRA 取得燃料组件并扣 1。两条路径与已有对照一致，沿用上游规则。

| 矩阵路径 | 基线燃料 | 补丁燃料 | 两侧结果 |
| --- | --- | --- | --- |
| 500 格本图极限射道 | [10→10](../qa/runs/20261227T072151Z-matrix-run-nkirewp1/batch-0001/baseline.log#L26287) | [10→10](../qa/runs/20261227T072151Z-matrix-run-nkirewp1/batch-0001/patched.log#L27768) | 1 枚 Bullet_KT_Massdriver，主墙 300 伤害 |
| 跨图打击 | [10→9](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0004/baseline.log#L25727) | [10→9](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0004/patched.log#L26980) | 本地展示 1 次、抵达 1 次、目标图 Bullet_KT_Massdriver_II 1 枚 |

## 穿甲与偏转

39 个专用弹体使用继承 ProjectilePropertiesCE 的属性类型，实体仍为原 Thing 类。下表是本次适配的默认值。锐穿参照四枪 60 / 60 / 75 / 90 与 UFHI 原生单发穿甲。MGX94D 缺少显式穿甲，按原版 8 伤 × 0.015 得到 0.12。钝穿按轻武器、重弹、光束和爆炸分别标定。白昼的 KTBeamBypassShields 继承游戏 Beam 的 Heat，沿用热穿 2 和穿盾标记。

| 攻击 | 锐穿 mm RHA | 钝穿 MPa |
| --- | ---: | ---: |
| 三联 12.7 mm / 哨兵两型 | 50 / 80 | 24 / 24 |
| 堡垒 / MGX94D | 90 / 12 | 18 / 12 |
| 狙击炮 / 蟒蛇两型 / 飓风 | 150 / 100 / 135 | 150 / 104 / 144 |
| 霰弹单丸 | 0 | 4.52 |
| 耀光直击 / 蓝色附爆 | 120 / 120 | 70 / 50 |
| 快子长矛 | 800 | 1600 |
| 质子鱼雷 / 共享分裂弹 | 120 / 120 | 140 / 80 |
| 203 / 381 mm 外圈 | 100 / 120 | 20 / 28 |
| 末日及 510 mm 外圈 | 120 | 40 |
| 末日 1500 / 500 伤子爆 | 200 / 120 | 600 / 200 |
| 麻醉气体 | 65 | 2 |

CE 将游戏 Bomb 改为 Blunt，继承它的弹头按各段基础伤害 × 0.4 取基础钝穿。末日两枚子爆采用各自分段的原始锐穿 2 和 1.2。快子长矛没有发射弹体，按原 4000 光束伤害 × 0.4 提供偏转压力。SRA 特殊伤害工人的原版护甲调用点仅对确认来源的炮塔爆炸与长矛走 ArmorUtilityCE。CE 的偏转算法、SRA 的部位、器官和伤害处理各自执行。

原生命中在 CE 偏转计算内临时传入实际弹体，返回时还原枪械来源，保留 CE 部分击穿副伤的空来源。爆炸按实际目标和爆炸实例匹配。光束与独立外圈仅给 CE 首次钝穿查询提供参数，避免借用母弹伤害作破片缩放分母。远程发射器和武器同时缺失时给 CE 提供来源以进入护甲计算，再还原存档来源。

## UFHI 设置与边界

KT_Weapon_Adjustment 的 DoingList 扫描到本模块 21 把 KT_weapon 炮枪，哨兵、蟒蛇各有两型共弹，得到 19 个默认弹体。连同 5 个替代弹、2 个同轴弹及 4 个专属子弹，共 30 个专用弹体、23 个有效伤害段。初始化及每次 Doing 后按基线重算伤害、穿甲和半径。穿甲倍率同步原生穿甲、CE 锐钝两项和 SRA 物理分段。CE 信息卡对有独立穿甲值的炮弹显示两项穿甲及原半径。EMP、眩晕、零伤布雷段和无标签枪保留自身规则。

- KTLM_BULLET_Splinter 与 KT_WLL 同为 25 伤、基础钝穿 10。KT_Bullet_Splitter_Gun_bulletLaunches 的 KTBLUEBomb 段读取 NativeArms 提供的共享参数，只有独立安装且收到上游原值 1.2 时才在该塔的爆炸实例内换算。Turrets 的 XML 和设置扫描均跳过两枚共享弹体。
- CE 危险度根据原生命中、爆炸和部分组件攻击上报。地图边缘或超大半径退回落点通知。原生瞄准、掩体、飞行、区域盾交互与制导继续生效。CE 三维弹道、沿途压制、BlockerRegistry 和 CE 世界炮击系统未接入。CE 的弹药自动装填机、第三方拦截器与跨模组 Harmony 执行顺序有待实测。
- 排除 KTPLASMAAC、KTPLASMACANNON、KTRAILAUTOGUN、KTRAILGUN、KTMEGARAILCANNON、KT_Turret_ElectromagneticCannon，以及主动护盾、无人机站、机械体和单兵装备。

## 静态验证

在仓库根目录执行 `python3 -B modules/Turrets/check_sra.py` 可只读检查工坊 SRALib 1.7。脚本用 ilspycmd 读取 IL，打印输入 SHA-256，逐个核对声明类型、实例方法参数和方法体内对应静态调用的完整签名与次数。`python3 -B modules/Turrets/build.py` 及整包 `tools/build.sh --all` 的 Turrets 步骤在编译前自动执行这项检查。通过后由 .NET 10 Roslyn 编译本目录 C#，引用 game、upstream/CombatExtended、UFHI 1.7 的 KT_Weapon_Adjustment 及工坊 Harmony、SRALib，输出 `mod/Assemblies/UFHI.Turrets.dll`。

### SRALib 调用点与模块顺序

发行版 SRALib SHA-256 为 `3dcefd59598971b33af3ca49e1fe62dc66be725bf66ce400a0a406180b6b74db`。以下偏移用于定位，检查依据为调用签名和次数。

| SRA 方法 | 原生调用 | 本版位置 | 预期次数 |
| --- | --- | --- | ---: |
| Verb_SRAShootBeam.TryApplyBeamFire | RimWorld.FireUtility.TryAttachFire | IL_005f | 1 |
| DamageWorker_AddInjury_NoDamageFactor.ApplyDamageToPart | Verse.ArmorUtility.GetPostArmorDamage | IL_0058 | 1 |

Harmony 应用补丁时，BeamFire 和 SpecialArmor 分别先检查传入的整段 IL。SraCalls.RequireSingle 在匹配为零或多处时抛出 InvalidOperationException，包含目标方法、模块名、MVID、预期调用和实测次数。原版静态方法签名解析失败时抛出 MissingMethodException。可用离线检查结果与报错的目标方法和版本比对，再查先执行的转译器是否改写了调用点。

附火仅替换原指令的操作数。护甲路径中 Turrets 以 Priority.First 且显式先于 Arms 执行，匹配本模块的爆炸或光矛时进入 CE。NativeArms 的猫娘磁轨弹和 Gear 的 UFC_SA_cut 近战各有独立条件，Gear 仅在该伤害定义存在时启用。三个分支都将入口标签移到条件判断，保留七个原参数及下一个分支所需的原版调用。命中分支后跳过其余判断，未命中时由 Priority.Last 的 Arms 接管，依来源走 CE 或回到原版护甲。检查次数以每个转译器收到的 IL 为准。

本次源码复核以 Roslyn 在内存独立编译 Turrets，并静态核对上述四模块的分支、优先级和回退路径。对两处发行版 IL 文本分别移除、复制调用、改成取函数指针、改变调用签名和改变外层方法签名，离线检查均拒绝，单独移动偏移通过。当前修订待统一重编及实机复测。

首轮加载记录中 b76b6f58 版在 Bootstrap.PatchAll 阶段中断，Turrets 已登记 17 条，缺少 NativeShot。对应 Harmony 3.0.0.0-rc.11 的 PatchTools.GetPatchMethod 会按名称回退查找 Prepare，导致射击前缀提前接收到空的 Verb。改名 BeforeCastShot 后，程序集内按名称命中的辅助回调只有 LaserAds.TargetMethods 与 TurretSettings.TargetMethod。矩阵 b9a17c4d 版实际登记 32 条。此次增加 BeamFire 后，静态预期为 28 个方法、33 条挂钩，含 15 个前缀、11 个后缀、6 个转译器和 1 个终结器。

离线将 1.7 防御建筑目录和本模块 AmmoSet 合并，以 xmllint 验证每条 XPath 的命中数并在内存应用补丁。标准与通用模式分别通过 88 和 98 项操作。核对了 30 组建筑与内置枪、15 个单主仓及耗量整除、13 组弹药及 CE 制作配方、39 个专用属性、原 Verb 与扩展、默认和多段穿甲、三条世界对象及终端弹引用。该检查覆盖原始 XML，游戏继承解析、运行时加载及联动效果待验。

## 独立测试场景

### 附火与跨图消耗回归

1. 确认 TryApplyBeamFire 上仅有一条 Turrets 的 BeamFire 转译器。让光矛首发和后续扫射分别命中会留下尸体的可燃敌人，在路径和终点各布置多名。用调试器在 AttachBeamFire 记录目标 Spawned、Destroyed 和 Map。至少捕获一次已抽中附火且目标 Map 为空的调用，确认该次在 AttachTo 前返回，后续扫射完成，日志无空地图生成 Fire。
2. 以能承受一跳的在图可燃人靶作阳性对照，确认抽中附火后原 API 收到同一目标、火势和施放者。另测 1 HP 木墙摧毁后地面起火、矿物产出、60 步扫射伤害与光效。对照其他 SRA 光束，检查附火按原参数执行。
3. 质量投射器用 10、1、0 单位燃料分别走跨图按钮，记录起射、余量、世界对象及终端弹。成功应扣 1，空仓应拒绝。另在已清理的 500 格射道复核本图单发与上表一致，记录两侧余量。

### 启动与首发回归

分别核对 core11 和 full17 下的 ApplyDamageToPart。选用同一 SRA 伤害工人处理的炮塔爆炸、快子光矛、猫娘磁轨终爆、Arms 弹体和四模块均未认领的伤害作对照，full17 加测 UFC_SA_cut。按每次到达护甲调用的部位记录分支和结算次数，检查对应分支只结算一次、其余来源能进入原版回退。

1. 单独加载 Turrets 和整包加载时均核对 Bootstrap 初始化、设置同步及信息卡。按 owner `rimdev.ufhi.ce17.turrets` 统计挂钩。NativeShot 应有 5 条，SRA.Verb_ShootWithOffset.TryCastShot 上的 BeforeCastShot 和 Fired 各一次，另有 Available、ShotgunCost 和 RemoteFuel。
2. 对比主炮单射、持续射击、霰弹齐射与同轴射击。检查主仓只在原方法执行且成功时扣 1 或 6，失去视线、装填中、弹数不足、其他前缀跳过原方法及副仓射击时主仓零扣弹。
3. 在起爆高度上方、恰好到达和越过高度时完成风灵照射，检查成功拦截后破片与爆炸次数均为零。对照组差一刻未照满，检查正常空爆一次。整包同时检查护盾边界拦截，HeightFuseAirBurst 的 Shields 挂钩为 LiveFuse 和 AtBurstPosition，Turrets 在该方法上的预期条数为零。

### Neon 复审回归

1. 用 60、90、125、250 锐甲及超过 800 的测试靶分别触发部分击穿与全偏转。记录快子每跳有无 CE null verb 警告、两级末日子爆的钝穿及原生实弹全偏转伤口的枪械来源。单独核对白昼热甲与耀光锐甲。
2. 同场发射 KT_Splitter_Gun 和质子鱼雷，比较同枚 80 伤子弹的 KTBLUEBomb 段、偏转缩放及 EMP 段。分别只改伤害、穿甲、半径，再重复应用、恢复默认并带非默认设置重启。检查 203 / 381 mm、末日替代模式、巡飞、同轴弹、耀光附爆、CE 信息卡和无标签枪。
3. 风灵阈值取 0、20、30 和高于各弹得分的值。混入 60 / 81 mm 燃烧、三种高度引信空爆、毒气、死灵、带二次爆炸的高抛弹、烟雾、照明与泡沫。比较单塔、双塔合照、临界高度完成照射和差一刻未完成。成功拦截后检查残余破片、重复爆炸和日志，漏过的引信应自然起爆。
4. 霰弹满仓连续射至第 14 次齐射，旧档 80 发射 13 次后检查余 2，补 4 发再射一次。混放断电、拉闸、启用、部分装填和原 CE 炮塔，检查工作优先级 1 / 9 / 5、半仓紧急补弹、不可达及已预约目标。
5. 哨兵导弹型、蟒蛇导弹型在主仓空或装填中保留满副仓。观察主炮预热饼、开火通知、同轴锁定与转向，分别在预热、持续连射及恢复供弹时存读档。

### 全链路回归

1. 分别启用标准弹、通用弹及关闭实物弹药。建造和放置主仓炮塔，检查信息卡、制作、搬运、部分补弹、途中取消、恢复、拆解和重新安装。核对 EMP 与灭火弹在关闭实物弹药时的供给。旧存档选空仓、半仓、满仓及已打包炮塔，连续读写两轮，确认余量只迁移一次。
2. 逐发记录哨兵、三联 12.7 mm、狙击炮和金属风暴的枪口、弹体数、成功返回及余量。强制失去视线、断电和目标消失，检查失败尝试零扣弹。霰弹分别放 5、6、18 个库存单位，核对 0、1、3 次齐射及每次 6 枚原弹丸、EMP 附伤。
3. 两种蟒蛇与飓风在持续射击中击倒首目标并转火，记录余下连发、后坐与原命中特效。两种带导弹的塔分别耗尽主仓、副仓，测试各自装填、停火、锁定目标死亡、重新寻敌和在途存读档。
4. 100、203、381 mm、末日炮及火箭在发射前切换模式，核对穿爆子弹、燃烧、眩晕、连锁爆炸或 IED 归属。比较无甲、重甲、建筑、矿石、护盾和空地。按原分段记录伤害、护甲调用、音画和 CE 危险度，检查重复结算。
5. 巡飞弹与质子鱼雷分别和单兵共用弹同场发射，核对各自穿甲、敌我识别与子弹数。虚鲸、坠星测试移动目标、遮挡、锁定图标、尾迹、分裂与目标死亡。麻醉、EMP、灭火检查消耗物、状态及泡沫。
6. 510 mm 分别留 2、3、6 发检查跨图门槛和余量，比较本地三连射。质量投射器检查单发、厚岩顶及弹坑。涡轮激光核对本地 3 发与远程 18 发、EMP 子弹和热浪。跨图在预热、起射、世界飞行及目标图落弹中存读档，并测试断电、取消、发射塔损毁和目标图卸载。重点检查 SRA 起射失败后仍投递载荷的上游回退路径。
7. 双特斯拉、白昼、耀光和快子长矛检查器官、友军、采矿、穿盾、路径伤害和原光效。多座风灵同时面对原版、CE 高抛、友军和低平弹，检查索敌、合并照射、单次拦截、冷却和对地模式。检查边缘爆炸越界与大半径性能。
8. 单独加载本模块与整包加载分别检查 Harmony 日志，尤其是其他模块也挂接 SRA 特殊护甲调用点时。用排除的电浆和磁轨炮作对照，核对其枪、弹和装填。
