# 联合系列武器矩阵 · RimWorld 1.7

由 `catalog.py` 根据本机 17 项组合的安装目录生成。`catalog.json` 的 `rows` 是完整入口，这里按载体和机制汇总。包名、加载目录、XML 来源、父链与条件均可在 JSON 中回查。

## 生成和选择

在仓库根执行。默认重新生成 JSON 和本页。`--check` 只读比较整份产物，遇到重复 ID、未覆盖的入口、对账差异或产物过期时返回非零。`--workshop` 可指定 Steam 的 294100 目录。

```sh
python3 -B qa/weapons/catalog.py
python3 -B qa/weapons/catalog.py --check
python3 -B qa/weapons/catalog.py --pack ufpc --kind ranged --ids
python3 -B qa/weapons/catalog.py --owner-pack ufpc --fixture direct --batch-size 12
python3 -B qa/weapons/catalog.py --def-name KT_TurretGun_Tachyon_Lances
python3 -B qa/weapons/catalog.py --family UFC_GrenadeLauncher_hediff --batch-size 5
python3 -B qa/weapons/catalog.py --status optional --status inactive --ids
```

选择参数只向标准输出写入结果。默认选择 active。相同字段重复取并集，不同字段取交集。`--ids` 每行一个稳定 ID，`--batch-size N` 每行一个最多 N 条的 JSON 批次，其他筛选输出一个含 rows 的对象。`--status all` 包含全部状态。空选择返回非零。

## 入口统计

| 入口包 | ranged | melee | mech | turret | gear | ability | strike | active | optional | inactive | 总数 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| ufhi | 37 | 138 | 33 | 49 | 10 | 35 | 27 | 325 | 3 | 1 | 329 |
| ufpc | 15 | 56 | 3 | 7 | 3 | 5 | 0 | 88 | 1 | 0 | 89 |
| dragoon | 0 | 23 | 4 | 0 | 1 | 0 | 0 | 28 | 0 | 0 | 28 |
| 合计 | 52 | 217 | 40 | 56 | 14 | 40 | 27 | 441 | 4 | 1 | 446 |

每行对应一个 Def、载体和动作槽。炮塔按炮枪和建筑配对，机体按 PawnKind 区分，装备、植入和模块沿实际授予关系展开。人类通用持枪者只记标签匹配。切换组的各形态使用各自 Def。同一架次的不同火力槽按 cast、cast2 等分别观察，可由一次施放触发。

active 表示可选择的入口。按探针绑定方式，315 行为 direct 基本模式候选，72 行需按容量选择，4 行需从穿戴物取近战工具，50 行需专项。执行器还需要支持对应模式和场景。飞越副槽、手动瞄准、特斯拉、近防、返射、地雷、轨道和跨图等要核实实际触发条件。弹仓按本地补丁写入值列出，未模拟 CE 运行时自动适配、模组数值设置、实际施放和命中。

## 对账

枚举 XML、继承和补丁后，按 Def 名集合与 `docs/coverage.md` 的本体分表双向比较。关联计数包含条件和闲置入口。扩展单独从 XML 枚举。

| 本体分表 | 关联 / 文档 | 无入口引用 |
|---|---:|---|
| 手持远程 | 36 / 36 | — |
| 炮塔建筑 | 36 / 36 | — |
| 炮塔与背包武器 | 37 / 37 | — |
| 机械体 | 7 / 7 | — |
| PawnKindDef | 9 / 9 | — |
| 机械体武器 | 15 / 15 | — |
| 近战 | 10 / 10 | — |
| AbilityDef | 16 / 16 | — |
| OrbitalStrikeDef | 12 / 12 | — |
| OrbitalWarheadDef | 7 / 8 | UFHICHE_HeavyHE |
| 弹体 | 122 / 123 | Bullet_KT_LMG |

