# UFHI 1.7 × CE · 单兵、机体和技能

2026-12-27，按本地 `upstream/UFHI/1.7`、`upstream/CombatExtended` 17.8.0.0、`upstream/CE-source` 和 `game` 1.7.5041 rev1065 核对。验证仅限 XML、源码、DLL 元数据与 IL、独立编译。下面的数值是默认设置下的设计值，场景是待执行的验收方案。

## 交付与范围

- `mod/Defs/Arms/Ammo.xml` 为每把有弹匣的枪定义单一 CE 补给链接。`mod/Patches/Arms/Weapons.xml` 处理枪械标签、单兵及挂载 Bulk、射程、弹匣和通用弹药，`Projectiles.xml` 处理本体弹体和实际伤害段，`Support.xml` 处理自由电子激光与可选 Odyssey。
- `modules/Arms/` 包含五个 C# 文件、独立编译脚本和离线 XML 生成与检查脚本。运行时程序集为 `mod/Assemblies/UFHI.Arms.dll`，Harmony ID 为 `rimdev.ufhi.ce17.arms`。
- 本体 24 件单兵武器中，23 件有 CE 弹匣，飞刀使用原生一次性投掷和回收。机体 13 个武器 Def，背包自卫炮 1 个。另含动力甲 120 mm 和 EMP 电浆炮、2 个机体发射技能、5 种空袭、轨道激光、2 个背包导弹技能、点防御及跳跃、冲刺固定撞击。桃木加特林随 `fxz.moelotlzombie.update` 增加 1 枪、1 弹匣和 1 弹体。
- MG-142 按机枪处理，101% 步枪借用 ECT 制导类，巨镰由 Arms 处理机枪模式。战争践踏实际是先锋的 SRA 挂载射击。建筑炮塔、洲际炮、盾、近战工具和防具属性归其他模块。
- 龙骑兵拓展 KindSeal.MobileDragoon 的 KTMD_Apparel_ShoulderCannon 使用 Proj_203mm。这枚弹单列，沿用 1.7 原生静态动词每次施放一发的行为。

### NativeArms 逐项核对

对照 `UFHICE_NativeArms.xml`、`UFHICE_NativeAmmo.xml`、`Source/NativeArms/` 和 `UFHICE.NativeArms.dll`，下表每个主弹均有 NativeShot 和锐钝穿。十把枪的 Magazine 各指向一条原弹体链接。另三件分别走一次性动词或挂载逻辑。

| 武器 Def | 原弹体 Def | Bulk | 容量或发射方式 |
|---|---|---:|---|
| KT_Pistol | Bullet_KT_Pistol | 2 | 60 |
| KT_SMG | Bullet_KT_SMG | 3 | 90 |
| KT_HSMG | Bullet_KT_HSMG | 4 | 75 |
| KT_AR | Bullet_KT_AR | 6 | 90 |
| KT_Plasma_Pistol | Bullet_KT_Plasma_Pistol | 4 | 12 |
| KT_Plasmagun | Bullet_KT_Plasmagun | 8 | 24 |
| KT_Splitter_Gun | KT_Bullet_Splitter_Gun | 12 | 4 |
| KT_HPLASMA | KT_HPLASMA_Bullet | 16 | 90，持续射击 |
| KT_HPLASMA_Grenade | KT_HPLASMA_Bullet_II | 16 | 6 |
| KT_SealRailgun | KT_Bullet_SealRailgun | 18 | 6 |
| KT_Analnail | Bullet_ElectromagneticCannon | 24 | Verb_ShootOneUse |
| KT_BIO_CATGIRL_Grenadelauncher | KT_Bullet_BIO_CATGIRL_Grenadelauncher | 12 | 机载 |
| KT_BIO_CATGIRL_Railgun | KT_Bullet_BIO_CATGIRL_Railgun | 14 | 机载 |

NativeArms 的 BlastArmor 识别分裂炮和重电浆榴弹的 `_bulletLaunches` 子弹及 KTBLUEBomb 实际物理段，锐 / 钝为 120 / 80 和 80 / 50。GuidedArmor 将猫娘磁轨末爆 KTBomb_EMPTY_20P 的 SRA 护甲调用送入 CE。二者均由 NativeArms 处理，Arms 只接收 NativeRound 及下文列明的特殊来源。KT_Bullet_shield_overloader 是共享 EMP 子弹。动力甲的 Proj_plasmabullet 和先锋战争践踏由 Arms 补齐。

## 单兵参数

以 [基础激光方案](laser-balance-v1.md) 的 AR-210 伤害 21、锐穿 90、钝穿 18、射程 55 为参照。机枪用长点射和转火，精确武器用较高的锐穿，爆炸保留原半径、实际分段、伤害衰减及伤害工人。表中“伤害 / 锐 / 钝”按主要伤害列出。CE 将核心 Bomb 改为 Blunt，继承该类别的爆炸直接用钝穿。锐伤的钝穿供 CE 转钝。补给省略 `Ammo_` 前缀，容量按一次成功射击扣一单位，时间单位为秒。

