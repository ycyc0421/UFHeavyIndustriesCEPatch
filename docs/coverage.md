# UFHI 1.7 × Combat Extended 17.8 整包战斗核销

主表以 Def 类型和 defName 为键。123 个弹体包含在 473 项中。旧列保存上次核对结论，便于直接筛出原 209 项待核查。当前状态按本行自身的行为判定，一条链上可以同时有原生炮塔、已接入的弹体和原生伤害定义。

- **接入** 有具体生效字段、匹配的模块代码路径或满足前置条件的 CE 通用入口。行内标明仅危险通知、仅归属、仅格挡等局部范围。CE 自动入口另见下表。
- **原生** 有实际调用或挂接，保留原发射、供能、状态、效果或调度。弹端有补丁时也单独核销。
- **可选** 受目录、顶层依赖、唯一宿主或载荷限制。方括号标出条件成立时的结论。依赖只影响某个子功能时在本体行内注明。
- **外围** 包括投送、材料、后勤、残留物及缺少使用方的定义。**未处理** 留给可达链中缺少实际效果的环节。旧列的“待核查”仅为历史标识。

## 数量与旧表迁移

本体 131 份 XML，743 个具名 Def，另有 32 个抽象父项。全表 473 行，其余 270 项在附录。数字仅用于对账。

| 范围 | 接入 | 原生 | 可选 | 外围 | 未处理 | 合计 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| AbilityDef | 0 | 11 | 4 | 1 | 0 | 16 |
| ApparelLayerDef | 0 | 0 | 0 | 1 | 0 | 1 |
| DamageDef | 19 | 13 | 1 | 5 | 0 | 38 |
| HediffDef | 6 | 10 | 1 | 6 | 0 | 23 |
| ManeuverDef | 5 | 0 | 0 | 1 | 0 | 6 |
| OrbitalStrikeDef | 0 | 0 | 12 | 0 | 0 | 12 |
| OrbitalWarheadDef | 0 | 0 | 8 | 0 | 0 | 8 |
| PawnKindDef | 9 | 0 | 0 | 0 | 0 | 9 |
| StatDef | 0 | 0 | 0 | 1 | 0 | 1 |
| ToolCapacityDef | 0 | 5 | 0 | 1 | 0 | 6 |
| WorldObjectDef | 0 | 3 | 1 | 0 | 0 | 4 |
| 弹体 | 108 | 4 | 9 | 2 | 0 | 123 |
| 手持远程 | 35 | 0 | 1 | 0 | 0 | 36 |
| 护盾建筑 | 4 | 5 | 0 | 0 | 0 | 9 |
| 支援、弹药与其他战斗关联物 | 8 | 11 | 1 | 11 | 0 | 31 |
| 服装与装备 | 15 | 0 | 7 | 0 | 0 | 22 |
| 机械体 | 7 | 0 | 0 | 0 | 0 | 7 |
| 机械体武器 | 15 | 0 | 0 | 0 | 0 | 15 |
| 炮塔与背包武器 | 17 | 19 | 1 | 0 | 0 | 37 |
| 炮塔建筑 | 17 | 18 | 1 | 0 | 0 | 36 |
| 空降与移动 | 3 | 0 | 20 | 0 | 0 | 23 |
| 近战 | 10 | 0 | 0 | 0 | 0 | 10 |
| 合计 | 278 | 99 | 67 | 29 | 0 | 473 |

| 范围 | 接入 | 原生 | 可选 | 外围 | 未处理 | 合计 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 原 CE自动 | 9 | 0 | 0 | 0 | 0 | 9 |
| 原 显式 | 229 | 3 | 21 | 2 | 0 | 255 |
| 原 待核查 | 40 | 96 | 46 | 27 | 0 | 209 |
| 原待核查中的弹体 | 7 | 1 | 0 | 1 | 0 | 9 |

常驻接入中，14 项以 CE 通用入口为据，包含 9 个 PawnKind、2 座区域盾、2 个引爆物与路障。其余依据整包字段或代码。主战步行机兼有区域盾，归入 Gear 显式机体项。

可选条件成立时，其中接入 21 项、原生 25 项、外围 21 项。

弹体按属性对象另计，`NativeShot` 20、`NativeRound` 57、`TurretProjectileProperties` 39，原属性 7。从主枪、挂载、能力、空袭、跨图及轨道沿子弹链可追到 121 项，含仅在拦截条件成立时产生盾效的过载弹。

## 合并判断与归属

| 对象 | 静态证据与影响 | 归属 |
| --- | --- | --- |
| 原生 · `KT_Bullet_shield_overloader` | EMP 640 的盾效在 Impact 前由原版地面拦截器按条件结算。短飞行段必须实际跨界并通过拦截检查。普通落点及拦截后均无额外 EMP 爆炸。 | UFHI/SRA 发射子弹，Verse 处理拦截。NativeArms 适配三枚母弹，子弹保留原属性。 |
| 仅定义 · `KT_AGT_AP` 与 `Proj_KT_AGT_AP` | AGT 种类仅授予 SmokepopMech，装备和植入也没有授予此能力。能力确实引用已恢复的 Projectile_Explosive。 | 上游确认是否应授予，Arms 仅有弹端。 |
| 授予冲突 · `KT_Main_battlewalker` | 同一 PawnKind 先后两个 abilities 列表分别写 AX 和 doommissile，两派生种类继承此父项。Verse.DirectXmlToObject 按字段赋值，存在后写覆盖风险。AX 另有轻型空袭植入；末日导弹只有这条种类入口。 | 上游机械体定义，Arms 核对能力弹。QA 分别查三种种类的实际技能。 |
| 闲置定义 | LMG 与 HMG 都发 `Bullet_KT_HMG`。`Bullet_KT_LMG` 无发射者。`KT_Melee_AOE_III` 容量没有工具使用，连带同名动作与 `KT_cut`。`UFHICHE_HeavyHE` 虽有穿甲写入，缺少 Strike 引用，专用 HeavyShellIncoming 随之悬空。 | 上游保留项，分别归 Arms、Gear、Arms 核对启用意图。 |
| 其他无使用边 | `KTGREENBomb`、`KTWHITEBomb`、`KT_PsychicShock`、`KT_Bomb_Buildingkiller` 缺伤害调用，`KT_Shell_EMP`、`KT_Crater_Massive` 缺本包生成链。两种主战步行机变体 Incoming 有载荷，未见本包事件选择它们。 | 上游内容。仅对包内 XML 和已核 IL 负责，外部调用待独立确认。 |

## 关键路径与证据索引

下列路径以仓库根为基准。主表补丁列相对 `mod/Patches`，仅列直接变更该 Def 的文件。来源相对 `upstream/UFHI/1.7/Defs`，Odyssey 行从 `1.7` 起算。工具与甲值按锐/钝，弹体“基穿”指 armorPenetrationBase。主属性与 SRA 实际执行的各段分列，不能相加推断一次实际命中。属性类继承 ProjectilePropertiesCE，实体和发射仍沿 Verse、SRA、ECT 或背包自有路径。

### 过载弹的原生拦截条件