三包共有 153 个弹体，沿 active 入口和子弹链可达 150 个。弹体、弹头、落体和被动损毁爆炸仅作为效果记账。LMG 和 HMG 都发 `Bullet_KT_HMG`。`UFHICHE_HeavyHE` 及其专用落体没有 Strike 引用。`KT_Melee_AOE_III`、`UFC_Melee_SA_AOE` 没有工具使用。

## 步行机技能授予与发射范围

RimWorld 1.7.5041 rev1065，套件 [`20261226T180230Z-suite-6lhaqr_1`](../runs/20261226T180230Z-suite-6lhaqr_1/review.md#L82)。基线加载 UFHI、CE 及其前置、官方内容和探针，补丁侧另加 rimdev.ufhi.ce17。这次授予核验覆盖本体组合。日志链接依赖本机 qa/runs/。

三种 PawnKind 各自同时获得 `KT_FlyOver_AX_Attack` 和 `KT_doommissile`。四份日志均为每种每技能 `kind=1 direct=1 granted=1`，合计 3 × 2 × 4 = 24/24。[ArmsProbe.Walkers](../ArmsProbe.cs#L109) 落图后检查种类声明、直接技能、可读技能和归属。两段 abilities 都提供有效授予。

| PawnKindDef | map 基线 | map 补丁 | map-off 基线 | map-off 补丁 |
|---|---|---|---|---|
| `KT_Main_battlewalker` | 34832 / 34847 | 39056 / 39071 | 34462 / 34477 | 38883 / 38898 |
| `KT_Main_battlewalker_PawnKind_main_autogun` | 34862 / 34877 | 39086 / 39101 | 34492 / 34507 | 38913 / 38928 |
| `KT_Main_battlewalker_PawnKind_main_gatling` | 34892 / 34907 | 39116 / 39131 | 34522 / 34537 | 38943 / 38958 |

表内为各目录 baseline.log 与 patched.log 的行号，依次为 AX / 末日导弹。map 开实物弹，map-off 关闭。AX 每次授予共用两个火力槽，`cast` 对应 GroundStrafing 的 `KT_Bullet_FlyOver_AX`，`cast2` 对应 SectorSurveillance 的 `KT_Bullet_FlyOver_AX_rocket`。六个 AX 槽和三条末日导弹入口均为 active。施放、各槽实际发射、命中和 AI 使用仍待验证。轻型植入、5000KG 和派系呼叫器分别单列。

## 条件与闲置入口

- `KT_MoeLotl_Gatling` 需要 `fxz.moelotlzombie.update`，`UFC_Mugirl_Charge` 需要 `HAR.MugirlRace`。Ratkin 选装种类共用现有枪械。Odyssey 和 Anomaly 在组合中启用。
- 唯一 inactive 为 `KT_AGT_AP`。有能力和弹体定义，未找到授予入口。`KT_AG_TANK` 授予的是 Biotech 的 `SmokepopMech`。
- Galo、猫娘挂炮和恐吓各有派系复用入口。pack 按实例 Def 归本体，ownerPack 按载体归派系。无人机站、派系空投见 deployments。`KT_TurretGun_Tachyon_Lances` 以扫射路径、目标销毁后附火为重点。
- 龙骑兵按模块物品 → 穿戴件 → Exosuit.CompModuleWeapon.Weapon 追踪五件右臂，另列 PE-2 核心工具与肩炮。DMS 在 1.7 加载 1.6/CE 两处父工具替换。能源剑的 WG_HeavySweep 来自 Exosuit。25MMAC 有横扫组件，实际容量由工具决定。机械臂背包没有独立武器授予。

## 取证范围

17 个包按 About 和 LoadFolders 确定候选。三包原始 Def 节点数为 {'ufhi': 775, 'ufpc': 226, 'dragoon': 40}。处理本地 16 份 Patch 的两种 genericAmmo 分支和可选定义开关。核对上游 FindMod 条件及 CE 近战、手雷父项和 DMS 工具替换。字段未给值时保留缺省。补丁归属为直接 XML 写入。

程序集复核点包括 `Verse.Tool.Maneuvers`、`Verse.VerbTracker`、`Verse.DirectXmlToObject` 与 `Exosuit.CompModuleWeapon.Weapon`。脚本复跑读取本地 XML 和覆盖表。

## 形态与载体索引

| 切换 Hediff | 形态 |
|---|---|
| KT_AG_TANK_Hediff | KT_AG_TANK_Turret、KT_AG_TANK_turret_Rocket、KT_AG_TANK_turret_AAGUN |
| KT_BCG_Hediff | KT_BIO_CATGIRL_Meleeweapon、KT_BIO_CATGIRL_Machinegun、KT_BIO_CATGIRL_Grenadelauncher、KT_BIO_CATGIRL_Railgun |
| KT_ChainSword_hediff | KT_ChainSword、KT_ChainSword_AOE |
| KT_HPLASMA_hediff | KT_HPLASMA、KT_HPLASMA_Grenade |
| KT_Sealweapon_hediff | KT_SealMG、KT_SealRailgun、KT_SealScythe |
| KT_battlewalker_Hediff | KT_Battle_walker_main_autogun、KT_Battle_walker_main_gatling_gun、KT_Main_battlewalker_main_gun |
| UFC_GrenadeLauncher_hediff | UFC_GrenadeLauncher、UFC_GrenadeLauncher_GAS、UFC_GrenadeLauncher_EMP、UFC_GrenadeLauncher_FLAME、UFC_GrenadeLauncher_Narcotic |

| 包 | 实例 Def | 载体 | 模式 | 状态 |
|---|---|---|---|---|
| dragoon | `KTMD_203MM` | KTMD_Apparel_203MM | verb1, tool1, tool2, tool3 | active |
| dragoon | `KTMD_25MMAC` | KTMD_Apparel_25MMAC | verb1, tool1, tool2, tool3, tool4, tool5 | active |
| dragoon | `KTMD_80MM` | KTMD_Apparel_80MM | verb1, tool1, tool2, tool3 | active |
| dragoon | `KTMD_ApocalypseLauncher` | KTMD_Apparel_ApocalypseLauncher | verb1, tool1, tool2, tool3 | active |
| dragoon | `KTMD_Apparel_ShoulderCannon` | — | verb1 | active |
| dragoon | `KTMD_ENERGYSword` | KTMD_Apparel_ENERGYSword | tool1, tool2, tool3, tool4, tool5 | active |
| dragoon | `KT_Apparel_PE2_Core` | — | tool1, tool2, tool3, tool4 | active |
| ufhi | `Ability_BezierMissileLaunch` | TurbojetBackpack_kindseal | cast | active |
| ufhi | `Ability_BezierMissileLaunch_II` | TurbojetBackpack_Armed | cast | active |
| ufhi | `DeflectorShieldController` | — | reflect | active |
| ufhi | `Gun_20MMAC` | KT20MMACTurret | verb1 | active |
| ufhi | `Gun_ElectromagneticCannon` | KT_Turret_ElectromagneticCannon | manual, verb1 | active |
| ufhi | `Gun_KT100MMCANNON` | KT100MMCANNON | alt1, verb1 | active |
| ufhi | `Gun_KT203MMCANNON` | KT203MMCANNON | alt1, verb1 | active |
| ufhi | `Gun_KT381MMCANNON` | KT381MMCANNON | alt1, verb1 | active |
| ufhi | `Gun_KT57MMCANNON` | KT57MMCANNON | verb1 | active |
| ufhi | `Gun_KTBEAMCANNON` | KTBEAMCANNON | verb1 | active |
| ufhi | `Gun_KTDOOMCANNON` | KTDOOMCANNON | alt1, verb1 | active |
| ufhi | `Gun_KTEMPMORTAR` | KTEMPMORTAR | verb1 | active |
| ufhi | `Gun_KTGRANTAUTOCANNON` | KTGRANTAUTOCANNON | verb1 | active |
| ufhi | `Gun_KTLASERTURRET` | KTLASERTURRET | verb1 | active |
| ufhi | `Gun_KTLM` | KTLM | verb1 | active |
| ufhi | `Gun_KTMACHINEGUN` | KTMACHINEGUN | verb1 | active |
| ufhi | `Gun_KTMACHINEGUN_Missile` | KTMACHINEGUN_Missile | coaxial, verb1 | active |
| ufhi | `Gun_KTMEGARAILCANNON` | KTMEGARAILCANNON | verb1 | active |
| ufhi | `Gun_KTMGX94D` | KTMGX94D | verb1 | active |
| ufhi | `Gun_KTNarcotic_MORTAR` | KTNarcotic_MORTAR | verb1 | active |
| ufhi | `Gun_KTPLASMAAC` | KTPLASMAAC | verb1 | active |
| ufhi | `Gun_KTPLASMACANNON` | KTPLASMACANNON | verb1 | active |
| ufhi | `Gun_KTRAILAUTOGUN` | KTRAILAUTOGUN | verb1 | active |
| ufhi | `Gun_KTRAILGUN` | KTRAILGUN | verb1 | active |
| ufhi | `Gun_KTROCKET` | KTROCKETTurret | alt1, verb1 | active |
| ufhi | `Gun_KTSHOTGUN` | KTSHOTGUN | verb1 | active |
| ufhi | `Gun_KTTranquilizerTurret` | KTTranquilizerTurret | verb1 | active |
| ufhi | `Gun_KT_510MMCannon` | KT_510MMCannon | verb1 | active |
| ufhi | `Gun_KT_Bunker` | KT_Bunker | verb1 | active |
| ufhi | `Gun_KT_Doom_missile` | KT_Doom_missile | verb1 | active |
| ufhi | `Gun_KT_Firefigher` | KT_FirefigherTurret | verb1 | active |
| ufhi | `Gun_KT_LARGEAUTOCANNON` | KT_LARGEAUTOCANNON | coaxial, verb1 | active |
| ufhi | `Gun_KT_LARGEAUTOCANNON_origin` | KT_LARGEAUTOCANNON_origin | verb1 | active |
| ufhi | `Gun_KT_Massdriver` | KT_Massdriver | verb1 | active |
| ufhi | `Gun_KT_Sniper_turret` | KT_Sniper_turret | verb1 | active |
| ufhi | `Gun_KT_missile` | KT_missile | verb1 | active |
| ufhi | `Gun_KT_protontorpedo` | KT_protontorpedo | verb1 | active |
| ufhi | `Gun_TripletTurbolasers` | Turret_TripletTurbolasers | verb1 | active |
| ufhi | `KTLaserArraygun` | — | tool1, verb1 | active |
| ufhi | `KTROCKET_IED_Trap` | — | detonate | active |
| ufhi | `KT_101Rifle` | — | tool1, verb1 | active |
| ufhi | `KT_510MMCannon` | — | world | active |
| ufhi | `KT_AGT_AP` | — | cast | inactive |
| ufhi | `KT_AG_TANK` | KT_AG_TANK | tool1 | active |
| ufhi | `KT_AG_TANK_LMG` | KT_AG_TANK | verb1 | active |
| ufhi | `KT_AG_TANK_Turret` | KT_AG_TANK | verb1, tool1 | active |
| ufhi | `KT_AG_TANK_turret_AAGUN` | KT_AG_TANK | verb1, tool1 | active |
| ufhi | `KT_AG_TANK_turret_Rocket` | KT_AG_TANK | verb1, tool1 | active |
| ufhi | `KT_AR` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_ATFieldGenerator` | — | reflect | active |
| ufhi | `KT_Analnail` | — | tool1, verb1 | active |
| ufhi | `KT_Assassingun` | — | tool1, verb1 | active |
| ufhi | `KT_BIO_CATGIRL_Grenadelauncher` | KT_BIO_CATGIRL_fabricor | verb1, tool1, tool2, tool2.Poke | active |
| ufhi | `KT_BIO_CATGIRL_Grenadelauncher` | KT_BIO_CATGIRL_logistics | verb1, tool1, tool2, tool2.Poke | active |
| ufhi | `KT_BIO_CATGIRL_Machinegun` | KT_BIO_CATGIRL_fabricor | verb1, tool1 | active |
| ufhi | `KT_BIO_CATGIRL_Machinegun` | KT_BIO_CATGIRL_logistics | verb1, tool1 | active |
| ufhi | `KT_BIO_CATGIRL_Meleeweapon` | KT_BIO_CATGIRL_fabricor | tool1, tool2 | active |
| ufhi | `KT_BIO_CATGIRL_Meleeweapon` | KT_BIO_CATGIRL_logistics | tool1, tool2 | active |
| ufhi | `KT_BIO_CATGIRL_Railgun` | KT_BIO_CATGIRL_fabricor | verb1, tool1, tool2, tool2.Poke | active |
| ufhi | `KT_BIO_CATGIRL_Railgun` | KT_BIO_CATGIRL_logistics | verb1, tool1, tool2, tool2.Poke | active |
| ufhi | `KT_BIO_CATGIRL_ghost_turret` | KT_BIO_CATGIRL_fabricor | verb1 | active |
| ufhi | `KT_BIO_CATGIRL_ghost_turret` | KT_BIO_CATGIRL_logistics | verb1 | active |
| ufhi | `KT_BIO_CATGIRL_ghost_turret` | UFC_BCG_JUMPER | verb1 | active |
| ufhi | `KT_BIO_CATGIRL_ghost_turret` | UFC_BCG_Ranger | verb1 | active |
| ufhi | `KT_Battle_walker_main_autogun` | KT_Main_battlewalker | verb1, tool1 | active |
| ufhi | `KT_Battle_walker_main_autogun` | KT_Main_battlewalker_PawnKind_main_autogun | verb1, tool1 | active |
| ufhi | `KT_Battle_walker_main_autogun` | KT_Main_battlewalker_PawnKind_main_gatling | verb1, tool1 | active |
| ufhi | `KT_Battle_walker_main_gatling_gun` | KT_Main_battlewalker | verb1, tool1 | active |
| ufhi | `KT_Battle_walker_main_gatling_gun` | KT_Main_battlewalker_PawnKind_main_autogun | verb1, tool1 | active |
| ufhi | `KT_Battle_walker_main_gatling_gun` | KT_Main_battlewalker_PawnKind_main_gatling | verb1, tool1 | active |
| ufhi | `KT_Boltgun` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_BoltgunP` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_Bow_Great` | — | tool1, tool1.Poke, verb1 | active |
| ufhi | `KT_ChainSword` | — | tool1 | active |
| ufhi | `KT_ChainSword_AOE` | — | tool1, tool2 | active |
| ufhi | `KT_Communication` | — | UFHICHE_Barrage_Area, UFHICHE_Barrage_Area_gas, UFHICHE_Barrage_Area_heavy, UFHICHE_Missile_Psychickiller_Strike, UFHICHE_Missile_Strike, UFHICHE_PrecisionStrike, UFHICHE_PrecisionStrike_Narcotic, UFHICHE_WorldStrike, UFHICHE_WorldStrike_small, beam | active |
| ufhi | `KT_Communication_tower` | — | UFHICHE_Barrage_Area, UFHICHE_Barrage_Area_gas, UFHICHE_Barrage_Area_heavy, UFHICHE_Missile_Psychickiller_Strike, UFHICHE_Missile_Strike, UFHICHE_PrecisionStrike, UFHICHE_PrecisionStrike_Narcotic, UFHICHE_WorldStrike, UFHICHE_WorldStrike_small, beam | active |
| ufhi | `KT_DoomLauncher` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_Drone_GALO` | KT_Drone_GALO | tool1, tool2 | active |
| ufhi | `KT_Drone_Ghost` | KT_Drone_Ghost | tool1, tool2, tool3 | active |
| ufhi | `KT_Drone_Ghost_gun` | KT_Drone_Ghost | verb1, tool1 | active |
| ufhi | `KT_Energy_sword` | — | tool1, tool2 | active |
| ufhi | `KT_FlyOver_AX_5000KG_Attack` | KT_Light_Air_Strike | cast | active |
| ufhi | `KT_FlyOver_AX_Attack` | KT_Light_Air_Strike | cast, cast2 | active |
| ufhi | `KT_FlyOver_AX_Attack` | KT_Main_battlewalker | cast, cast2 | active |
| ufhi | `KT_FlyOver_AX_Attack` | KT_Main_battlewalker_PawnKind_main_autogun | cast, cast2 | active |
| ufhi | `KT_FlyOver_AX_Attack` | KT_Main_battlewalker_PawnKind_main_gatling | cast, cast2 | active |
| ufhi | `KT_FlyOver_Bomber_Attack` | KT_Light_Air_Strike | cast, cast2 | active |
| ufhi | `KT_FlyOver_Super_Destroyer_Attack` | KT_Heavy_Air_Strike | cast | active |
| ufhi | `KT_FlyOver_Supportship_Attack` | KT_Heavy_Air_Strike | cast, cast2, cast3, cast4, cast5 | active |
| ufhi | `KT_Folding_fan` | — | tool1 | active |
| ufhi | `KT_GALO` | KT_GALO | tool1, tool2 | active |
| ufhi | `KT_Galo_weapon` | KT_Drone_GALO | tool1, tool2 | active |
| ufhi | `KT_Galo_weapon` | KT_GALO | tool1, tool2 | active |
| ufhi | `KT_Galo_weapon` | UFC_GALO | tool1, tool2 | active |
| ufhi | `KT_HEAVYLASERCANNON` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_HMG` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_HPLASMA` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_HPLASMA_Grenade` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_HSMG` | — | tool1, verb1 | active |
| ufhi | `KT_Hammer` | — | tool1, tool2 | active |
| ufhi | `KT_JETPACK_TURRET_GUN` | TurbojetBackpack_Armed | verb1 | active |
| ufhi | `KT_JETPACK_TURRET_GUN` | TurbojetBackpack_kindseal | verb1 | active |
| ufhi | `KT_LMG` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_LaserADSTurret` | — | ground, intercept | active |
| ufhi | `KT_LaserDMR` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_Longjump_biocat` | KT_BIO_CATGIRL_fabricor | cast | active |
| ufhi | `KT_Longjump_biocat` | KT_BIO_CATGIRL_logistics | cast | active |
| ufhi | `KT_MG142D` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_Main_battlewalker` | KT_Main_battlewalker | tool1 | active |
| ufhi | `KT_Main_battlewalker` | KT_Main_battlewalker_PawnKind_main_autogun | tool1 | active |
| ufhi | `KT_Main_battlewalker` | KT_Main_battlewalker_PawnKind_main_gatling | tool1 | active |
| ufhi | `KT_Main_battlewalker_EMPlauncher` | KT_Main_battlewalker | verb1 | active |
| ufhi | `KT_Main_battlewalker_EMPlauncher` | KT_Main_battlewalker_PawnKind_main_autogun | verb1 | active |
| ufhi | `KT_Main_battlewalker_EMPlauncher` | KT_Main_battlewalker_PawnKind_main_gatling | verb1 | active |
| ufhi | `KT_Main_battlewalker_machinegun` | KT_Main_battlewalker | verb1 | active |
| ufhi | `KT_Main_battlewalker_machinegun` | KT_Main_battlewalker_PawnKind_main_autogun | verb1 | active |
| ufhi | `KT_Main_battlewalker_machinegun` | KT_Main_battlewalker_PawnKind_main_gatling | verb1 | active |
| ufhi | `KT_Main_battlewalker_main_gun` | KT_Main_battlewalker | verb1, tool1 | active |
| ufhi | `KT_Main_battlewalker_main_gun` | KT_Main_battlewalker_PawnKind_main_autogun | verb1, tool1 | active |
| ufhi | `KT_Main_battlewalker_main_gun` | KT_Main_battlewalker_PawnKind_main_gatling | verb1, tool1 | active |
| ufhi | `KT_Main_battlewalker_war_tramples` | KT_Main_battlewalker | verb1 | active |
| ufhi | `KT_Main_battlewalker_war_tramples` | KT_Main_battlewalker_PawnKind_main_autogun | verb1 | active |
| ufhi | `KT_Main_battlewalker_war_tramples` | KT_Main_battlewalker_PawnKind_main_gatling | verb1 | active |
| ufhi | `KT_Massdriver` | — | world | active |
| ufhi | `KT_Mininggun` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_MoeLotl_Gatling` | — | tool1, tool2, verb1 | optional |
| ufhi | `KT_Pistol` | — | tool1, verb1 | active |
| ufhi | `KT_Pknife` | — | tool1, tool2 | active |
| ufhi | `KT_Plasma_Pistol` | — | tool1, verb1 | active |
| ufhi | `KT_Plasmagun` | — | tool1, verb1 | active |
| ufhi | `KT_Powerarmor` | — | verb1, verb2 | active |
| ufhi | `KT_Rumbler` | — | tool1, verb1 | active |
| ufhi | `KT_SKGUN` | — | tool1, verb1 | active |
| ufhi | `KT_SK_Powerarmor` | — | verb1 | active |
| ufhi | `KT_SMG` | — | tool1, verb1 | active |
| ufhi | `KT_SPEAR` | — | tool1, tool2, verb1 | active |
| ufhi | `KT_SealMG` | — | tool1, tool2, verb1 | active |
| ufhi | `KT_SealRailgun` | — | tool1, tool2, verb1 | active |
| ufhi | `KT_SealScythe` | — | tool1, tool2 | active |
| ufhi | `KT_Sniper` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_SniperII` | — | tool1, alt1, verb1 | active |
| ufhi | `KT_Sniperknife` | — | tool1, tool2, verb1 | active |
| ufhi | `KT_Special_SMG` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_Splitter_Gun` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_Sword` | — | tool1, tool2 | active |
| ufhi | `KT_TerrorRoar_biocat` | KT_BIO_CATGIRL_fabricor | cast | active |
| ufhi | `KT_TerrorRoar_biocat` | KT_BIO_CATGIRL_logistics | cast | active |
| ufhi | `KT_TerrorRoar_biocat` | UFC_BCG_JUMPER | cast | active |
| ufhi | `KT_TerrorRoar_biocat` | UFC_BCG_Ranger | cast | active |
| ufhi | `KT_Tesla` | — | pulse1 | active |
| ufhi | `KT_Tesla_tower` | — | pulse1, pulse2 | active |
| ufhi | `KT_Tranquilizer` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_TurretGun_Tachyon_Lances` | KT_Turret_Tachyon_Lances | verb1 | active |
| ufhi | `KT_WLL` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufhi | `KT_WSGW` | — | tool1, verb1 | active |
| ufhi | `KT_doommissile` | KT_Main_battlewalker | cast | active |
| ufhi | `KT_doommissile` | KT_Main_battlewalker_PawnKind_main_autogun | cast | active |
| ufhi | `KT_doommissile` | KT_Main_battlewalker_PawnKind_main_gatling | cast | active |
| ufhi | `SmokepopMech` | KT_AG_TANK | cast | active |
| ufhi | `TurbojetBackpack_Armed` | — | intercept | active |
| ufhi | `TurbojetBackpack_kindseal` | — | intercept | active |
| ufhi | `TurbojetDash_Ability` | TurbojetBackpack | cast | active |
| ufhi | `TurbojetDash_Ability` | TurbojetBackpack_kindseal | cast | active |
| ufhi | `TurbojetJump_Ability` | TurbojetBackpack | cast | active |
| ufhi | `TurbojetJump_Ability` | TurbojetBackpack_Armed | cast | active |
| ufhi | `TurbojetJump_Ability` | TurbojetBackpack_kindseal | cast | active |
| ufhi | `Turret_TripletTurbolasers` | — | world | active |
| ufhi | `UFHICHE_OrbitalBarrageAbility` | KT_OrbitalSupport | UFHICHE_Barrage_small_Area, UFHICHE_SingleStrike | active |
| ufhi | `UFHICHE_OrbitalPrecisionAbility` | KT_OrbitalSupport | UFHICHE_SinglePrecisionStrike | active |
| ufhi | `UFHICHE_OrbitalWorldAbility` | KT_OrbitalSupport | UFHICHE_WorldStrike_small | active |
| ufpc | `UFC_AR` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_AirstrikeCaller_Attack` | UFC_AirstrikeCaller | cast, cast2 | active |
| ufpc | `UFC_BIO_CATGIRL_AC` | UFC_BCG_Ranger | verb1, tool1, tool2, tool2.Poke | active |
| ufpc | `UFC_BIO_CATGIRL_Laser` | UFC_BCG_Ranger | verb1, tool1, tool2, tool2.Poke | active |
| ufpc | `UFC_BIO_CATGIRL_sword` | UFC_BCG_JUMPER | tool1, tool2 | active |
| ufpc | `UFC_BIO_Mugirl` | UFC_BIO_Mugirl | tool1 | active |
| ufpc | `UFC_BIO_Mugirl_Heavycannon` | UFC_BIO_Mugirl | verb1, tool1, tool2 | active |
| ufpc | `UFC_Fertilizer_IED` | — | detonate | active |
| ufpc | `UFC_Flamethrower` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_Flamethrower_Burner` | UFC_Flamethrower | cast | active |
| ufpc | `UFC_GALO` | UFC_GALO | tool1, tool2 | active |
| ufpc | `UFC_GrenadeLauncher` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_GrenadeLauncher_EMP` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_GrenadeLauncher_FLAME` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_GrenadeLauncher_GAS` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_GrenadeLauncher_Narcotic` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_HMG` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_LargeDropturret_HeavyRailcannon_Gun` | UFC_LargeDropturret_HeavyRailcannon | verb1 | active |
| ufpc | `UFC_LargeDropturret_missile_Gun` | UFC_LargeDropturret_missile | verb1 | active |
| ufpc | `UFC_Longjump_biocat` | UFC_BCG_JUMPER | cast | active |
| ufpc | `UFC_MediumDropturret_MG_Gun` | UFC_MediumDropturret_MG | verb1 | active |
| ufpc | `UFC_MediumDropturret_Rocket_Gun` | UFC_MediumDropturret_Rocket | verb1 | active |
| ufpc | `UFC_Missile` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_Mugirl_Charge` | UFC_BIO_Mugirl | cast | optional |
| ufpc | `UFC_Powerarmor` | — | verb1 | active |
| ufpc | `UFC_Railgun` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_Revolver` | — | tool1, verb1 | active |
| ufpc | `UFC_SMG` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_Shield_AT` | — | reflect | active |
| ufpc | `UFC_Shotgun` | — | tool1, tool2, tool2.Poke, verb1 | active |
| ufpc | `UFC_Shotgunaxe` | — | tool1, tool2, verb1 | active |
| ufpc | `UFC_Shotgunaxe_black` | — | tool1, tool2, verb1 | active |
| ufpc | `UFC_SmallDropturret_AC_Gun` | UFC_SmallDropturret_AC | verb1 | active |
| ufpc | `UFC_SmallDropturret_EMP_Gun` | UFC_SmallDropturret_EMP | verb1 | active |
| ufpc | `UFC_SmallDropturret_Gun` | UFC_SmallDropturret | verb1 | active |
| ufpc | `UFC_Stunbaton` | — | tool1, tool2 | active |