| Def | 伤害 / 锐 / 钝 | 射程 | 连发 | Bulk | 容量 / 换弹 | CE 补给 |
|---|---|---:|---:|---:|---|---|
| KT_Mininggun | 50 / 65 / 25 | 18 | 1 | 10 | 12 / 4 | LaserChargePack |
| KT_LMG | 28 / 99 / 24 | 64 | 30 | 9 | 120 / 4.5 | LaserChargePack |
| KT_HMG | 28 / 99 / 24 | 80 | 45 | 14 | 180 / 6 | LaserChargePack |
| KT_Sniper | 76 / 125 / 36 | 140 | 1 | 10 | 10 / 4.5 | LaserChargePack |
| KT_WLL | 100 / — / 40 | 90 | 1 | 12.5 | 4 / 5 | 50mmRocket_HE |
| KT_MG142D | 15 / 72 / 20 | 65 | 100 | 16 | 100 / 5 | 6x24mmCharged |
| KT_HEAVYLASERCANNON | 150 / 135 / 55 | 90 | 1 | 15 | 6 / 6 | LaserChargePack |
| KT_DoomLauncher | 2500 / — / 1000 | 70 | 1 | 22 | 1 / 6 | ChargedRocket |
| KT_Boltgun | 45 / — / 28 | 62 | 6 | 10 | 24 / 4.5 | 20x42mm_APHE |
| KT_Tranquilizer | 2，麻醉 | 39 | 10 | 9 | 50 / 4 | Dart_Venom |
| KT_SealMG | 60 / 150 / 55 | 88 | 16 | 20 | 64 / 6 | 8x35mmCharged_AP |
| KT_SPEAR | 120 / 130 / 46 | 75 | 1 | 10 | 12 / 4 | LaserChargePack |
| KTLaserArraygun | 24 / 105 / 19 | 30 | 45 | 10 | 90 / 5 | LaserChargePack |
| KT_WSGW | 450 / — / 180 | 500 | 1 | 35 | 1 / 6 | ChargedRocket_BB |
| KT_BoltgunP | 80 / — / 42 | 85 | 2 | 12 | 12 / 4.5 | 25x40mmGrenade_HE |
| KT_Special_SMG | 25 / 85 / 21 | 55 | 6 | 4 | 60 / 3.5 | 6x24mmCharged |
| KT_Bow_Great | 20 / 70 / 22 | 50 | 80 | 5 | 80 / 4 | GreatArrow_Steel |
| KT_SKGUN | 78 / 125 / 36 | 65 | 3 | 12 | 45 / 5 | LaserChargePack |
| KT_Assassingun | 200 / 180 / 85 | 16 | 2 | 3 | 2 / 3 | 12Gauge_Slug |
| KT_101Rifle | 120 / 125 / 55 | 120 | 1 | 7 | 8 / 4 | 8x35mmCharged_AP |
| KT_Rumbler | 120 / — / 48 | 110 | 3 | 11.5 | 3 / 5 | Shell_HighExplosive |
| KT_SniperII | 200 / — / 80，追踪弹 400 / 155 / 85 | 500 | 1 | 10 | 6 / 5 | 8x35mmCharged_AP |
| KT_Sniperknife | 120 / 110 / 45 | 40 | 1 | 1 | 投掷回收 | 原物 |
| KT_LaserDMR | 72 / 120 / 32 | 100 | 3 | 10 | 36 / 4.5 | LaserChargePack |
| KT_MoeLotl_Gatling（可选） | 8 / 40 / 12 | 55 | 20 | 16 | 100 / 4 | LaserChargePack |

手持舰炮使用压缩弹药的设定，选占用 5.6 Bulk 的 BB 充能火箭。麻醉针借用 CE 吹箭物资，命中仍调用 BulletTranquilizer 的麻醉效果。追迹者两种模式共用一个弹匣，切换由 SRALib 控制。

**M-26 供弹**　UFHI 指定三连发 80 mm 迫击炮。CE 的 80 mm S-8 是火箭，最接近的迫击炮弹是 `Defs/Ammo/Shell/81mmMortar.xml` 中的 81 mm 高爆弹 `Shell_HighExplosive`。CE 的 50 mm 和 60 mm 迫击炮组在通用模式下也归入 81 mm。M-26 常规与通用模式均用该物资，标签随 CE 切换。原弹体 Bullet_KT_Rumbler 保留北向弧线、烟迹、毒气和半径 4.5 的衰减爆炸。

**实物弹药开关**　CE 的 CompAmmoUser.UseAmmo 读取当前 AmmoSet。Arms 全部 23 把基础枪及可选桃木加特林的弹组使用默认的 `isMortarAmmoSet=false`。关闭实物弹药后仍扣仓数、执行换弹，装填走 CE 虚拟补满分支。CE 自带迫击炮弹组及炮弹物资各有独立例外。旧档 M-26 装有 50 mm 弹时，从存档字段 currentAmmoInt 辨认原物资，避免关弹药时 CurrentAmmo 返回空导致误换。实物模式下旧弹可射完或退出，下次装填选 81 mm。

**重武器负载**　按 CE 的 Stats_Pawns_Inventory.xml 取体型 1、移动正常、无装备加成的基础值 20 Bulk、40 kg。StatPart_LoadedAmmo 将匣内质量计入枪重，匣内体积乘默认系数 0。两枪空重各 15 kg。枪体 Bulk 按基础容量至少能携一发备弹、以 0.5 为步长向下取整。表中每格为 kg / Bulk，仅计武器与实弹。

| 武器 | 散弹单发 | 满仓 | 满仓加一发 | 满仓加一整匣备弹 |
|---|---:|---:|---:|---:|
| M-26 | 5.27 / 8.17 | 30.81 / 11.5 | 36.08 / 19.67 | 46.62 / 36.01 |
| WLL | 4.5 / 7.07 | 33 / 12.5 | 37.5 / 19.57 | 51 / 40.78 |

满仓另携一整匣需要同时增加负重和体积容量。即使按 30 Bulk、40 kg 计算，两枪满仓后也各只能再带一发，限制来自重量。

