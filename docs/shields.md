# UFHI 1.7 × CE 盾行为

核对目标为本地 `upstream/UFHI/1.7`、可选 UFPC 1.7（Workshop 3698316804）、CE 17.8、游戏 1.7 和 SRALib 1.7。静态依据为 XML、对应版本 CE 源码与发行 DLL。实测数据引用 2026-12-27 的独立整包 QA，仅适用于记录中的场景。[整包复核记录](../qa/runs/20261226T180230Z-suite-6lhaqr_1/review.md) · [合并清单](coverage.md)

## 哪一层作决定

| UFHI 入口 | 普通 CE 弹 | 原生弹与特殊攻击 |
| --- | --- | --- |
| `KT_ATFieldGenerator`、可选 `UFC_Shield_AT` | 集成圆形盾，支持普通 CE 弹原弹返射 | UFHI 集成盾通过父盾网处理 |
| `DeflectorShieldController` | 分体盾，复用同一组入射、穹顶和返射逻辑 | UFHI 自己的逐段、落点、光束和爆炸处理 |
| `KTShieldGeneratorBullets`、`KTShieldGeneratorMortar`，UFPC 的 `UFC_Shield`、`UFC_ShieldM` | 半径均为 25，分别拦地面和高空。CE 直接识别 `CompProjectileInterceptor` | 由原生飞行和各特殊弹自己的路径决定 |
| `KT_Main_battlewalker` | 半径 6 的地面拦截器，6400 HP。CE 接手，还可能有个人 SRA 屏障 | 区域判定和个人伤害阶段各有入口 |
| `KT_Backpack` 及机械体的 6 个 SRA 屏障 | 对剩余 DamageInfo 按 SRA 排序和阈值结算。本模块增加按定义限定的穿盾判断 | 同样按每个实际 DamageInfo 判断 |
| 3 个 Turbojet 背包 | 沿用征召、充能、破盾和阈值。本模块跳过穿盾和已归零的伤害 | 同左。武装款另有主动防御 |
| `KT_HeavyShield` | 服装提供被动属性，未挂能量盾或拦截器 | 走服装路径。服装数值归装备模块 |
| 原版 `CompShield` | CE 的 `Harmony_CompShield` 处理个人盾带、EMP、倍率和 `ignoreShields` | 已到伤害阶段时也走现有判断 |

### AT 与分体偏转盾