交叉依据为 [README 的过载弹路径](../README.md#过载弹的原生盾效静态路径)、[check_lasers.py 的 IL 断言](../tools/check_lasers.py) 和整包合成后的 Def。

- `Bullet_KT_Plasma_Pistol`、`Bullet_KT_Plasmagun`、`Bullet_KTPLASMACANNON` 先执行 KTBLUEBomb 和仅对敌的 EMP 50，再由 `LaunchAdditionalBullets` 各发 2、2、4 枚过载弹，传递原射手与装备。距离固定为 1，方向分量取整后目标常在原格，Verse 再加小幅随机偏移。发射数量不能直接当作拦截次数。
- `Verse.Projectile.TickInterval → CheckForFreeInterceptBetween → CompProjectileInterceptor.CheckIntercept` 先检查有效飞行段、盾激活、地面许可、敌我、出射限制与盾缘相交。拦截成功时，`disarmedByEmpForTicks > 0` 才调用 `BreakShieldEmp`，`currentHitPoints > 0` 才扣 `Projectile.DamageAmount`，基础 640 受装备倍率影响。
- `KT_Main_battlewalker` 地面盾 R6、盾值 6400、EMP 参数 900 tick，传给 StunHandler 的量为 900 / 30 = 30。实物弹开启时，基线与补丁各有 9 枚派生子弹从外向内穿过激活盾缘，均扣 640 并写入 900 tick 停盾计时，Electrical 当次实伤为 0。两侧直瞄机体样本各 4 枚派生子弹均未跨界。个人盾带直射未掉能。[步行机专项](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L3) · [分组记录](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L38)`KTShieldGeneratorBullets` 对地，默认盾值 −1、EMP 参数 0。`KTShieldGeneratorMortar` 仅对空。AT 和分体盾另走 `ProjectileInterception.DamageForShield`，EMP 的 `harmsHealth=false` 使直接盾伤为 0，返射由原生判定。
- 普通落点和原版拦截后的 `SRA.Projectile_MultiExplosive.Impact → Explode` 都只遍历扩展中的爆炸与子弹列表。过载弹两表均空，随后销毁。EMP 640、半径 1 的主属性没有额外起爆调用。子弹缺少 NativeShot，NativeArms 设置扫描跳过它。

### CE 自动与整包显式入口

| 路径 | 适用证据及实际边界 |
| --- | --- |
| CE `Compatibility/PawnKindAutoPatcher.cs` | 默认开启。7 个 ToolUser 机械体经 BasePawn 或重置后显式补 Inventory，9 种 PawnKind 均无 LoadoutPropertiesExtension，故可追加 primaryMagazineCount 2–5。没有给机载枪创建弹匣。机械体避开 RaceAutoPatcher 的 Animal 条件。 |
| CE `ProjectileCE.CheckIntercept` | 读取 ProjectileInterceptor 的地/空开关。两座区域盾和主战步行机自带拦截器走此入口。 |
| CE `Harmony_CompExplosive.cs`、`CollisionVertical` | 原 CompExplosive 引爆时转 GenExplosionCE，适用于布雷陷阱和肩炮生成的小 EMP 物件。路障按 fillPercent 参与碰撞高度。 |
| CE 自动开关 | `CombatExtended/ModSettings/Settings.cs` 中 Gun 与 Apparel 自动补丁默认关闭。88 个武器按合成后 Patched、默认弹实体和 verbClass 复查，均有排除条件。22 件穿戴物都有 Bulk/WornBulk。WeaponToughness 默认开，仍受 IsWeapon、现有韧性与非零 Bulk 等限制，表内韧性仅列显式值。 |
| Gear | `mod/Patches/Gear` 的 ToolCE 双穿、机体父甲和 RacePropertiesExtensionCE、穿戴体积逐项核值。`modules/Gear/Verb_MeleeAreaCE.cs` 由 requiredCapacity 配对，沿 SRA 范围选敌后调用 CE DamageInfosToApply。SH-12 是 Belt 部位甲，`ShieldParry.cs` 仅处理 CE Apparel_Shield 遇爪刀麻醉和链锯眩晕的附伤。 |

CE 源码从 `upstream/CE-source/Source/CombatExtended` 起算。父补丁取 `upstream/CombatExtended/Patches/Core` 下 Races_Animal_Base、Damages_LocalInjury、Weapons_RangedNeolithic、Weapons_Grenades。自动配装取决于对应 CE 开关与最终父链。标签列只表示 weaponTags 交集候选，另列实际 WeaponSwitcher 和 MultiTurretGun，从候选无法推出出生必带。

### 手持、特殊武器与机载

- `modules/Arms/Ammo.cs` 的 ArmsMod.Owns 要求同名 UFHI_Arms_ 弹组、单一主弹 NativeRound 和当前主武器。Magazine 拦原 Verb_Shoot 与 SRA.Verb_ShootWithOffset，后者也承接 Sustained。BeforeWarmup 有阵营和库存时查 TryStartCastChecks。`Source/NativeArms/NativeArms.cs` 的 Feed.For / Fire 要求 Magazine、NativeShot、主 Verb。两路均先 TryPrepareShot，成功后 Notify_ShotFired。手持常驻 23 + 10 匣，可选 MoeLotl 再加 1，另有两把一次性。主表列普通物资，切换 genericAmmo 有差异才加箭头。Rumbler 的弹组未设 isMortarAmmoSet，按 AmmoSetDef 默认 false 随 CE 弹药开关。EMP 迫击炮与灭火塔弹组显式设 true，适用 AmmoUtility.IsAmmoSystemActive 的迫击炮例外。
- `KT_Analnail` 与 ECT 炮塔共享 Bullet_ElectromagneticCannon。`KT_101Rifle` 走 ECT 制导，巨弓弹恢复 Bullet。`KT_SniperII` 的跟踪弹经替代列表进入 Arms.Settings.ScaleTracker。WLL 子片按 `Armor.cs` 的 Blast.IsSplinter 与 `Settings.cs` 的 Splinter 匹配武器、弹体和 Bomb，KTLM 同弹由 Turrets 按炮枪或炮塔来源处理。质子鱼雷与分裂枪共享子弹，`Source/NativeArms/Impacts.cs` 的 Blast.Owns 和 `modules/Turrets/NativeImpacts.cs` 的 IsTurretExplosion 依来源分流。
- `KT_SPEAR` 同时有射击和两条 ToolCE。HPLASMA 两形态走 NativeArms，巨镰的 SealMG、SealRailgun、SealScythe 分属 Arms、NativeArms、Gear，链锯两态走 Gear。原生切换由 Hediff 的 linkedWeapons 决定。战争践踏是步行机挂载射击，射程 2、连发 2，弹端是 500 伤的 KTBomb_EMPTY 段。
- `KT_Powerarmor` 两个 Verb_LaunchProjectileStatic 共用 ApparelReloadable，8 格，每格 25 Steel。`Proj_120mm` 和 `Proj_plasmabullet` 各自恢复 Projectile_Explosive，后者生成 KT_Shell_EMP_small。两枚机械能力弹同样显式恢复，四弹 explosionDamageFalloff=false。CE 的 Harmony_CompAbilityEffect_LaunchProjectile 同时检查实体和属性，原生实体继续走原发射。`KT_SK_Powerarmor` 走 Verb_Jump。

### 炮塔、伤害和主动防御

- `modules/Turrets/TurretFeed.cs` 的 NativeShot 要求 Building_TurretGunHasSpeed、同枪、CompTurretFeed。15 座与 15 枪成对，13 组供给，霰弹每次耗 6。两把同轴副仓按各自 ammoThingDef 补给。其余 21 座保留燃料或供电，其中 510 的 RemoteFuel 仅在 consumeFuelPerShot=1 时避开跨图二次扣费。三种跨图炮经 GlobalBallisticAttack 同时指向世界物与 HighOrbitAttack 载荷，后者发独立 II 弹。长矛无弹，须同时匹配枪、塔和 KT_SEALBullet。
- ¹ `TurretSettings.Sync → Remember → RememberStages` 在上游字典可用时沿 KT_weapon 主弹、替代、同轴和专属子弹递归，触达 30 弹。CE 把 Bomb 改为 Blunt，正伤钝段按伤害 ×0.4 后乘穿甲倍率，箭头给倍率 1 的推算值。203/381 燃烧弹的 Bomb 段分别为 80/120。² `NativeImpacts.ApplyBlast` 对识别到的炮塔爆炸且钝穿大于零时以弹端钝穿覆盖钝段。三联热弹与 Tesla 限危险通知，灭火与零伤在此早退。白昼用 RimWorld.Beam，继承 Bullet.Impact，原热穿 2，个人盾逻辑随 KTBeamBypassShields。
- `modules/Arms/Armor.cs` 的 SraArmor.Apply、`Source/NativeArms/Impacts.cs` 的 GuidedArmor、`modules/Turrets/SpecialArmor.cs` 的 UseCE 按实际来源将 SRA NoDamageFactor 的指定命中转给 ArmorUtilityCE。普通伤害行保留原 Worker，弹体参数另计。`SRA_ExplosionWithProcessing` 由 SRALib_DefOf 取用，独立 StartExplosion 也有入口。DangerTracker 落点或爆炸通知只说明危险上报。
- `modules/Shields/Startup.cs` 限六个 SRA 屏障、三种 Turbojet 盾及指定 ignoreShields 伤害。AT 与控制器经 DeflectorBridge 的 CE 线段/落点回调、SpecialShots 空爆/射线与 ExplosionBridge 的 StartExplosionCE 前缀。TryShieldDamage 计入 CE 破片载荷，FragmentBurst 仅在本次爆炸实际受抑制时取消配对投片。原生过载弹走上文拦截路径。
- `modules/Arms/PointDefense.cs` 的 BackpackScan、BackpackTracking 和 `modules/Turrets/LaserAds.cs` 的 Candidate 通过可选委托查询 `ReturnFlight.ReturnedBy(ProjectileCE, Faction)`。仅排除最后由本方成功返射的 CE 弹，其他来弹沿用原判敌。返射保留原射手和装备。NativeArms 的 StartCast.Postfix 经 CE CheckReload 进入供弹及战术检查，Feed.Busy 避让已有战术、换弹和取装作业。
- 双背包曲线导弹依能力弹仓。跳跃与冲刺经原生 Flyer，`modules/Arms/Impacts.cs` 改固定撞击，`modules/Gear/JetToolDamage.cs` 处理工具命中。轻重空袭芯片经手术、Hediff 授予五种 FlyOver。舰炮落体限 Blast.IsShipShell 的无来源、伤害、半径和类型组合。Odyssey 三能力和两个通信建筑分别查 strikes，轨道直接爆炸按 `Arms/Support.xml` 和 Blast.IsOrbitalBomb / IsOrbitalNarcotic 核对，发射式弹头另查原生 projectileDef 及其子弹。

## 可复核范围

在仓库根执行 `python3 -B modules/Shields/coverage.py > docs/coverage.md`。依赖 Python 3.10+、`ilspycmd --disable-updatecheck` 和 `tools/check_lasers.py --il` 所需的本地游戏与 Workshop 依赖。只读取当前 XML、源码和程序集元数据。

- 按 UFHI LoadFolders.xml 取目录，用 `tools/check_package_xml.py` 的 Composition 在内存叠加整包。Odyssey、MoeLotl 武器、其他顶层依赖整体开关、genericAmmo 共 16 组，每组通过主弹与物资唯一链接、肩炮断言，各有 46 或 47 个 AmmoSet。主表用全量条件，嵌套依赖按字段记录。按本包 ParentName 读取列表、标量与 Inherit=False，外部父类只核本文所引分支。
- 只追运行字段。XML 注释、说明、标签同名、条件测试、只读 `Laser.xml` 和单独 AmmoLink 均不构成发射证据。旧基线锁定分组、名称和旧状态的逐键摘要。合成或关键证据变化时需复审。
- 生成器调用 `tools/check_lasers.py --il` 复查原生盾效与母子弹链，逐组核对过载弹及三种拦截器配置。对交付 DLL 按方法体核关键 call/callvirt、返射委托签名与调用、CE 源码守卫和 Core 父补丁。交付 DLL 在检查前后比对完整 SHA-256，以下列前 12 位。
  `UFHI.Arms.dll` 4b3fd7529ced、`UFHI.Gear.dll` df2248b686c9、`UFHI.Shields.dll` 5ad6231bcc81、`UFHI.Turrets.dll` b9a17c4d4ad8、`UFHICE.NativeArms.dll` 10fe6ee03f97。

独立 QA 留证范围包括实际加载条件与补丁顺序、切换及供弹、弹体归属和护甲分段、重复技能字段、过载弹实际跨界与 EMP 停机、盾与近防竞争、跨图落点、空袭与轨道效果。主表按离线证据分类，步行机实测见上文专项记录。

## 手持远程

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `KTLaserArraygun` | Verb_Shoot；主→Bullet_KTLaserArraygun；Arms UFHI_Arms_KTLaserArraygun 仓90，耗1，Ammo_LaserChargePack；Bulk 10；ToolCE Cut 72/26；韧性 38 | Arms/Weapons.xml、Gear/Melee.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_101Rifle` | Verb_Shoot；主→KT_Bullet_101Rifle；Arms UFHI_Arms_KT_101Rifle 仓8，耗1，Ammo_8x35mmCharged_AP→通用 Ammo_RifleCharged_AP；Bulk 7；ToolCE Cut 42/18；韧性 28 | Arms/Weapons.xml、Gear/Melee.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_AR` | Verb_Shoot；主→Bullet_KT_AR；NativeArms UFHICE_Set_KT_AR 仓90，耗1，Ammo_LaserChargePack；Bulk 6；ToolCE Blunt 0/8，Blunt+Poke 0/5 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_Analnail` | Verb_ShootOneUse；主→Bullet_ElectromagneticCannon；一次性，弹端 NativeArms；Bulk 24；ToolCE Blunt 0/8 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Assassingun` | Verb_Shoot；主→KT_Bullet_Assassingun；Arms UFHI_Arms_KT_Assassingun 仓2，耗1，Ammo_12Gauge_Slug→通用 Ammo_Shotgun_Slug；Bulk 3；ToolCE Blunt 0/4 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Boltgun` | Verb_Shoot；主→Bullet_KT_Boltgun；Arms UFHI_Arms_KT_Boltgun 仓24，耗1，Ammo_20x42mm_APHE→通用 Ammo_LauncherGrenade_APHE；Bulk 10；ToolCE Blunt 0/10，Blunt+Poke 0/6 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_BoltgunP` | Verb_Shoot；主→Bullet_KT_BoltgunP；Arms UFHI_Arms_KT_BoltgunP 仓12，耗1，Ammo_25x40mmGrenade_HE→通用 Ammo_LauncherGrenade_HE；Bulk 12；ToolCE Blunt 0/10，Blunt+Poke 0/6 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Bow_Great` | Verb_Shoot；主→KT_Super_Arrow_Great；Arms UFHI_Arms_KT_Bow_Great 仓80，耗1，Ammo_GreatArrow_Steel；Bulk 5；ToolCE Blunt+Poke 0/4 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_DoomLauncher` | Verb_Shoot；主→Bullet_KT_DoomLauncher；Arms UFHI_Arms_KT_DoomLauncher 仓1，耗1，Ammo_ChargedRocket；Bulk 22；ToolCE Blunt 0/15，Blunt+Poke 0/10 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_HEAVYLASERCANNON` | Verb_Shoot；主→Bullet_KT_HEAVYLASERCANNON；Arms UFHI_Arms_KT_HEAVYLASERCANNON 仓6，耗1，Ammo_LaserChargePack；Bulk 15；ToolCE Blunt 0/15，Blunt+Poke 0/10 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_HMG` | SRA.Verb_ShootSustained；主→Bullet_KT_HMG；Arms UFHI_Arms_KT_HMG 仓180，耗1，Ammo_LaserChargePack；Bulk 14；ToolCE Blunt 0/15，Blunt+Poke 0/10 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_HPLASMA` | 切换·KT_HPLASMA_hediff；SRA.Verb_ShootSustained；主→KT_HPLASMA_Bullet；NativeArms UFHICE_Set_KT_HPLASMA 仓90，耗1，Ammo_PlasmaCellRifle；Bulk 16；ToolCE Blunt 0/12，Blunt+Poke 0/8；KT_HPLASMA_hediff | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_HPLASMA_Grenade` | 切换·KT_HPLASMA_hediff；Verb_Shoot；主→KT_HPLASMA_Bullet_II；NativeArms UFHICE_Set_KT_HPLASMA_Grenade 仓6，耗1，Ammo_PlasmaCellHeavy；Bulk 16；ToolCE Blunt 0/12，Blunt+Poke 0/8；KT_HPLASMA_hediff | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_HSMG` | Verb_Shoot；主→Bullet_KT_HSMG；NativeArms UFHICE_Set_KT_HSMG 仓75，耗1，Ammo_LaserChargePack；Bulk 4；ToolCE Blunt 0/6 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_LMG` | SRA.Verb_ShootSustained；主→Bullet_KT_HMG；Arms UFHI_Arms_KT_LMG 仓120，耗1，Ammo_LaserChargePack；Bulk 9；ToolCE Blunt 0/13，Blunt+Poke 0/8 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_LaserDMR` | SRA.Verb_ShootWithOffset；主→Bullet_KT_LaserDMR；Arms UFHI_Arms_KT_LaserDMR 仓36，耗1，Ammo_LaserChargePack；Bulk 10；ToolCE Blunt 0/10，Blunt+Poke 0/6 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_MG142D` | SRA.Verb_ShootSustained；主→KT_MG142D_Bullet；Arms UFHI_Arms_KT_MG142D 仓100，耗1，Ammo_6x24mmCharged→通用 Ammo_RifleCharged；Bulk 16；ToolCE Blunt 0/12，Blunt+Poke 0/8 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_Mininggun` | Verb_Shoot；主→Bullet_KT_Mininggun；Arms UFHI_Arms_KT_Mininggun 仓12，耗1，Ammo_LaserChargePack；Bulk 10；ToolCE Blunt 0/13，Blunt+Poke 0/8 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 可选 | 显式 | `KT_MoeLotl_Gatling` | 【接入】fxz.moelotlzombie.update；Verb_Shoot；主→Bullet_KT_MoeLotl_Gatling；Arms UFHI_Arms_KT_MoeLotl_Gatling 仓100，耗1，Ammo_LaserChargePack；Bulk 16；ToolCE Stab 72/20，Cut 48/25 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_MoeLotl.xml |
| 接入 | 显式 | `KT_Pistol` | Verb_Shoot；主→Bullet_KT_Pistol；NativeArms UFHICE_Set_KT_Pistol 仓60，耗1，Ammo_LaserChargePack；Bulk 2；ToolCE Blunt 0/5 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_Plasma_Pistol` | Verb_Shoot；主→Bullet_KT_Plasma_Pistol；NativeArms UFHICE_Set_KT_Plasma_Pistol 仓12，耗1，Ammo_PlasmaCellPistol；Bulk 4；ToolCE Blunt 0/8 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_Plasma.xml |
| 接入 | 显式 | `KT_Plasmagun` | Verb_Shoot；主→Bullet_KT_Plasmagun；NativeArms UFHICE_Set_KT_Plasmagun 仓24，耗1，Ammo_PlasmaCellRifle；Bulk 8；ToolCE Blunt 0/10 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Rumbler` | Verb_Shoot；主→Bullet_KT_Rumbler；Arms UFHI_Arms_KT_Rumbler 仓3，耗1，Shell_HighExplosive（随 CE 弹药开关）；Bulk 11.5；ToolCE Cut 12/7 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_SKGUN` | Verb_Shoot；主→Bullet_KT_SKGUN；Arms UFHI_Arms_KT_SKGUN 仓45，耗1，Ammo_LaserChargePack；Bulk 12；ToolCE Cut 30/12 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_SMG` | Verb_Shoot；主→Bullet_KT_SMG；NativeArms UFHICE_Set_KT_SMG 仓90，耗1，Ammo_LaserChargePack；Bulk 3；ToolCE Blunt 0/6 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_SPEAR` | Verb_Shoot；主→Bullet_KT_SPEAR；Arms UFHI_Arms_KT_SPEAR 仓12，耗1，Ammo_LaserChargePack；Bulk 10；ToolCE KT_Melee_AOE_II 125/80，KT_Melee_AOE 125/72；韧性 55 | Arms/Weapons.xml、Gear/Melee.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_SealMG` | 切换·KT_Sealweapon_hediff；Verb_Shoot；主→KT_Bullet_SealMG；Arms UFHI_Arms_KT_SealMG 仓64，耗1，Ammo_8x35mmCharged_AP→通用 Ammo_RifleCharged_AP；Bulk 20；ToolCE Stab 72/20，Cut 42/23；KT_Sealweapon_hediff；韧性 85 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_seal.xml |
| 接入 | 显式 | `KT_SealRailgun` | 切换·KT_Sealweapon_hediff；Verb_Shoot；主→KT_Bullet_SealRailgun；NativeArms UFHICE_Set_KT_SealRailgun 仓6，耗1，Ammo_8mmRailgun_Sabot；Bulk 18；ToolCE Stab 84/26，Cut 48/25；KT_Sealweapon_hediff；韧性 85 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_seal.xml |
| 接入 | 显式 | `KT_Sniper` | Verb_Shoot；主→Bullet_KT_Sniper；Arms UFHI_Arms_KT_Sniper 仓10，耗1，Ammo_LaserChargePack；Bulk 10；ToolCE Blunt 0/13，Blunt+Poke 0/8 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_SniperII` | SRA.Verb_ShootWithOffset；主→KT_SniperII_Bullet、替代→KT_SniperII_track_Bullet；Arms UFHI_Arms_KT_SniperII 仓6，耗1，Ammo_8x35mmCharged_AP→通用 Ammo_RifleCharged_AP；Bulk 10；ToolCE Cut 60/21；Settings.ScaleTracker | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Sniperknife` | Verb_ShootOneUse；主→KT_Bullet_Sniperknife；一次性，弹端 Arms；Bulk 1；ToolCE Stab 60/8，Cut 30/9 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Special_SMG` | Verb_Shoot；主→KT_Bullet_Special_SMG；Arms UFHI_Arms_KT_Special_SMG 仓60，耗1，Ammo_6x24mmCharged→通用 Ammo_RifleCharged；Bulk 4；ToolCE Blunt 0/8，Blunt+Poke 0/5 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Splitter_Gun` | Verb_Shoot；主→KT_Bullet_Splitter_Gun；NativeArms UFHICE_Set_KT_Splitter_Gun 仓4，耗1，Ammo_PlasmaCellHeavy；Bulk 12；ToolCE Blunt 0/10，Blunt+Poke 0/6 | Gear/WeaponTools.xml、UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Tranquilizer` | Verb_Shoot；主→Bullet_KT_Tranquilizer；Arms UFHI_Arms_KT_Tranquilizer 仓50，耗1，Ammo_Dart_Venom；Bulk 9；ToolCE Blunt 0/13，Blunt+Poke 0/8 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_WLL` | SRA.Verb_ShootWithOffset；主→KT_WLL_Bullet；Arms UFHI_Arms_KT_WLL 仓4，耗1，Ammo_50mmRocket_HE；Bulk 12.5；ToolCE Blunt 0/15，Blunt+Poke 0/10 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `KT_WSGW` | Verb_Shoot；主→Bullet_KT_WSGW；Arms UFHI_Arms_KT_WSGW 仓1，耗1，Ammo_ChargedRocket_BB；Bulk 35；ToolCE Cut 240/115 | Arms/Weapons.xml、Gear/WeaponTools.xml | ThingDefs_Items/KT_Weapons_special.xml |

## 炮塔建筑

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `KT100MMCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KT100MMCANNON；主→Bullet_KT100MMCANNON、替代→Bullet_KT100MMCANNON_II；Turrets.CompTurretFeed → UFHI_AmmoSet_KT100MMCANNON | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_100MMCANNON.xml |
| 原生 | 待核查 | `KT203MMCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KT203MMCANNON；主→Bullet_KT203MMCANNON、替代→Bullet_KT203MMCANNON_II；原仓 ComponentSpacer 容量40 | — | ThingDefs_defense_Buildings/KT_203MMCANNON.xml |
| 接入 | 显式 | `KT20MMACTurret` | SRA.Building_TurretGunHasSpeed；Gun_20MMAC；主→Bullet_20MMAC；Turrets.CompTurretFeed → UFHI_AmmoSet_KT20MMACTurret | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_20MMAC.xml |
| 原生 | 待核查 | `KT381MMCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KT381MMCANNON；主→Bullet_KT381MMCANNON、替代→Bullet_KT381MMCANNON_II；原仓 ComponentSpacer 容量30 | — | ThingDefs_defense_Buildings/KT_381MMCANNON.xml |
| 接入 | 显式 | `KT57MMCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KT57MMCANNON；主→Bullet_KT57MMCANNON；Turrets.CompTurretFeed → UFHI_AmmoSet_KT57MMCANNON | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_57MMCANNON.xml |
| 可选 | 待核查 | `KTBEAMCANNON` | 【原生】Ludeon.RimWorld.Odyssey；SRA.Building_TurretGunHasSpeed；Gun_KTBEAMCANNON；主→Bullet_KTBEAMCANNON；供电，无主燃料仓 | — | ThingDefs_defense_Buildings/KT_Beamcannon.xml |
| 原生 | 待核查 | `KTDOOMCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KTDOOMCANNON；主→Bullet_KTDOOMCANNON、替代→Bullet_KTDOOMCANNON_II；原仓 ComponentSpacer 容量5 | — | ThingDefs_defense_Buildings/KT_DOOMCANNON.xml |
| 接入 | 显式 | `KTEMPMORTAR` | SRA.Building_TurretGunHasSpeed；Gun_KTEMPMORTAR；主→KTEMPMORTAR_BULLET；Turrets.CompTurretFeed → UFHI_AmmoSet_KTEMPMORTAR | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_EMPMORTAR.xml |
| 接入 | 显式 | `KTGRANTAUTOCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KTGRANTAUTOCANNON；主→Bullet_KTGRANTAUTOCANNON；Turrets.CompTurretFeed → UFHI_AmmoSet_KTGRANTAUTOCANNON | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_GRANTAUTOCANNON.xml |
| 原生 | 待核查 | `KTLASERTURRET` | SRA.Building_TurretGunHasSpeed；Gun_KTLASERTURRET；主→Bullet_KTLASERTURRET；供电，无主燃料仓 | — | ThingDefs_defense_Buildings/KT_LASERCTURRET.xml |
| 原生 | 待核查 | `KTLM` | SRA.Building_TurretGunHasSpeed；Gun_KTLM；主→KTLM_BULLET；原仓 Steel 容量12 | — | ThingDefs_defense_Buildings/KT_LM.xml |
| 接入 | 显式 | `KTMACHINEGUN` | SRA.Building_TurretGunHasSpeed；Gun_KTMACHINEGUN；主→Bullet_KTMACHINEGUN；Turrets.CompTurretFeed → UFHI_AmmoSet_KTMACHINEGUN | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_MACHINEGUN.xml |
| 接入 | 显式 | `KTMACHINEGUN_Missile` | SRA.Building_TurretGunHasSpeed；Gun_KTMACHINEGUN_Missile；主→Bullet_KTMACHINEGUN、同轴→Bullet_KTMACHINEGUN_missile；Turrets.CompTurretFeed → UFHI_AmmoSet_KTMACHINEGUN | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_MACHINEGUN.xml |
| 原生 | 待核查 | `KTMEGARAILCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KTMEGARAILCANNON；主→Bullet_KTMEGARAILCANNON；原仓 ComponentSpacer 容量25 | — | ThingDefs_defense_Buildings/KT_MEGARAILCANNON.xml |
| 接入 | 显式 | `KTMGX94D` | SRA.Building_TurretGunHasSpeed；Gun_KTMGX94D；主→Bullet_KTMGX94D；Turrets.CompTurretFeed → UFHI_AmmoSet_KTMGX94D | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_MGX94.xml |
| 原生 | 待核查 | `KTNarcotic_MORTAR` | SRA.Building_TurretGunHasSpeed；Gun_KTNarcotic_MORTAR；主→KTNarcotic_MORTAR_BULLET；原仓 PsychoidLeaves 容量40 | — | ThingDefs_defense_Buildings/KT_Narcotic_MORTAR.xml |
| 原生 | 待核查 | `KTPLASMAAC` | SRA.Building_TurretGunHasSpeed；Gun_KTPLASMAAC；主→Bullet_KTPLASMAAC；供电，无主燃料仓 | — | ThingDefs_defense_Buildings/KT_PLASMAAC.xml |
| 原生 | 待核查 | `KTPLASMACANNON` | SRA.Building_TurretGunHasSpeed；Gun_KTPLASMACANNON；主→Bullet_KTPLASMACANNON；供电，无主燃料仓 | — | ThingDefs_defense_Buildings/KT_PLASMACANNON.xml |
| 原生 | 待核查 | `KTRAILAUTOGUN` | SRA.Building_TurretGunHasSpeed；Gun_KTRAILAUTOGUN；主→Bullet_KTRAILAUTOGUN；原仓 Steel 容量400 | — | ThingDefs_defense_Buildings/KT_RAILAUTOGUN.xml |
| 原生 | 待核查 | `KTRAILGUN` | SRA.Building_TurretGunHasSpeed；Gun_KTRAILGUN；主→Bullet_KTRAILGUN；原仓 Steel 容量40 | — | ThingDefs_defense_Buildings/KT_RAILGUN.xml |
| 接入 | 显式 | `KTROCKETTurret` | SRA.Building_TurretGunHasSpeed；Gun_KTROCKET；主→Bullet_KTROCKET、替代→Bullet_KTROCKET_IED；Turrets.CompTurretFeed → UFHI_AmmoSet_KTROCKETTurret | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_LIGHT_ROCKET.xml |
| 接入 | 显式 | `KTSHOTGUN` | SRA.Building_TurretGunHasSpeed；Gun_KTSHOTGUN；主→Bullet_KTSHOTGUN；Turrets.CompTurretFeed → UFHI_AmmoSet_KTSHOTGUN | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_SHOTGUN.xml |
| 原生 | 待核查 | `KTTranquilizerTurret` | SRA.Building_TurretGunHasSpeed；Gun_KTTranquilizerTurret；主→Bullet_KTTranquilizerTurret；原仓 Steel 容量80 | — | ThingDefs_defense_Buildings/KT_TranquilizerTurret.xml |
| 接入 | 待核查 | `KT_510MMCannon` | SRA.Building_TurretGunHasSpeed；Gun_KT_510MMCannon；主→Bullet_KT_510MMCannon；原仓 ComponentSpacer 容量60；载荷→Bombardment_KT_510MMCannon、世界→Cluster_KT_510MMCannon；仅跨图耗量 Turrets.RemoteFuel | — | ThingDefs_defense_Buildings/IntercontinentalTurret/KT_510MMCannon.xml |
| 接入 | 显式 | `KT_Bunker` | SRA.Building_TurretGunHasSpeed；Gun_KT_Bunker；主→Bullet_KT_Bunker；Turrets.CompTurretFeed → UFHI_AmmoSet_KT_Bunker | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_Bunker.xml |
| 原生 | 待核查 | `KT_Doom_missile` | SRA.Building_TurretGunHasSpeed；Gun_KT_Doom_missile；主→KT_Bullet_Doom_missile；原仓 ComponentSpacer 容量32 | — | ThingDefs_defense_Buildings/KT_MISSILEDOOM.xml |
| 接入 | 显式 | `KT_FirefigherTurret` | SRA.Building_TurretGunHasSpeed；Gun_KT_Firefigher；主→KT_Firefigher_BULLET；Turrets.CompTurretFeed → UFHI_AmmoSet_KT_FirefigherTurret | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_Firefigher_rocket.xml |
| 接入 | 显式 | `KT_LARGEAUTOCANNON` | SRA.Building_TurretGunHasSpeed；Gun_KT_LARGEAUTOCANNON；主→Bullet_KT_LARGEAUTOCANNON、同轴→Bullet_KT_LARGEAUTOCANNON_missile；Turrets.CompTurretFeed → UFHI_AmmoSet_KT_LARGEAUTOCANNON | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_LARGEAUTOCANNON.xml |
| 接入 | 显式 | `KT_LARGEAUTOCANNON_origin` | SRA.Building_TurretGunHasSpeed；Gun_KT_LARGEAUTOCANNON_origin；主→Bullet_KT_LARGEAUTOCANNON；Turrets.CompTurretFeed → UFHI_AmmoSet_KT_LARGEAUTOCANNON | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_LARGEAUTOCANNON.xml |
| 原生 | 待核查 | `KT_Massdriver` | SRA.Building_TurretGunHasSpeed；Gun_KT_Massdriver；主→Bullet_KT_Massdriver；原仓 ComponentSpacer 容量10；载荷→Bombardment_KT_Massdriver、世界→Cluster_KT_Massdriver | — | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 接入 | 显式 | `KT_Sniper_turret` | SRA.Building_TurretGunHasSpeed；Gun_KT_Sniper_turret；主→Bullet_KT_Sniper_turret；Turrets.CompTurretFeed → UFHI_AmmoSet_KT_Sniper_turret | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_Sniper.xml |
| 原生 | 待核查 | `KT_Turret_ElectromagneticCannon` | ECT.Building_TurretGunHasSpeed；Gun_ElectromagneticCannon；主→Bullet_ElectromagneticCannon；原仓 ComponentSpacer 容量60 | — | ThingDefs_defense_Buildings/KT_ElectromagneticCannon.xml |
| 接入 | 待核查 | `KT_Turret_Tachyon_Lances` | SRA.Building_TurretGunHasSpeed；KT_TurretGun_Tachyon_Lances；KT_SEALBullet；供电，无主燃料仓；Turrets.Beam 按施法塔上报危险 | — | ThingDefs_defense_Buildings/KT_Tachyon_Lances.xml |
| 原生 | 待核查 | `KT_missile` | SRA.Building_TurretGunHasSpeed；Gun_KT_missile；主→KT_Bullet_missile；原仓 ComponentIndustrial 容量8 | — | ThingDefs_defense_Buildings/KT_MISSILE.xml |
| 原生 | 待核查 | `KT_protontorpedo` | SRA.Building_TurretGunHasSpeed；Gun_KT_protontorpedo；主→KT_Bullet_protontorpedo；供电，无主燃料仓 | — | ThingDefs_defense_Buildings/KT_ENERGYMISSILE.xml |
| 原生 | 待核查 | `Turret_TripletTurbolasers` | SRA.Building_TurretGunHasSpeed；Gun_TripletTurbolasers；主→Bullet_TripletTurbolasers；供电，无主燃料仓；载荷→Bombardment_TripletTurbolasers、世界→Cluster_TripletTurbolasers | — | ThingDefs_defense_Buildings/IntercontinentalTurret/TripletTurbolasersTurret.xml |

## 炮塔与背包武器

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `Gun_20MMAC` | 塔·KT20MMACTurret；SRA.Verb_ShootWithOffset；主→Bullet_20MMAC；Turrets UFHI_AmmoSet_KT20MMACTurret 仓2000，耗1，Ammo_50BMG_FMJ→通用 Ammo_AntiMateriel_FMJ | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_20MMAC.xml |
| 原生 | 待核查 | `Gun_ElectromagneticCannon` | 塔·KT_Turret_ElectromagneticCannon；ECT.Verb_ShootWithOffset；主→Bullet_ElectromagneticCannon；原供给，弹端 NativeArms 物理参数 | — | ThingDefs_defense_Buildings/KT_ElectromagneticCannon.xml |
| 接入 | 显式 | `Gun_KT100MMCANNON` | 塔·KT100MMCANNON；SRA.Verb_ShootWithOffset；主→Bullet_KT100MMCANNON、替代→Bullet_KT100MMCANNON_II；Turrets UFHI_AmmoSet_KT100MMCANNON 仓100，耗1，Ammo_100x695mmRCannonShell_HE→通用 Ammo_HeavyCannonShell_HE | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_100MMCANNON.xml |
| 原生 | 待核查 | `Gun_KT203MMCANNON` | 塔·KT203MMCANNON；SRA.Verb_ShootWithOffset；主→Bullet_KT203MMCANNON、替代→Bullet_KT203MMCANNON_II；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_203MMCANNON.xml |
| 原生 | 待核查 | `Gun_KT381MMCANNON` | 塔·KT381MMCANNON；SRA.Verb_ShootWithOffset；主→Bullet_KT381MMCANNON、替代→Bullet_KT381MMCANNON_II；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_381MMCANNON.xml |
| 接入 | 显式 | `Gun_KT57MMCANNON` | 塔·KT57MMCANNON；SRA.Verb_ShootWithOffset；主→Bullet_KT57MMCANNON；Turrets UFHI_AmmoSet_KT57MMCANNON 仓120，耗1，Ammo_57x438mmBofors_HE→通用 Ammo_LightCannonShell_HE | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_57MMCANNON.xml |
| 可选 | 待核查 | `Gun_KTBEAMCANNON` | 【原生】宿主 Ludeon.RimWorld.Odyssey；塔·KTBEAMCANNON；SRA.Verb_ShootWithOffset；主→Bullet_KTBEAMCANNON；原供给，弹端 Beam 继承 Bullet，Turrets 限未挡且在图的 Impact 危险通知，热穿原生 | — | ThingDefs_defense_Buildings/KT_Beamcannon.xml |
| 原生 | 待核查 | `Gun_KTDOOMCANNON` | 塔·KTDOOMCANNON；SRA.Verb_ShootWithOffset；主→Bullet_KTDOOMCANNON、替代→Bullet_KTDOOMCANNON_II；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_DOOMCANNON.xml |
| 接入 | 显式 | `Gun_KTEMPMORTAR` | 塔·KTEMPMORTAR；SRA.Verb_ShootWithOffset；主→KTEMPMORTAR_BULLET；Turrets UFHI_AmmoSet_KTEMPMORTAR 仓15，耗1，Shell_EMP（迫击炮组） | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_EMPMORTAR.xml |
| 接入 | 显式 | `Gun_KTGRANTAUTOCANNON` | 塔·KTGRANTAUTOCANNON；SRA.Verb_ShootSustained；主→Bullet_KTGRANTAUTOCANNON；Turrets UFHI_AmmoSet_KTGRANTAUTOCANNON 仓4000，耗1，Ammo_30x173mmNATO_AP→通用 Ammo_Autocannon_AP | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_GRANTAUTOCANNON.xml |
| 原生 | 待核查 | `Gun_KTLASERTURRET` | 塔·KTLASERTURRET；SRA.Verb_ShootWithOffset；主→Bullet_KTLASERTURRET；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_LASERCTURRET.xml |
| 原生 | 待核查 | `Gun_KTLM` | 塔·KTLM；SRA.Verb_ShootWithOffset；主→KTLM_BULLET；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_LM.xml |
| 接入 | 显式 | `Gun_KTMACHINEGUN` | 塔·KTMACHINEGUN；SRA.Verb_ShootWithOffset；主→Bullet_KTMACHINEGUN；Turrets UFHI_AmmoSet_KTMACHINEGUN 仓400，耗1，Ammo_50BMG_FMJ→通用 Ammo_AntiMateriel_FMJ | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_MACHINEGUN.xml |
| 接入 | 显式 | `Gun_KTMACHINEGUN_Missile` | 塔·KTMACHINEGUN_Missile；SRA.Verb_ShootWithOffset；主→Bullet_KTMACHINEGUN、同轴→Bullet_KTMACHINEGUN_missile；副仓 Steel ×1 发/件；Turrets UFHI_AmmoSet_KTMACHINEGUN 仓400，耗1，Ammo_50BMG_FMJ→通用 Ammo_AntiMateriel_FMJ | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_MACHINEGUN.xml |
| 原生 | 待核查 | `Gun_KTMEGARAILCANNON` | 塔·KTMEGARAILCANNON；ECT.Verb_ShootWithOffset；主→Bullet_KTMEGARAILCANNON；原供给，弹端 NativeArms 物理参数 | — | ThingDefs_defense_Buildings/KT_MEGARAILCANNON.xml |
| 接入 | 显式 | `Gun_KTMGX94D` | 塔·KTMGX94D；SRA.Verb_ShootWithOffset；主→Bullet_KTMGX94D；Turrets UFHI_AmmoSet_KTMGX94D 仓400，耗1，Ammo_556x45mmNATO_FMJ→通用 Ammo_RifleIntermediate_FMJ | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_MGX94.xml |
| 原生 | 待核查 | `Gun_KTNarcotic_MORTAR` | 塔·KTNarcotic_MORTAR；SRA.Verb_ShootWithOffset；主→KTNarcotic_MORTAR_BULLET；原供给，弹端 Turrets 物理参数 | — | ThingDefs_defense_Buildings/KT_Narcotic_MORTAR.xml |
| 原生 | 待核查 | `Gun_KTPLASMAAC` | 塔·KTPLASMAAC；SRA.Verb_ShootSustained；主→Bullet_KTPLASMAAC；原供给，弹端 NativeArms 物理参数 | — | ThingDefs_defense_Buildings/KT_PLASMAAC.xml |
| 原生 | 待核查 | `Gun_KTPLASMACANNON` | 塔·KTPLASMACANNON；SRA.Verb_ShootWithOffset；主→Bullet_KTPLASMACANNON；原供给，弹端 NativeArms 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_PLASMACANNON.xml |
| 原生 | 待核查 | `Gun_KTRAILAUTOGUN` | 塔·KTRAILAUTOGUN；SRA.Verb_ShootWithOffset；主→Bullet_KTRAILAUTOGUN；原供给，弹端 NativeArms 物理参数 | — | ThingDefs_defense_Buildings/KT_RAILAUTOGUN.xml |
| 原生 | 待核查 | `Gun_KTRAILGUN` | 塔·KTRAILGUN；SRA.Verb_ShootWithOffset；主→Bullet_KTRAILGUN；原供给，弹端 NativeArms 物理参数 | — | ThingDefs_defense_Buildings/KT_RAILGUN.xml |
| 接入 | 显式 | `Gun_KTROCKET` | 塔·KTROCKETTurret；SRA.Verb_ShootWithOffset；主→Bullet_KTROCKET、替代→Bullet_KTROCKET_IED；Turrets UFHI_AmmoSet_KTROCKETTurret 仓120，耗1，Ammo_57mmRocket_HE | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_LIGHT_ROCKET.xml |
| 接入 | 显式 | `Gun_KTSHOTGUN` | 塔·KTSHOTGUN；SRA.Verb_ShootWithOffset；主→Bullet_KTSHOTGUN；Turrets UFHI_AmmoSet_KTSHOTGUN 仓84，耗6，Ammo_12Gauge_Buck→通用 Ammo_Shotgun_Buck | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_SHOTGUN.xml |
| 原生 | 待核查 | `Gun_KTTranquilizerTurret` | 塔·KTTranquilizerTurret；SRA.Verb_ShootWithOffset；主→Bullet_KTTranquilizerTurret；原供给，弹端 Turrets 仅 Bullet.Impact 危险通知，麻醉原生 | — | ThingDefs_defense_Buildings/KT_TranquilizerTurret.xml |
| 原生 | 待核查 | `Gun_KT_510MMCannon` | 塔·KT_510MMCannon；SRA.Verb_ShootWithOffset；主→Bullet_KT_510MMCannon；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/KT_510MMCannon.xml |
| 接入 | 显式 | `Gun_KT_Bunker` | 塔·KT_Bunker；SRA.Verb_ShootWithOffset；主→Bullet_KT_Bunker；Turrets UFHI_AmmoSet_KT_Bunker 仓800，耗1，Ammo_762x51mmNATO_FMJ→通用 Ammo_Rifle_FMJ | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_Bunker.xml |
| 原生 | 待核查 | `Gun_KT_Doom_missile` | 塔·KT_Doom_missile；SRA.Verb_ShootWithOffset；主→KT_Bullet_Doom_missile；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_MISSILEDOOM.xml |
| 接入 | 显式 | `Gun_KT_Firefigher` | 塔·KT_FirefigherTurret；SRA.Verb_ShootWithOffset；主→KT_Firefigher_BULLET；Turrets UFHI_AmmoSet_KT_FirefigherTurret 仓90，耗1，Shell_Firefoam（迫击炮组） | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_Firefigher_rocket.xml |
| 接入 | 显式 | `Gun_KT_LARGEAUTOCANNON` | 塔·KT_LARGEAUTOCANNON；SRA.Verb_ShootSustained；主→Bullet_KT_LARGEAUTOCANNON、同轴→Bullet_KT_LARGEAUTOCANNON_missile；副仓 ComponentIndustrial ×30 发/件；Turrets UFHI_AmmoSet_KT_LARGEAUTOCANNON 仓2500，耗1，Ammo_25x137mmNATO_AP→通用 Ammo_Autocannon_AP | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_LARGEAUTOCANNON.xml |
| 接入 | 显式 | `Gun_KT_LARGEAUTOCANNON_origin` | 塔·KT_LARGEAUTOCANNON_origin；SRA.Verb_ShootSustained；主→Bullet_KT_LARGEAUTOCANNON；Turrets UFHI_AmmoSet_KT_LARGEAUTOCANNON 仓2500，耗1，Ammo_25x137mmNATO_AP→通用 Ammo_Autocannon_AP | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_LARGEAUTOCANNON.xml |
| 原生 | 待核查 | `Gun_KT_Massdriver` | 塔·KT_Massdriver；SRA.Verb_ShootWithOffset；主→Bullet_KT_Massdriver；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 接入 | 显式 | `Gun_KT_Sniper_turret` | 塔·KT_Sniper_turret；SRA.Verb_ShootWithOffset；主→Bullet_KT_Sniper_turret；Turrets UFHI_AmmoSet_KT_Sniper_turret 仓60，耗1，Ammo_50BMG_AP→通用 Ammo_AntiMateriel_AP | Turrets/Feeds.xml | ThingDefs_defense_Buildings/KT_Sniper.xml |
| 原生 | 待核查 | `Gun_KT_missile` | 塔·KT_missile；SRA.Verb_ShootWithOffset；主→KT_Bullet_missile；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_MISSILE.xml |
| 原生 | 待核查 | `Gun_KT_protontorpedo` | 塔·KT_protontorpedo；SRA.Verb_ShootWithOffset；主→KT_Bullet_protontorpedo；原供给，弹端 Turrets 物理参数，含分段 | — | ThingDefs_defense_Buildings/KT_ENERGYMISSILE.xml |
| 原生 | 待核查 | `Gun_TripletTurbolasers` | 塔·Turret_TripletTurbolasers；SRA.Verb_ShootWithOffset；主→Bullet_TripletTurbolasers；原供给，弹端 Turrets.ApplyBlast 仅上报危险，热/EMP 原生 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/TripletTurbolasersTurret.xml |
| 接入 | 显式 | `KT_JETPACK_TURRET_GUN` | 挂载·KT_JETPACK_TURRET；Verb_Shoot；主→KT_JETPACK_TURRET_Bullet；原挂载/供给，弹端 Arms；Bulk 0.1 | Arms/Weapons.xml | Ability/KT_TurbojetBackpack_Abilities.xml |
| 接入 | 显式 | `KT_TurretGun_Tachyon_Lances` | 塔·KT_Turret_Tachyon_Lances；SRA.Verb_SRAShootBeam → KT_SEALBullet 穿800，Turrets.IsLance | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_Tachyon_Lances.xml |

## 机械体

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `KT_AG_TANK` | KTSuperHeavyMechanoid；Vehicle 甲 250/500；BasePawn 继承 Inventory + 机体弹药组件；ToolCE Blunt 0/390；挂载→KT_AG_TANK_LMG | Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_BIO_CATGIRL_fabricor` | KTLightMechanoid；Humanoid 甲 125/250；BasePawn 继承 Inventory + 机体弹药组件；挂载→KT_BIO_CATGIRL_ghost_turret | Gear/Mechanoids.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_BIO_CATGIRL_logistics` | KTLightMechanoid；Humanoid 甲 125/250；BasePawn 继承 Inventory + 机体弹药组件；挂载→KT_BIO_CATGIRL_ghost_turret | Gear/Mechanoids.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_Drone_GALO` | KTTinyMechanoid；Quadruped 甲 60/110；重置后补 Inventory + 机体弹药组件；ToolCE Bite 62/36，Blunt 0/48 | Gear/Mechanoids.xml | ThingDefs_Races/KT_Races_Mechanoid_drone.xml |
| 接入 | 显式 | `KT_Drone_Ghost` | KTTinyMechanoid；Plane 甲 60/110；重置后补 Inventory + 机体弹药组件；ToolCE Bite 62/36，Blunt 0/48，Blunt 0/36 | Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_drone.xml |
| 接入 | 显式 | `KT_GALO` | KTTinyMechanoid；Quadruped 甲 60/110；BasePawn 继承 Inventory + 机体弹药组件；ToolCE Bite 62/36，Blunt 0/48 | Gear/Mechanoids.xml | ThingDefs_Races/KT_Races_Mechanoid_galo.xml |
| 接入 | 显式 | `KT_Main_battlewalker` | KTSuperHeavyMechanoid；QuadrupedLow 甲 250/500；BasePawn 继承 Inventory + 机体弹药组件；ToolCE Blunt 0/580；挂载→KT_Main_battlewalker_machinegun、挂载→KT_Main_battlewalker_EMPlauncher、挂载→KT_Main_battlewalker_war_tramples；CE 自动 CheckIntercept 对地 R6 | Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |

## PawnKindDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | CE自动 | `KT_AG_TANK` | KT_AG_TANK → CE 自动 Loadout 2–5；初始 KT_AG_TANK_Hediff；标签候选 KT_AG_TANK_Turret、KT_AG_TANK_turret_AAGUN、KT_AG_TANK_turret_Rocket；SmokepopMech | — | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | CE自动 | `KT_BIO_CATGIRL_fabricor` | KT_BIO_CATGIRL_fabricor → CE 自动 Loadout 2–5；初始 KT_BCG_Hediff；标签候选 KT_BIO_CATGIRL_Meleeweapon、KT_BIO_CATGIRL_Machinegun、KT_BIO_CATGIRL_Grenadelauncher、KT_BIO_CATGIRL_Railgun；KT_Longjump_biocat、KT_TerrorRoar_biocat（Ludeon.RimWorld.Odyssey） | — | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | CE自动 | `KT_BIO_CATGIRL_logistics` | KT_BIO_CATGIRL_logistics → CE 自动 Loadout 2–5；初始 KT_BCG_Hediff；标签候选 KT_BIO_CATGIRL_Meleeweapon、KT_BIO_CATGIRL_Machinegun、KT_BIO_CATGIRL_Grenadelauncher、KT_BIO_CATGIRL_Railgun；KT_Longjump_biocat、KT_TerrorRoar_biocat（Ludeon.RimWorld.Odyssey） | — | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 待核查 | `KT_Drone_GALO` | KT_Drone_GALO → CE 自动 Loadout 2–5；初始 KT_drone_Hediff；标签候选 KT_Galo_weapon | — | ThingDefs_Races/KT_Races_Mechanoid_drone.xml |
| 接入 | 待核查 | `KT_Drone_Ghost` | KT_Drone_Ghost → CE 自动 Loadout 2–5；初始 KT_drone_Hediff；标签候选 KT_Drone_Ghost_gun | — | ThingDefs_Races/KT_Races_Mechanoid_drone.xml |
| 接入 | CE自动 | `KT_GALO` | KT_GALO → CE 自动 Loadout 2–5；初始 KT_Galo_Hediff；标签候选 KT_Galo_weapon | — | ThingDefs_Races/KT_Races_Mechanoid_galo.xml |
| 接入 | CE自动 | `KT_Main_battlewalker` | KT_Main_battlewalker → CE 自动 Loadout 2–5；初始 KT_battlewalker_Hediff；标签候选 KT_Main_battlewalker_main_gun、KT_Battle_walker_main_autogun、KT_Battle_walker_main_gatling_gun；KT_FlyOver_AX_Attack、KT_doommissile（重复字段，见授予风险） | — | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | CE自动 | `KT_Main_battlewalker_PawnKind_main_autogun` | KT_Main_battlewalker → CE 自动 Loadout 2–5；初始 KT_battlewalker_Hediff；标签候选 KT_Battle_walker_main_autogun；KT_FlyOver_AX_Attack、KT_doommissile（重复字段，见授予风险） | — | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | CE自动 | `KT_Main_battlewalker_PawnKind_main_gatling` | KT_Main_battlewalker → CE 自动 Loadout 2–5；初始 KT_battlewalker_Hediff；标签候选 KT_Battle_walker_main_gatling_gun；KT_FlyOver_AX_Attack、KT_doommissile（重复字段，见授予风险） | — | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |

## 机械体武器

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `KT_AG_TANK_LMG` | 挂载·KT_AG_TANK；Verb_Shoot；主→KT_Bullet_AG_TANK_LMG；原挂载/供给，弹端 Arms；Bulk 12 | Arms/Weapons.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_AG_TANK_Turret` | 切换·KT_AG_TANK_Hediff、候选·KT_AG_TANK；Verb_Shoot；主→KT_Bullet_AG_TANK_Turret；原挂载/供给，弹端 Arms；Bulk 40；ToolCE Blunt 0/110；韧性 90 | Arms/Weapons.xml、Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_AG_TANK_turret_AAGUN` | 切换·KT_AG_TANK_Hediff、候选·KT_AG_TANK；SRA.Verb_ShootSustained；主→KT_Bullet_AG_TANK_Turret_AAGUN；原挂载/供给，弹端 Arms；Bulk 32；ToolCE Blunt 0/110；韧性 90 | Arms/Weapons.xml、Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_AG_TANK_turret_Rocket` | 切换·KT_AG_TANK_Hediff、候选·KT_AG_TANK；Verb_Shoot；主→KT_Bullet_AG_TANK_Turret_Rocket；原挂载/供给，弹端 Arms；Bulk 36；ToolCE Blunt 0/110；韧性 90 | Arms/Weapons.xml、Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_BIO_CATGIRL_Grenadelauncher` | 切换·KT_BCG_Hediff、候选·KT_BIO_CATGIRL_fabricor、候选·KT_BIO_CATGIRL_logistics；Verb_Shoot；主→KT_Bullet_BIO_CATGIRL_Grenadelauncher；原挂载/供给，弹端 NativeArms；Bulk 12；ToolCE Blunt 0/12，Blunt+Poke 0/12；韧性 32 | Gear/Melee.xml、UFHICE_NativeArms.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_BIO_CATGIRL_Machinegun` | 切换·KT_BCG_Hediff、候选·KT_BIO_CATGIRL_fabricor、候选·KT_BIO_CATGIRL_logistics；SRA.Verb_ShootSustained；主→KT_Bullet_BIO_CATGIRL_Machinegun；原挂载/供给，弹端 Arms；Bulk 12；ToolCE KT_Melee_AOE 95/38；韧性 45 | Arms/Weapons.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_BIO_CATGIRL_Railgun` | 切换·KT_BCG_Hediff、候选·KT_BIO_CATGIRL_fabricor、候选·KT_BIO_CATGIRL_logistics；Verb_Shoot；主→KT_Bullet_BIO_CATGIRL_Railgun；原挂载/供给，弹端 NativeArms；Bulk 14；ToolCE Blunt 0/12，Blunt+Poke 0/12；韧性 32 | Gear/Melee.xml、UFHICE_NativeArms.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_BIO_CATGIRL_ghost_turret` | 挂载·KT_BIO_CATGIRL_fabricor、挂载·KT_BIO_CATGIRL_logistics；Verb_Shoot；主→KT_Bullet_BIO_CATGIRL_ghost_turret；原挂载/供给，弹端 Arms；Bulk 0.1 | Arms/Weapons.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_Battle_walker_main_autogun` | 切换·KT_battlewalker_Hediff、候选·KT_Main_battlewalker、候选·KT_Main_battlewalker_PawnKind_main_autogun；Verb_Shoot；主→KT_Bullet_Battle_walker_main_autogun；原挂载/供给，弹端 Arms；Bulk 42；ToolCE Blunt 0/110；韧性 110 | Arms/Weapons.xml、Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Battle_walker_main_gatling_gun` | 切换·KT_battlewalker_Hediff、候选·KT_Main_battlewalker、候选·KT_Main_battlewalker_PawnKind_main_gatling；SRA.Verb_ShootSustained；主→KT_Bullet_Battle_walker_main_gatling_gun；原挂载/供给，弹端 Arms；Bulk 48；ToolCE Blunt 0/110；韧性 110 | Arms/Weapons.xml、Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Drone_Ghost_gun` | 候选·KT_Drone_Ghost；SRA.Verb_ShootSustained；主→KT_Bullet_Drone_Ghost；原挂载/供给，弹端 Arms；Bulk 6；ToolCE Blunt 0/45；韧性 18 | Arms/Weapons.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_drone.xml |
| 接入 | 显式 | `KT_Main_battlewalker_EMPlauncher` | 挂载·KT_Main_battlewalker；Verb_Shoot；主→KT_Main_battlewalker_EMPlauncher_BULLET；原挂载/供给，弹端 Arms；Bulk 16 | Arms/Weapons.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Main_battlewalker_machinegun` | 挂载·KT_Main_battlewalker；Verb_Shoot；主→KT_Bullet_Main_battlewalker_machinegunn；原挂载/供给，弹端 Arms；Bulk 14 | Arms/Weapons.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Main_battlewalker_main_gun` | 切换·KT_battlewalker_Hediff、候选·KT_Main_battlewalker；Verb_Shoot；主→KT_Bullet_Main_battlewalker_main_gun；原挂载/供给，弹端 Arms；Bulk 60；ToolCE Blunt 0/110；韧性 110 | Arms/Weapons.xml、Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 待核查 | `KT_Main_battlewalker_war_tramples` | 挂载·KT_Main_battlewalker；Verb_Shoot；主→KT_Bullet_Main_battlewalker_war_tramples；原挂载/供给，弹端 Arms；Bulk 0 | Arms/Weapons.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |

## AbilityDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 原生 | 待核查 | `Ability_BezierMissileLaunch` | 穿戴·TurbojetBackpack_kindseal → TurbojetBackpack.Verb_BezierMissileLaunch（4充能）→ Projectile_BezierMissile | — | Ability/Ability_BezierMissileLaunch.xml |
| 原生 | 待核查 | `Ability_BezierMissileLaunch_II` | 穿戴·TurbojetBackpack_Armed → TurbojetBackpack.Verb_BezierMissileLaunch（2充能）→ Projectile_BezierMissile | — | Ability/Ability_BezierMissileLaunch.xml |
| 外围 | 待核查 | `KT_AGT_AP` | 无授予 → AbilityLaunchProjectile → Proj_KT_AGT_AP，仅弹体有补丁 | — | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 原生 | 待核查 | `KT_FlyOver_AX_5000KG_Attack` | 植入·KT_Light_Air_Strike → AbilitySpawnFlyOver → KT_FlyOver_AX_5000KG，后续载荷另列 | — | Ability/KT_Air_Strike_Abilities.xml |
| 原生 | 待核查 | `KT_FlyOver_AX_Attack` | 植入·KT_Light_Air_Strike、种类·KT_Main_battlewalker → AbilitySpawnFlyOver → KT_FlyOver_AX，后续载荷另列 | — | Ability/KT_Air_Strike_Abilities.xml |
| 原生 | 待核查 | `KT_FlyOver_Bomber_Attack` | 植入·KT_Light_Air_Strike → AbilitySpawnFlyOver → KT_FlyOver_Bomber，后续载荷另列 | — | Ability/KT_Air_Strike_Abilities.xml |
| 原生 | 待核查 | `KT_FlyOver_Super_Destroyer_Attack` | 植入·KT_Heavy_Air_Strike → AbilitySpawnFlyOver → KT_FlyOver_Super_Destroyer，后续载荷另列 | — | Ability/KT_Air_Strike_Abilities.xml |
| 原生 | 待核查 | `KT_FlyOver_Supportship_Attack` | 植入·KT_Heavy_Air_Strike → AbilitySpawnFlyOver → KT_FlyOver_Supportship，后续载荷另列 | — | Ability/KT_Air_Strike_Abilities.xml |
| 原生 | 待核查 | `KT_Longjump_biocat` | 种类·KT_BIO_CATGIRL_fabricor、种类·KT_BIO_CATGIRL_logistics → LongJumpMech 跳跃，范围 80 | — | Ability/KT_Abilities.xml |
| 可选 | 待核查 | `KT_TerrorRoar_biocat` | 【原生】Ludeon.RimWorld.Odyssey；种类·KT_BIO_CATGIRL_fabricor、种类·KT_BIO_CATGIRL_logistics → AnimalRoar / Terror | — | Ability/KT_Abilities.xml |
| 原生 | 待核查 | `KT_doommissile` | 种类·KT_Main_battlewalker（重复字段）→ AbilityLaunchProjectile → Proj_kt_doommissile，Arms 处理弹端 | — | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 原生 | 待核查 | `TurbojetDash_Ability` | 穿戴·TurbojetBackpack、穿戴·TurbojetBackpack_kindseal → TurbojetBackpack.Verb_TurbojetDash → PawnFlyer_Turbojet_Dash，撞击另列 | — | Ability/KT_TurbojetBackpack_Abilities.xml |
| 原生 | 待核查 | `TurbojetJump_Ability` | 穿戴·TurbojetBackpack、穿戴·TurbojetBackpack_Armed、穿戴·TurbojetBackpack_kindseal → TurbojetBackpack.Verb_TurbojetJump → PawnFlyer_Turbojet_Jump，撞击另列 | — | Ability/KT_TurbojetBackpack_Abilities.xml |
| 可选 | 待核查 | `UFHICHE_OrbitalBarrageAbility` | 【原生】Odyssey；植入·KT_OrbitalSupport → OrbitalAbilityExtension → UFHICHE_SingleStrike、UFHICHE_Barrage_small_Area | — | Odyssey/Defs/AbilityDefs/PawnStrike.xml |
| 可选 | 待核查 | `UFHICHE_OrbitalPrecisionAbility` | 【原生】Odyssey；植入·KT_OrbitalSupport → OrbitalAbilityExtension → UFHICHE_SinglePrecisionStrike | — | Odyssey/Defs/AbilityDefs/PawnStrike.xml |
| 可选 | 待核查 | `UFHICHE_OrbitalWorldAbility` | 【原生】Odyssey；植入·KT_OrbitalSupport → OrbitalAbilityExtension → UFHICHE_WorldStrike_small | — | Odyssey/Defs/AbilityDefs/PawnStrike.xml |

## 弹体

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `Bullet_20MMAC` | 主·Gun_20MMAC；Bullet / TurretProjectileProperties；Bullet ×15，基穿 50；锐/钝 50/24；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_20MMAC.xml |
| 接入 | 显式 | `Bullet_ElectromagneticCannon` | 主·KT_Analnail、主·Gun_ElectromagneticCannon；ECT.Projectile_HeavyArmourPiercer / NativeShot；Bomb ×1200，基穿 1000；高抛；锐/钝 0/1000；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_defense_Buildings/KT_ElectromagneticCannon.xml |
| 接入 | 显式 | `Bullet_KT100MMCANNON` | 主·Gun_KT100MMCANNON；Projectile_Explosive / TurretProjectileProperties；KTBomb_10P ×100，基穿 40；高抛；锐/钝 0/40；爆前→Filth_BlastMark；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_100MMCANNON.xml |
| 接入 | 显式 | `Bullet_KT100MMCANNON_II` | 替代·Gun_KT100MMCANNON；SRA.Projectile_MultiExplosive / TurretProjectileProperties；Bomb ×80，基穿 24；高抛；锐/钝 0/24；段 Bomb ×60 穿 1.0→24¹；子→Bullet_KT100MMCANNON_II_bulletLaunches ×12；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_100MMCANNON.xml |
| 接入 | 显式 | `Bullet_KT100MMCANNON_II_bulletLaunches` | 子弹·Bullet_KT100MMCANNON_II；Projectile_Explosive / TurretProjectileProperties；Bomb ×40，基穿 16；高抛；锐/钝 0/16；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_100MMCANNON.xml |
| 接入 | 显式 | `Bullet_KT203MMCANNON` | 主·Gun_KT203MMCANNON；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KTBomb_20P ×400，基穿 160；高抛；锐/钝 0/160；段 KTBomb_20P ×400 穿 1.2→160¹；段 KTBomb_EMPTY ×50 穿 100；段 Stun ×5 穿 0.1；段前→Filth_BlastMark；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_203MMCANNON.xml |
| 接入 | 显式 | `Bullet_KT203MMCANNON_II` | 替代·Gun_KT203MMCANNON；SRA.Projectile_MultiExplosive / TurretProjectileProperties；Flame ×100，基穿 1.2；高抛；段 Bomb ×200 穿 1.2→80¹；段 Flame ×100 穿 1.0；段 Stun ×5 穿 0.1；段前→Filth_Fuel；段后→Filth_Fuel；Turrets.RememberStages 处理 Bomb，燃烧原生 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_203MMCANNON.xml |
| 接入 | 显式 | `Bullet_KT381MMCANNON` | 主·Gun_KT381MMCANNON；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KTBomb_50P ×650，基穿 260；高抛；锐/钝 0/260；段 KTBomb_50P ×650 穿 1.8→260¹；段 KTBomb_EMPTY ×70 穿 120；段 Stun ×8 穿 0.1；段前→Filth_BlastMark；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_381MMCANNON.xml |
| 接入 | 显式 | `Bullet_KT381MMCANNON_II` | 替代·Gun_KT381MMCANNON；SRA.Projectile_MultiExplosive / TurretProjectileProperties；Flame ×150，基穿 1.2；高抛；段 Bomb ×300 穿 1.4→120¹；段 Flame ×150 穿 1.0；段 Stun ×10 穿 0.1；段前→Filth_Fuel；段后→Filth_Fuel；Turrets.RememberStages 处理 Bomb，燃烧原生 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_381MMCANNON.xml |
| 接入 | 显式 | `Bullet_KT57MMCANNON` | 主·Gun_KT57MMCANNON；Projectile_Explosive / TurretProjectileProperties；Bomb ×50，基穿 20；锐/钝 0/20；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_57MMCANNON.xml |
| 可选 | 显式 | `Bullet_KTBEAMCANNON` | 【接入】宿主 Ludeon.RimWorld.Odyssey；主·Gun_KTBEAMCANNON；Beam / TurretProjectileProperties；KTBeamBypassShields ×25，基穿 2；Beam 继承 Bullet，Turrets 限未挡且在图的 Impact 危险通知，热穿原生 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_Beamcannon.xml |
| 接入 | 显式 | `Bullet_KTDOOMCANNON` | 主·Gun_KTDOOMCANNON；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KT_SEALBomb ×5000，基穿 2000；高抛；锐/钝 0/2000；段 KT_SEALBomb ×5000 穿 5→2000¹；段 KTBomb_EMPTY ×100 穿 120；段 Stun ×15 穿 0.1；段前→KT_CraterLarge_II；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_DOOMCANNON.xml |
| 接入 | 显式 | `Bullet_KTDOOMCANNON_1_II` | 子弹·Bullet_KTDOOMCANNON_II；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KTBomb_EMPTY_50P ×1500，基穿 200；高抛；锐/钝 200/600；段 KTBomb_EMPTY_50P ×1500 穿 200；段 Stun ×15 穿 0.1；子→Bullet_KTDOOMCANNON_2_II ×1；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_DOOMCANNON.xml |
| 接入 | 显式 | `Bullet_KTDOOMCANNON_2_II` | 子弹·Bullet_KTDOOMCANNON_1_II；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KTBomb_EMPTY_10P ×500，基穿 120；高抛；锐/钝 120/200；段 KTBomb_EMPTY_10P ×500 穿 120；段 Stun ×15 穿 0.1；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_DOOMCANNON.xml |
| 接入 | 显式 | `Bullet_KTDOOMCANNON_II` | 替代·Gun_KTDOOMCANNON；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KT_SEALBomb ×3000，基穿 1200；高抛；锐/钝 0/1200；段 KT_SEALBomb ×3000 穿 5→1200¹；段 KTBomb_EMPTY ×100 穿 120；段 Stun ×15 穿 0.1；子→Bullet_KTDOOMCANNON_1_II ×1；段前→KT_CraterLarge_II；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_DOOMCANNON.xml |
| 接入 | 显式 | `Bullet_KTGRANTAUTOCANNON` | 主·Gun_KTGRANTAUTOCANNON；SRA.Projectile_BulletWithEffect / TurretProjectileProperties；Bullet ×36，基穿 135；锐/钝 135/144；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_GRANTAUTOCANNON.xml |
| 接入 | 显式 | `Bullet_KTLASERTURRET` | 主·Gun_KTLASERTURRET；SRA.Projectile_MultiExplosive_Beam / TurretProjectileProperties；KT_Beamflashlight ×70，基穿 120；锐/钝 120/70；段 EMP ×50 穿 4；段 KTBLUEBomb_slow ×50 穿 120；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_LASERCTURRET.xml |
| 接入 | 显式 | `Bullet_KTLaserArraygun` | 主·KTLaserArraygun；SRA.Projectile_BeamWithEffect / NativeRound；KT_Beamflashlight ×24，基穿 105；锐/钝 105/19；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `Bullet_KTMACHINEGUN` | 主·Gun_KTMACHINEGUN、主·Gun_KTMACHINEGUN_Missile；Bullet / TurretProjectileProperties；Bullet ×15，基穿 80；锐/钝 80/24；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_MACHINEGUN.xml |
| 接入 | 显式 | `Bullet_KTMACHINEGUN_missile` | 同轴·Gun_KTMACHINEGUN_Missile；SRA.Projectile_MultiExplosive_NorthArcTrail / TurretProjectileProperties；Bomb ×50，基穿 20；高抛；锐/钝 0/20；段 Bomb ×50 穿 1.35→20¹；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_MACHINEGUN.xml |
| 接入 | 显式 | `Bullet_KTMEGARAILCANNON` | 主·Gun_KTMEGARAILCANNON；ECT.Projectile_HeavyArmourPiercer / NativeShot；Bomb ×800，基穿 1000；高抛；锐/钝 0/1000；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_defense_Buildings/KT_MEGARAILCANNON.xml |
| 接入 | 显式 | `Bullet_KTMGX94D` | 主·Gun_KTMGX94D；Bullet / TurretProjectileProperties；Bullet ×8，基穿 12；锐/钝 12/12；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_MGX94.xml |
| 接入 | 显式 | `Bullet_KTPLASMAAC` | 主·Gun_KTPLASMAAC；SRA.Projectile_BulletWithEffect / NativeShot；Bullet ×30，基穿 95；锐/钝 95/32；附 EMP；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_defense_Buildings/KT_PLASMAAC.xml |
| 接入 | 显式 | `Bullet_KTPLASMACANNON` | 主·Gun_KTPLASMACANNON；SRA.Projectile_MultiExplosive / NativeShot；KTBLUEBomb ×160，基穿 100；高抛；锐/钝 100/160；段 KTBLUEBomb ×160 穿 100；段 EMP ×50 穿 8；子→KT_Bullet_shield_overloader ×4；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_defense_Buildings/KT_PLASMACANNON.xml |
| 接入 | 显式 | `Bullet_KTRAILAUTOGUN` | 主·Gun_KTRAILAUTOGUN；SRA.Projectile_SRA_Railgun / NativeShot；Bullet ×65，基穿 150；锐/钝 150/260；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_defense_Buildings/KT_RAILAUTOGUN.xml |
| 接入 | 显式 | `Bullet_KTRAILGUN` | 主·Gun_KTRAILGUN；ECT.Projectile_GuidedCartridge / NativeShot；KTBomb_EMPTY ×300，基穿 200；高抛；锐/钝 200/400；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_defense_Buildings/KT_RAILGUN.xml |
| 接入 | 显式 | `Bullet_KTROCKET` | 主·Gun_KTROCKET；Projectile_Explosive / TurretProjectileProperties；Bomb ×40，基穿 16；高抛；锐/钝 0/16；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_LIGHT_ROCKET.xml |
| 原生 | 显式 | `Bullet_KTROCKET_IED` | 替代·Gun_KTROCKET；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KTBomb_EMPTY ×0，基穿 —；高抛；段 KTBomb_EMPTY ×0 穿 0；爆前→KTROCKET_IED_Trap；段前→KTROCKET_IED_Trap；零伤布雷，后续陷阱另列 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_LIGHT_ROCKET.xml |
| 接入 | 显式 | `Bullet_KTSHOTGUN` | 主·Gun_KTSHOTGUN；Bullet / TurretProjectileProperties；Blunt ×12，基穿 4.52；锐/钝 0/4.52；附 EMP；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_SHOTGUN.xml |
| 接入 | 显式 | `Bullet_KTTranquilizerTurret` | 主·Gun_KTTranquilizerTurret；Bullet / TurretProjectileProperties；BulletTranquilizer ×4，基穿 —；Turrets 仅 Bullet.Impact 危险通知，麻醉原生 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_TranquilizerTurret.xml |
| 接入 | 显式 | `Bullet_KT_510MMCannon` | 主·Gun_KT_510MMCannon；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KT_SEALBomb_With_II_effect ×1500，基穿 600；高抛；锐/钝 0/600；段 KT_SEALBomb_With_II_effect ×1500 穿 20→600²；段 KTBomb_EMPTY ×100 穿 120；段 Stun ×15 穿 0.1；段前→KT_CraterLarge_II；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/IntercontinentalTurret/KT_510MMCannon.xml |
| 接入 | 显式 | `Bullet_KT_510MMCannon_II` | 跨图·Bombardment_KT_510MMCannon；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KT_SEALBomb_With_II_effect ×1500，基穿 600；高抛；锐/钝 0/600；段 KT_SEALBomb_With_II_effect ×1500 穿 20→600²；段 KTBomb_EMPTY ×100 穿 120；段 Stun ×15 穿 0.1；段前→KT_CraterLarge_II；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/IntercontinentalTurret/KT_510MMCannon.xml |
| 接入 | 显式 | `Bullet_KT_AR` | 主·KT_AR；SRA.Projectile_BeamWithEffect / NativeShot；KT_Beamflashlight ×21，基穿 90；锐/钝 90/18；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_Boltgun` | 主·KT_Boltgun；Projectile_Explosive / NativeRound；KTBomb_20P ×45，基穿 28；锐/钝 0/28；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_BoltgunP` | 主·KT_BoltgunP；Projectile_Explosive / NativeRound；KTBomb_20P ×80，基穿 42；锐/钝 0/42；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `Bullet_KT_Bunker` | 主·Gun_KT_Bunker；Bullet / TurretProjectileProperties；Bullet ×15，基穿 90；锐/钝 90/18；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_Bunker.xml |
| 接入 | 显式 | `Bullet_KT_DoomLauncher` | 主·KT_DoomLauncher；Projectile_Explosive / NativeRound；KTBomb_50P ×2500，基穿 1000；高抛；锐/钝 0/1000；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_HEAVYLASERCANNON` | 主·KT_HEAVYLASERCANNON；SRA.Projectile_MultiExplosive_Beam / NativeRound；KT_Beamflashlight ×150，基穿 135；锐/钝 135/55；段 KTREDomb ×110 穿 95；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_HMG` | 主·KT_LMG、主·KT_HMG；SRA.Projectile_BeamWithEffect / NativeRound；KT_Beamflashlight ×28，基穿 99；锐/钝 99/24；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_HSMG` | 主·KT_HSMG；SRA.Projectile_BeamWithEffect / NativeShot；KT_Beamflashlight ×19，基穿 75；锐/钝 75/20；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_LARGEAUTOCANNON` | 主·Gun_KT_LARGEAUTOCANNON、主·Gun_KT_LARGEAUTOCANNON_origin；Bullet / TurretProjectileProperties；Bullet ×26，基穿 100；锐/钝 100/104；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_LARGEAUTOCANNON.xml |
| 接入 | 显式 | `Bullet_KT_LARGEAUTOCANNON_missile` | 同轴·Gun_KT_LARGEAUTOCANNON；SRA.Projectile_MultiExplosive_NorthArcTrail / TurretProjectileProperties；Bomb ×75，基穿 30；高抛；锐/钝 0/30；段 Bomb ×75 穿 1.35→30¹；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_LARGEAUTOCANNON.xml |
| 外围 | 待核查 | `Bullet_KT_LMG` | 无发射边；SRA.Projectile_BeamWithEffect / 原属性；KT_Beamflashlight ×18，基穿 0.75；LMG 与 HMG 共用另一弹 | — | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_LaserDMR` | 主·KT_LaserDMR；SRA.Projectile_BeamWithEffect / NativeRound；KT_Beamflashlight ×72，基穿 120；锐/钝 120/32；附 KT_Special_LaserDMR；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `Bullet_KT_Massdriver` | 主·Gun_KT_Massdriver；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KT_SEALBomb_With_effect ×120000，基穿 48000；高抛；锐/钝 0/48000；段 KT_SEALBomb_With_effect ×120000 穿 200→48000²；段后→KT_CraterLarge；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 接入 | 显式 | `Bullet_KT_Massdriver_II` | 跨图·Bombardment_KT_Massdriver；SRA.Projectile_MultiExplosive / TurretProjectileProperties；KT_SEALBomb_With_effect ×20000，基穿 8000；高抛；锐/钝 0/8000；段 KT_SEALBomb_With_effect ×20000 穿 200→8000²；段前→KT_CraterLarge；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 接入 | 显式 | `Bullet_KT_Mininggun` | 主·KT_Mininggun；SRA.Projectile_MultiExplosive / NativeRound；KTREDomb_Buildingkiller ×50，基穿 65；锐/钝 65/25；段 KTREDomb_Buildingkiller ×50 穿 65；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 可选 | 显式 | `Bullet_KT_MoeLotl_Gatling` | 【接入】宿主 fxz.moelotlzombie.update；主·KT_MoeLotl_Gatling；Bullet / NativeRound；Bullet ×8，基穿 40；锐/钝 40/12；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_MoeLotl.xml |
| 接入 | 显式 | `Bullet_KT_Pistol` | 主·KT_Pistol；SRA.Projectile_BeamWithEffect / NativeShot；KT_Beamflashlight ×14，基穿 60；锐/钝 60/14；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_Plasma_Pistol` | 主·KT_Plasma_Pistol；SRA.Projectile_MultiExplosive / NativeShot；KTBLUEBomb ×60，基穿 100；锐/钝 100/60；段 KTBLUEBomb ×60 穿 100；段 EMP ×50 穿 8；子→KT_Bullet_shield_overloader ×2；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_Plasma.xml |
| 接入 | 显式 | `Bullet_KT_Plasmagun` | 主·KT_Plasmagun；SRA.Projectile_MultiExplosive / NativeShot；KTBLUEBomb ×40，基穿 140；锐/钝 140/40；段 KTBLUEBomb ×40 穿 140；段 EMP ×50 穿 8；子→KT_Bullet_shield_overloader ×2；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `Bullet_KT_Rumbler` | 主·KT_Rumbler；SRA.Projectile_MultiExplosive_NorthArcTrail / NativeRound；Bomb ×120，基穿 48；高抛；锐/钝 0/48；段 ToxGas ×默认 穿 默认；段 Bomb ×120 穿 48；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `Bullet_KT_SKGUN` | 主·KT_SKGUN；SRA.Projectile_BeamWithEffect / NativeRound；KT_Beamflashlight ×78，基穿 125；锐/钝 125/36；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `Bullet_KT_SMG` | 主·KT_SMG；SRA.Projectile_BeamWithEffect / NativeShot；KT_Beamflashlight ×10，基穿 60；锐/钝 60/14；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_SPEAR` | 主·KT_SPEAR；SRA.Projectile_MultiExplosive_Beam / NativeRound；KT_Beamflashlight ×120，基穿 130；锐/钝 130/46；段 KTREDomb_20P ×50 穿 25；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `Bullet_KT_Sniper` | 主·KT_Sniper；SRA.Projectile_MultiExplosive_Beam / NativeRound；KT_Beamflashlight ×76，基穿 125；锐/钝 125/36；段 KTREDomb ×50 穿 72；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_Sniper_turret` | 主·Gun_KT_Sniper_turret；Bullet / TurretProjectileProperties；Bullet ×150，基穿 150；锐/钝 150/150；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_Sniper.xml |
| 接入 | 显式 | `Bullet_KT_Tranquilizer` | 主·KT_Tranquilizer；Bullet / NativeRound；BulletTranquilizer ×2，基穿 —；Arms 仅 Bullet.Impact 危险通知，麻醉原生 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Bullet_KT_WSGW` | 主·KT_WSGW；Projectile_Explosive / NativeRound；KTBomb_20P ×450，基穿 180；高抛；锐/钝 0/180；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 可选 | 显式 | `Bullet_OrbitalBombardment_Eden` | 【接入】Odyssey；弹头·UFHICHE_OrbitalBombardment；SRA.Projectile_MultiExplosive / NativeRound；KT_SEALBomb_With_effect ×3000，基穿 1200；高抛；锐/钝 0/1200；段 KT_SEALBomb_With_II_effect ×3000 穿 1200；段 Stun ×15 穿 0.1；段后→KT_CraterLarge_II；Arms 物理参数，含分段 | Arms/Support.xml | Odyssey/Defs/Orbital/Orbital_bullet.xml |
| 可选 | 显式 | `Bullet_OrbitalBombardment_gas_Eden` | 【接入】Odyssey；弹头·UFHICHE_Area_gas_bullet；SRA.Projectile_MultiExplosive / NativeRound；KTBomb_EMPTY ×200，基穿 60；高抛；锐/钝 60/40；段 KT_ToxGas ×默认 穿 默认；段 KTBomb_EMPTY ×200 穿 60；Arms 物理参数，含分段 | Arms/Support.xml | Odyssey/Defs/Orbital/Orbital_bullet.xml |
| 可选 | 显式 | `Bullet_Orbital_missile_Eden` | 【接入】Odyssey；弹头·UFHICHE_OrbitalMissile；SRA.Projectile_MultiExplosive / NativeRound；KT_SEALBomb_With_effect ×120000，基穿 48000；高抛；锐/钝 0/48000；段 KT_SEALBomb_With_effect ×120000 穿 48000；子→Bullet_Orbital_missile_Eden_I ×1；段后→KT_CraterLarge；Arms 物理参数，含分段 | Arms/Support.xml | Odyssey/Defs/Orbital/Orbital_bullet.xml |
| 可选 | 显式 | `Bullet_Orbital_missile_Eden_I` | 【接入】Odyssey；子弹·Bullet_Orbital_missile_Eden；SRA.Projectile_MultiExplosive / NativeRound；KTBomb_EMPTY_50P ×1500，基穿 250；高抛；锐/钝 250/600；段 KTBomb_EMPTY_50P ×1500 穿 250；段 Stun ×15 穿 0.1；子→Bullet_Orbital_missile_Eden_II ×1；Arms 物理参数，含分段 | Arms/Support.xml | Odyssey/Defs/Orbital/Orbital_bullet.xml |
| 可选 | 显式 | `Bullet_Orbital_missile_Eden_II` | 【接入】Odyssey；子弹·Bullet_Orbital_missile_Eden_I；SRA.Projectile_MultiExplosive / NativeRound；KTBomb_EMPTY_10P ×1000，基穿 210；高抛；锐/钝 210/400；段 KTBomb_EMPTY_10P ×1000 穿 210；段 Stun ×15 穿 0.1；子→Bullet_Orbital_missile_Eden_III ×1；Arms 物理参数，含分段 | Arms/Support.xml | Odyssey/Defs/Orbital/Orbital_bullet.xml |
| 可选 | 显式 | `Bullet_Orbital_missile_Eden_III` | 【接入】Odyssey；子弹·Bullet_Orbital_missile_Eden_II；SRA.Projectile_MultiExplosive / NativeRound；KTBomb_EMPTY ×800，基穿 180；高抛；锐/钝 180/320；段 KTBomb_EMPTY ×800 穿 180；段 Stun ×15 穿 0.1；Arms 物理参数，含分段 | Arms/Support.xml | Odyssey/Defs/Orbital/Orbital_bullet.xml |
| 可选 | 显式 | `Bullet_Orbital_missile_Psychickiller` | 【接入】Odyssey；弹头·UFHICHE_OrbitalMissile_Psychickiller；SRA.Projectile_MultiExplosive / NativeRound；KT_Psychickiller ×10，基穿 200；高抛；锐/钝 200/10；段 KT_Psychickiller ×10 穿 200；段后→KT_CraterLarge；Arms 物理参数，含分段 | Arms/Support.xml | Odyssey/Defs/Orbital/Orbital_bullet.xml |
| 接入 | 待核查 | `Bullet_TripletTurbolasers` | 主·Gun_TripletTurbolasers；SRA.Projectile_MultiExplosive / 原属性；PlasmaBlast ×300，基穿 —；高抛；段 EMP ×15 穿 1；段 PlasmaBlast ×200 穿 1；段 NuclearFlame ×80 穿 1.5；子→KT_Bullet_TripletTurbolasers_EMP_bulletLaunches ×1；Turrets.ApplyBlast 仅上报危险，热/EMP 原生 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/TripletTurbolasersTurret.xml |
| 接入 | 待核查 | `Bullet_TripletTurbolasers_II` | 跨图·Bombardment_TripletTurbolasers；SRA.Projectile_MultiExplosive / 原属性；PlasmaBlast ×300，基穿 —；高抛；段 EMP ×15 穿 1；段 PlasmaBlast ×200 穿 1；段 NuclearFlame ×80 穿 1.5；子→KT_Bullet_TripletTurbolasers_EMP_bulletLaunches ×1；Turrets.ApplyBlast 仅上报危险，热/EMP 原生 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/TripletTurbolasersTurret.xml |
| 接入 | 显式 | `KTEMPMORTAR_BULLET` | 主·Gun_KTEMPMORTAR；Projectile_Explosive / TurretProjectileProperties；EMP ×100，基穿 —；高抛；Turrets.ApplyBlast 危险通知，EMP 原生 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_EMPMORTAR.xml |
| 接入 | 显式 | `KTLM_BULLET` | 主·Gun_KTLM；SRA.Projectile_MultiExplosive_NorthArcTrail / TurretProjectileProperties；Bomb ×80，基穿 32；高抛；锐/钝 0/32；段 Bomb ×80 穿 0.8→32¹；子→KTLM_BULLET_Splinter ×6；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_LM.xml |
| 接入 | 待核查 | `KTLM_BULLET_Splinter` | 子弹·KT_WLL_Bullet、子弹·KTLM_BULLET；Projectile_Explosive / 原属性；Bomb ×25，基穿 0.5；高抛；Arms.Splinter 按 WLL 来源，Turrets.ApplyBlast 按 KTLM 来源，基准钝穿 10 | — | ThingDefs_defense_Buildings/KT_LM.xml |
| 接入 | 显式 | `KTNarcotic_MORTAR_BULLET` | 主·Gun_KTNarcotic_MORTAR；Projectile_Explosive / TurretProjectileProperties；KT_Narcotic_gas ×5，基穿 65；高抛；锐/钝 65/2；Turrets 物理参数 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_Narcotic_MORTAR.xml |
| 接入 | 显式 | `KT_Bullet_101Rifle` | 主·KT_101Rifle；ECT.Projectile_GuidedCartridge / NativeRound；KTBomb_EMPTY ×120，基穿 125；高抛；锐/钝 125/55；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Bullet_AG_TANK_LMG` | 主·KT_AG_TANK_LMG；Bullet / NativeRound；Bullet ×24，基穿 60；锐/钝 60/19；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_Bullet_AG_TANK_Turret` | 主·KT_AG_TANK_Turret、子弹·KT_Bullet_Main_battlewalker_main_gun；Projectile_Explosive / NativeRound；Bomb ×120，基穿 58；高抛；锐/钝 0/58；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_Bullet_AG_TANK_Turret_AAGUN` | 主·KT_AG_TANK_turret_AAGUN；Bullet / NativeRound；Bullet ×42，基穿 100；锐/钝 100/40；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_Bullet_AG_TANK_Turret_Rocket` | 主·KT_AG_TANK_turret_Rocket；SRA.Projectile_MultiExplosive_NorthArcTrail / NativeRound；Bomb ×55，基穿 32；高抛；锐/钝 0/32；段 Bomb ×60 穿 32；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `KT_Bullet_Assassingun` | 主·KT_Assassingun；Bullet / NativeRound；Bullet ×200，基穿 180；锐/钝 180/85；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Bullet_BIO_CATGIRL_Grenadelauncher` | 主·KT_BIO_CATGIRL_Grenadelauncher；SRA.Projectile_MultiExplosive / NativeShot；KTBLUEBomb ×90，基穿 120；锐/钝 120/90；段 KTBLUEBomb ×90 穿 120；段 EMP ×60 穿 8；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_Bullet_BIO_CATGIRL_Machinegun` | 主·KT_BIO_CATGIRL_Machinegun；Bullet / NativeRound；Bullet ×30，基穿 95；锐/钝 95/32；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_Bullet_BIO_CATGIRL_Railgun` | 主·KT_BIO_CATGIRL_Railgun；ECT.Projectile_GuidedCartridge / NativeShot；KTBomb_EMPTY_20P ×160，基穿 200；高抛；锐/钝 200/160；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_Bullet_BIO_CATGIRL_ghost_turret` | 主·KT_BIO_CATGIRL_ghost_turret；Bullet / NativeRound；Bullet ×19，基穿 60；锐/钝 60/16；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_Bullet_Battle_walker_main_autogun` | 主·KT_Battle_walker_main_autogun；Projectile_Explosive / NativeRound；Bomb ×55，基穿 34；锐/钝 0/34；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Bullet_Battle_walker_main_gatling_gun` | 主·KT_Battle_walker_main_gatling_gun；Bullet / NativeRound；Bullet ×48，基穿 115；锐/钝 115/45；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Bullet_Doom_missile` | 主·Gun_KT_Doom_missile；SRA.Projectile_MultiExplosive_NorthArcTrail / TurretProjectileProperties；KT_SEALBomb ×1500，基穿 600；高抛；锐/钝 0/600；段 KT_SEALBomb ×1500 穿 4→600¹；子→KT_Bullet_Doom_missile_bulletLaunches ×5；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_MISSILEDOOM.xml |
| 接入 | 显式 | `KT_Bullet_Doom_missile_bulletLaunches` | 子弹·KT_Bullet_Doom_missile；SRA.Projectile_MultiExplosive / TurretProjectileProperties；EMP ×80，基穿 200；锐/钝 0/200；段 KT_SEALBomb ×500 穿 2→200¹；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_MISSILEDOOM.xml |
| 接入 | 显式 | `KT_Bullet_Drone_Ghost` | 主·KT_Drone_Ghost_gun；Bullet / NativeRound；Bullet ×14，基穿 45；锐/钝 45/12；附 EMP；附 Stun；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_drone.xml |
| 接入 | 显式 | `KT_Bullet_FlyOver_AX` | 组件·KT_FlyOver_AX；Projectile_Explosive / NativeRound；Bomb ×90，基穿 40；锐/钝 0/40；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Misc/KT_Flyover_light.xml |
| 接入 | 显式 | `KT_Bullet_FlyOver_AX_5000KG` | 组件·KT_FlyOver_AX_5000KG；SRA.Projectile_MultiExplosive / NativeRound；EMP ×8000，基穿 300；高抛；锐/钝 300/3200；段 EMP ×800 穿 8；段 KTBlueBomb_50P ×8000 穿 300；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Misc/KT_Flyover_light.xml |
| 接入 | 显式 | `KT_Bullet_FlyOver_AX_rocket` | 组件·KT_FlyOver_AX；SRA.Projectile_MultiExplosive / NativeRound；EMP ×200，基穿 120；高抛；锐/钝 120/80；段 EMP ×60 穿 8；段 KTBLUEBomb ×200 穿 120；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Misc/KT_Flyover_light.xml |
| 接入 | 显式 | `KT_Bullet_FlyOver_Supportship` | 组件·KT_FlyOver_Supportship；Projectile_Explosive / NativeRound；Bomb ×150，基穿 75；锐/钝 0/75；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Misc/KT_Flyover_heavy.xml |
| 接入 | 显式 | `KT_Bullet_FlyOver_Supportship_tiny` | 组件·KT_FlyOver_Supportship；Projectile_Explosive / NativeRound；Bomb ×50，基穿 25；锐/钝 0/25；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Misc/KT_Flyover_heavy.xml |
| 接入 | 显式 | `KT_Bullet_Main_battlewalker_machinegunn` | 主·KT_Main_battlewalker_machinegun；Bullet / NativeRound；Bullet ×36，基穿 85；锐/钝 85/30；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Bullet_Main_battlewalker_main_gun` | 主·KT_Main_battlewalker_main_gun；SRA.Projectile_MultiExplosive / NativeRound；KTBomb_20P ×300，基穿 120；高抛；锐/钝 0/120；段 KTBomb_20P ×300 穿 120；子→KT_Bullet_AG_TANK_Turret ×5；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 待核查 | `KT_Bullet_Main_battlewalker_war_tramples` | 主·KT_Main_battlewalker_war_tramples；SRA.Projectile_MultiExplosive / NativeRound；KTBomb_EMPTY ×500，基穿 180；锐/钝 180/200；段 KTBomb_EMPTY ×500 穿 180；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_Bullet_SealMG` | 主·KT_SealMG；SRA.Projectile_BulletWithEffect / NativeRound；KT_SEALBullet ×60，基穿 150；锐/钝 150/55；附 KT_SealMG_curse；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_seal.xml |
| 接入 | 显式 | `KT_Bullet_SealRailgun` | 主·KT_SealRailgun；ECT.Projectile_HeavyArmourPiercer / NativeShot；Bomb ×300，基穿 1000；高抛；锐/钝 0/1000；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_seal.xml |
| 接入 | 显式 | `KT_Bullet_Sniperknife` | 主·KT_Sniperknife；SRA.Projectile_MultiExplosive_NorthArcTrail / NativeRound；KTBomb_EMPTY ×120，基穿 110；高抛；锐/钝 110/45；段 KTBomb_EMPTY_50P ×120 穿 110；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Bullet_Special_SMG` | 主·KT_Special_SMG；SRA.Projectile_BulletWithEffect / NativeRound；Bullet ×25，基穿 85；锐/钝 85/21；附 KT_Special_SMG_crystal；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Bullet_Splitter_Gun` | 主·KT_Splitter_Gun；SRA.Projectile_MultiExplosive / NativeShot；KTBLUEBomb ×120，基穿 150；锐/钝 150/120；段 KTBLUEBomb ×120 穿 150；段 EMP ×60 穿 8；子→KT_Bullet_Splitter_Gun_bulletLaunches ×8；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Bullet_Splitter_Gun_bulletLaunches` | 子弹·KT_Bullet_Splitter_Gun、子弹·KT_Bullet_protontorpedo；SRA.Projectile_MultiExplosive / NativeShot；EMP ×80，基穿 1；锐/钝 120/80；段 KTBLUEBomb ×80 穿 120；段 EMP ×60 穿 8；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 待核查 | `KT_Bullet_TripletTurbolasers_EMP_bulletLaunches` | 子弹·Bullet_TripletTurbolasers、子弹·Bullet_TripletTurbolasers_II；SRA.Projectile_MultiExplosive / 原属性；EMP ×300，基穿 1；段 EMP ×60 穿 8；Turrets.ApplyBlast 仅上报危险，热/EMP 原生 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/TripletTurbolasersTurret.xml |
| 接入 | 显式 | `KT_Bullet_missile` | 主·Gun_KT_missile；SRA.Projectile_MultiExplosive_NorthArcTrail / TurretProjectileProperties；KTBomb_20P ×800，基穿 320；高抛；锐/钝 0/320；段 KTBomb_20P ×800 穿 2→320¹；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_MISSILE.xml |
| 接入 | 显式 | `KT_Bullet_protontorpedo` | 主·Gun_KT_protontorpedo；SRA.Projectile_MultiExplosive_NorthArcTrail / TurretProjectileProperties；KTBLUEBomb ×140，基穿 120；高抛；锐/钝 120/140；段 EMP ×50 穿 4；段 KTBLUEBomb ×140 穿 120；子→KT_Bullet_Splitter_Gun_bulletLaunches ×8；Turrets 物理参数，含分段 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_ENERGYMISSILE.xml |
| 原生 | 待核查 | `KT_Bullet_shield_overloader` | 子弹·Bullet_KT_Plasma_Pistol、子弹·Bullet_KT_Plasmagun、子弹·Bullet_KTPLASMACANNON；SRA.Projectile_MultiExplosive / 原属性；EMP ×640，基穿 1；仅地面跨界且 CheckIntercept 成功时按盾配置触发 EMP、扣正盾值；AT/分体直接盾伤 0；SRA 空扩展，落点及拦截后均无额外 EMP 爆炸 | — | ThingDefs_Items/KT_Weapons_Plasma.xml |
| 原生 | 显式 | `KT_Firefigher_BULLET` | 主·Gun_KT_Firefigher；Projectile_Explosive / TurretProjectileProperties；Extinguish ×默认，基穿 —；高抛；灭火，ApplyBlast 明确跳过 | Turrets/Projectiles.xml | ThingDefs_defense_Buildings/KT_Firefigher_rocket.xml |
| 接入 | 显式 | `KT_FlyOver_Bomber_bullet` | 组件·KT_FlyOver_Supportship、组件·KT_FlyOver_Bomber；SRA.Projectile_MultiExplosive / NativeRound；EMP ×350，基穿 135；高抛；锐/钝 135/100；段 KTBlueBomb_50P ×250 穿 135；段 EMP ×60 穿 8；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Misc/KT_Flyover_light.xml |
| 接入 | 显式 | `KT_HPLASMA_Bullet` | 主·KT_HPLASMA；SRA.Projectile_BulletWithEffect / NativeShot；Bullet ×22，基穿 85；锐/钝 85/24；附 EMP；NativeArms 物理参数 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_HPLASMA_Bullet_II` | 主·KT_HPLASMA_Grenade；SRA.Projectile_MultiExplosive / NativeShot；KTBLUEBomb ×80，基穿 120；锐/钝 120/80；段 KTBLUEBomb ×80 穿 120；段 EMP ×35 穿 8；子→KT_HPLASMA_Bullet_II_bulletLaunches ×3；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_HPLASMA_Bullet_II_bulletLaunches` | 子弹·KT_HPLASMA_Bullet_II；SRA.Projectile_MultiExplosive / NativeShot；EMP ×50，基穿 1；锐/钝 80/50；段 KTBLUEBomb ×50 穿 80；段 EMP ×15 穿 8；NativeArms 物理参数，含分段 | UFHICE_NativeArms.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_JETPACK_TURRET_Bullet` | 主·KT_JETPACK_TURRET_GUN；SRA.Projectile_MultiExplosive / NativeRound；KTBomb_with_effect ×65，基穿 90；锐/钝 90/32；段 KTBomb_with_effect ×65 穿 90；Arms 物理参数，含分段 | Arms/Projectiles.xml | Ability/KT_TurbojetBackpack_Abilities.xml |
| 接入 | 显式 | `KT_MG142D_Bullet` | 主·KT_MG142D；Bullet / NativeRound；Bullet ×15，基穿 72；锐/钝 72/20；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 原生 | 显式 | `KT_Main_battlewalker_EMPlauncher_BULLET` | 主·KT_Main_battlewalker_EMPlauncher；SRA.Projectile_MultiExplosive_NorthArcTrail / NativeRound；EMP ×100，基穿 —；高抛；段 EMP ×100 穿 默认；EMP 原生，Arms.Report 要求 harmsHealth | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 显式 | `KT_SniperII_Bullet` | 主·KT_SniperII；SRA.Projectile_MultiExplosive_NorthArcTrail / NativeRound；KTBomb_50P ×200，基穿 80；高抛；锐/钝 0/80；段 KTBomb_50P ×200 穿 80；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_SniperII_track_Bullet` | 替代·KT_SniperII；Bullet / NativeRound；KT_Bullet_50P ×400，基穿 155；锐/钝 155/85；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Super_Arrow_Great` | 主·KT_Bow_Great；Bullet / NativeRound；Arrow ×20，基穿 70；锐/钝 70/22；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_WLL_Bullet` | 主·KT_WLL；SRA.Projectile_MultiExplosive_NorthArcTrail / NativeRound；Bomb ×100，基穿 40；高抛；锐/钝 0/40；段 Bomb ×100 穿 40；子→KTLM_BULLET_Splinter ×8；Arms 物理参数，含分段 | Arms/Projectiles.xml | ThingDefs_Items/KT_Weapons.xml |
| 接入 | 显式 | `Proj_120mm` | 主·KT_Powerarmor；Projectile_Explosive / NativeRound；KTBomb_50P ×250，基穿 100；高抛；锐/钝 0/100；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_PowerArmor.xml |
| 外围 | 显式 | `Proj_KT_AGT_AP` | 组件·KT_AGT_AP；Projectile_Explosive / NativeRound；Bullet ×1500，基穿 225；锐/钝 225/180；Arms 已恢复实体，能力无授予 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_AGT.xml |
| 接入 | 显式 | `Proj_kt_doommissile` | 组件·KT_doommissile；Projectile_Explosive / NativeRound；KTBomb_50P ×1800，基穿 720；高抛；锐/钝 0/720；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Races/KT_Races_Mechanoid_vanguard.xml |
| 接入 | 待核查 | `Proj_plasmabullet` | 主·KT_Powerarmor；Projectile_Explosive / NativeRound；KTBLUEBomb ×100，基穿 130；锐/钝 130/40；爆前→KT_Shell_EMP_small；Arms 物理参数 | Arms/Projectiles.xml | ThingDefs_Items/KT_PowerArmor.xml |
| 接入 | 显式 | `Projectile_BezierMissile` | 技能·Ability_BezierMissileLaunch、技能·Ability_BezierMissileLaunch_II；TurbojetBackpack.Projectile_BezierMissile / NativeRound；Bomb ×180，基穿 72；高抛；锐/钝 0/72；Arms 物理参数 | Arms/Projectiles.xml | Ability/Ability_BezierMissileLaunch.xml |
| 接入 | 待核查 | `Projectile_InterceptorMissile` | 近防·TurbojetBackpack_Armed、近防·TurbojetBackpack_kindseal；TurbojetBackpack.Projectile_ActiveInterceptor / 原属性；Bomb ×0，基穿 —；高抛；Arms.BackpackTracking 对 CE 高抛执行 InterceptProjectile | — | Ability/Ability_BezierMissileLaunch.xml |

## DamageDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 待核查 | `BulletTranquilizer` | 默认 Worker；无显式甲类；主·Bullet_KT_Tranquilizer、工具附·KT_Pknife、主·Bullet_KTTranquilizerTurret；附加→Anesthetic；仅 KT_Pknife 附伤的 Gear.ShieldParry，麻醉原生 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 显式 | `FreeElectronLaserFlame` | DamageWorker_Flame；Heat；直接·FreeElectronOrbitalLaserBeam；Arms 环境伤，默认热穿 1.5 | Arms/Support.xml | DamageDefs/KT_Damage_OrbitalLaserFlame.xml |
| 原生 | 待核查 | `KTBLUEBomb` | DamageWorker_AddInjury；Sharp；主·Proj_plasmabullet、主·Bullet_KT_Plasma_Pistol、段·Bullet_KT_Plasma_Pistol、主·Bullet_KT_Plasmagun、段·Bullet_KT_Plasmagun、主·KT_Bullet_Splitter_Gun、段·KT_Bullet_Splitter_Gun、段·KT_Bullet_Splitter_Gun_bulletLaunches、主·KT_HPLASMA_Bullet_II、段·KT_HPLASMA_Bullet_II、段·KT_HPLASMA_Bullet_II_bulletLaunches、段·KT_Bullet_FlyOver_AX_rocket、主·KT_Bullet_BIO_CATGIRL_Grenadelauncher、段·KT_Bullet_BIO_CATGIRL_Grenadelauncher、主·KT_Bullet_protontorpedo、段·KT_Bullet_protontorpedo、主·Bullet_KTPLASMACANNON、段·Bullet_KTPLASMACANNON | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KTBLUEBomb_slow` | DamageWorker_AddInjury；Sharp；束段·Bullet_KTLASERTURRET | — | DamageDefs/KT_Damages_Misc.xml |
| 可选 | 待核查 | `KTBeamBypassShields` | 【接入】宿主 Ludeon.RimWorld.Odyssey；继承 Beam；Heat；主·Bullet_KTBEAMCANNON；ignoreShields → Shields 个人盾白名单 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTBlueBomb_50P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；落地·KT_Orbital_FirePower_Incoming、段·KT_FlyOver_Bomber_bullet、段·KT_Bullet_FlyOver_AX_5000KG；Arms 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTBomb_10P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；主·Bullet_KT100MMCANNON；Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTBomb_20P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；主·Bullet_KT_Boltgun、主·Bullet_KT_WSGW、主·Bullet_KT_BoltgunP、主·KT_Bullet_Main_battlewalker_main_gun、段·KT_Bullet_Main_battlewalker_main_gun、主·Bullet_KT203MMCANNON、段·Bullet_KT203MMCANNON、主·KT_Bullet_missile、段·KT_Bullet_missile；Arms/Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTBomb_50P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；主·Proj_120mm、主·Bullet_KT_DoomLauncher、主·KT_SniperII_Bullet、段·KT_SniperII_Bullet、主·Proj_kt_doommissile、主·Bullet_KT381MMCANNON、段·Bullet_KT381MMCANNON；Arms/Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KTBomb_EMPTY` | DamageWorker_AddInjury；Sharp；主·KT_Bullet_101Rifle、主·KT_Bullet_Sniperknife、主·KT_Bullet_Main_battlewalker_war_tramples、段·KT_Bullet_Main_battlewalker_war_tramples、段·Bullet_KT_510MMCannon、段·Bullet_KT_510MMCannon_II、段·Bullet_KT203MMCANNON、段·Bullet_KT381MMCANNON、段·Bullet_KTDOOMCANNON、段·Bullet_KTDOOMCANNON_II、主·Bullet_KTROCKET_IED、段·Bullet_KTROCKET_IED、主·Bullet_KTRAILGUN、主·Bullet_OrbitalBombardment_gas_Eden、段·Bullet_OrbitalBombardment_gas_Eden、主·Bullet_Orbital_missile_Eden_III、段·Bullet_Orbital_missile_Eden_III | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTBomb_EMPTY_10P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；主·Bullet_KTDOOMCANNON_2_II、段·Bullet_KTDOOMCANNON_2_II、主·Bullet_Orbital_missile_Eden_II、段·Bullet_Orbital_missile_Eden_II；Arms/Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTBomb_EMPTY_20P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；主·KT_Bullet_BIO_CATGIRL_Railgun；NativeArms 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTBomb_EMPTY_50P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；段·KT_Bullet_Sniperknife、主·Bullet_KTDOOMCANNON_1_II、段·Bullet_KTDOOMCANNON_1_II、主·Bullet_Orbital_missile_Eden_I、段·Bullet_Orbital_missile_Eden_I；Arms/Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KTBomb_with_effect` | DamageWorker_AddInjury；Sharp；主·KT_JETPACK_TURRET_Bullet、段·KT_JETPACK_TURRET_Bullet | — | DamageDefs/KT_Damages_Misc.xml |
| 外围 | 待核查 | `KTGREENBomb` | DamageWorker_AddInjury；Sharp；无伤害引用；未见可达效果 | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KTREDomb` | DamageWorker_AddInjury；Sharp；束段·Bullet_KT_Sniper、束段·Bullet_KT_HEAVYLASERCANNON | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KTREDomb_20P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；束段·Bullet_KT_SPEAR；Arms 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KTREDomb_Buildingkiller` | DamageWorker_AddInjury；Sharp；主·Bullet_KT_Mininggun、段·Bullet_KT_Mininggun | — | DamageDefs/KT_Damages_Misc.xml |
| 外围 | 待核查 | `KTWHITEBomb` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；无伤害引用；未见可达效果 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_Beamflashlight` | DamageWorker_AddInjury；Sharp；主·Bullet_KT_Pistol、主·Bullet_KT_SMG、主·Bullet_KT_HSMG、主·Bullet_KT_AR、主·Bullet_KT_LMG、主·Bullet_KT_HMG、主·Bullet_KT_Sniper、主·Bullet_KT_HEAVYLASERCANNON、主·Bullet_KT_SPEAR、主·Bullet_KTLaserArraygun、主·Bullet_KT_SKGUN、主·Bullet_KT_LaserDMR、主·Bullet_KTLASERTURRET；ignoreShields → Shields 个人盾白名单 | — | DamageDefs/KT_Damages_Misc.xml |
| 外围 | 待核查 | `KT_Bomb_Buildingkiller` | 继承 Bomb；Blunt；无伤害引用；未见可达效果 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_Bullet_50P` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；主·KT_SniperII_track_Bullet；Arms 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_Narcotic_gas` | DamageWorker_AddInjury；Sharp；主·KTNarcotic_MORTAR_BULLET、直接·UFHICHE_Orbital_Narcotic_Bullet；附加→Anesthetic；ignoreShields → Shields 个人盾白名单 | — | DamageDefs/KT_Damages_Misc.xml |
| 外围 | 待核查 | `KT_PsychicShock` | 默认 Worker；无显式甲类；无伤害引用；附加→PsychicShock；未见可达效果 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_Psychickiller` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；主·Bullet_Orbital_missile_Psychickiller、段·Bullet_Orbital_missile_Psychickiller；附加→KT_PsychicKiller；Arms 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_SEALBomb` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；主·Bullet_KTDOOMCANNON、段·Bullet_KTDOOMCANNON、主·Bullet_KTDOOMCANNON_II、段·Bullet_KTDOOMCANNON_II、主·KT_Bullet_Doom_missile、段·KT_Bullet_Doom_missile、段·KT_Bullet_Doom_missile_bulletLaunches；Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_SEALBomb_Super` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；直接·UFHICHE_Area_bullet、直接·UFHICHE_Precision_Bullet；Arms 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_SEALBomb_With_II_effect` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；主·Bullet_KT_510MMCannon、段·Bullet_KT_510MMCannon、主·Bullet_KT_510MMCannon_II、段·Bullet_KT_510MMCannon_II、段·Bullet_OrbitalBombardment_Eden；Arms/Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_SEALBomb_With_effect` | SRA.DamageWorker_AddInjury_NoDamageFactor；Blunt；主·Bullet_KT_Massdriver、段·Bullet_KT_Massdriver、主·Bullet_KT_Massdriver_II、段·Bullet_KT_Massdriver_II、主·Bullet_OrbitalBombardment_Eden、主·Bullet_Orbital_missile_Eden、段·Bullet_Orbital_missile_Eden；Arms/Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 接入 | 待核查 | `KT_SEALBullet` | SRA.DamageWorker_AddInjury_NoDamageFactor；Sharp；主·KT_Bullet_SealMG、束·KT_TurretGun_Tachyon_Lances；Arms/Turrets 限来源转 CE 护甲 | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KT_SealMG_curse` | 默认 Worker；无显式甲类；附·KT_Bullet_SealMG；附加→KT_SealMG_curse | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KT_Special_LaserDMR` | 默认 Worker；无显式甲类；附·Bullet_KT_LaserDMR；附加→KT_Special_LaserDMR | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KT_Special_SMG_crystal` | 默认 Worker；无显式甲类；附·KT_Bullet_Special_SMG；附加→KT_Special_SMG_crystal | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KT_TeslaFlame` | 继承 Flame；Heat；组件·KT_Tesla、组件·KT_Tesla_tower | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `KT_ToxGas` | 默认 Worker；无显式甲类；段·Bullet_OrbitalBombardment_gas_Eden；附加→ToxicBuildup | — | DamageDefs/KT_Damages_Misc.xml |
| 外围 | 待核查 | `KT_cut` | 继承 CutBase；Sharp；动作·KT_Melee_AOE_III；未见可达效果 | — | DamageDefs/KT_Damages_Misc.xml |
| 原生 | 待核查 | `NuclearFlame` | DamageWorker_NuclearFlame；Heat；段·Bullet_TripletTurbolasers、段·Bullet_TripletTurbolasers_II | — | DamageDefs/Damage_Turbolasers.xml |
| 原生 | 待核查 | `PlasmaBlast` | DamageWorker_Vaporize；Heat；主·Bullet_TripletTurbolasers、段·Bullet_TripletTurbolasers、主·Bullet_TripletTurbolasers_II、段·Bullet_TripletTurbolasers_II | — | DamageDefs/Damage_Turbolasers.xml |

## 护盾建筑

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `DeflectorShieldController` | DeflectorShields.DeflectorShieldController → Shields.DeflectorBridge + ExplosionBridge | — | ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldController.xml |
| 原生 | 待核查 | `DeflectorShieldGenerator` | DeflectorShields.DeflectorShieldGenerator → 控制器 linkableFacilities，原生盾网 | — | ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldGenerator.xml |
| 原生 | 待核查 | `DeflectorShieldGenerator_MID` | DeflectorShields.DeflectorShieldGenerator → 控制器 linkableFacilities，原生盾网 | — | ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldGenerator.xml |
| 原生 | 待核查 | `DeflectorShieldGenerator_SMALL` | DeflectorShields.DeflectorShieldGenerator → 控制器 linkableFacilities，原生盾网 | — | ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldGenerator.xml |
| 原生 | 待核查 | `DeflectorShieldGenerator_charger` | DeflectorShields.DeflectorShieldGenerator → 控制器 linkableFacilities，原生盾网 | — | ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldGenerator.xml |
| 原生 | 待核查 | `DeflectorShieldProjector` | DeflectorShields.DeflectorShieldProjector → 控制器 linkableFacilities，原生盾网 | — | ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldProjector.xml |
| 接入 | CE自动 | `KTShieldGeneratorBullets` | CE 自动 CheckIntercept 对地 R25 | — | ThingDefs_Buildings/KT_Shields/KT_ShieldGeneratorBullets.xml |
| 接入 | CE自动 | `KTShieldGeneratorMortar` | CE 自动 CheckIntercept 对空 R25 | — | ThingDefs_Buildings/KT_Shields/KT_ShieldGeneratorBullets.xml |
| 接入 | 显式 | `KT_ATFieldGenerator` | IntegratedDeflectorShields.IntegratedGenerator → Shields.DeflectorBridge + ExplosionBridge | Shields/ATField.xml | ThingDefs_Buildings/KT_Shields/KT_ATFieldGenerator.xml |

## 服装与装备

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `KT_Backpack` | Gear Bulk/穿戴 7/2，甲 0.01/0.01；KT_Backpack_Hediff | Gear/Apparel.xml | ThingDefs_Items/KT_Backpack.xml |
| 接入 | 显式 | `KT_Boots` | Gear Bulk/穿戴 3/0.5，甲 0.01/0.01；KT_Boots_Hediff | Gear/Apparel.xml | ThingDefs_Items/KT_Boots.xml |
| 可选 | 显式 | `KT_Fox` | 【接入】miho.fortifiedoutremer；Gear Bulk/穿戴 8/2，甲 60/110；负重/容积 +30/10 | Gear/Apparel.xml | ThingDefs_Items/KT_suit.xml |
| 接入 | 显式 | `KT_HeavyShield` | Gear Bulk/穿戴 18/5，甲 60/110；Belt 部位甲 | Gear/Apparel.xml | ThingDefs_Items/KT_Heavyshield.xml |
| 可选 | 显式 | `KT_Kiiro` | 【接入】Ancot.KiiroRace；Gear Bulk/穿戴 8/2，甲 60/110；负重/容积 +30/10 | Gear/Apparel.xml | ThingDefs_Items/KT_suit.xml |
| 可选 | 显式 | `KT_Milira` | 【接入】Ancot.MiliraRace；Gear Bulk/穿戴 8/2，甲 60/110；负重/容积 +30/10 | Gear/Apparel.xml | ThingDefs_Items/KT_suit.xml |
| 可选 | 显式 | `KT_MoeLotl` | 【接入】HenTaiLoliTeam.Axolotl；Gear Bulk/穿戴 8/2，甲 60/110；负重/容积 +30/10 | Gear/Apparel.xml | ThingDefs_Items/KT_suit.xml |
| 可选 | 显式 | `KT_Mugirl_powersuit` | 【接入】HAR.MugirlRace；Gear Bulk/穿戴 85/12，甲 100/190；负重/容积 +220/48 | Gear/Apparel.xml | ThingDefs_Items/KT_PowerArmor_Mugirl.xml |
| 接入 | 显式 | `KT_Powerarmor` | Gear Bulk/穿戴 85/12，甲 100/190；负重/容积 +120/32；Verb_LaunchProjectileStatic；Verb_LaunchProjectileStatic；主→Proj_120mm、主→Proj_plasmabullet；原充能 8，Steel | Gear/Apparel.xml | ThingDefs_Items/KT_PowerArmor.xml |
| 可选 | 显式 | `KT_Ratkin` | 【接入】Solaris.RatkinRaceMod；Gear Bulk/穿戴 8/2，甲 60/110；负重/容积 +30/10 | Gear/Apparel.xml | ThingDefs_Items/KT_suit.xml |
| 接入 | 显式 | `KT_Ring` | Gear Bulk/穿戴 0.1/0.05，甲 0.01/0.01；负重/容积 +45/30 | Gear/Apparel.xml | ThingDefs_Items/KT_Ring.xml |
| 接入 | 显式 | `KT_SAG` | Gear Bulk/穿戴 0.5/0.1，甲 0.01/0.01 | Gear/Apparel.xml | ThingDefs_Items/KT_SAG.xml |
| 接入 | 显式 | `KT_SK_Powerarmor` | Gear Bulk/穿戴 110/15，甲 125/250；负重/容积 +300/65；Verb_Jump；原充能 12，Chemfuel | Gear/Apparel.xml | ThingDefs_Items/KT_SK_PowerArmor.xml |
| 接入 | 显式 | `KT_SK_helmet` | Gear Bulk/穿戴 12/2，甲 125/250 | Gear/Apparel.xml | ThingDefs_Items/KT_SK_PowerArmor.xml |
| 接入 | 显式 | `KT_SK_open_helmet` | Gear Bulk/穿戴 12/2，甲 125/250 | Gear/Apparel.xml | ThingDefs_Items/KT_SK_PowerArmor.xml |
| 接入 | 显式 | `KT_Suit` | Gear Bulk/穿戴 8/2，甲 60/110；负重/容积 +30/10 | Gear/Apparel.xml | ThingDefs_Items/KT_suit.xml |
| 可选 | 显式 | `KT_Wolfein` | 【接入】MelonDove.WolfeinRace；Gear Bulk/穿戴 8/2，甲 60/110；负重/容积 +30/10 | Gear/Apparel.xml | ThingDefs_Items/KT_suit.xml |
| 接入 | 显式 | `KT_helmet` | Gear Bulk/穿戴 9/1.5，甲 90/165 | Gear/Apparel.xml | ThingDefs_Items/KT_PowerArmor.xml |
| 接入 | 显式 | `KT_helmet_shark_teeth` | Gear Bulk/穿戴 9/1.5，甲 90/165 | Gear/Apparel.xml | ThingDefs_Items/KT_PowerArmor.xml |
| 接入 | 显式 | `TurbojetBackpack` | Gear Bulk/穿戴 45/8，甲 60/110；负重/容积 +100/18；Shields.AllowTurbojet；穿戴→TurbojetJump_Ability、穿戴→TurbojetDash_Ability | Gear/Apparel.xml | ThingDefs_Items/KT_TurbojetBackpack.xml |
| 接入 | 显式 | `TurbojetBackpack_Armed` | Gear Bulk/穿戴 75/12，甲 60/110；负重/容积 +90/16；Shields.AllowTurbojet；近防→Projectile_InterceptorMissile；穿戴→TurbojetJump_Ability、穿戴→Ability_BezierMissileLaunch_II；KT_JETPACK_TURRET | Gear/Apparel.xml | ThingDefs_Items/KT_TurbojetBackpack_Armed.xml |
| 接入 | 显式 | `TurbojetBackpack_kindseal` | Gear Bulk/穿戴 100/15，甲 60/110；负重/容积 +150/25；Shields.AllowTurbojet；近防→Projectile_InterceptorMissile；穿戴→TurbojetJump_Ability、穿戴→TurbojetDash_Ability、穿戴→Ability_BezierMissileLaunch；KT_JETPACK_TURRET | Gear/Apparel.xml | ThingDefs_Items/KT_TurbojetBackpack_Armed.xml |

## 近战

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `KT_BIO_CATGIRL_Meleeweapon` | 切换·KT_BCG_Hediff、候选·KT_BIO_CATGIRL_fabricor、候选·KT_BIO_CATGIRL_logistics；ToolCE KT_Melee_AOE_II 125/80，KT_Melee_AOE 125/72；韧性 50 | Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml |
| 接入 | 显式 | `KT_ChainSword` | 切换·KT_ChainSword_hediff；ToolCE Cut 150/30；KT_ChainSword_hediff；韧性 55；Gear.ShieldParry 限无甲类附伤 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_ChainSword_AOE` | 切换·KT_ChainSword_hediff；ToolCE KT_Melee_AOE_yellow 85/45，Cut 60/26；KT_ChainSword_hediff；韧性 55 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Energy_sword` | ToolCE Stab 95/32，Cut 48/40；韧性 45 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_Melee.xml |
| 接入 | 显式 | `KT_Folding_fan` | ToolCE KT_Melee_AOE_pink 125/28；韧性 28 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_special.xml |
| 接入 | 显式 | `KT_Galo_weapon` | 候选·KT_Drone_GALO、候选·KT_GALO；ToolCE Bite 62/36，Blunt 0/48；韧性 16 | Gear/Mechanoids.xml、Gear/Melee.xml | ThingDefs_Races/KT_Races_Mechanoid_galo.xml |
| 接入 | 显式 | `KT_Hammer` | ToolCE Poke 0/180，KT_Melee_hammer_AOE 0/280；韧性 65 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_Melee.xml |
| 接入 | 显式 | `KT_Pknife` | ToolCE Stab 60/6，Cut 36/8；韧性 12；Gear.ShieldParry 限无甲类附伤 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_Melee.xml |
| 接入 | 显式 | `KT_SealScythe` | 切换·KT_Sealweapon_hediff；ToolCE KT_Melee_AOE_II 310/135，KT_Melee_AOE 310/150；KT_Sealweapon_hediff；韧性 85 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_seal.xml |
| 接入 | 显式 | `KT_Sword` | ToolCE Stab 72/19，Cut 42/24；韧性 32 | Gear/Melee.xml | ThingDefs_Items/KT_Weapons_Melee.xml |

## ToolCapacityDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 原生 | 待核查 | `KT_Melee_AOE` | 工具·KT_SealScythe、工具·KT_SPEAR、工具·KT_BIO_CATGIRL_Meleeweapon、工具·KT_BIO_CATGIRL_Machinegun；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | — | Maneuvers/KT_Maneuvers.xml |
| 原生 | 待核查 | `KT_Melee_AOE_II` | 工具·KT_SealScythe、工具·KT_SPEAR、工具·KT_BIO_CATGIRL_Meleeweapon；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | — | Maneuvers/KT_Maneuvers.xml |
| 外围 | 待核查 | `KT_Melee_AOE_III` | 无工具使用；requiredCapacity → Gear.Verb_MeleeAreaCE → KT_cut | — | Maneuvers/KT_Maneuvers.xml |
| 原生 | 待核查 | `KT_Melee_AOE_pink` | 工具·KT_Folding_fan；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | — | Maneuvers/KT_Maneuvers.xml |
| 原生 | 待核查 | `KT_Melee_AOE_yellow` | 工具·KT_ChainSword_AOE；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | — | Maneuvers/KT_Maneuvers.xml |
| 原生 | 待核查 | `KT_Melee_hammer_AOE` | 工具·KT_Hammer；requiredCapacity → Gear.Verb_MeleeAreaCE → Blunt | — | Maneuvers/KT_Maneuvers.xml |

## ManeuverDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 接入 | 显式 | `KT_Melee_AOE` | 工具·KT_SealScythe、工具·KT_SPEAR、工具·KT_BIO_CATGIRL_Meleeweapon、工具·KT_BIO_CATGIRL_Machinegun；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | Gear/AreaManeuvers.xml | Maneuvers/KT_Maneuvers.xml |
| 接入 | 显式 | `KT_Melee_AOE_II` | 工具·KT_SealScythe、工具·KT_SPEAR、工具·KT_BIO_CATGIRL_Meleeweapon；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | Gear/AreaManeuvers.xml | Maneuvers/KT_Maneuvers.xml |
| 外围 | 显式 | `KT_Melee_AOE_III` | 无工具使用；requiredCapacity → Gear.Verb_MeleeAreaCE → KT_cut | Gear/AreaManeuvers.xml | Maneuvers/KT_Maneuvers.xml |
| 接入 | 显式 | `KT_Melee_AOE_pink` | 工具·KT_Folding_fan；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | Gear/AreaManeuvers.xml | Maneuvers/KT_Maneuvers.xml |
| 接入 | 显式 | `KT_Melee_AOE_yellow` | 工具·KT_ChainSword_AOE；requiredCapacity → Gear.Verb_MeleeAreaCE → Cut | Gear/AreaManeuvers.xml | Maneuvers/KT_Maneuvers.xml |
| 接入 | 显式 | `KT_Melee_hammer_AOE` | 工具·KT_Hammer；requiredCapacity → Gear.Verb_MeleeAreaCE → Blunt | Gear/AreaManeuvers.xml | Maneuvers/KT_Maneuvers.xml |

## HediffDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 外围 | 待核查 | `KT_30000_CountdownDeath` | 倒计时·KT_Drone_station；HediffCountdownTimer | — | HediffDefs/KT_Hediffs.xml |
| 接入 | 显式 | `KT_AG_TANK_Hediff` | 初始·KT_AG_TANK；HediffSRABarrier、HediffIgnoreTerrainCost、HediffWeaponSwitcher；切换→KT_AG_TANK_Turret、切换→KT_AG_TANK_turret_Rocket、切换→KT_AG_TANK_turret_AAGUN；Shields.AllowBarrier | — | HediffDefs/KT_Hediffs.xml |
| 接入 | 显式 | `KT_BCG_Hediff` | 初始·KT_BIO_CATGIRL_fabricor、初始·KT_BIO_CATGIRL_logistics；HediffSRABarrier、HediffIgnoreTerrainCost、HediffWeaponSwitcher；切换→KT_BIO_CATGIRL_Meleeweapon、切换→KT_BIO_CATGIRL_Machinegun、切换→KT_BIO_CATGIRL_Grenadelauncher、切换→KT_BIO_CATGIRL_Railgun；Shields.AllowBarrier | — | HediffDefs/KT_Hediffs.xml |
| 接入 | 显式 | `KT_Backpack_Hediff` | 装备·KT_Backpack；HediffSRABarrier、HediffRemoveIfApparelDropped；Shields.AllowBarrier | — | HediffDefs/KT_Hediffs.xml |
| 外围 | 待核查 | `KT_Boots_Hediff` | 装备·KT_Boots；HediffIgnoreTerrainCost、HediffRemoveIfApparelDropped | — | HediffDefs/KT_Hediffs.xml |
| 原生 | 待核查 | `KT_ChainSword_hediff` | 装备·KT_ChainSword、装备·KT_ChainSword_AOE；HediffWeaponSwitcher；切换→KT_ChainSword、切换→KT_ChainSword_AOE | — | HediffDefs/KT_Hediffs.xml |
| 接入 | 显式 | `KT_Galo_Hediff` | 初始·KT_GALO；HediffSRABarrier、HediffIgnoreTerrainCost；Shields.AllowBarrier | — | HediffDefs/KT_Hediffs.xml |
| 原生 | 待核查 | `KT_HPLASMA_hediff` | 装备·KT_HPLASMA、装备·KT_HPLASMA_Grenade；HediffWeaponSwitcher；切换→KT_HPLASMA、切换→KT_HPLASMA_Grenade | — | HediffDefs/KT_Hediffs.xml |
| 原生 | 待核查 | `KT_Heavy_Air_Strike` | 手术·InstallKTHASC；HediffGiveAbility；植入→KT_FlyOver_Super_Destroyer_Attack、植入→KT_FlyOver_Supportship_Attack；阶段 MechBandwidth、MechRemoteRepairDistance、MechFormingSpeed、MechRepairSpeed | — | HediffDefs/KT_air_strike_chip_heavy_Hediffs.xml |
| 原生 | 待核查 | `KT_JETPACK_TURRET` | 装备·TurbojetBackpack_Armed、装备·TurbojetBackpack_kindseal；HediffTopTurret、HediffRemoveIfApparelDropped；挂载→KT_JETPACK_TURRET_GUN | — | Ability/KT_TurbojetBackpack_Abilities.xml |
| 原生 | 待核查 | `KT_Light_Air_Strike` | 手术·InstallKTLASC；HediffGiveAbility；植入→KT_FlyOver_AX_Attack、植入→KT_FlyOver_AX_5000KG_Attack、植入→KT_FlyOver_Bomber_Attack；阶段 MechBandwidth、MechRemoteRepairDistance、MechFormingSpeed、MechRepairSpeed | — | HediffDefs/KT_air_strike_chip_Hediffs.xml |
| 可选 | 待核查 | `KT_OrbitalSupport` | 【原生】Odyssey；手术·InstallKTOS；HediffGiveAbility；植入→UFHICHE_OrbitalBarrageAbility、植入→UFHICHE_OrbitalPrecisionAbility、植入→UFHICHE_OrbitalWorldAbility；阶段 MechBandwidth、MechRemoteRepairDistance、MechFormingSpeed、MechRepairSpeed | — | Odyssey/Defs/HediffDefs/KT_Orbital_chip_Hediffs.xml |
| 原生 | 待核查 | `KT_PsychicKiller` | 附加·KT_Psychickiller；HediffWithComps；Consciousness 上限 0 | — | HediffDefs/KT_Hediffs.xml |
| 外围 | 待核查 | `KT_ResurrectionAlready` | 复活·KT_Phoenix；HediffDisappears、HediffSRARegen；Consciousness 上限 0.1 | — | HediffDefs/KT_Hediffs.xml |
| 外围 | 待核查 | `KT_ResurrectionBound` | 绑定·KT_Phoenix；HediffWithComps | — | HediffDefs/KT_Hediffs.xml |
| 原生 | 待核查 | `KT_SealMG_curse` | 附加·KT_SealMG_curse；HediffDisappears；阶段 IncomingDamageFactor | — | HediffDefs/KT_Hediffs.xml |
| 原生 | 待核查 | `KT_Sealweapon_hediff` | 装备·KT_SealMG、装备·KT_SealRailgun、装备·KT_SealScythe；HediffWeaponSwitcher；切换→KT_SealMG、切换→KT_SealRailgun、切换→KT_SealScythe | — | HediffDefs/KT_Hediffs.xml |
| 原生 | 待核查 | `KT_Special_LaserDMR` | 附加·KT_Special_LaserDMR；HediffDisappears；阶段 IncomingDamageFactor | — | HediffDefs/KT_Hediffs.xml |
| 原生 | 待核查 | `KT_Special_SMG_crystal` | 附加·KT_Special_SMG_crystal；HediffDisappears；阶段 IncomingDamageFactor | — | HediffDefs/KT_Hediffs.xml |
| 外围 | 待核查 | `KT_Voidwalker` | 手术·InstallKTVW；阶段 ComfyTemperatureMin、ComfyTemperatureMax、ToxicEnvironmentResistance、DecompressionResistance、VacuumSpeedMultiplier、VacuumResistance | — | HediffDefs/KT_Voidwalker_chip_Hediffs.xml |
| 接入 | 显式 | `KT_battlewalker_Hediff` | 初始·KT_Main_battlewalker；HediffSRABarrier、HediffWeaponSwitcher；切换→KT_Battle_walker_main_autogun、切换→KT_Battle_walker_main_gatling_gun、切换→KT_Main_battlewalker_main_gun；Shields.AllowBarrier | — | HediffDefs/KT_Hediffs.xml |
| 接入 | 显式 | `KT_drone_Hediff` | 初始·KT_Drone_GALO、初始·KT_Drone_Ghost；HediffSRABarrier、HediffIgnoreTerrainCost；Shields.AllowBarrier | — | HediffDefs/KT_Hediffs.xml |
| 外围 | 待核查 | `KT_medical` | 手术·InstallKTMED；HediffSRARegen | — | HediffDefs/KT_medical_chip_Hediffs.xml |

## 支援、弹药与其他战斗关联物

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 原生 | 待核查 | `Bombardment_KT_510MMCannon` | 载荷·KT_510MMCannon → HighOrbitAttack → 跨图→Bullet_KT_510MMCannon_II | — | ThingDefs_defense_Buildings/IntercontinentalTurret/KT_510MMCannon.xml |
| 原生 | 待核查 | `Bombardment_KT_Massdriver` | 载荷·KT_Massdriver → HighOrbitAttack → 跨图→Bullet_KT_Massdriver_II | — | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 原生 | 待核查 | `Bombardment_TripletTurbolasers` | 载荷·Turret_TripletTurbolasers → HighOrbitAttack → 跨图→Bullet_TripletTurbolasers_II | — | ThingDefs_defense_Buildings/IntercontinentalTurret/TripletTurbolasersTurret.xml |
| 接入 | 显式 | `FreeElectronOrbitalLaserBeam` | 光束·KT_Communication、光束·KT_Communication_tower → FreeElectronLaserFlame，Arms 热穿 1.5 | Arms/Support.xml | ThingDefs_Buildings/KT_Communication.xml |
| 接入 | 待核查 | `KTROCKET_IED_Trap` | 爆前·Bullet_KTROCKET_IED、段前·Bullet_KTROCKET_IED → CompExplosive Bomb R3.5，引爆时 CE 自动 Detonate | — | ThingDefs_defense_Buildings/KT_LIGHT_ROCKET.xml |
| 接入 | 待核查 | `KT_Barricade` | CE 自动 CollisionVertical 读取 fillPercent 0.72 | — | ThingDefs_defense_Buildings/KT_Barricade.xml |
| 原生 | 待核查 | `KT_Communication` | 光束→FreeElectronOrbitalLaserBeam、熔融→LaserLiquationRuins；Odyssey → UFHICHE_Barrage_Area、UFHICHE_Barrage_Area_gas、UFHICHE_Barrage_Area_heavy、UFHICHE_PrecisionStrike、UFHICHE_PrecisionStrike_Narcotic、UFHICHE_Missile_Strike、UFHICHE_Missile_Psychickiller_Strike、UFHICHE_WorldStrike、UFHICHE_WorldStrike_small | — | ThingDefs_Buildings/KT_Communication.xml |
| 原生 | 待核查 | `KT_Communication_tower` | 光束→FreeElectronOrbitalLaserBeam、熔融→LaserLiquationRuins；Odyssey → UFHICHE_Barrage_Area、UFHICHE_Barrage_Area_gas、UFHICHE_Barrage_Area_heavy、UFHICHE_PrecisionStrike、UFHICHE_PrecisionStrike_Narcotic、UFHICHE_Missile_Strike、UFHICHE_Missile_Psychickiller_Strike、UFHICHE_WorldStrike、UFHICHE_WorldStrike_small | — | ThingDefs_Buildings/KT_Communication.xml |
| 外围 | 待核查 | `KT_CraterLarge` | 段后·Bullet_KT_Massdriver、段前·Bullet_KT_Massdriver_II、段后·Bullet_Orbital_missile_Psychickiller、段后·Bullet_Orbital_missile_Eden → CraterBase (25, 25) | — | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 外围 | 待核查 | `KT_CraterLarge_II` | 段前·Bullet_KT_510MMCannon、段前·Bullet_KT_510MMCannon_II、段前·Bullet_KTDOOMCANNON、段前·Bullet_KTDOOMCANNON_II、段后·Bullet_OrbitalBombardment_Eden → CraterBase (7, 7) | — | ThingDefs_defense_Buildings/IntercontinentalTurret/KT_510MMCannon.xml |
| 外围 | 待核查 | `KT_Crater_Massive` | 未见生成边 → CraterBase (15, 15) | — | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 原生 | 待核查 | `KT_Drone_station` | WarUnitSpawner → KT_Drone_Ghost、KT_Drone_GALO | — | ThingDefs_defense_Buildings/KT_Galo_station.xml |
| 原生 | 待核查 | `KT_FlyOver_AX` | 召唤·KT_FlyOver_AX_Attack → PlaySoundOnSpawn、GroundStrafing、SectorSurveillance → 组件→KT_Bullet_FlyOver_AX、组件→KT_Bullet_FlyOver_AX_rocket | — | ThingDefs_Misc/KT_Flyover_light.xml |
| 原生 | 待核查 | `KT_FlyOver_AX_5000KG` | 召唤·KT_FlyOver_AX_5000KG_Attack → PlaySoundOnSpawn、GroundStrafing → 组件→KT_Bullet_FlyOver_AX_5000KG | — | ThingDefs_Misc/KT_Flyover_light.xml |
| 原生 | 待核查 | `KT_FlyOver_Bomber` | 召唤·KT_FlyOver_Bomber_Attack → PlaySoundOnSpawn、GroundStrafing、SectorSurveillance → 组件→KT_FlyOver_Bomber_bullet | — | ThingDefs_Misc/KT_Flyover_light.xml |
| 原生 | 待核查 | `KT_FlyOver_Super_Destroyer` | 召唤·KT_FlyOver_Super_Destroyer_Attack → PlaySoundOnSpawn、ShipArtillery → 舰炮→KT_Orbital_FirePower_Incoming | — | ThingDefs_Misc/KT_Flyover_heavy.xml |
| 原生 | 待核查 | `KT_FlyOver_Supportship` | 召唤·KT_FlyOver_Supportship_Attack → PlaySoundOnSpawn、GroundStrafing、SectorSurveillance → 组件→KT_FlyOver_Bomber_bullet、组件→KT_Bullet_FlyOver_Supportship、组件→KT_Bullet_FlyOver_Supportship_tiny | — | ThingDefs_Misc/KT_Flyover_heavy.xml |
| 外围 | 待核查 | `KT_Heavy_Air_Strike_Chip` | 植入材料 → InstallKTHASC → KT_Heavy_Air_Strike | — | HediffDefs/KT_air_strike_chip_heavy_Hediffs.xml |
| 接入 | 待核查 | `KT_LaserADSTurret` | Turrets.LaserAds 高抛筛选与拦截，GroundLaser 地面命中危险 | — | ThingDefs_defense_Buildings/KT_LaserADS.xml |
| 外围 | 待核查 | `KT_Light_Air_Strike_Chip` | 植入材料 → InstallKTLASC → KT_Light_Air_Strike | — | HediffDefs/KT_air_strike_chip_Hediffs.xml |
| 外围 | 待核查 | `KT_Maintenance_Station` | RepairTower、BuildingDrawExtraFourRot、Power，复活/维修 | — | ThingDefs_Buildings/KT_Maintenance_Station.xml |
| 可选 | 待核查 | `KT_OrbitalSupport_Chip` | 【外围】Odyssey；植入材料 → InstallKTOS → KT_OrbitalSupport | — | Odyssey/Defs/HediffDefs/KT_Orbital_chip_Hediffs.xml |
| 外围 | 待核查 | `KT_Phoenix` | BuildingDrawExtraFourRot、ResurrectionBeacon、Power，复活/维修 | — | ThingDefs_Buildings/KT_Phoenix.xml |
| 外围 | 待核查 | `KT_Shell_EMP` | CompExplosive EMP R5，未见本包生成链 | — | ThingDefs_Items/KT_Items.xml |
| 接入 | 待核查 | `KT_Shell_EMP_small` | 爆前·Proj_plasmabullet → CompExplosive EMP R1，引爆时 CE 自动 Detonate | — | ThingDefs_Items/KT_Items.xml |
| 接入 | 待核查 | `KT_Tesla` | PulseElectrode ×1 → KT_TeslaFlame，Turrets 仅爆炸危险 | — | ThingDefs_defense_Buildings/KT_Tesla.xml |
| 接入 | 待核查 | `KT_Tesla_tower` | PulseElectrode ×2 → KT_TeslaFlame，Turrets 仅爆炸危险 | — | ThingDefs_defense_Buildings/KT_Teslatower.xml |
| 外围 | 待核查 | `KT_Voidwalker_Chip` | 植入材料 → InstallKTVW → KT_Voidwalker | — | HediffDefs/KT_Voidwalker_chip_Hediffs.xml |
| 外围 | 待核查 | `KT_medical_Chip` | 植入材料 → InstallKTMED → KT_medical | — | HediffDefs/KT_medical_chip_Hediffs.xml |
| 外围 | 待核查 | `LaserLiquationRuins` | 熔融·KT_Communication、熔融·KT_Communication_tower → FreeElectronOrbitalLaser.MoltenFlowProcess | — | ThingDefs_Buildings/KT_Communication.xml |
| 接入 | 待核查 | `SRA_ExplosionWithProcessing` | SRALib_DefOf → 独立 StartExplosion，Arms / NativeArms / Turrets 均按来源挂钩 | — | ThingDefs_Misc/SRA_ThingDefs.xml |

## OrbitalStrikeDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 可选 | 待核查 | `UFHICHE_Barrage_Area` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_Barrage → UFHICHE_Area_bullet ×50 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_Barrage_Area_gas` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_Barrage → UFHICHE_Area_gas_bullet ×30 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_Barrage_Area_heavy` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_Barrage → UFHICHE_OrbitalBombardment ×20 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_Barrage_small_Area` | 【原生】Odyssey；能力·UFHICHE_OrbitalBarrageAbility → OrbitalStrikeWorker_Barrage → UFHICHE_Area_bullet ×15 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_Missile_Psychickiller_Strike` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_Barrage → UFHICHE_OrbitalMissile_Psychickiller ×1 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_Missile_Strike` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_Barrage → UFHICHE_OrbitalMissile ×1 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_PrecisionStrike` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_Precision → UFHICHE_Precision_Bullet ×8 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_PrecisionStrike_Narcotic` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_Precision → UFHICHE_Orbital_Narcotic_Bullet ×8 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_SinglePrecisionStrike` | 【原生】Odyssey；能力·UFHICHE_OrbitalPrecisionAbility → OrbitalStrikeWorker_Precision → UFHICHE_Precision_Bullet ×1 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_SingleStrike` | 【原生】Odyssey；能力·UFHICHE_OrbitalBarrageAbility → OrbitalStrikeWorker_Barrage → UFHICHE_OrbitalBombardment ×1 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_WorldStrike` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower → OrbitalStrikeWorker_World → Scarlands R20 | — | Odyssey/Defs/Orbital/Strikes.xml |
| 可选 | 待核查 | `UFHICHE_WorldStrike_small` | 【原生】Odyssey；通信·KT_Communication、通信·KT_Communication_tower、能力·UFHICHE_OrbitalWorldAbility → OrbitalStrikeWorker_World → Scarlands R0 | — | Odyssey/Defs/Orbital/Strikes.xml |

## OrbitalWarheadDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 可选 | 显式 | `UFHICHE_Area_bullet` | 【接入】Odyssey；打击·UFHICHE_Barrage_small_Area、打击·UFHICHE_Barrage_Area → UFHICHE_380ShellIncoming → KT_SEALBomb_Super ×1000 R15，Arms 穿400 | Arms/Support.xml | Odyssey/Defs/Orbital/Warheads.xml |
| 可选 | 待核查 | `UFHICHE_Area_gas_bullet` | 【原生】Odyssey；打击·UFHICHE_Barrage_Area_gas → Bullet_OrbitalBombardment_gas_Eden，ignoreGroundInterceptors=true | — | Odyssey/Defs/Orbital/Warheads.xml |
| 可选 | 显式 | `UFHICHE_HeavyHE` | 【外围】Odyssey；无打击引用 → UFHICHE_HeavyShellIncoming → Bomb ×1000 R6，Arms 穿400 | Arms/Support.xml | Odyssey/Defs/Orbital/Warheads.xml |
| 可选 | 待核查 | `UFHICHE_OrbitalBombardment` | 【原生】Odyssey；打击·UFHICHE_SingleStrike、打击·UFHICHE_Barrage_Area_heavy → Bullet_OrbitalBombardment_Eden，ignoreGroundInterceptors=true | — | Odyssey/Defs/Orbital/Warheads.xml |
| 可选 | 待核查 | `UFHICHE_OrbitalMissile` | 【原生】Odyssey；打击·UFHICHE_Missile_Strike → Bullet_Orbital_missile_Eden，ignoreGroundInterceptors=true | — | Odyssey/Defs/Orbital/Warheads.xml |
| 可选 | 待核查 | `UFHICHE_OrbitalMissile_Psychickiller` | 【原生】Odyssey；打击·UFHICHE_Missile_Psychickiller_Strike → Bullet_Orbital_missile_Psychickiller，ignoreGroundInterceptors=true | — | Odyssey/Defs/Orbital/Warheads.xml |
| 可选 | 显式 | `UFHICHE_Orbital_Narcotic_Bullet` | 【接入】Odyssey；打击·UFHICHE_PrecisionStrike_Narcotic → UFHICHE_PrecisionShellIncoming → KT_Narcotic_gas ×2 R6，Arms 穿65 | Arms/Support.xml | Odyssey/Defs/Orbital/Warheads.xml |
| 可选 | 显式 | `UFHICHE_Precision_Bullet` | 【接入】Odyssey；打击·UFHICHE_SinglePrecisionStrike、打击·UFHICHE_PrecisionStrike → UFHICHE_PrecisionShellIncoming → KT_SEALBomb_Super ×5000 R2.5，Arms 穿2000 | Arms/Support.xml | Odyssey/Defs/Orbital/Warheads.xml |

## WorldObjectDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 原生 | 待核查 | `Cluster_KT_510MMCannon` | 世界·KT_510MMCannon → SRA.WorldObject_GlobalAttackDevice，载荷见同塔 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/KT_510MMCannon.xml |
| 原生 | 待核查 | `Cluster_KT_Massdriver` | 世界·KT_Massdriver → SRA.WorldObject_GlobalAttackDevice，载荷见同塔 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/Massdriver.xml |
| 原生 | 待核查 | `Cluster_TripletTurbolasers` | 世界·Turret_TripletTurbolasers → SRA.WorldObject_GlobalAttackDevice，载荷见同塔 | — | ThingDefs_defense_Buildings/IntercontinentalTurret/TripletTurbolasersTurret.xml |
| 可选 | 待核查 | `UFHICHE_OrbitalObservation` | 【外围】Odyssey；UFHICHEOrbitalSupportLibrary.OrbitalObservationMapParent，Odyssey 观测地图 | — | Odyssey/Defs/WorldObjectDefs/OrbitalObservation.xml |

## 空降与移动

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 可选 | 待核查 | `Duckmazon_AGT_Incoming` | 【外围】载荷 Ludeon.RimWorld.Biotech；事件·KT_EVENT_PANTSU_SHOP_15 → spawnThing → KT_duckmazon_express_AG_TANK | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `Galo_express_Incoming` | 【外围】载荷 Ludeon.RimWorld.Biotech；事件·KT_EVENT_PANTSU_SHOP_17 → spawnThing → KT_galo_Express | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `Humanoid_Express_BIO_CATGIRL_fabricor_Incoming` | 【外围】载荷 Ludeon.RimWorld.Biotech；事件·KT_EVENT_PANTSU_SHOP_16 → spawnThing → KT_Humanoid_Express_BIO_CATGIRL_fabricor | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `Humanoid_Express_BIO_CATGIRL_logistics_Incoming` | 【外围】载荷 Ludeon.RimWorld.Biotech；事件·KT_EVENT_PANTSU_SHOP_16 → spawnThing → KT_Humanoid_Express_BIO_CATGIRL_logistics | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `KT_Humanoid_Express_BIO_CATGIRL_fabricor` | 【外围】Ludeon.RimWorld.Biotech；投送·Humanoid_Express_BIO_CATGIRL_fabricor_Incoming → ActivateMech → KT_BIO_CATGIRL_fabricor | — | ThingDefs_Buildings/KT_Communication.xml |
| 可选 | 待核查 | `KT_Humanoid_Express_BIO_CATGIRL_logistics` | 【外围】Ludeon.RimWorld.Biotech；投送·Humanoid_Express_BIO_CATGIRL_logistics_Incoming → ActivateMech → KT_BIO_CATGIRL_logistics | — | ThingDefs_Buildings/KT_Communication.xml |
| 接入 | 待核查 | `KT_Orbital_FirePower_Incoming` | 舰炮·KT_FlyOver_Super_Destroyer → KTBlueBomb_50P ×15，Arms.IsShipShell 限无来源 750/R10 | — | ThingDefs_Misc/KT_Flyover_heavy.xml |
| 可选 | 待核查 | `KT_UF_Express_main_autogun` | 【外围】Ludeon.RimWorld.Biotech；投送·UF_Express_vanguard_main_autogun_Incoming → ActivateMech → KT_Main_battlewalker_PawnKind_main_autogun | — | ThingDefs_Buildings/KT_Communication.xml |
| 可选 | 待核查 | `KT_UF_Express_main_gatling_gun` | 【外围】Ludeon.RimWorld.Biotech；投送·UF_Express_vanguard_main_gatling_gun_Incoming → ActivateMech → KT_Main_battlewalker_PawnKind_main_gatling | — | ThingDefs_Buildings/KT_Communication.xml |
| 可选 | 待核查 | `KT_UF_Express_main_gun` | 【外围】Ludeon.RimWorld.Biotech；投送·UF_Express_vanguard_main_gun_Incoming → ActivateMech → KT_Main_battlewalker | — | ThingDefs_Buildings/KT_Communication.xml |
| 可选 | 待核查 | `KT_duckmazon_express_AG_TANK` | 【外围】Ludeon.RimWorld.Biotech；投送·Duckmazon_AGT_Incoming → ActivateMech → KT_AG_TANK | — | ThingDefs_Buildings/KT_Communication.xml |
| 可选 | 待核查 | `KT_galo_Express` | 【外围】Ludeon.RimWorld.Biotech；投送·Galo_express_Incoming → ActivateMech → KT_GALO | — | ThingDefs_Buildings/KT_Communication.xml |
| 接入 | 待核查 | `PawnFlyer_Turbojet_Dash` | TurbojetBackpack.PawnFlyer_TurbojetFlat.ApplyKnockback → Arms.JetImpact，工具命中 Gear.JetToolDamage | — | ThingDefs_Items/KT_TurbojetBackpack_Flyer.xml |
| 接入 | 待核查 | `PawnFlyer_Turbojet_Jump` | TurbojetBackpack.PawnFlyer_Turbojet.DoLandingImpact → Arms.JetImpact，工具命中 Gear.JetToolDamage | — | ThingDefs_Items/KT_TurbojetBackpack_Flyer.xml |
| 可选 | 待核查 | `UFC_BCG_Unstarted_Jumper_Incoming` | 【外围】Kindseal.UFPC；事件·KT_EVENT_PANTSU_SHOP_18 → spawnThing → UFC_BCG_Unstarted_Jumper | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `UFC_BCG_Unstarted_Ranger_Incoming` | 【外围】Kindseal.UFPC；事件·KT_EVENT_PANTSU_SHOP_18 → spawnThing → UFC_BCG_Unstarted_Ranger | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `UFC_BMG_Unstarted_Incoming` | 【外围】Kindseal.UFPC；事件·KT_EVENT_PANTSU_SHOP_19 → spawnThing → UFC_BMG_Unstarted | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `UFHICHE_380ShellIncoming` | 【原生】Odyssey；落体·UFHICHE_Area_bullet → UFHICHEOrbitalSupportLibrary.Skyfaller_OrbitalShell，伤害见弹头 | — | Odyssey/Defs/ThingDefs/Skyfallers.xml |
| 可选 | 待核查 | `UFHICHE_HeavyShellIncoming` | 【外围】Odyssey；落体·UFHICHE_HeavyHE → UFHICHEOrbitalSupportLibrary.Skyfaller_OrbitalShell，伤害见弹头 | — | Odyssey/Defs/ThingDefs/Skyfallers.xml |
| 可选 | 待核查 | `UFHICHE_PrecisionShellIncoming` | 【原生】Odyssey；落体·UFHICHE_Precision_Bullet、落体·UFHICHE_Orbital_Narcotic_Bullet → UFHICHEOrbitalSupportLibrary.Skyfaller_OrbitalShell，伤害见弹头 | — | Odyssey/Defs/ThingDefs/Skyfallers.xml |
| 可选 | 待核查 | `UF_Express_vanguard_main_autogun_Incoming` | 【外围】载荷 Ludeon.RimWorld.Biotech；未见本包事件 → spawnThing → KT_UF_Express_main_autogun | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `UF_Express_vanguard_main_gatling_gun_Incoming` | 【外围】载荷 Ludeon.RimWorld.Biotech；未见本包事件 → spawnThing → KT_UF_Express_main_gatling_gun | — | ThingDefs_Misc/KT_Skyfallers.xml |
| 可选 | 待核查 | `UF_Express_vanguard_main_gun_Incoming` | 【外围】载荷 Ludeon.RimWorld.Biotech；事件·KT_EVENT_PANTSU_SHOP_14 → spawnThing → KT_UF_Express_main_gun | — | ThingDefs_Misc/KT_Skyfallers.xml |

## ApparelLayerDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 外围 | 待核查 | `KT_Equipment` | 原穿戴层 → KT_Boots、KT_Ring | — | ThingDefs_Items/KT_Layers.xml |

## StatDef

| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |
| --- | --- | --- | --- | --- | --- |
| 外围 | 待核查 | `AdditionalQualityCarry` | Turbojet 原 MassUtility.Capacity 读值，整包移除 21 处装备偏移 | — | Stats/KT_Stats_FlightCarryingQuality.xml |

## 附录 · 父项和其余具名 Def

| 抽象父项 | 上级 | 直接补丁 |
| --- | --- | --- |
| `BaseIncendiaryProjectile_KTarmor` | BaseGrenadeProjectile | — |
| `BodyPartProstheticKTBase` | BodyPartBase | — |
| `HeavyNavalGunTurretBase` | BuildingBase | — |
| `KTHeavyMechanoidKind` | — | — |
| `KTLightMechanoid` | KT_BaseMechanoid | Gear/Mechanoids.xml |
| `KTLightMechanoidKind` | — | — |
| `KTSuperHeavyMechanoid` | KT_BaseMechanoid | Gear/Mechanoids.xml |
| `KTTinyMechanoid` | KT_BaseMechanoid | Gear/Mechanoids.xml、Gear/Melee.xml |
| `KTTinyMechanoidKind` | — | — |
| `KT_AutocannonTurret` | BuildingBase | — |
| `KT_BaseMakeableArmor` | ArmorMachineableBase | Gear/Apparel.xml |
| `KT_BaseMakeableGun` | BaseGunWithQuality | — |
| `KT_BaseMakeableHelmet` | ArmorHelmetMakeableBase | — |
| `KT_BaseMechanoid` | BasePawn | Gear/Mechanoids.xml |
| `KT_BaseUnMakeableArmor` | ApparelNoQualityBase | — |
| `KT_BaseUnMakeableHelmet` | ApparelNoQualityBase | — |
| `KT_BaseUnMakeableMeleeWeapon` | BaseWeapon | — |
| `KT_BenchBase` | BenchBase | — |
| `KT_Express_box` | BuildingBase | — |
| `KT_Express_box_Impassable` | KT_Express_box | — |
| `KT_Mecha_WeaponBase` | BaseGunWithQuality | — |
| `KT_MeleeWeapon` | BaseWeapon | — |
| `KT_MeleeWeapon_unmanufacturable` | BaseWeapon | — |
| `KT_ResearchProject_high_Base` | — | — |
| `KT_ResearchProject_low_Base` | — | — |
| `KT_SBenchBase` | BenchBase | — |
| `KT_Weapon_unmanufacturable` | BaseWeapon | — |
| `UFHICHE_OrbitalAbilityBase` | — | — |
| `UFHICHE_OrbitalShaderBase` | — | — |
| `UFHICHE_ShellBase` | SkyfallerBase | — |
| `UFHICHE_StrikeFeedbackBase` | — | — |
| `UFHICHE_WarheadFeedbackBase` | — | — |

下列按类型列出其余具名项。手术、事件等会作为主表行的来源证据。

- DesignationCategoryDef（1） `KT_designation_group`
- DesignatorDropdownGroupDef（5） `KTMACHINEGUN_Menu`、`KT_ADV_Shield`、`KT_ADV_ShieldGenerator`、`KT_HolographicMenu`、`KT_LARGEAUTOCANNONMenu`
- EffecterDef（19） `KTBomb_Massive_II_effect`、`KTBomb_Massive_effect`、`KTBomb_effect`、`KT_BlastMechBandShockwave`、`KT_Energy_halo_Hit`、`KT_GiantExplosion`、`KT_Laserhit`、`KT_Laserhit_large`、`KT_SealMG_curse_Hit`、`KT_SlashArc`、`KT_SlashArc_Big`、`KT_SlashArc_pink`、`KT_SlashArc_yellow`、`KT_Special_SMG_crystal_Hit`、`KT_Super_Laser_End`、`NuclearFlameWave`、`UFHICHE_OrbitalCallFlash`、`UFHICHE_OrbitalEMPImpact`、`UFHICHE_OrbitalTargetSparks`
- FleckDef（26） `ATF2_CoolantVapor`、`FleckKT_MeltMetal`、`Fleck_ADSInterceptSpark`、`Fleck_CherenkovLightA`、`Fleck_CherenkovLightB`、`Fleck_HeatCyclone`、`Fleck_ImpactSpark`、`Fleck_KT_Super_Laser_GroundBurn`、`Fleck_KT_Super_Laser_ImpactGlow`、`Fleck_KT_Super_Laser_ImpactHalo`、`Fleck_KT_Super_Laser_ImpactShard`、`Fleck_KT_Super_Laser_LineSpark`、`Fleck_KT_Super_Laser_ScorchGlow`、`Fleck_NuclearHeatWave`、`KT_BlastDry`、`KT_EMPTY`、`KT_FlashSlash`、`KT_FlashSlash_Big`、`KT_Fleck_Smoke_Tail`、`KT_Fleck_Smoke_Tail_II`、`KT_Fleck_Smoke_Tail_III`、`KT_Fleck_blue_particle_Tail`、`KT_Fleck_blue_particle_Tail_II`、`KT_Fleck_blue_ring_Tail`、`KT_Fleck_red_particle_Tail`、`MissileSmoke`
- JobDef（1） `UseKT_Tactical_Terminal`
- JoyGiverDef（1） `UseKT_Tactical_Terminal`
- JoyKindDef（1） `KT_Tactical_Terminal`
- MaterialDef（2） `UFHICHE_OrbitalDustMaterial`、`UFHICHE_OrbitalEnergyMaterial`
- RecipeDef（17） `InstallKTHASC`、`InstallKTLASC`、`InstallKTMED`、`InstallKTOS`、`InstallKTVW`、`KT_CookMeal`、`Make_KTNutrientPaste`、`Make_KTNutrientPaste_ten`、`Make_KT_cloth`、`Make_KT_cloth_hundred`、`Make_KT_steel`、`Make_KT_steel_hundred`、`RemoveKTHASC`、`RemoveKTLASC`、`RemoveKTMED`、`RemoveKTOS`、`RemoveKTVW`
- ResearchProjectDef（41） `KT_Base_Workbench`、`KT_Base_armor`、`KT_Base_backpack`、`KT_Base_t0_turret`、`KT_Base_t1_drone_turret`、`KT_Base_t1_turret`、`KT_Base_t1_weapon`、`KT_Base_t2_Artillery_turret`、`KT_Base_t2_energy_turret`、`KT_Base_t2_missile_turret`、`KT_Base_t2_rail_turret`、`KT_Base_t2_weapon`、`KT_Base_t3_Artillery_turret`、`KT_Base_t3_energy_turret`、`KT_Base_t3_missile_turret`、`KT_Base_t3_plasma_weapon`、`KT_Base_t3_rail_turret`、`KT_Base_t3_weapon`、`KT_Base_t4_Artillery_turret`、`KT_Base_t4_energy_turret`、`KT_Base_t4_rail_turret`、`KT_Base_t4_weapon`、`KT_Base_t5_Artillery_Intercontinental_turret`、`KT_Base_t5_Intercontinental_turret`、`KT_Base_t5_energy_turret`、`KT_Communication_tech`、`KT_Jetpack`、`KT_Maintenance_Station_tech`、`KT_Mecha_tech`、`KT_Orbital_bombardment_tech`、`KT_Phoenix_tech`、`KT_Remote_Monitoring_tech`、`KT_Shield`、`KT_Shield_AT`、`KT_UFGenerator_small_tech`、`KT_UFGenerator_tech`、`KT_chip_tech`、`UFHICHE_OrbitalAnnihilation`、`UFHICHE_OrbitalBarrage`、`UFHICHE_OrbitalDoomMissile`、`UFHICHE_OrbitalPrecision`
- ResearchTabDef（1） `KT_Research`
- RulePackDef（2） `Description_KT_Book`、`Namer_KT_Book`
- SRA.EventDef（20） `KT_EVENT_PANTSU_SHOP_0`、`KT_EVENT_PANTSU_SHOP_1`、`KT_EVENT_PANTSU_SHOP_10`、`KT_EVENT_PANTSU_SHOP_11`、`KT_EVENT_PANTSU_SHOP_12`、`KT_EVENT_PANTSU_SHOP_13`、`KT_EVENT_PANTSU_SHOP_14`、`KT_EVENT_PANTSU_SHOP_15`、`KT_EVENT_PANTSU_SHOP_16`、`KT_EVENT_PANTSU_SHOP_17`、`KT_EVENT_PANTSU_SHOP_18`、`KT_EVENT_PANTSU_SHOP_19`、`KT_EVENT_PANTSU_SHOP_2`、`KT_EVENT_PANTSU_SHOP_3`、`KT_EVENT_PANTSU_SHOP_4`、`KT_EVENT_PANTSU_SHOP_5`、`KT_EVENT_PANTSU_SHOP_6`、`KT_EVENT_PANTSU_SHOP_7`、`KT_EVENT_PANTSU_SHOP_8`、`KT_EVENT_PANTSU_SHOP_9`
- SRA.EventUIConfigDef（1） `KT_EventUIConfig`
- ShaderDef（8） `DeflectorShieldImpactFlash`、`DeflectorShieldLightningArc`、`DeflectorShieldRim`、`DeflectorShieldRipple`、`DeflectorShieldWeatherFog`、`DeflectorShieldWeatherRain`、`UFHICHE_OrbitalDust`、`UFHICHE_OrbitalEnergy`
- SoundDef（65） `KT57MMRound`、`KTLMRound`、`KTNONESOUND`、`KTPLASMACANNONRound`、`KTRAILAUTOGUNRound`、`KTRAILGUNRound`、`KTSound_Cannonii`、`KT_AUTOCANNON`、`KT_AUTOCANNON_II`、`KT_AUTOCANNON_III`、`KT_AUTOCANNON_IV`、`KT_AUTOCANNON_V`、`KT_AUTOCANNON_VI`、`KT_AUTOCANNON_VII`、`KT_AX5000KG`、`KT_AX_CANNON`、`KT_Beamflashlight_heavy`、`KT_Beamflashlight_light`、`KT_Boltgun`、`KT_Earthquake`、`KT_Largecannon`、`KT_Largecannon_II`、`KT_Largecannon_III`、`KT_Largecannon_IV`、`KT_Largecannon_IX`、`KT_Largecannon_V`、`KT_Largecannon_VI`、`KT_Largecannon_VII`、`KT_Largecannon_VIII`、`KT_Laser`、`KT_Laser_II`、`KT_Massivecannon`、`KT_Massivecannon_map`、`KT_Missile`、`KT_Missile_II`、`KT_Psychickiller`、`KT_Railgun`、`KT_Railgun_II`、`KT_Supportship_CANNON`、`KT_Supportship_CANNON_tiny`、`KT_Tesla_weapon`、`KT_alarm`、`KT_blastercannon`、`KT_explosion`、`KT_flyby`、`KT_flyby_II`、`KT_gunshot`、`KT_gunshot_II`、`KT_gunshot_III`、`KT_gunshot_IV`、`KT_gunshot_IX`、`KT_gunshot_V`、`KT_gunshot_VI`、`KT_gunshot_VII`、`KT_gunshot_VIII`、`KT_gunshot_X`、`KT_gunshot_XI`、`KT_hissing`、`KT_rocket`、`KT_tachyon_lance_fire`、`Pawn_KT_BIO_CATGIRL_Call`、`Pawn_KT_BIO_CATGIRL_Death`、`Pawn_KT_BIO_CATGIRL_Wounded`、`Pocket20MMACRound`、`UFHICHE_OrbitalWorldBeam`
- ThingCategoryDef（3） `KT_ThingCategory_Weapons`、`KT_ThingCategory_WeaponsMelee`、`KT_ThingCategory_WeaponsRanged`
- ThingDef（47） `Beam_KTBEAMCANNON`、`KTNutrientPaste`、`KT_Beamflashlight`、`KT_Beamflashlight_heavy`、`KT_Beamflashlight_pink_heavy`、`KT_Beamflashlight_turret_blue`、`KT_Book`、`KT_Holographic_advertisement`、`KT_Holographic_logo`、`KT_Holographic_logo_small`、`KT_Mote_05fire`、`KT_Mote_Fragments`、`KT_Mote_Fragments_blue`、`KT_Mote_Laserhit`、`KT_Mote_Laserhit_large`、`KT_Mote_MissileLocked_blue`、`KT_Mote_MissileLocked_yellow`、`KT_Mote_MissileLocked_yellow_large`、`KT_Mote_MissileLocked_yellow_small`、`KT_Mote_halo`、`KT_ResearchCasket`、`KT_SWorkbench`、`KT_Sandbox_Table`、`KT_Tactical_Terminal`、`KT_UFGenerator`、`KT_UFGenerator_small`、`KT_Workbench`、`KT_ammobox`、`KT_cloth`、`KT_kebabseal`、`KT_missile_racks`、`KT_steel`、`KT_wallTV`、`Mote_KT_II_MassiveExplosion`、`Mote_KT_II_MassiveExplosionInner`、`Mote_KT_MassiveExplosion`、`Mote_KT_MassiveExplosionInner`、`Mote_KT_SmallExplosion`、`Mote_KT_SmallExplosionInner`、`Mote_KT_Super_Laser`、`Mote_KT_Super_Laser_ImpactSplash`、`Mote_KT_Super_Laser_SparkSheath`、`Mote_TurbojetFlame_Orange`、`Mote_TurbojetFlame_Red`、`Mote_TurbojetFlame_White`、`TurbojetShadow`、`TurbojetSmoke`
- TraderKindDef（7） `KT_Book_Trader`、`KT_armament_Trader`、`KT_food_Trader`、`KT_material_Trader`、`KT_medic_Trader`、`KT_pantsushop_Trader`、`KT_slave_Trader`
- WorkGiverDef（2） `KT_Operate`、`KT_Operate_II`