**通用弹药。** 依据 CE 的 similarTo 与 ammoClass 匹配，在载入 XML 时按 genericAmmo 切换以下八把枪的单一链接和标签。读档按当前链接恢复弹种与选择，保留仓内数量。表内省略 Ammo_。

| 武器 | 常规补给 | 通用补给 |
|---|---|---|
| KT_MG142D、KT_Special_SMG | 6x24mmCharged | RifleCharged |
| KT_SealMG、KT_101Rifle、KT_SniperII | 8x35mmCharged_AP | RifleCharged_AP |
| KT_Boltgun | 20x42mm_APHE | LauncherGrenade_APHE |
| KT_BoltgunP | 25x40mmGrenade_HE | LauncherGrenade_HE |
| KT_Assassingun | 12Gauge_Slug | Shotgun_Slug |

上游 KT_LMG 和 KT_HMG 实际都发射 Bullet_KT_HMG。保留该共享引用，未启用闲置的 Bullet_KT_LMG。按 60 tick/s、全命中、忽略换目标和走位，整轮周期分别为 1.3 + 1.7 + 29×6/60 = 5.9 秒、1.8 + 2 + 44×5/60 ≈ 7.47 秒。四轮一换弹，摊入换弹的理论 DPS 分别为 119.6 和 140.5。单层锐防 80 时每发余锐伤约 5.37，锐防 100 时为零。转钝、损甲和多层传播另计。

## 机体、装备与支援

机体与背包由原持有者管理开火、转向与补给。挂载保留原射程、选敌和弹药逻辑。下表的 Bulk 为武器自身的设计值，顺序与武器列一致。虚拟挂载按本体的 0 或 0.1 名义质量定值。Gear 独立处理 ToolCE 和 ToughnessRating。

| 来源 | 武器与入口 | Bulk | 实际伤害 / 锐 / 钝或特殊效果 |
|---|---|---|---|
| AG 坦克 | KT_AG_TANK_Turret、KT_AG_TANK_turret_AAGUN、KT_AG_TANK_turret_Rocket、KT_AG_TANK_LMG | 40、32、36、12 | 120 / — / 58，42 / 100 / 40，火箭实际爆炸 60 / — / 32，24 / 60 / 19 |
| 先锋 | KT_Main_battlewalker_main_gun、KT_Battle_walker_main_autogun、KT_Battle_walker_main_gatling_gun | 60、42、48 | 300 / — / 120 并发射 AG 主炮子弹，55 / — / 34，48 / 115 / 45 |
| 先锋副武器 | KT_Main_battlewalker_machinegun、KT_Main_battlewalker_EMPlauncher | 14、16 | 36 / 85 / 30，EMP 100 半径 8 |
| 战争践踏 | KT_Main_battlewalker_war_tramples | 0 | 500 / 180 / 200，射程和半径均为 2，隔 1 tick 连发 2 枚，仅敌对、随距离衰减 |
| 猫娘、无人机 | KT_BIO_CATGIRL_Machinegun、KT_BIO_CATGIRL_ghost_turret、KT_Drone_Ghost_gun | 12、0.1、6 | 30 / 95 / 32，19 / 60 / 16，14 / 45 / 12，保留 EMP 与眩晕 |
| 武天使 | KT_JETPACK_TURRET_GUN → KT_JETPACK_TURRET_Bullet | 0.1 | 65 / 90 / 32，75 格，4 连发，间隔 18 tick，SRA 顶置炮与多爆炸 |

| 来源 | 技能与入口 | 实际伤害 / 锐 / 钝或特殊效果 |
|---|---|---|
| 机体技能 | KT_AGT_AP、KT_doommissile | 1500 / 225 / 180，1800 / — / 720。原 8、16 充能，冷却 30000 tick |
| KT_Powerarmor | Verb_LaunchProjectileStatic → Proj_120mm | 250 / — / 100，射程 20–70，高抛，半径 2.5 |
| KT_Powerarmor | Verb_LaunchProjectileStatic → Proj_plasmabullet | 100 / 130 / 40，射程 35，平射，KTBLUEBomb 半径 3.5，前置生成 KT_Shell_EMP_small |
| 背包导弹 | Ability_BezierMissileLaunch 与 _II | 180 / — / 72。每次技能消耗 1 充能，原生生成 16 弹及着火、眩晕。分别 4、2 充能，30000 tick 补充 |
| 背包战斗模式 | TurbojetJump_Ability、TurbojetDash_Ability | 原 25 钝伤，直接撞击钝穿 16，落地区域爆炸钝穿 10。只调两个原方法的固定 Blunt 穿甲常量，工具攻击、击退和眩晕走原路径 |

**动力甲。** 两个手动动词经原 CompApparelVerbOwner 的 AllVerbs 出命令，共用 CompApparelReloadable 的 8 格，每格 25 钢，基础装填 30 tick。Verb_LaunchProjectile.TryCastShot 在生成并强转 Verse.Projectile 前调用 UsedOnce。四枚 BaseIncendiaryProjectile_KTarmor 子弹均显式恢复 Projectile_Explosive 及原来的无衰减设定，避开 CE 对 BaseGrenadeProjectile 的改类。爆炸仍由 Projectile_Explosive.Explode 传递实际武器、弹体、穿甲及生成物。电浆弹上游两次声明 stoppingPower，补丁去除首值 5，保留末值 1.5。EMP 小弹自身定义半径 1、引信 30–60 tick，触发时机由原 CompExplosive 控制。