本体 `KT_ATFieldGenerator` 与 UFPC `1.7/Defs/ThingDefs_Buildings/UFC_Shield.xml` 第 167–171 行的 `UFC_Shield_AT` 都声明了两次 `thingClass`。仅当同一 Def 已有 `IntegratedDeflectorShields.IntegratedGenerator` 时才删除旧 `ATFieldGenerator.Building_ATFieldGenerator` 节点。UFPC 分支在 `PatchOperationSequence` 的列表项上用 `MayRequire` 同时要求 `KindSeal.LOL` 和 `Kindseal.UFPC`。离线合成仅本体时删除 1 个旧节点，加入 UFPC 时共删除 2 个。重复应用、仅有旧类及其他名称均匹配 0 个。[条件补丁](../mod/Patches/Shields/ATField.xml#L11)

`IntegratedGenerator` 继承 `DeflectorShields.DeflectorShieldController`。上游 `IntegratedNetworkRegistration` 以 `~thingIDNumber` 为集成盾单独分配频道，`IntegratedSpanIndex` 将圆弧写入共用盾网索引。本体 AT 半径 5–100，初始 30。UFPC AT 半径 25–40，初始 35，基础储能 100000，每 30 tick 配置回充 500。分体盾的 `DeflectorShieldProjector`、`DeflectorShieldGenerator`、`DeflectorShieldGenerator_MID`、`DeflectorShieldGenerator_SMALL`、`DeflectorShieldGenerator_charger` 经网络参与边界、储能或回充。

### 原生返射的决定顺序

1. 直射由 `ProjectileInterception.Postfix` 调用 `ShieldNetwork.Hit → HitSurface`，高抛由 `ShieldGrid.TryInterceptOverhead` 调用 `HitDome`。两者都先走 `Console.IncomingDamage`、涟漪、冲击音与储能结算，直射还有投射器负荷和自适应。两款 AT 和分体盾的反射承伤倍率实际均为 **1 倍**。5.56 FMJ 输入 14，达到三者门槛，储能充足时扣 14。
2. 之后才调用 `ProjectileReflection.TryReturn`。它查反射开关、Beam 类型、起点距离、速度和飞行时间。瞄准本段发射点加随机散布，三者散布半径均为 10 格。直射传入实际 `ShieldSpan.Rim`，按直边或圆弧在接触点的法线检查出射方向，必要时反用散布，仍指向内侧时拒绝。新起点沿外法线偏移至多 0.001 格。高抛以落点格中心起飞，省去边缘法线。
3. 成功时上游改写同一枚弹的起终点、目标格、碰撞标记和寿命，保留原发射者。原生 `CollisionLauncher` 允许回击射手，排除最后的反射控制器。`LastReflectorId` 还用于高抛选盾。上游承伤倍率由模式决定，即使返射失败也已结算。CE 接口沿用此顺序和结果。

### CE 飞行、叠盾与销毁

`CombatExtended.ProjectileCE` 直接继承 `ThingWithComps`。本模块通过 `Compatibility.BlockerRegistry` 注册一次真实飞行段和一次落点回调。普通弹为精确类型 `BulletCE`、`ProjectileCE_Explosive`。先查本地图、存活状态、入口类型、组件安全和盾网，再由普通弹单独判断返射资格。高度引信和即时光束另有专用入口。

- 同段优先级由 CE 决定。`ProjectileCE.CheckForCollisionBetween` 先查原版拦截器，再按注册顺序查各模组，首个 true 结束。随后才是逐格掩体。高速同段跨越墙、原版盾与偏转盾时，优先级可能与物理距离次序不同。原版盾拦直射可触发 CE 的 `Impact(null)`，高抛直接销毁。
- 直射只查 `LastPos → ExactPosition`，过滤 CE 对候选中心的附加探测。`TraceFrom` 取 CE 的 `LauncherFaction`，盾网判断激活、阵营和入射方向。`TraceEntry` 取最近入边，同距离取控制器 ID 较小者。命中点按比例插值，`HitSurface` 使用当次发射原点和下文的合计伤害。
- 普通高抛在 `ImpactSomethingCallback` 以落点格中心调用 `FindOverheadShield`，排除上一反射者，首次也识别控制器发射源。选最高穹顶，同高取控制器 ID 较小者。`HitDome` 收到取整伤害。飞越由 CE 自带拦截器检查。
- `ReturnPlan` 是传给真实 `TryReturn` 的临时 `Verse.Projectile` 参数，只在内存中计算几何和目标，地图里始终只有原 CE 弹。81 mm 迫击炮等父 Def 速度为零，临时参数用发射药决定的在飞速度换算原版速度，原 Def 保持原值。CE 用自身 `CanReachPos`、`ShotAngle`、`ShotRotation`、`GetFlightTime` 和 `GetInitialVelocity` 重建低弧或高弧。直射保留接触高度，高抛由格中心地面起飞。插值轨迹取整至整 tick，防止 `LerpUnclamped` 越过散布终点。动力学弹用当前速度矢量的模，后续阻力、重力和碰撞仍能改变实际落点。
- 复用原弹 ID、launcher、equipment、equipmentDef、伤害覆盖、附伤、弹重、阻力、初速和弹体组件。CE 依旧按武器倍率、伤害类别及剩余速度或动能算穿甲。返射更新目标格、速度向量、碰撞起点、计时、预测、拖尾和绘制缓存，打开 `canTargetSelf`，清除近射豁免。仅对有返射记录的弹与最后反射控制器本体跳过 `CanCollideWith`，其它目标照常碰撞。
- 同弹同 tick 只结算一次。本模块另设**每弹最多两次成功返射**，允许 A → B 两盾各返一次，再次有效入射按吸收收尾。上游拒绝、CE 无可达解或无有效飞行时间也按吸收收尾。已结算的反射模式倍率沿用上游。返射成功直接结束当前 CE 碰撞或落点处理。
- Neon 第 7 项所说的同 tick 格坐标滞后未成立。CE 17.8 发行 DLL 的 `ProjectileCE.set_ExactPosition` 先写精确坐标，地图内再执行 `Thing.Position = exactPosition.ToIntVec3()`。返射已先查起点在图内，写入 `ExactPosition = LastPos = start`。此时格坐标同步完成，回调返回 true 使本 tick 跳过旧轨迹的 `nextPosition` 回写。
- 吸收时清零 `ticksToDetonation`，标记原版 `CompExplosive.destroyedThroughDetonation`，高抛按上游 `ResolveBlastSound` 补一次可用的爆音。唯一的 `InterceptProjectile(..., destroyCompletely: true)` 走 Vanish。这里绕开 CE 的 `Impact`、`CompFragments.Throw`、`CompExplosiveCE` 和原版 `CompExplosive.PostDestroy` 引爆条件。成功返射后实际落地的爆炸、破片和二次伤害各自独立。CE 的 `ExplosionCE.Tick` 调用继承的 `AffectCell`，仍可能经过上游爆炸波跨盾检查，和飞行段拦截分开计数。

### CE 引信和光束

按 CE 17.8 的 `Defs` 追溯父级、弹体类型、组件和引信配置，以下 25 个具体 Def 满足相应入口的静态条件。8 个激光 Def 位于联动弹药目录，实际可用性取决于加载组合。三类都只吸收，仍由原生盾网结算，当前配置下开关反射均按 1 倍输入。

| 类型 | 已核对的 Def | 结算位置与后续行为 |
| --- | --- | --- |
| `ProjectileCE_HeightFuse` ×5 | 81、105、120、152、155 mm 的 `HE_HFuzed` | 在 `HeightFuseAirBurst` 写入 CE 自算的插值点后、`base.Impact` 前，以该格中心查穹顶。已武装且达到高度时让落点回调让位，普通落地仍有落点检查。精确类型的已销毁弹在空爆入口退出，覆盖原版高空盾先截和基类已处理 Impact 后的同 tick 续跑。 |
| `ProjectileCE_Bursting` ×12 | 25×40、25×59、30×29、30×113B、40×46、40×53、VOG25、40×365、57×348、57×438、84×246R、90 mm 的 `HE_TFuzed` | 都是直射，武装延迟 2 或 3 tick。按真实入边吸收，CE 倒数归零还有 `!Destroyed` 检查。未跨入盾边就起爆时，由独立爆炸规则处理。 |
| `LaserBeamCE` ×8 | Lasgun 的 Pistol、Rifle、HellGun、Cannon、CannonDouble，以及 SpartanLaserInf、MeltaCharge、PlasmaDestroyer | `ProjectileCE.RayCast` 每次算完距离衰减和采样点，取相邻两点调用 UFHI `BeamInterception.Trace`，沿用同格遮挡判断。截获后照 CE 射线高度把光效和压制截到接触点，吸收并退出 RayCast，跳过后续 Impact 和重复绘制。 |

5 种高度引信弹均为 `Smoke`、主伤 0，实际杀伤来自 `CompFragments`。CE 的 `Defs/Ammo/Projectiles_Fragments.xml` 定义大破片 34、小破片 12。按 `Defs/Ammo/Shell` 各口径的 `HE_HFuzed` 逐项计算，穹顶拦截的输入如下。

| 口径 | 大片 + 小片（枚） | 标称输入 | QA 吸收实扣（本体 AT / 分体） |
| --- | ---: | ---: | ---: |
| 81 mm | 23 + 38 | 1238 | [1238 / 1238](../qa/runs/20261226T180230Z-suite-6lhaqr_1/review.md#L73) |
| 105 mm | 40 + 65 | 2140 | 未测 |
| 120 mm | 57 + 76 | 2850 | 未测 |
| 152 mm | 40 + 80 | 2320 | 未测 |
| 155 mm | 40 + 80 | 2320 | 未测 |

返射限速度有效的普通弹和 CE 插值、精确绘制插值或普通动力学轨迹。带武装延迟、燃料、加速或制导的已知安全弹只吸收。可接受组件为未点燃的原版 `CompExplosive`、CE 的 `CompFragments`、`CompExplosiveCE`、`CompCIWSImpactHandler_Projectile`、`CompProjectileFleck`，也接受无组件弹。跨图、已开始落地倒数、外部或旧式轨迹、未知组件、钻地、照明及其它派生类保留原路径。跨图 `TravelingRaycast` 使用的 `useSameHeight` 路径和可由图像自行延时引爆的激光也保留原路径。射线检查止于 CE 实际逐格采样，纯绘制的末尾不足一格部分没有额外判定。

### 盾面耗能

以当前实例主伤 `DamageAmount` 为起点。同一主伤用于主爆时计一次。另按 CE `Impact` 选中的首个有效 `CompExplosiveCE` 加入独立爆伤，要求正半径，负数沿用默认伤害回退。缺主伤定义时可用组件伤害类型判断。每项均检查健康伤害和已核实的穿盾范围。对 `secondaryDamage` 采用 `amount × clamp(chance, 0, 1)` 的期望值，避免提前抽取实际附伤或改变返射散布的随机序列。CE 原版拦截器的专用倍率和 EMP 瞬破留在其自身入口。

`TryShieldDamage` 遍历弹体实际挂载的每个 `CompFragments`，以正数量乘破片 `GetDamageAmount(null)` 的非负值计入同一次 `HitDome` 或 `HitSurface`。采用无武器倍率的标称值，排除穿盾范围外及非健康伤害。主爆与组件爆并存时整组只计一次。12 种 `HE_TFuzed` 都有此载荷。未生成的破片没有命中率或动能实测值，估值也未展开破片的后续载荷、武器特质和地面效果。

| CE 弹 | 标称主伤及独立载荷 | 标称输入 | QA 分体盾返射实扣 |
| --- | --- | ---: | ---: |
| `Bullet_155mmHowitzerShell_Incendiary` | 31 + Thermobaric 253 | 284 | 未测 |
| `Bullet_57mmRocket_HEAT` | 158 + Bomb 88 + 8 大 5 小 | 578 | 未测 |
| `Bullet_20x42mm_APHE` | 32 + Bomb_Secondary 33 | 65 | 未测 |
| `Bullet_40x46mmGrenade_HE_TFuzed` | 22 + 20 小 | 262 | 只吸收 |
| `Bullet_81mmMortarShell_HE` | 156 + 16 大 25 小 | 1000 | 1000 |
| `Proj_GrenadeFrag` | 56 + 40 小 | 536 | 未测 |

两表的标称输入按主伤无武器和动能修正计算。实际输入取决于 CE 当前伤害和射线衰减等因素。桥接在 `ResolveHit` 中将直射输入交给 `HitSurface`，高抛输入取整后交给 `HitDome`，再判断能否返射。[桥接调用顺序](../modules/Shields/DeflectorBridge.cs#L159)

**原生倍率与扣能。** 三份 XML 的 `reflectionDamageMultiplier` 均为 0.2。`deflectorshield.serval.dll` 的 `DeflectorShieldControllerProperties.get_ReflectionDamageMultiplier` 对有限值取 `Math.Max(1f, reflectionDamageMultiplier)`（`IL_0013` 至 `IL_001e`），非有限值回退到 5。`DeflectorShieldController.IncomingDamage` 仅在反射开启时乘以该属性值，关闭时直接返回输入。因此三个控制器在两种模式下的阈值前伤害均等于输入。[AT 配置](../upstream/UFHI/1.7/Defs/ThingDefs_Buildings/KT_Shields/KT_ATFieldGenerator.xml#L115) · [分体盾配置](../upstream/UFHI/1.7/Defs/ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldController.xml#L112)

`DeflectorShieldDamageProperties.ShieldDamage` 对低于门槛的伤害返回 0，等于门槛即全额计入。两款 AT 门槛为 10，分体盾为 5。达到门槛后取 `min(阈值前伤害, 5000) / damagePerShieldPoint`，三者除数均为 1。`SpendOnHit → Spend` 最多扣到储能归零。返射成功、失败或只吸收均沿用这一次结算。[AT 限伤](../upstream/UFHI/1.7/Defs/ThingDefs_Buildings/KT_Shields/KT_ATFieldGenerator.xml#L101) · [分体盾限伤](../upstream/UFHI/1.7/Defs/ThingDefs_Buildings/KT_Shields/Buildings_DeflectorShieldController.xml#L98)

**四投影分体盾实测。** 反射开启时，弹药开、关两组补丁日志中每个样本都记录了 1 次命中和 1 次返射。5.56 FMJ 储能 104400 → 104386，扣 **14**。敌方 81 mm HE 高抛储能 104400 → 103400，扣 **1000**，与 `156 + 16 × 34 + 25 × 12` 一致。[复核记录](../qa/runs/20261226T180230Z-suite-6lhaqr_1/review.md#L17) · [开 FMJ](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map/patched.log#L34872) · [开 HE](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map/patched.log#L39321) · [关 FMJ](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map-off/patched.log#L35015) · [关 HE](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map-off/patched.log#L39148)

同口径的高度引信弹在本体 AT 和分体盾上均只吸收，扣 1238。另一个分体盾内地面 HE 起爆样本开启防爆后只扣主爆 156，配对破片投放为 0。[穹顶吸收与罩内防爆](../qa/runs/20261226T180230Z-suite-6lhaqr_1/review.md#L73)

### CE 爆炸抑制与波源

CE 17.8 的 `GenExplosionCE.DoExplosion → ExplosionCE.StartExplosionCE` 绕过上游挂在 `GenExplosion.DoExplosion` 和 `Explosion.StartExplosion` 的两个前缀。新桥只接精确类型 `ExplosionCE`，在 CE 完成倍率计算和生成后、合并与 Worker 启动前判断。

1. 通过上游 `TakeImpactBlast` 取匹配的原生盾边接触及豁免控制器，普通爆炸使用爆心格中心。复用 `CoveringShields` 的激活、抑制开关、来源阵营和罩内判断。按 `TryPayForExplosion` 的次序，在三个受支持的控制器定义中只让 ID 最小的合格网络按 `BlastDamage → HitDome` 付款。
2. 抑制成功即 Vanish 并跳过启动，CE 仍执行 `destroyAfterwards` 的原物品清理。未抑制则调用 `BeginExplosion` 登记原点、来源及包围盾。CE 继续用继承的 `AffectCell` 命中上游逐格拦截，波前存取由上游 `Explosion.ExposeData` 后缀处理。
3. 弱表按实例去重，读档中的爆炸在 LoadingVars 标记为已启动。CE 合并重启沿用保留实例首次登记的波源，合并后即使 CE 重选 instigator 也沿用该快照。不同主爆、组件爆或殉爆各按自身来源和缩放伤害判断。防爆仍按原生 `BlastDamage` 单次结算，配对破片随本次抑制取消，免于追加扣费。例示手雷在飞行中被盾面拦截的标称输入为 536，已落地后才抑制主爆的标称输入为 56。非健康爆伤按原生规则可为 0。

### 本次爆发的破片

CE 17.8 发行 DLL 的 `CompFragments.Throw` 启动 `FragRoutine`，首批破片能立即执行 `Tick`。单等爆炸生成再查找破片会漏掉这批伤害。配对依据如下，偏移为各调用者内的 IL 位置。

| 调用者 | 破片与爆炸顺序 | 关联范围 |
| --- | --- | --- |
| `ProjectileCE.Impact` | Throw 0421 → DoExplosion 0715 | 缺少组件爆时，跟随实际有半径及伤害类型的主爆或特质爆。含延时手雷。 |
| `CompExplosiveCE.Explode` | Throw 004a → DoExplosion 01b1 | 使用该组件的 instigator、地图和爆点。弹体另有主爆时，主爆的抑制结果独立。 |
| `AmmoThing.TryDetonate` | Throw 00d7 → DoExplosion 01be | 有组件爆时由组件处理，直接投片分支只跟随 detonateProjectile。 |
| `ProjectileCE_BunkerBuster.Impact` | DoExplosion 019c → Throw 01ca | 命中建筑分支的后置投片。飞行拦截仍限原白名单。 |
| `CompExplosive.Detonate`、`CompHunterDrone.Detonate` | CE 转译器插入 DoExplosion → 各自的 ThrowFragments | 仅在 CE 转译后能确认唯一配对时接入。 |

`FragmentBurst` 在前置投片处只读预查 `CoveringShields`，有可能抑制时才暂存本次调用参数。CE 的 `DoExplosion` 将 `ignoredThings` 原样传给 `StartExplosionCE`（0205 → 0207）。每次调用用独立列表副本传递状态，进入判定时还原原列表引用或 null。身份随调用传递，同格、同刻、同来源及递归殉爆各自独立。仅实际付款分支取消该组投片，放行时在爆炸 Worker 前按原参数投出一次。启动调用被跳过时在返回处补投。后置投片直接检查同次结果。

没有配对爆炸的独立 Throw、纯破片、外部穿盾类型混载的投片组件、已投出的其他弹、点伤和调用方压制各走原路径。转译器无法确认唯一配对时告警并保留该调用者原行为。其他模组若在传递途中另换列表，桥接失去配对，按放行处理。

### 返射与本方近防

`ReturnFlight.ReturnedBy(ProjectileCE, Faction)` 只认最后一次成功返射当时的控制器阵营 ID。A → B 二次返射后只认 B。原射手、LauncherFaction、装备及穿甲仍由 CE 管理。两个模块按签名各自查找一次可选委托。只有同阵营命中才排除。敌方返射、阵营未知、普通来弹及缺少接口时沿用原射手敌对判断。

- `Arms/PointDefense.cs` 在扫描、开火、在途目标读取和最终拦截检查，扫描时释放已返射的本方锁定。失锁导弹走原生清理。
- `Turrets/LaserAds.cs` 在 SRA 选敌与持续照射两处检查，已锁定本方返射时调用 `ResetTarget`。其余目标仍经过 SRA 原有的 Launcher 检查。

## 个人盾与穿盾

`Defs/DamageDefs/KT_Damages_Misc.xml` 中直接声明 `ignoreShields=true` 的三项是 `KT_Beamflashlight`、`KTBeamBypassShields`、`KT_Narcotic_gas`。Odyssey 另有 `BeamBypassShields`。原版 `CompShield` 先处理 EMP，再对远程或爆炸伤害查该标记。CE 的个人盾前缀先查标记。SRA 和 Turbojet 自身没有这项判断，因此本模块只对这四项仍带标记的伤害与下列 UFHI 个人盾组合开通穿盾。追加爆炸、次级伤害或另发子弹各查自己的 DamageDef。

原版 `CompProjectileInterceptor`、CE `CheckIntercept` 与 UFHI 盾网的 `Trace`、`TryInterceptOverhead` 均按各自条件判定区域拦截。上述四项若作为 CE 实例伤害，盾网照常判定。其它模组带标记的 CE 弹交还原路径，其 SRA 屏障及其自定义伤害与 UFHI 个人盾的原有互动也由原组件处理。四枪原生 Beam 穿过普通区域盾的依据是即时发射路径与已有基线。

- SRALib 的 `SRABarrierHarmonyPatches.PreApplyDamage_Prefix` 在 Pawn 受伤入口按顺序调用 `HediffComp_SRABarrier.AbsorbDamage(ref DamageInfo, ref bool)`。本模块仅在下表六个 Hediff 上跳过穿盾伤害。保留当前伤害量、涟漪状态、原生溢出处理和其他模组的屏障。
- `Pawn_HealthTracker.PreApplyDamage → Apparel.CheckPreAbsorbDamage` 分派到 `TurbojetBackpack.CompTurbojetShield.PostPreApplyDamage`。穿盾或已归零时返回 `absorbed=false`，其余留给组件。普通、Armed、kindseal 三款的容量分别为 800、500、1800，最低伤害阈值分别为 8、15、15。低伤免耗与破盾吸收由原组件决定。

| Hediff | 挂载来源 | 容量 | 单次上限 | 固定减免 |
| --- | --- | ---: | ---: | ---: |
| KT_Backpack_Hediff | KT_Backpack | 30 | 45 | 35 |
| KT_battlewalker_Hediff | KT_Main_battlewalker | 600 | 60 | 35 |
| KT_AG_TANK_Hediff | KT_AG_TANK | 480 | 80 | 35 |
| KT_BCG_Hediff | KT_BIO_CATGIRL_fabricor、KT_BIO_CATGIRL_logistics | 80 | 40 | 15 |
| KT_Galo_Hediff | KT_GALO | 35 | 25 | 10 |
| KT_drone_Hediff | KT_Drone_GALO、KT_Drone_Ghost | 20 | 15 | 7 |

### 原生特殊路径

| 入口 | 结算路径与验证范围 |
| --- | --- |
| `Beam.Launch`、9 个 `SRA.Projectile_BeamWithEffect`、4 个 `SRA.Projectile_MultiExplosive_Beam`、1 个直接 `Beam` | 即时进入落点，跳过普通 `CheckForFreeInterceptBetween`。仓库已有四枪基线为穿过 `BulletShieldPsychic` 和个人盾带。UFHI 的 `InstantBeamInterception` 在基类 Launch 后另查偏转盾边界，可能在命中前截断。这条规则也适用于 AT。多爆炸光束还要按子伤害复核。 |
| `SRA.Projectile_BulletWithEffect`、`SRA.Projectile_MultiExplosive`、`SRA.Projectile_SRA_Railgun`、ECT 两类弹 | 原生 `Projectile.TickInterval`、各自 Tick 和 Impact 共同决定结果。偏转盾在原生飞行段和高抛落点有自己的 Harmony 入口。`MultiExplosive.Impact` 遇 `blockedByShield` 仍可调用 Explode，盾边爆炸或另发子弹须按事件单列。 |
| `KT_Bullet_shield_overloader` | 三种电浆母弹发射的 SRA 地面子弹。步行机激活的区域盾拦截外入内子弹时扣 640，写入 900 tick 停盾计时。个人盾带直射样本无额外 EMP。 |
| `Projectile_MultiExplosive_NorthArcTrail`、`Projectile_BezierMissile` | 前者有自定义跟踪 Tick 和直接 Impact，后者在 Tick 自查 `CompProjectileInterceptor.CheckIntercept`。还需结合继承的 TickInterval 核对实际顺序。 |
| `KT_LaserADSTurret` 与两款武装背包的主动拦截 | Turrets、Arms 分别接入 CE 曲射弹，原生 Projectile 仍走 SRA 与背包原路径。本方返射过滤见上节。 |
| `SRA.Verb_SRAShootBeam`、特斯拉脉冲、自由电子轨道激光 | 分别有直接伤害、组件或轨道打击入口。按实际到达的 DamageInfo 处理个人盾，区域行为留在原路径。 |
| Odyssey 轨道支援 | `UFHICHE_Area_gas_bullet`、`UFHICHE_OrbitalBombardment`、`UFHICHE_OrbitalMissile`、`UFHICHE_OrbitalMissile_Psychickiller` 同时设 `interceptAsOverhead=false` 和 `ignoreGroundInterceptors=true`。`OrbitalProjectileInterception` 对指定原生弹实例改写 `InterceptsProjectile`，两种普通区域盾均绕过。偏转盾另有自己的几何判定。 |

### 过载子弹与个人盾、区域盾

电浆炮、手枪、步枪的母弹各有独立的 EMP 50 段，分别发射 4、2、2 枚 `KT_Bullet_shield_overloader`。子弹主属性写有 EMP 640、半径 1，但 `SRA.MultiExplosiveExtension` 的爆炸与子弹列表均空。`Projectile_MultiExplosive.Impact → Explode` 遍历后销毁弹体，普通落点和原版拦截后均无额外 EMP 爆炸。[子弹定义](../upstream/UFHI/1.7/Defs/ThingDefs_Items/KT_Weapons_Plasma.xml#L163) · [原生拦截条件](coverage.md#L67)

**个人盾带实测。** 弹药开关与基线、补丁交叉共四图，每图另从 10 格定向发射一枚子弹，命中满能个人盾带一次，盾能均为 1.65 → 1.65。另一盾带直接施加 640 EMP 的正控均为 1.65 → 0。四图合计 36 枚子弹各进入一次 `Explode` 后销毁，分段、爆炸请求、爆炸启动和同步 `TakeDamage` 均为 0。[整包观察](../qa/runs/20261226T180230Z-suite-6lhaqr_1/review.md#L11) · [开基线](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map/baseline.log#L34970) · [开补丁](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map/patched.log#L39194) · [关基线](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map-off/baseline.log#L34600) · [关补丁](../qa/runs/20261226T180230Z-suite-6lhaqr_1/map-off/patched.log#L39021)

**步行机区域盾实测。** 实物弹开启时，`KT_Main_battlewalker` 的地面拦截器半径为 6 格。基线和补丁各有 **9 枚**母弹派生的过载子弹在盾激活时从外向内穿过盾缘，均在拦截时扣 **640**（6400 → 5760），盾组件的 EMP 停机计时均从 0 写入 **900 tick**。另有 7 枚跨界时盾已停机，均未重复扣盾。[专项复核](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L3) · [逐弹记录](../qa/runs/20261226T182046Z-map-o00e5b0q/flights.csv)

| 侧别 | 母弹派生子弹 | 外入内 | 其中盾激活 | 拦截并停盾 | 手枪、步枪直瞄机体时子弹触发数 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 基线 | 48 | 13 | 9 | 9 | 0 / 4 |
| 补丁 | 48 | 12 | 9 | 9 | 0 / 4 |

手枪、步枪直接瞄准机体时，每侧两枚母弹均被拦截，派生的四枚子弹都未跨界。改瞄贴边钢墙时，基线有 3/12 枚、补丁有 4/12 枚子弹触发停盾。另用独立过载子弹直接射向步行机，两侧各成功一次，单独计数。[分组与直瞄样本](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L38) · [独立直发对照](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L12)

成功过载时，机体眩晕计时均为 0 → 0，内层 SRA 屏障为 600 → 600，CE Electrical 输入 30、当次实伤 0。同场个人盾带复验仍为 1.65 → 1.65。专项只记录了停盾计时写入，完整恢复周期、后续伤害、关闭实物弹和其他区域盾仍待验证。[伤害观察](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L14) · [个人盾基线](../qa/runs/20261226T182046Z-map-o00e5b0q/baseline.log#L34782) · [个人盾补丁](../qa/runs/20261226T182046Z-map-o00e5b0q/patched.log#L39083) · [验证边界](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L44)

**原生判定。** 原版地面拦截器在 `Impact` 前检查飞行段。子弹须实际跨盾边并通过激活、阵营、方向等检查。`CompProjectileInterceptor.CheckIntercept` 成功时，仅 `disarmedByEmpForTicks > 0` 才调用 `BreakShieldEmp`，仅 `currentHitPoints > 0` 才扣 `Projectile.DamageAmount`。AT 与分体盾另走 `ProjectileInterception.DamageForShield`，EMP 的 `harmsHealth=false` 使直接盾伤为 0，返射另判。[各盾配置与 IL 依据](coverage.md#L72)

## 动力甲 EMP 弹的只读追踪

合并核对归 **Arms 的原生发射兼容**。依据是 [Arms 挂载表](arms.md)、`modules/Arms/definitions.py` 的 `ROUNDS`、`RESTORE` 及 `mod/Patches/Arms/Projectiles.xml` 对同件动力甲第一枚弹的处理。Gear 的 `Apparel.xml` 只落在装备属性。初查时成品 XML 仅恢复 `Proj_120mm`。复查时 Arms 生成源已纳入 `Proj_plasmabullet`，预期恢复 `Projectile_Explosive`、显式设置 `UFHI.Arms.NativeRound`、回填衰减并去除首个重复的 `stoppingPower`。合并时以实际加载的补丁和同版 Arms DLL 为准，需核到第二个 Verb。

1. `KT_PowerArmor.xml` 中 `KT_Powerarmor` 的 `CompApparelReloadable` 管理 8 次共用充能，每次 25 钢。`CompApparelVerbOwner.CompGetWornGizmosExtra` 枚举全部带标准命令的 Verb。征召后的第二项「EMP等离子炮」射程 35，`Verb_LaunchProjectileStatic.OrderForceTarget → UseVerbOnThingStatic → Verb_LaunchProjectile.TryCastShot`，取 `defaultProjectile=Proj_plasmabullet`。CE 重装界面保留原命令。
2. `Proj_plasmabullet → BaseIncendiaryProjectile_KTarmor → BaseGrenadeProjectile`。CE 的 `Patches/Core/ThingDefs_Misc/Weapons_Grenades.xml` 第 43、57、63 行替换父级弹体类、设属性类并添加爆炸衰减。前两级缺少自己的 `thingClass`，因而静态推导得到 `CombatExtended.ProjectileCE_Explosive`。它经 `ProjectileCE` 继承 `ThingWithComps`。动力甲沿 `KT_BaseMakeableArmor → ArmorMachineableBase → ApparelBase → ApparelNoQualityBase` 得到 `Apparel`，不满足 CE `GunAutoPatcher.shouldPatch` 的宿主条件。
3. 原版 `TryCastShot` 在射线检查通过后先调 `UsedOnce()`，再执行 `(Projectile)GenSpawn.Spawn(...)`。缺少 Arms 子级恢复时，Spawn 返回 CE 对象后会触发 `InvalidCastException`，此时已扣次，地图上可能留下未 Launch 的对象，盾回调介入太晚。另有属性类型风险。游戏 1.7 的 `XmlInheritance.RecursiveNodeCopyOverwriteElements` 在默认合并分支清空同名节点的属性再复制子节点属性。UFHI 两层都写了无 Class 的 `<projectile>`，静态推导为原版 `ProjectileProperties`，CE 的 `Props` 强转和 `Launch` 中 `TickToTruePos` 读取均要求 CE 属性。上游子弹 XML 还重复写入 `stoppingPower` 5 与 1.5。
4. 主伤为 `KTBLUEBomb` 100、半径 3.5、地面直射。`preExplosionSpawnSingleThingDef=KT_Shell_EMP_small` 引用的是带 `CompExplosive` 的 1 HP 物品，EMP 半径 1，引信配置 30–60 tick。后续核验应分别观察发射扣次、主爆、单件生成和实际 EMP 触发。以上为静态类型与控制流推导。

## 独立构建与核对

在仓库根目录执行 `dotnet build modules/Shields/UFHI.Shields.csproj -c Release -warnaserror`。目标为 net10.0，项目只引用游戏的 Assembly-CSharp、UnityStubs、当前 CE 与 Harmony。可用 MSBuild 属性 `GameDir`、`CeDir`、`HarmonyDir` 指定各 DLL 所在目录。仅复制 `UFHI.Shields.dll` 到 `mod/Assemblies`。独立拆装单元为该 DLL 和 `mod/Patches/Shields/ATField.xml`。

启动时分别绑定 Turbojet、SRA 和偏转盾。盾网从当前加载的 `ShieldGrid` 所在程序集中解析类型，绑定委托和字段。类型或签名不匹配时，对应入口给出 `[UFHI.Shields]` 警告。返射状态以 CE 弹实例为弱键，`ProjectileCE.ExposeData` 保存 `ufhiShieldsLastReflector`、`ufhiShieldsReturnCount` 和可选的 `ufhiShieldsReflectorFaction`。仅有旧控制器 ID 时，首次近防查询按同图 ID、来源包、Def 和控制器类型找回当前阵营。原控制器已换阵营时无法还原历史阵营，查无控制器则回到原判敌。发射者和装备由 CE 序列化。CE 自身对已销毁发射者可只保留阵营，临时伤害覆盖与附伤跨读档的保留程度也受 CE 原序列化范围限制。

本次 Shields 离线独立编译（`--no-restore`）为 0 警告、0 错误，部署 DLL 与 Release 产物逐字节一致。离线核对 XML、发行程序集和输出 IL。CE 的高度引信写入点为 `IL_004e`，RayCast 循环采样存储为 `IL_0196`。补丁按方法与指令形态匹配，偏移仅供复核。两个注册表回调各有一个注册点，吸收共用一个 `InterceptProjectile` 调用点，直接 Destroy 仅在爆炸抑制处。修复前本体整包 QA 的本方返射样本中，激光防空解除锁定，背包拦截弹失锁销毁，补射和误拦均为 0。[委托核对](coverage.md#L101) · [近防记录](../qa/runs/20261226T180230Z-suite-6lhaqr_1/review.md#L75)

程序集 SHA-256 前 12 位如下。

| 文件 | 前缀 |
| --- | --- |
| Assembly-CSharp.dll | `2eb731476ccc` |
| CombatExtended.dll | `7c2b02aaadba` |
| deflectorshield.serval.dll | `d92bd778412c` |
| deflectorshield.serval.integrated.dll | `84620d0b33a1` |
| TurbojetBackpack.dll | `4eb38b88c94f` |
| SRALib.dll | `3dcefd595989` |
| UFHI.Shields.dll | `44a020a3701c` |

## UFPC 接入与 full17 异常复核

**修复前的缺口。** Strict 模式下开启返射、关闭防爆，UFPC AT 的原生爆矢已接触并重定向 2 次。补丁侧 CE 5.56 FMJ 穿入 3 发，81 mm HE 在盾内造成爆伤，两组网络接触和返射均为 0，储能均为 100000 → 100000。旧桥接在上游选出网络后按两个本体 defName 筛掉了 UFPC。新 DLL 的 UFPC 路径仅完成离线核对。[矩阵报告](../qa/runs/20261227T070032Z-matrix-merge-7gukzxwm/report.md#L39) · [收尾报告](../qa/runs/20261227-full17-close-jBtnCuGD/report.md#L58) · [逐组读数](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0004/patched.log#L27104)

**控制器范围。** `ShieldControllers.Supports` 检查当前实例类型与 Def 的 `thingClass` 一致，再核对来源包、defName 和类全名。本体包只接受分体控制器和本体集成 AT，UFPC 包只接受集成 `UFC_Shield_AT`。直射、高抛、高度引信、即时光束共用 `ResolveHit`，防爆付款及破片预查共用 `Payer`，均检查同一网络的 `Console`。返程碰撞豁免和旧存档的反射者阵营恢复也使用同一判定。近防查询仍按最后一次成功返射时的阵营排除本方弹。[控制器判定](../modules/Shields/DeflectorBridge.cs#L17) · [防爆付款](../modules/Shields/ExplosionBridge.cs#L40) · [近防与碰撞](../modules/Shields/ReturnFlight.cs#L112)

**拦截顺序。** CE 先处理普通区域拦截器，包括 `UFC_Shield`、`UFC_ShieldM` 与 `UFC_GALO` 的地面盾等各自允许的弹种。CE 已拦截的飞行段在进入盾网回调前结束。两款 AT 共用原有回调，按原生最近入边或最高穹顶选一次。反射与防爆分别读取控制器开关，前者处理入射弹，后者针对实际发生的爆炸。UFPC 的 `UFC_ShieldBelt` 走个人涡喷盾组件。报告中的缺类型来自 `UFC_Power.xml` 第 75 行的发电机，AT 光效使用 `SRA.CompProperties_BuildingDrawExtraFourRot`。[CE 拦截顺序](../upstream/CE-source/Source/CombatExtended/CombatExtended/Projectiles/ProjectileCE.cs#L1003) · [原始错误分类](../qa/runs/20261227T070032Z-matrix-merge-7gukzxwm/report.md#L84)

**无头异常。** 现有记录不足以判定分体盾或本体 AT 另有独立返射缺陷，相关用例仍按原报告保留 FAIL。

- 分体盾的 FMJ 基线和补丁均在 `ready` 阶段经 `CanHitCellFromCellIgnoringRange → HighestCoverAt → ForPlant → BoundMap` 报错，发射数均为 0。补丁的 81 mm HE 有 1 次接触、重定向和反向位移，随后破片碰撞查询报植物纹理缓存异常。[基线](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0001/baseline.log#L25490) · [补丁](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0001/patched.log#L27244) · [破片栈](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0001/patched.log#L27112)
- 本体 AT 复采记录中，补丁侧原生爆矢、FMJ、HE 分别有 2、3、1 发逆行。HE 后续的 `Fragment_Large` 查询 `BushA`，CE 抛出纹理未缓存异常。UFPC 基线也有破片异常。保留 CE 抛错及实际伤害路径。[复采报告](../qa/runs/20261227-full17-close-jBtnCuGD/report.md#L67) · [本体 AT 栈](../qa/runs/20261227T072151Z-matrix-run-nkirewp1/batch-0001/patched.log#L26925) · [UFPC 基线栈](../qa/runs/20261227T062952Z-matrix-run-kqgmclgr/batch-0004/baseline.log#L25818)

## 后续独立复核与补测

将只含当前依赖和 UFHI 的 CE 基线与仅加入 Shields 单元的环境成对核对，再核完整合并版。分别跑仅本体和本体加 UFPC，在纹理已缓存的环境或无植被的射线及落点区域复查。固定地图、阵营、发射点、落点和随机条件。每次按弹体 ID 记录飞行段、控制器 ID、拦截返回值、能量差、Impact、爆炸、子弹 ID、DamageInfo 和盾后损伤。

1. 用 `Bullet_556x45mmNATO_FMJ` 和输入低于、等于、高于各盾门槛的直射弹分别打两款 AT 圆弧、分体直边和弧边。对照启停、断电、暖机、内射、同盟、严格模式、半径变化、切线、同段前置墙和跨两盾。记录模式开关、散布修正、涟漪和当次扣能。UFPC 复用原矩阵 Strict 场景，逐发在命中调用前后取能量差，避开回充。标称 FMJ 预期扣 14，81 mm HE 预期扣 1000。成功返射应为同 ID、原射手与武器、原 CE 穿甲输入，可命中射手，拐点没有 Impact。
2. 用 `Bullet_81mmMortarShell_HE` 分别落在盾外、盾内、重叠穹顶下，组合地面盾、高空盾、步行机。检查纯飞越、最高穹顶、同高平局、上一返射者豁免、A/B 双向返射、返程存取后次数上限。已由 CE 直接截走的弹体应有零次本桥扣能。吸收后继续观察完整引信周期，主爆、破片、附伤均应为零。返射弹按最终碰撞另计。
3. 单独测 SRA、三款背包征召前后、原版盾带与可叠加组合。测阈值上下、耗尽、冷却、部分溢出、四种已知标志与其他模组自定义标志。UFHI 已知穿盾组合预期个人盾能量不变，普通伤害只传递剩余量。另对照高空盾截获已武装的 `Bullet_81mmMortarShell_HE_HFuzed` 后同 tick 的空爆入口。
4. 原生四枪分别打空格、墙、普通区域盾、个人盾和偏转盾。对照原始命中、落空特效与穿盾基线。过载子弹补测步行机停盾恢复、关闭实物弹及其他区域盾，按弹体 ID 排除母弹 EMP 50。另测多爆炸 Beam、NorthArc、ECT、主动拦截、CE 即时与特殊引信。
5. Odyssey 开关分开核对。四种带地面绕过标记的轨道战斗部与普通高抛弹对照，检查原生拦截器、独立盾网、爆炸抑制各自是否触发。
6. 罩内、罩缘与罩外分别触发 CE 手雷、堆叠殉爆、主爆和组件爆。让 UFPC AT 与本体盾重叠，交叉切换防爆、阵营、严格模式和 CE 合并。抑制时核对单一付款盾、原物品清理和零受影响格。放行时核对来源、包围盾、跨盾波及重启或读档后的付款次数。
7. 高度引信选插值前后格不同的落点，核对仅实际空爆格所在穹顶反馈、零破片。定时弹让入边与倒数归零同 tick，核对一次吸收。即时激光分别打墙前、盾后和空格，核对光效、压制终点及盾后零伤。带独立爆伤的激光应无组件爆。
8. 固定武器倍率复查表内弹种，记录主伤、组件、破片、附伤、阈值前输入和扣能。返射成功同 tick 核对 `Position == ExactPosition.ToIntVec3()`、`LastPos == ExactPosition`，随后检查下一段方向及原射手归属。
9. 将延时破片手雷、带 CompExplosiveCE 的弹药、仅有 detonateProjectile 的殉爆与独立投片在同格同刻交叉触发，观察首批和后续整段协程。只有成功抑制的配对组应为零投片。加入纯破片、异源、跨罩、嵌套、重叠盾和主爆与组件爆判定不同的对照，核对每次爆发仅一方付款。
10. 让两款背包、激光防空在扫描前、已锁定、拦截弹在途或照射将满时遇到本方 UFPC 或本体盾返射。对照敌方返射、二次返射、返程存读档、反射器销毁和拆除 Shields 的情况，逐弹核对归属、是否失锁、拦截次数、弹体存活与实际落点。