**点防御。** 普通 TurbojetBackpack 的自卫炮授予节点在上游为注释。TurbojetBackpack_Armed 与 TurbojetBackpack_kindseal 的 CompInterceptorSystem 分别按 720、480 tick 哈希间隔扫描。原组件要求穿戴者在图、未倒地、已征召且主动防御开启。搜索范围为同图露天的敌对高抛弹。该组件没有距离上限、独立能量字段或额外冷却，导弹技能的充能与护盾能量分别由各自组件管理。

PointDefense.cs 在原 TryFindAndIntercept 的同一轮扫描中加入 CE 候选。要求实际 ProjectileCE 和 ProjectilePropertiesCE、高抛、非瞬时、真实高度大于零，坐标在图，排除已落地、延时待爆和有屋顶的目标。敌对性取发射者，读档丢失发射者时取 CE 保存的 LauncherFaction。原 engagedTargets 和在途拦截弹的 intendedTarget 共同去重。每目标一发，混合来袭共享一次发射音。

原 LaunchInterceptor 参数类型为 Verse.Projectile。仅在同步调用期间向两个 LocalTargetInfo 构造点传入 CE 实体，沿用原导弹的 intendedTarget 存档引用。SetInterceptTarget、InitializeBezier、Tick 和 DoIntercept 经同一目标读取逻辑处理。速度 150、贝塞尔曲线、尾迹、距离平方小于 2.25 的接触判定、火花、声音及自毁由原导弹执行。接触 CE 目标时调用其 InterceptProjectile，使用真实位置与 destroyCompletely=true。目标提前落地、消失或转为友方时走原失锁自毁分支。

**与风灵、偏转盾竞争同一枚 CE 高抛弹**　三个系统可以同时追踪。按本地 DLL 与模块源码，三条拦截路径均未直接调用 Messages.Message。发射音、照射火花、盾面反馈和成功命中音各有独立触发条件。

- 背包先命中时，接触前再次确认目标仍在空中。仅该弹上的原版 CompExplosive 标记为 destroyedThroughDetonation，阻止 PostDestroy 触发 explodeOnDestroyed。CE 将弹标为 landed、归零 ticksToImpact 并 Vanish，跳过 Impact、组件爆炸及破片。导弹随后自行销毁。导弹在自身 Tick 内处理，Verse.TickList 跳过已销毁目标，后续高度引信失去执行机会。
- 风灵先完成照射或盾先吸收时，导弹读到失效目标后自毁，跳过接触音和火花。风灵有原生拦截音，护盾吸收高抛弹时可额外播放爆音。核对爆炸应计实际 Explosion、ExplosionCE、破片和伤害事件。风灵的 CE 分支直接调用 InterceptProjectile，若第三方弹体自带原版 explodeOnDestroyed 组件，该模块仍需单独核对。
- 盾返射沿用同一枚弹及原 launcher，按原有敌对关系继续判断。返射成功已结算一次盾命中，之后的有效拦截属于后续飞行。CE 的 ExactPosition setter 对图内坐标同步写入 Position。背包用 ExactPosition 所在格查屋顶。返射后的正常同 tick 路径没有审查所述的一格延迟。

五个 KT_FlyOver_*_Attack 由原芯片、CompAbilityEffect_SpawnFlyOver、GroundStrafing、SectorSurveillance 和 ShipArtillery 执行。

- Bomber 的有效段为 250 锐穿 135 加 EMP 60。AX 机炮 90 钝穿 40，火箭先 EMP 60 再 200 锐穿 120。AX_5000KG 先 EMP 800 再 8000 锐穿 300。
- Supportship 复用轰炸机弹及两种舰炮弹，舰炮分别 150 钝穿 75、50 钝穿 25。Super_Destroyer 仍投放 KT_Orbital_FirePower_Incoming。Skyfaller 传入空发射者、空武器、空弹体，按专用伤害类型 KTBlueBomb_50P 和半径 10 定位，CE 计算时传入原空降物 Def 和锐穿 180。默认伤害 50×15 = 750，转钝基础穿甲 300。
- KT_Communication 与 KT_Communication_tower 仍调用 FreeElectronLaserBeam。将其专用 FreeElectronLaserFlame 标记为 CE 环境热伤，Def 默认热穿与光柱参数均为 1.5。CE 的倍率按 1 + 热穿 − 覆盖热防之和限制到 0–1。保留每 tick 50 次、半径 15、500–1000 伤害区间、尸体分支、火焰及熔融流程。
- Odyssey 存在时处理 4 个直接爆炸弹头和 7 个 SRA 弹体。HeavyHE、Area_bullet、Precision_Bullet 的钝穿为 400、400、2000，Orbital_Narcotic_Bullet 锐穿 65，转钝基础穿甲 0.8。轨道轰炸钝穿 1200，毒气弹物理段锐穿 60，焚心锐穿 200，末日弹钝穿 48000，三级子弹锐穿依次 250、210、180。保留原预处理、器官目标、毒气、弹坑、子弹链、世界地图打击及能力选择。

## 衔接位置与限制

**战术 AI**　CE 在 Verb.TryStartCastOn 通过 CanHitTarget 后、进入预热前插入 CheckReload。Arms 在该方法返回时只对本模块持有者的主枪原生射击动词补调 TryStartCastChecks，传递原目标和目的地。有弹时 CE 也能评估战术换枪。普通作业空仓后，CompReload 有备弹时安排装填，实物模式无备弹时请求切换可用武器。管理器拒绝后立即结束本次尝试。缺少阵营、库存、管理器或 CE 略过检查时，空仓仍阻止射击，普通作业回退到 TryStartReload。射出最后一发后沿用 CE 的即时换弹和缺弹策略，并排除正在换弹、拾弹、切枪的作业。

CE 的 IJobDriver_Tactical 会短路管理器内的检查，TryStartReload 也直接返回。Arms 在这类作业中仅拦空仓，换枪与收尾交由 CE。JobDriver_AttackOpportunistic 在需要时先用 ReloadEquipedWeapon 装实弹，通常只攻击一次。AttackStatic 在空闲且达到次数后成功结束，空闲且尝试失败时以 Incompletable 结束，完成动作换回原枪。静态路径未见持续空转。

1. CE 的 GunAutoPatcher 会接管部分普通 Bullet 和 Projectile_Explosive。具体枪上添加 Patched 标签，保留原 Verb、SRA 多弹种属性、持续射击组件、枪口偏移、原精度、预热、冷却、音效和渲染。另在巨弓箭上恢复被 CE 从 BaseProjectileNeolithic 改写的 Bullet。
2. Ammo.cs 核对 UFHI_Arms_ 加完整枪名、唯一原弹体链接、NativeRound、主武器动词及持有者，排除炮塔。在原 Verb_Shoot 或 SRA.Verb_ShootWithOffset 的 TryCastShot 前检查 CE 弹匣，原方法执行并返回成功才 Notify_ShotFired。SRA.Verb_ShootSustained 继承后一路。命中与落空均消耗，子弹、爆炸、持续效果不重复计数。换弹任务只由在图且仍持枪的角色触发。巨镰切换前仅对当前 LinkedWeapons 中由同一角色持有、已装实弹的 KT_SealMG 调用 CE 退弹。巨镰磁轨和重电浆两模式由 NativeArms 的 Magazine 处理。
3. NativeRound 继承 ProjectilePropertiesCE，挂在原弹体的数据节点。原生飞行和命中读取 armorPenetrationBase，SRA 多爆炸与光束另读扩展中的 armorPenetration。狙击、矛枪、重激光的附加爆炸穿甲分别 72 锐、25 钝、95 锐。WLL 的 8 枚子弹与 KTLM 的 6 枚共用 KTLM_BULLET_Splinter。仅 KT_WLL 发射且伤害为 Bomb 时，在 GenExplosion.DoExplosion 入口、原生盾扣能前，按伤害、穿甲、半径倍率调整此次入参，基础值为 25、10、1。共享 Def 保留原值。
4. Armor.cs 从当前爆炸和命中对象或武器的实际动词解析弹体，只在 CE 按值接收的 DamageInfo 内传递弹体并在返回时恢复来源。CE 用此读取钝穿。SRA 的 DamageWorker_AddInjury_NoDamageFactor 直接继承 DamageWorker，单独将该工人中命中本模块的护甲调用送至 ArmorUtilityCE。部位、器官规则、承伤减免穿透、传播和伤口由 SRA 处理。未额外调用 Launch、Impact 或 TakeDamage。
5. Settings.cs 跟随 KT_Weapon_Adjustment 的 SimpleClass.Ado.Doing 及其实际武器字典，依据初始值更新锐钝穿和 SRA 物理段的伤害、穿甲、半径。追迹者默认弹登记后，从同一动词的 alternativeProjectiles 确认二模式，按原始 400 / 155 / 85 同步基础伤害、基础穿甲和 CE 双穿。WLL 子弹只随母弹的登记生效。其余机载、技能与空袭沿用上游登记范围。Impacts.cs 在原弹着点和爆炸通知 CE DangerTracker，范围可能越界时只通知中心。
6. 原生射击路径没有 CE 三维飞行、沿途压制、CE 瞄准与射击模式。CE 常规弹药面板会按伤害乘 0.4 估算爆炸钝穿，不能完整展示自定义爆炸、光束直击和追迹者第二模式。点防御扩展只覆盖原扫描时刻仍在飞行的 CE 高抛弹，短航程炮弹可能在两轮扫描之间落地。
7. 超级驱逐舰的空降炮击、Odyssey 直接麻醉弹都缺少源弹体。DirectDeflection 在 CE GetDeflectDamageInfo 第一次读取穿甲数据时补入伤害 × 0.4 的钝穿，沿用 CE 对部分穿透的折算。直接麻醉弹限定无武器、无弹体、KT_Narcotic_gas、半径 6、伤害 2、穿甲 65。建筑麻醉迫击炮有源弹体，伤害 5。两种直接命中的识别依赖本版参数。转钝、背包固定撞击和 SRA 护甲桥依赖当前 IL 结构。Harmony 实际挂接、旧档读写、AI、换弹衔接、视觉与声音均待运行验证。

## full17 收尾核对

以下实测值来自修复前的既有记录，顺序为基线 / 当时的补丁。主版异常看首栈，复测与专项按 active.csv 的分组及行号回查，保留原 FAIL 和 BLOCKED。各组探针版本见[对账报告](../qa/runs/20261227-full17-close-jBtnCuGD/report.md)、[动作明细](../qa/runs/20261227-full17-close-jBtnCuGD/active.csv)、[复测异常](../qa/runs/20261227-full17-close-jBtnCuGD/exceptions.csv)和[主版首栈](../qa/runs/20261227T070032Z-matrix-merge-7gukzxwm/first-stacks.md)。

**龙骑兵肩炮**　active.csv 第 415 行，两侧各尝试 4 次，充能 4 → 0，成功及发射均为 0。first-stacks.md 第 449 行记录 Verb_LaunchProjectile.TryCastShot 的强转失败。游戏 IL 中 UsedOnce 在 GenSpawn.Spawn 和强转之前。3569644276 的 Module_ShoulderCannon.xml 第 108、125、131 行依次指定 Verb_LaunchProjectileStatic、Proj_203mm 和 BaseIncendiaryProjectile_KTarmor。UFHI 的 KT_BaseWeapons.xml 第 3 行将该父项接到 BaseGrenadeProjectile。CE 的 Weapons_Grenades.xml 第 43、63 行把原生 Projectile_Explosive 改为 ProjectileCE_Explosive，并开启爆炸衰减。

Projectiles.xml 给上述关联的子弹显式恢复 Projectile_Explosive 和原生 explosionDamageFalloff=false。沿用 35–150 格、强制偏移 1.5、4 格充能、每格 1 个 ComponentSpacer、装填 60 tick、Bomb 1500、半径 12 和原穿甲 2。独立武器 KTMD_203MM 使用 Bullet_KTMD_203MM。扫描本体、Odyssey、UFPC 和龙骑兵后，该手雷父链共找到本体四枚和肩炮一枚，另有已处理的巨弓箭继承 CE 改类的 BaseProjectileNeolithic。

**肩炮复核 · 1.7.5041 rev1065**　2026-12-27 的 082211Z 批次中，两侧都记录 `Verse.Verb_LaunchProjectileStatic` 和 `burstXml=2 burstLive=1`。基线读到 CE 实体，4 次尝试均在强转处失败，充能 4 → 0。补丁侧读到 Verse.Projectile_Explosive，1 次尝试成功，发射 1 枚，产生 1 次半径 12 的 Bomb 爆炸，输入 1500/2，墙靶损失 300，充能 4 → 3。补丁侧的唯一错误来自判据要求两发、两次扣费、两爆，原始结果仍为 FAIL。[基线第 26732 行](../qa/runs/20261227T082211Z-matrix-run-jqkqo0io/batch-0001/baseline.log#L26732) · [补丁第 27465 行](../qa/runs/20261227T082211Z-matrix-run-jqkqo0io/batch-0001/patched.log#L27465) · [汇总第 34 行](../qa/runs/20261227T082211Z-matrix-run-jqkqo0io/results.csv#L34)

拓展的中英文 KTMD_core.xml 称其为“双联 / Twin”，Module_ShoulderCannon.xml 声明 burstShotCount=2。游戏程序集中的 Verb.WarmupComplete 用 ShotsPerBurst 初始化 burstShotsLeft。Verb 的默认值为 1，Verb_LaunchProjectile 和 Verb_LaunchProjectileStatic 均继承此值。Verb_Shoot 才将该属性重写为 BurstShotCount。CE 的 Harmony_Verb_TryCastNextBurstShot 修改射击间隔读取和冷却前的生成状态检查。Arms 的弹仓入口限定 Verb_Shoot。两侧实测属性与原生调用链一致，按每次成功施放一发、一格充能验收。[属性取证](../qa/weapons/ProbeActions.cs#L141) · [当时的双发判据](../qa/weapons/ProbeResults.cs#L96) · [CE 补丁](../upstream/CE-source/Source/CombatExtended/Harmony/Harmony_Verb.cs#L28)

**肩炮生成守卫**　3569644276 的 About/About.xml 第 5 行指定 `KindSeal.MobileDragoon`。生成器把 `MayRequire` 放在 PatchOperationSequence 的 operations/li 上。1.7 的 ModContentPack.LoadPatches 直接反序列化顶层 Operation，DirectXmlToObject.ListFromXml 才按包筛选列表项，缺包时空序列成功结束。装备与弹体各须唯一，装备父类须为 DMS_ModuleApparelAttachment，静态动词须直接指向该弹。另核对 UFHI 手雷父链和单一 Bomb 数据节点。已有自定义实体类、显式弹体数据类或不符的旧版结构时跳过。对匹配的定义分别补缺失的实体类和衰减，尊重子项已有值及 UFHI 中间父项的显式衰减。重复应用时新增字段数为零。MayRequire 验证包是否启用，XML 无法单独证明结构完全相同的唯一定义来自哪个包。[生成器](../modules/Arms/definitions.py) · [静态核对](../modules/Arms/check.py)

**三种步行机践踏**　active.csv 第 76–78 行均为同一挂载，主版每侧每种各成功 2 发、2 爆，墙靶伤害为 0。first-stacks.md 第 156、186 行指向 TryCastNextBurstShot → PlayOneShotOnCamera。KT_World_Oneshots_Turrets.xml 第 141 行的 KTNONESOUND 只有音量 0 的地图子音效。Weapons.xml 仅移除 KT_Races_Mechanoid_vanguard.xml 第 885 行这个值的 soundCastTail。保留 soundCast、soundExplode、SRA explosionSound、1 tick 间隔及 onlyAntiHostile。四组来源的 122 个原始尾音节点中，另 121 个引用带 onCamera 子音效的 GunTail_Light、Medium 或 Heavy。

**UFPC EMP 榴弹**　active.csv 第 396 行对应主版日志第 26423 / 27543 行，两侧均成功发射、爆炸各一次，targetHit=True、emp=True/True，记录 EMP/1/0.2。UFC_Weapons.xml 第 1121 行起的弹体基础伤害为 100，SRA 实际爆炸段省略 damageAmount，MultiExplosionProperties 默认值为 1。first-stacks.md 第 280、373 行的错误来自机械体 AI 选敌时 CE BoundsInjector 读取未缓存的 Lancer_east。保留上游实际段值及异常。专项中记录 3000 tick 的 UFPC 武器是小炮。

**步行机 EMP**　active.csv 第 67–69 行和 exceptions.csv 第 10、15 行需分组看。retest 记录偏转与 BoundMap 异常。focus 远距及 supervised 近距两侧均发出一枚，登记 EMP/100/1，落点偏差 (−3,+8) 约 8.54 格，超出半径 8。默认机型的主靶眩晕仍缺证据，自动炮与加特林机型在主版两侧均命中并触发 EMP。沿用原散布、半径及北向轨迹。

**轰炸机、支援舰与重型轨道弹幕**　下表来自 focus 的原始结果行。每列中的两数依次对应基线、补丁。登记弹数取 stagedShots，爆炸数取 blasts。

| 入口 | 每侧发射 | 登记弹数 | 爆炸数 | focus 日志行 |
|---|---:|---:|---:|---:|
| 轰炸机首挂点 | 12 | 7 / 4 | 14 / 8 | 25282 / 27046 |
| 支援舰首挂点 | 6 | 4 / 5 | 8 / 10 | 25295 / 27059 |
| KT_Communication 重型弹幕 | 20 | 20 / 18 | 40 / 36 | 25402 / 27149 |
| KT_Communication_tower 重型弹幕 | 20 | 17 / 19 | 34 / 38 | 25415 / 27162 |

各组爆炸总数均为登记弹数的两倍。缺段样本首栈记录 ExplosionDamageThing → TakeDamage → Kill → Destroy。两种弹体独立定义，沿用 ThingDef.useHitPoints 默认 true。SRA.Projectile_MultiExplosive 在 Impact 和 Explode 入口检查 Destroyed，存活时按序执行 multiexplosions。轰炸弹是 250 物理段和 60 EMP，重型弹幕是 3000 物理段和 15 Stun，附带弹坑和器官效果。支援舰和通信塔此前在 retest 补丁侧有完整登记。现有记录无法逐枚确定伤害来源，保留易损性、散布、两段顺序和特效。

## 离线复核

QA 冻结期间在仓库根目录执行 `python3 -B modules/Arms/check.py --generated`，用内存生成的四份 XML 复核守卫、XPath 和程序集。上述 082211Z 记录来自冻结产物，新增守卫仅经离线核对。解除冻结后按以下顺序落盘并检查字节一致性。

```sh
python3 -B modules/Arms/definitions.py --write
python3 -B modules/Arms/check.py
```

生成器只写内容有变化的 XML，本次预览差异仅在 Projectiles.xml 的肩炮分支。检查脚本对照生成结果、上游具名节点、CE 两处父类改写、弹药及子弹引用，使用 xmllint 校验 XPath，在内存模拟本模块的增改。ilspycmd 只读核验游戏连发、发射与爆炸方法、NativeArms 处理类和背包原 DLL 的插入点。该检查依赖当前仓库中的 NativeArms XML 和 DLL。若另有 C# 修改，解除冻结后可用 `bash modules/Arms/build.sh` 独立编译。该脚本以 .NET 10 SDK Roslyn 显式枚举本模块的源文件和只读 DLL 引用，可用 RIMWORLD_WORKSHOP 指定含 2009463077 与 3565275325 的目录。

检查脚本按本地目录是否存在分别加入龙骑兵 3569644276、UFPC 3698316804 的有包分支，始终检查缺席分支。本次 Odyssey、桃木、通用弹药、龙骑兵、UFPC 五项交叉共 32 组。表中操作数依次对应通用弹药关、开，包含移除尾音。龙骑兵在每格另加 2 项及 1 枚肩炮弹，UFPC 增量为 0。本次只核对静态选择、字段及编译，实际加载顺序与运行结果待复测。

| Odyssey | 桃木依赖 | 有效增改（关 / 开） | 单兵 | 挂载含背包 | 弹体 |
|---|---|---:|---:|---:|---:|
| 关 | 关 | 223 / 239 | 24 | 14 | 49 |
| 关 | 开 | 232 / 248 | 25 | 14 | 50 |
| 开 | 关 | 256 / 272 | 24 | 14 | 56 |
| 开 | 开 | 265 / 281 | 25 | 14 | 57 |

## 独立验收场景（均未执行）

每项使用独立空白配置与存档，以相同上游和依赖为基线，单模块组只额外加载 Arms 目录内容及本 DLL。记录 CE 实物弹药、通用弹药、自动补丁及 UFHI 设置值。跨模块场景另设对照组。

1. **长点射与换弹**　LMG、HMG、MG142D 分别测满仓、余 2 发、空仓、半轮失去视线、击倒后转火、存取档续射。核对 30/45/100 发、6/5/2 tick、枪口、转火余数和成功开火次数。分别开关 CE 弹药，核对换弹任务与库存差值。巨弓、阵列枪另测极短间隔。
2. **护甲与原特效**　固定品质、部位及 0、20、28、60、80、100、125 锐防，先做一次不同钝穿的近战，再测直击、擦边、落空。记录 CE 入口锐穿、转钝来源和伤口。分开计光束、SRA 附加爆炸、摄金、弱点、巨镰诅咒、麻醉。反复调整并复原 UFHI 倍率，检查无累乘。
3. **特殊发射**　同一追迹者弹匣切换两模式，分别跨墙和追踪移动目标。检查 101% 制导、WLL 母弹与八子弹、迫击炮三发与毒气、采矿产物、飞刀脱手和原地回收。巨镰半仓切换再切回，核对退弹总数。
4. **载具与装备**　分别切换坦克、先锋的三门主武器，同时触发副炮。核对主炮子爆、EMP、猫娘双挂载和无人机眩晕。主武器空仓时单独触发 AG 穿甲弹、先锋末日弹和动力甲 120 mm，记录技能充能或库存钢差值。
5. **背包**　普通背包测跳跃与冲刺，战斗开关各一次，区分撞击、眩晕、击退、落区爆炸和工具攻击。两款武装背包分别测自卫炮与导弹齐射，核对 1 充能、16 发、附加火焰与眩晕及恢复时间。
6. **空袭与轨道**　五种飞越分别测中央、地图边缘和不同阵营混合区域。逐段核对投弹、扫射、舰炮、空降炮击、EMP 和危险区。两个通讯入口分别照射不同热防靶，记录热伤、火焰、熔融、光柱和声音。Odyssey 单独测试直接弹头、轰炸、精准、毒气、焚心、三级末日弹和世界能力，核对地图切换、冷却与效果数量。超级驱逐舰炮击与轨道麻醉弹分别对低于、等于和高于其锐穿的靶射击，改变此前近战武器的钝穿，检查部分穿透和完全偏转时的钝穿来源。另用建筑麻醉迫击炮核验作用域。
7. **动力甲交替开火**　两命令交替使用 8 次，覆盖 120 mm 最短与最远距离、电浆 35 格内外、视线阻断、强制偏移及最后一格。记录每次成功发射的运行时类、共享余量、主枪仓数、钢耗。电浆按 100 / 130 / 40 校核低甲、部分穿透、完全偏转、中心与边缘，对照小 EMP 弹的生成次数、原引信与实际触发。
8. **挂载与践踏**　逐个核对表内 14 项 Bulk，区分武器体积和机体 CarryBulk。在先锋 2 格内混放友敌，核对相隔 1 tick 的两次范围攻击、衰减、阵营和主枪余弹。另加 Gear 对照工具伤害、ToughnessRating 和固定撞击。
9. **点防御**　分别在 720、480 tick 扫描窗口送入 CE 高抛弹和原生高抛弹，核对同轮音效、每目标发数、曲线、接触火花及 CE 弹头消失。两背包同抢一弹、在途存读档、发射者消失、先落地、途中被其他系统击毁各测一轮。以友方、无阵营、平射、瞬时、屋顶下、延迟待爆、地图边缘、解除征召、倒地和关闭开关为对照。记录导弹充能、护盾能量及下轮扫描时间。
10. **供弹与旧档**　交叉切换实物弹药与通用弹药。核对八把枪的装填、退弹、再读档，M-26 三发满仓与余一发、旧 50 mm 半仓、81 mm 物资质量与 Bulk、毒气与物理段。空仓旧档检查恢复弹种后仍需换弹。
11. **跨模块对照**　依次加入 NativeArms、Turrets、Gear。让巨镰机枪、磁轨、两种重电浆轮换，背包中夹带非关联枪。逐次检查旧物移除前恰好退一次、其他枪仓数、库存与新枪仓数。对照 WLL 与 KTLM 共用子弹、分裂炮与 KT_protontorpedo 共用子弹、猫娘磁轨和先锋的不同伤害路径，记录每个受害部位的护甲调用与每次爆炸的危险区通知，核对原武器归属。
12. **战术作业**　同一角色分别用普通、偏移、持续射击动词，交叉有弹、空仓带备弹、空仓只有副武器、无副武器、关闭实物弹药。对照目标不可命中和已经在换弹。记录每次有效起射的管理器调用、作业切换、扣仓。再让 AttackOpportunistic 临时持 M-26 打空三发，核对成功或失败退出、旧枪恢复以及下一次攻击。
13. **倍率复位**　以正常品质、装备倍率 1 测伤害 ×2、穿甲 ×0.5、半径 ×2，重复应用后恢复全 1。追迹者二模式应先为 800 / 77.5 / 42.5，再回到 400 / 155 / 85。WLL 每枚子弹应先为 50 伤、5 钝穿、半径 2，再回到 25 / 10 / 1。同期发射 KTLM，对照其自身倍率、共享 Def 和护盾扣能。
14. **同刻拦截**　分别让背包接触、风灵照射完成、盾吸收先发生，再测盾返射和三者都错过。每组使用独立的 CE 高爆、带破片空爆和带二次爆炸弹。按弹 ID 记录接触、发射音、命中音、消息、能量、冷却、Vanish、Impact、实际爆炸和破片。成功销毁时目标只销毁一次，失锁导弹另计，弹头载荷应为零。返射核对同刻 Position 与 ExactPosition 所在格。
15. **重武器补给**　按上表分别测试满仓加一发、空仓拾弹和增加携行能力后补满整匣。常规和通用模式分别关闭实物弹药，以空库存打空、装填、再射，核对 M-26 三发、WLL 四发、库存差值为零。用 CE 原迫击炮验证实物例外。
16. **肩炮与践踏复测**　肩炮以 36 格新墙靶分别下达四次指令，逐次记录 burstXml、ShotsPerBurst、TryCastShot、弹体类型、落点与爆炸。每次成功施放应生成 1 枚 Verse.Projectile_Explosive，正常落地触发 1 次半径 12 的 Bomb，充能 4 → 3 → 2 → 1 → 0，再验装填。另查拓展缺席和同名冲突时补丁跳过。三种先锋各复跑墙靶并加同半径敌友活靶，分别验收尾音报错、两发两爆和仅敌对目标受伤。
17. **EMP 与多爆复测**　在纹理缓存正常的环境复核 UFPC 榴弹和三种步行机，分别记录 CE 选敌异常、实际落点、主靶距离、EMP 输入与即时眩晕。沿用原种子并增加多组自然散布样本。轰炸机、支援舰首挂点及两个重型弹幕入口逐枚关联发射、受伤来源、销毁栈、Impact 和两段实际参数，单列在途损失及存活到 Impact 后的缺段，保留原完整性判据。
