# 联合重工 1.7 × CE · 穿戴物、近战与机械体

2026-12-27，Neon 首轮复核及 full17 收尾。对照本地 UFHI 1.7、Combat Extended 17.8.0.0、CE-source v1.7.8.0.0、game 1.7.5041 及 SRALib 1.7。下列数值是 XML 基值或按代码推算的示例。验证限于离线 XML、独立编译和反编译检查。

## 2026-12-27 Gear 产品同步与交接

上一轮独立 QA 在旧版 Gear DLL（SHA-256 `5d86ca20272e78bca91908e27181e374384b5cbcef4529d564736ae10c548c06`）实测到四次扫击空 Verb 警告。以下文件已同步，当前验证为离线检查，实机回归待独立 QA 执行。

| 产品路径 | SHA-256 |
|---|---|
| `mod/Assemblies/UFHI.Gear.dll` | `192ade91885b065ffe2ea156919575147b6c21ae3ebd75b3e673f0366511bbb6` |
| `mod/Patches/Gear/Dragoon.xml` | `9b85e78fda38b103d4cde37e94826972adbad992ebeea1e5dee74a300560acb5` |
| `mod/Patches/Gear/UFPC.xml` | `dc1cd1e07f00ecbd64f7a0ec1150a445b3ebba0595e734dd9f9998df1c62bdfb` |

### 能源剑第五招

[DragoonSweep.cs](../modules/Gear/DragoonSweep.cs) 按 `KindSeal.MobileDragoon` 的 KTMD_ENERGYSword 与 `Aoba.Exosuit.Framework` 的 WG_HeavySweep 解析实际 Verb 类型，检查提供程序集和 ToolCE。保留原生 VerbTracker、工具序号和存档 ID。挂接按本地实装 DLL 的以下 IL 定位。

| 位置 | 原始调用与产品处理 |
|---|---|
| Exosuit.Verb_MeleeSweep.DoSweep | IL_00d2 为眩晕，IL_0127 为带剑来源的直击，IL_02df 为 GenExplosion.DoExplosion。只将 IL_0251 音效后 IL_0256 的空 weapon 参数替换为当前扫击的剑 Def。其他武器仍传空值。 |
| Verse.Explosion.Tick、ExposeData 与 DamageWorker.ExplosionDamageThing | 扇区按格延时生效，weapon 经 Scribe_Defs 保存并写回各次 DamageInfo。偏转时能沿用挥击时的来源，期间换武器也能识别。 |
| CE ArmorUtilityCE.GetDeflectDamageInfo | IL_00d8 查询 LastAttackVerb，IL_00e4 读钝穿。仅对该剑、Cut、空 Tool 的原生伤害在该分支取扫击 ToolCE 的 armorPenetrationBlunt，接回 IL_00e9 的浮点存储。保留 CE 后续转钝、部位和部分穿透计算。 |
| CE Verb_MeleeAttackCE.DoParry | IL_011a 选一次 Verb，IL_011f 复制，IL_0120 转 CE 类型。只在两者之间包装实际选中的能源剑 WG_HeavySweep。临时 CE Verb 将反击目标交给原生 ApplyMeleeDamageToTarget，后者在 IL_0024 调一次 DoSweep。音效、反击对象和格挡登记仍由 CE 处理。 |

原生扫击固定 50 点直击、55 锐穿，偏转取基础 34 MPa，与组件的固定伤害和穿甲同尺度。保留原生眩晕、扇区、忽略列表、爆炸、特效及伤害次数。前四条工具的 CE 伤害携带 Tool，继续使用自身穿甲和倍率。新增逻辑不写全局 LastAttackVerb。识别边界为该剑的无 Tool 的 Cut；若未来新增同剑、同伤害类型且同样省略 Tool 的动作，需要再细分来源。

### Harmony 挂接与回调

`UFHI.Gear.Startup` 在 PatchAll 后调用 `UFHI.Gear.DragoonSweep.Install`，Harmony owner 为 `rimdev.ufhi.ce17.gear`。下表第二列供核对 Harmony 注册，第三列供核对转译后的调用。

| 目标 | Transpiler | 注入回调 |
|---|---|---|
| `Exosuit.Verb_MeleeSweep.DoSweep` | `UFHI.Gear.DragoonSweep.TagSector` | `UFHI.Gear.DragoonSweep.SectorWeapon` |
| `CombatExtended.ArmorUtilityCE.GetDeflectDamageInfo` | `UFHI.Gear.DragoonSweep.SweepDeflection` | `UFHI.Gear.DragoonSweep.IsNativeCut` |
| `CombatExtended.Verb_MeleeAttackCE.DoParry` | `UFHI.Gear.DragoonSweep.Riposte` | `UFHI.Gear.DragoonSweep.AdaptRiposte` |
| `SRA.DamageWorker_AddInjury_NoDamageFactor.ApplyDamageToPart` | `UFHI.Gear.AreaArmor.Transpiler` | `UFHI.Gear.AreaArmor.IsAreaHit`、`UFHI.Gear.AreaArmor.Resolve` |

反击桥接入口为 `UFHI.Gear.DragoonSweep+SweepRiposte.ApplyMeleeDamageToTarget`（CLR 嵌套类型名），委托给原生 `Exosuit.Verb_MeleeSweep.ApplyMeleeDamageToTarget`。

### UFPC 黑斧与可选 XML

- [AreaArmor.cs](../modules/Gear/AreaArmor.cs) 在 Prepare 和实际命中时都检查 UFC_SA_cut 的 modContentPack.PackageIdPlayerFacing，要求 Kindseal.UFPC。命中还要求当前 Gear 范围 Verb 与 DamageInfo 持同一工具。实装 SRALib 的 ApplyDamageToPart 在 IL_0058 唯一调用 ArmorUtility.GetPostArmorDamage，转译匹配数为零或大于一时抛出含数量的异常。保留原调用供 Turrets 和 Arms 各自分支使用。
- [optional_patches.py](../modules/Gear/optional_patches.py) 从标准输出生成 [UFPC.xml](../mod/Patches/Gear/UFPC.xml) 与 [Dragoon.xml](../mod/Patches/Gear/Dragoon.xml)。原版 ModContentPack.LoadPatches 逐个读取顶层 Operation，DirectXmlToObject.ListFromXml 对列表项执行 MayRequire。包条件放在 operations/li。UFPC 检查 kindseal.ufpc，龙骑兵检查 kindseal.mobiledragoon、aoba.deadmanswitch.mobiledragoon 和 aoba.exosuit.framework。包门禁以启用状态为准，XML 阶段只能进一步用 Def、容量和字段特征筛选。
- PatchOperationSequence 遇到失败会中止。先处理独立的 UFC 动作，再对每个写入路径做存在性判断。工具按容量、枪托枪管标签和黑斧两档威力定位。仅转换原生 Tool，按字段补缺，已有锐穿、钝穿、自定义 Class、第三方横扫穿甲与已有 PE2 动作组件均保留。

### 离线验证与交接

产品 DLL 由 `bash modules/Gear/build.sh` 独立构建。以下命令可复核产品，临时编译目录位于 modules/Gear，退出后自动清理。

```bash
bash -n modules/Gear/build.sh
bash modules/Gear/build.sh --check
python -B modules/Gear/optional_patches.py UFPC | xmllint --noout -
python -B modules/Gear/optional_patches.py Dragoon | xmllint --noout -
xmllint --noout mod/Patches/Gear/*.xml
sha256sum mod/Assemblies/UFHI.Gear.dll mod/Patches/Gear/*.xml
ilspycmd --disable-updatecheck -r game -il mod/Assemblies/UFHI.Gear.dll
```

本地候选编译 SHA-256 为 `192ade91885b065ffe2ea156919575147b6c21ae3ebd75b3e673f0366511bbb6`。通过 ilspycmd 的 -il 输出核对候选调用、可选程序集引用和上表匹配点。离线 Python 与 xmllint 在内存中重复套用候选补丁，16 种组合二次结果一致，全开映射 215 条。现有上游的候选输出与冻结补丁结果按 XML 字段比较相同。分别移除 21 个 UFPC 武器或机体定义和 2 个龙骑兵武器定义，剩余目标均完成转换。另核对四种缺包同名输入、44 条工具分别预填单锐、单钝、双穿、工具换序、标签变更、其他工具类和已有 PE2 组件。

同步后复核产品 DLL 与独立重编译哈希相同，两份产品 XML 与生成器输出逐字节相同。保留同名 Def，枚举 UFPC、龙骑兵、DMS 龙骑兵和 Exosuit 四个包的 16 种启用组合，分别重复套用两次。全开时 44 条 ToolCE、三个范围动作及 PE2 单一绑定与旧版有效字段相同。同时移除 UFC_Shotgunaxe、UFC_Revolver 和 KTMD_25MMAC 后，剩余工具和动作仍正确绑定。实装程序集与产品 DLL 已按上表核对 IL。

独立 QA 请先核对新版哈希和对应包启用时的 Harmony 注册。按旧版出现四次警告的条件复测，验收要求实际触发偏转且该剑的 `has null verb, overriding AP` 和 `CE failed to get attack verb for riposte` 均为零。

1. 用 `dragoon.melee.KTMD_ENERGYSword.KTMD_Apparel_ENERGYSword.tool5` 复测相邻双靶，另以锐甲超过 55 的主副靶检查偏转，记录转钝输入 34、眩晕、一次原生扫击及延时扇区。扇区传播中换武器、存读档，核对来源及空 Verb 警告。
2. 非盾格挡反击选中第五招时核对原生扫击一次、音效、格挡冷却和反击报错。另测第四招、盾击反击、DMS 原生剑斧和其他 Exosuit 使用者，核对普通 CE 转钝与原生动作。
3. 黑斧双 BIG 对高甲与不同承伤靶检查一次 CE 结算。其他 SRA 伤害、同名外包伤害及无 UFPC 组合检查路由。另核对三模块共同加载后的 Harmony 实际调用顺序。

## 穿戴物与负重

[Apparel.xml](../mod/Patches/Gear/Apparel.xml) 覆盖 15 件基础装备及 7 件可选装备。体积为 Bulk / WornBulk，容量为 CarryWeight / CarryBulk 的装备偏移，质量为上游 kg。锐防单位为 mm RHA，钝防为 MPa，热防沿用百分比尺度。容量仍受体型等因素影响，库存会计入穿戴物的质量和 WornBulk。

| Def | 质量 | 体积 | 容量加成 | 锐防 / 钝防 | 热防 |
|---|---:|---:|---:|---:|---:|
| KT_Powerarmor | 12 | 85 / 12 | 120 / 32 | 100 / 190 | 1.98 |
| KT_Mugirl_powersuit（可选） | 12 | 85 / 12 | 220 / 48 | 100 / 190 | 1.98 |
| KT_helmet、KT_helmet_shark_teeth | 2 | 9 / 1.5 | — | 90 / 165 | 1.9 |
| KT_SK_Powerarmor | 20 | 110 / 15 | 300 / 65 | 125 / 250 | 2 |
| KT_SK_helmet、KT_SK_open_helmet | 4 | 12 / 2 | — | 125 / 250 | 2 |
| KT_Suit、KT_Ratkin | 1 | 8 / 2 | 30 / 10 | 60 / 110 | 1.2 |
| KT_MoeLotl、KT_Fox、KT_Milira、KT_Kiiro、KT_Wolfein | 2 | 8 / 2 | 30 / 10 | 60 / 110 | 1.2 |
| KT_Boots | 1 | 3 / 0.5 | — | 0.01 / 0.01 | — |
| KT_SAG | 0.1 | 0.5 / 0.1 | — | 0.01 / 0.01 | — |
| KT_Ring | 0.1 | 0.1 / 0.05 | 45 / 30 | — | — |
| KT_Backpack | 1.5 | 7 / 2 | — | 0.01 / 0.01 | — |
| KT_HeavyShield（装备层） | 4 | 18 / 5 | — | 60 / 110 | 1 |
| TurbojetBackpack | 35 | 45 / 8 | 100 / 18 | 60 / 110 | 1 |
| TurbojetBackpack_Armed | 70 | 75 / 12 | 90 / 16 | 60 / 110 | 1 |
| TurbojetBackpack_kindseal | 100 | 100 / 15 | 150 / 25 | 60 / 110 | 1 |

### 防护与属性尺度

- **High-1**　CE 的 `ArmorUtilityCE.GetAfterArmorDamage` 先按穿戴顺序逆向检查 `CoversBodyPart`，再按 `CoveredByNaturalArmor` 检查天然层。硬甲分支进入零穿甲或零护甲判断且三防全零时才会 `Log.ErrorOnce`。前层拦截、环境伤害及软甲分支都会改变结果。四件配饰采用 CE Biotech 的 `Apparel_BiotechHeadgear.xml` 先例，给 0.01 双防及 `ApparelDefExtension.isSoftArmor`，仍会按软甲规则承受锐伤磨损。
- SH-12 的锐钝热防从穿戴者偏移移入自身 statBases。Torso、Neck、Arms、Legs、Eyes、Mouth 按上游部位组检查，2500 HP 参与硬甲磨损。低穿钝击、伤害舍入等情形允许零磨损。保留 Belt、开槽兼容各种武器的定位、来伤、移速、闪避与踉跄偏移。CE 手持盾的专用拦截及单手限制由 `Apparel_Shield` 实现。
- 参照[激光草案](laser-balance-v1.md)的 100 / 125 靶值与 CE 重装甲骑兵 28 / 60。PA-22 头盔弱于躯干，星际卫士的开闭两款头盔上游均为 FullHead。单层、普通品质、满耐久时，90 锐穿对制服剩余锐伤比例 1/3，对两套动力甲躯干为零，转钝另计。制服 3000、PA-22 7000、星际卫士 40000 HP 保留，预期磨损慢。
- **High-3**　CE `Patches/Core/Stats/Stats.xml` 的射击操控曲线将输入 5、13 映射到 2.875、4.5。零级、正常操作能力、单件 +10 时输入 11 对应 4.09375，叠加才可能封顶。制服继承父级 +0.25，PA-22 两版各自覆盖为 +0.6，SAG +0.45。制服闪避偏移 +0.4，标准、武装、康德涡喷分别 +0.95、+0.65、+0.85，体现武装版飞行性能降低。闪避还受技能因子、移动与视力、`StatWorker_MoveSpeed` 的重量和体积倍率影响。

### 涡喷背包与远行队

- **Medium-3**　`Harmony_MassUtility_Capacity.Postfix` 对非零容量写入 CarryWeight，`TurbojetBackpack.Patch_MassUtility_Capacity.Postfix` 对有 apparel 且 AdditionalQualityCarry 为正的角色再加该值。两者先后顺序会改变结果。移除已映射的 14 件穿戴物、加罗武器和 6 门重炮共 21 条旧偏移。原搬运属性 CarryingCapacity 继续生效。体型 1 且正常移动时，三款背包单计质量的净增负重为 65、20、50 kg。
- **Low-1**　Human 确有 Waist 组及同名部位，`Bodies_Humanlike.xml` 第 442–446 行为 coverage 0，`BodyParts_Humanoid.xml` 第 64–66 行为 conceptual。三款沿用上游槽位，60 / 110 为面板值，普通随机命中没有腰部防护收益。
- **Medium-2**　[JetToolDamage.cs](../modules/Gear/JetToolDamage.cs) 只接入 UFHI 飞行器冲刺、着陆共享的 `ApplyToolDamage`。上游仍分别选本体和纯近战主武器的最高 power 工具。按首个 capacity 从 Pawn 或 CompEquippable 的 VerbTracker 找对应 CE 攻击，沿用 power × MeleeDamageFactor、伤害类型与外层部位，写入 Tool、实际锐穿或钝穿，临时设置 LastAttackVerb，单次 TakeDamage。这样锐转钝使用同一 Verb 的钝穿。原生路径只有在锐伤发生转钝、缺少 Verb 和有效默认穿甲等条件下才可能回退 50 MPa。缺少匹配 CE 工具或 Verb 时交还上游。固定冲击、爆炸、主动护盾和技能选取由原有实现处理。

## 近战与持盾

[Melee.xml](../mod/Patches/Gear/Melee.xml) 和 [WeaponTools.xml](../mod/Patches/Gear/WeaponTools.xml) 在上游工具原位设置 `CombatExtended.ToolCE` 及一对锐钝穿。保留 power、cooldownTime、armorPenetration、权重、部位绑定、附伤与特效。以下穿甲按锐穿 / 钝穿列出。压制格挡为 MeleeCounterParryBonus，三项装备偏移依次为 MeleeCritChance、MeleeParryChance、MeleeDodgeChance，均为曲线前参数。

| Def | Bulk / 韧性 | 压制格挡 | 暴击 / 格挡 / 闪避 | 工具与基础穿甲 |
|---|---:|---:|---:|---|
| KT_Sword | 3 / 32 | 0.52 | 1.05 / 0.52 / 0.3 | 刺 72/19，切 42/24 |
| KT_Pknife | 0.5 / 12 | 0.28 | 1.15 / 0.22 / 0.45 | 刺 60/6，切 36/8 |
| KT_Hammer | 9 / 65 | 0.85 | 1 / 0.48 / -0.08 | 柄 0/180，锤头范围 0/280 |
| KT_Energy_sword | 4 / 45 | 0.6 | 1.2 / 0.4 / 0.2 | 刺 95/32，切 48/40 |
| KT_ChainSword | 8 / 55 | 0.8 | 1.25 / 0.42 / 0.05 | 单切 150/30 |
| KT_ChainSword_AOE | 8 / 55 | 0.55 | 0.75 / 0.55 / 0.1 | 黄弧 85/45，普通切 60/26 |
| KT_Folding_fan | 1 / 28 | 0.42 | 0.9 / 0.6 / 0.5 | 粉弧 125/28 |
| KT_SealScythe | 16 / 85 | 1.1 | 1.3 / 0.72 / 0.18 | 大弧 310/135，普通弧 310/150 |
| KT_BIO_CATGIRL_Meleeweapon | 10 / 50 | 0.65 | 0.09 / 0.14 / 0.06 | 大弧 125/80，普通弧 125/72 |
| KT_Galo_weapon | 0.2 / 16 | 0.18 | 0.04 / 0.02 / 0.06 | 咬 62/36，撞 0/48 |

- **Medium-4**　按 CE `Apparel_Shield.AllowVerbCast` 给长剑、麻醉爪刀、等离子腕剑、折扇添加 `CE_OneHandedWeapon`。其余按双手重武器或机载处理。参照 Royalty 单分子剑的 0.4 压制格挡和 1 / 0.4 / 0.27 偏移。机械体武器采用较小的直接偏移。
- CE `DoParry` 把附伤也交给格挡物，`ApplyParryDamage` 在防具分支直接取 armorCategory.armorRatingStat。原版 Stun 和 UFHI BulletTranquilizer 均无类别，CE 为 EMP 单独加了 Electric。[ShieldParry.cs](../modules/Gear/ShieldParry.cs) 仅在 CE 盾接到链锯剑或 UFPC 电击棒的无类别 Stun、爪刀的无类别麻醉时跳过对物品无效的附伤。主击、EMP、人体命中仍按原路径处理。
- CS-1 按上游说明区分高频破甲和横扫。保留单切 15 / 0.1 秒、EMP 和 Stun，黄弧 240 / 1 秒以及普通切 100 / 0.7 秒。单切基础锐穿高于 125，黄弧低于 100。横扫仍有高单次伤害和多目标优势。巨镰从收起、展开到完全展开逐步提高近战穿甲，三态均为韧性 85。

### 混合武器、枪托及其他工具

- 显式混合的 KT_SPEAR 大弧 125/80、普通弧 125/72，韧性 55。KTLaserArraygun 切 72/26，韧性 38。KT_101Rifle 切 42/18，韧性 28。CE `WeaponToughnessAutoPatcher` 依赖 Bulk、材料和自动适配开关，三把混合、巨镰枪态及十件机载装备显式提供韧性。Gear 的武器 Bulk 只写十件纯近战。
- 新增 32 个 Def 的 54 条工具。参照 CE `Weapons_Guns.xml` 的枪托强于枪管关系，按 UFHI 原威力和武器规模分档。下表纯钝击的锐穿均为 0。

| Def | 钝穿或锐穿 / 钝穿 |
|---|---|
| KT_AR、KT_Special_SMG | 托 8，管 5 |
| KT_Boltgun、KT_BoltgunP、KT_Splitter_Gun、KT_LaserDMR | 托 10，管 6 |
| KT_MG142D、KT_HPLASMA、KT_HPLASMA_Grenade | 托 12，管 8 |
| KT_Mininggun、KT_LMG、KT_Sniper、KT_Tranquilizer | 托 13，管 8 |
| KT_HMG、KT_WLL、KT_HEAVYLASERCANNON、KT_DoomLauncher | 托 15，管 10 |
| KT_Assassingun、KT_Bow_Great | 4 |
| KT_Pistol、KT_SMG、KT_HSMG | 手枪 5，两款冲锋枪 6 |
| KT_Plasma_Pistol、KT_Analnail、KT_Plasmagun | 前两者 8，后者 10 |
| KT_SealMG | 刺 72/20，切 42/23 |
| KT_SealRailgun | 刺 84/26，切 48/25 |
| KT_MoeLotl_Gatling（可选） | 刺 72/20，切 48/25 |
| KT_WSGW、KT_SKGUN、KT_Rumbler、KT_SniperII | 依次切 240/115、30/12、12/7、60/21 |
| KT_Sniperknife | 刺 60/8，切 30/9 |

## 范围近战

`mod/Patches/Gear/AreaManeuvers.xml` 将六项 ManeuverDef 的 verb 设为 `CombatExtended.VerbPropertiesCE` 和 `UFHI.Gear.Verb_MeleeAreaCE`。CE 的 Core/Maneuvers 补丁匹配原版 Verb_MeleeAttackDamage，普通切、刺、钝击、戳、咬走该路径。范围动作使用如下原始参数，目标上限包含主目标。

| 动作 | 角度 / 半径 / 上限 | 伤害及原生 Effecter |
|---|---|---|
| KT_Melee_AOE | 240° / 1.5 / 6 | Cut，KT_SlashArc |
| KT_Melee_AOE_II | 120° / 2.5 / 8 | Cut，KT_SlashArc_Big |
| KT_Melee_AOE_III | 120° / 2.5 / 8 | KT_cut，KT_SlashArc_Big |
| KT_Melee_AOE_pink | 180° / 1.5 / 6 | Cut，KT_SlashArc_pink |
| KT_Melee_AOE_yellow | 180° / 2 / 6 | Cut，KT_SlashArc_yellow |
| KT_Melee_hammer_AOE | 240° / 2 / 6 | Blunt，原定义无弧光 |

**Medium-1**　[Verb_MeleeAreaCE.cs](../modules/Gear/Verb_MeleeAreaCE.cs) 每挥调用一次 SRALib 的 TryCastShot，沿用扇区、敌我筛选、随机上限、特效、经验、踉跄与声音。两个 SRA 概率入口仅在实例为本模块私有 AreaSwing 时接入 CE `Verb_MeleeAttackCE.GetHitChance / GetDodgeChance`。对有技能且正常攻击可动目标的攻击者，上段 ×0.7、下段 ×0.8。逐个目标计算，偷袭、目标无法移动或处于眩晕时闪避为零，远程忙碌沿用 CE 闪避。SRA 自身 extraAccuracy 和 extraTracking 仍在掷骰处参与计算，当前动作均为零。

每个命中暂时把 CE 当前目标指向实际受击者，按 `DamageInfosToApply` 顺序处理一次主伤和后续附伤。SRA 取主伤结果关联战报，累计总伤，保留主伤部位、伤情和弹开标志。原先只有最后一次结果为 stunned 且无 parts 时才会触发 SRA 删战报，目标销毁后也会停止附伤。每次处理用 finally 恢复 LastAttackVerb，结束后恢复主目标。CE 反击直接调用单体伤害入口。

范围攻击沿用 SRA 的命中流程，缺少 CE 单体格挡、反击和暴击掷骰。CE 单体提示会高估部分防御机会。SRA 选择副目标会输出坐标，落空和闪避日志仍用 SRA 默认目标。第 III 型动作有定义，当前引用为零。

## full17 扩展近战修复

对照 [收尾报告](../qa/runs/20261227-full17-close-jBtnCuGD/report.md)、[逐项记录](../qa/runs/20261227-full17-close-jBtnCuGD/active.csv)、[异常表](../qa/runs/20261227-full17-close-jBtnCuGD/exceptions.csv) 和 [首栈](../qa/runs/20261227T070032Z-matrix-merge-7gukzxwm/first-stacks.md)。六条范围攻击为基线 PASS、补丁 FAIL，首栈 561EB6C4。两条普通 Cut 为双侧 FAIL，首栈 CD9CFBBC。四条 PE2 为双侧绑定阻塞。异常表的基线记录以及麻醉枪和两款榴弹发射器九条判据复核与这十二项分开计数。

CE `Verb_MeleeAttackCE.cs` 第 55、65–66、491 行与实装 DLL 一致。原生 Tool 转型得到空值，锐伤命中 Pawn 时读取 `ToolCE.capacities` 崩溃。钝击能短路通过，但双穿取值会落到零。`GunAutoPatcher` 第 71 行要求所有工具都缺 ToolCE，无法兜住龙骑兵这种混合列表。

### 工具和原生动作

[UFPC.xml](../mod/Patches/Gear/UFPC.xml) 对照 3698316804 的 1.7/Defs。[Dragoon.xml](../mod/Patches/Gear/Dragoon.xml) 对照 3569644276 的 Defs，以及 3377130226、3352894993 在 1.7 加载的 1.6 定义和 CE 补丁。两者各按实际 Def 存在条件启用。在继承前原位设 Class 与锐钝穿，保留原始工具次序、capacity、power、冷却、权重、部位组及附伤。表中每对数值依次为 mm RHA / MPa。

| 定义 | 按工具顺序的基础穿甲 |
|---|---|
| UFC_BIO_CATGIRL_sword、UFC_Shotgunaxe | 125/80，125/72 |
| UFC_Shotgunaxe_black | 125/95，125/80，两条均沿用 BIG |
| UFC_BIO_Mugirl、UFC_BIO_Mugirl_Heavycannon | 头撞 375/190，巨斧 560/270、560/245 |
| UFC_Revolver、UFC_Stunbaton | 左轮刃 60/12，电击棒两条钝击各 0/220 |
| UFC_SMG、UFC_AR、UFC_Flamethrower（Anomaly） | 托 0/8，管 0/5 |
| UFC_Shotgun、UFC_Railgun | 托 0/10，管 0/6 |
| UFC_HMG、UFC_GrenadeLauncher 及 GAS、EMP、FLAME、Narcotic | 托 0/12，管 0/8 |
| UFC_Missile | 托 0/5，管 0/10 |
| UFC_BIO_CATGIRL_AC、UFC_BIO_CATGIRL_Laser | 托 0/45，管 0/30 |
| KTMD_25MMAC | 第四条大弧 95/48，第五条 Cut 42/18 |
| KTMD_ENERGYSword | 第四条大弧 95/48，第五条 WG_HeavySweep 68/34 |

- 锐穿以本体 0.7 → 42、1.5 → 95、2 → 125、5 → 310 为锚点。雪牛娘头撞原生使用锐伤，未填穿甲，按 `VerbProperties.AdjustedArmorPenetration` 的普通倍率 400 × 0.015 = 6 估算。巨斧的原值 9 高于巨镰，外推为 560。电击棒原值 2 按钝穿约 220，保留双工具 Stun、EMP。盾挡时仅过滤无类别 Stun 对 CE 盾物品的结算。
- 三个 UFC 动作沿用 SRA 扇区与原伤害定义。UFC_Melee_AOE_III 为 120° / 2.5 / 8，使用 UFC_cut 和大弧。UFC_Melee_SA_AOE 与 BIG 分别为 120° / 2.5 / 8 和 240° / 4.5 / 12，使用 UFC_SA_cut 和各自特效。上游只给黑斧绑定 BIG。黑斧的 SRA 独立伤害工人直接调原版护甲，Arms 的 Round 对带 Tool 的伤害返回空。[AreaArmor.cs](../modules/Gear/AreaArmor.cs) 在 UFC_SA_cut 存在时，仅对带工具、当前攻击为 Gear 范围 Verb 的该伤害调用 CE 护甲，保留 SRA 的 penetrationFactor、部位传播和伤害扩展。原护甲调用仍可供 Turrets 和 Arms 处理各自命中。
- 外部原生 Tool 使用共享扇区时，仅在单目标的 CE 伤害枚举和 TakeDamage 期间使用 `RaceUtil.ConvertTool` 的副本。保留 CE 对未知工具的穿甲取值，补回附伤、偷袭、音效、标签、部位可用性等字段。finally 恢复原工具、攻击上下文和目标，直接反击也经过此入口。普通 Cut 依靠 XML 与 CE 的 Slash 动作。
- UFC_GALO 继承 KTTinyMechanoid 两条。五件龙骑兵武器各继承 DMS 三条 ToolCE，25MMAC 与 ENERGYSword 各自再追加原有两条。ENERGYSword 第五招由 `Exosuit.Verb_MeleeSweep.DoSweep` 读取独立组件，按原值 0.9 折算为 55 锐穿。保留 50 点直击、眩晕及半径 3.5 的原生扇区爆炸。该方法自行构造伤害，工具的 EMP 列表不会自动追加。25MMAC 第五招为 Cut，其组件也有横扫配置，但工具没有绑定 WG_HeavySweep。

### PE2 核心

`KT_Module_PE2_Core` 的 EquipedThingDef 指向穿戴物 `KT_Apparel_PE2_Core`。DMS 的 Base_Defs/Base.xml 第 131 行起提供机械拳、腿和 +1.25 近战倍率，CE_Frames.xml 第 7–50 行将父级工具替成左右拳与两腿。拳为 24 / 1.96 秒 / 12.756 MPa，腿为 18 / 2.87 秒 / 9.372 MPa。原生穿戴物缺少动作所有者。

原版 `Pawn_MeleeVerbs.GetUpdatedAvailableVerbsList(false)` 从穿戴物取 CompEquippable.AllVerbs，`CompEquippable.IVerbOwner.VerbsStillUsableBy` 检查是否仍在穿戴。不过其 ConstantCaster 为空，ApparelTracker 也只自动绑定服装专用的 VerbOwner。[CompFrameMelee.cs](../modules/Gear/CompFrameMelee.cs) 仅挂到 PE2 穿戴物，继承 CompEquippable。由原版 VerbTracker 根据四个继承工具生成 Smash，穿戴时绑定驾驶员，脱卸时通知丢失并清空，旧存档缺 tracker 时重建，PostLoadInit 按 Wearer 恢复。健康驾驶员应有四个不同工具引用各对应一个动作，肢体效率仍由原版判定。

## 机械体

**High-2**　[Mechanoids.xml](../mod/Patches/Gear/Mechanoids.xml) 对照 CE Core 的 `Races_Animal_Base.xml`、`Races_Mechanoid.xml` 和 Biotech 轻型、超重型机械体。KT_BaseMechanoid 直接继承 BasePawn，后者给出三项零基值及库存、战术组件。五种实体能继承组件，两个 Drone 的 comps 设了 Inherit=False，单独补回。七种都补 CompPawnGizmo、CompAmmoGiver、CompProperties_MechAmmo、黑烟敏感度 0 和夜视效率 0.8。`Smoke.ApplyHediffs` 用敏感度计算黑烟吸入。`CompMechAmmo.IsWorkable` 仍要求玩家阵营、主武器和可用的 CE 弹药。

| 实体与形体 | 锐防 / 钝防 / 热防 | 基础闪避 / 暴击 / 格挡 | 体型折算后 kg / 体积 | 本体攻击 |
|---|---|---|---:|---|
| KT_GALO、KT_Drone_GALO · Quadruped | 60 / 110 / 1 | 0.18 / 0.08 / 0.04 | 68 / 24 | 继承咬 62/36、撞 0/48 |
| KT_Drone_Ghost · Plane | 60 / 110 / 1 | 0.18 / 0.08 / 0.04 | 28 / 20 | 继承上述两项，另有头撞 0/36，权重 0.2 |
| KT_BIO_CATGIRL_fabricor、KT_BIO_CATGIRL_logistics · Humanoid | 125 / 250 / 2 | 0.14 / 0.16 / 0.28 | 120 / 60 | 装备提供攻击 |
| KT_AG_TANK · Vehicle | 250 / 500 / 4 | 0.02 / 0.22 / 0.64 | 960 / 420 | 践踏 0/390，威力 300、冷却 6 秒 |
| KT_Main_battlewalker · QuadrupedLow | 250 / 500 / 4 | 0.02 / 0.22 / 0.64 | 2000 / 800 | 践踏 0/580，威力 500、冷却 2 秒 |

- 沿用 Mech_Light、Mech_Warqueen 部位分组、原生命尺度与来伤倍率。天然层是固定种族护甲。仅猫娘开放 canParry，CE 仍检查操作能力、姿势、眩晕和格挡次数。两种猫娘原生没有徒手攻击，补空 tools 列表供 `StatPart_NonHumanParry.ExplanationPart` 安全取 Count。
- `StatWorker.GetValueUnfinalized` 加装备偏移后，`FinalizeValue` 再经 `StatPart_BodySize` 乘体型。加罗旧 +60 / +20 在体型 0.2 下只增加 12 / 4。按原生念力搬运描述，把能力放在两种加罗机体上，基础 340 / 120，卸下牙齿武器也保有 68 / 24。各容量按正常移动、标准生命阶段估算。
- `CompInventory.UpdateInventory` 计主武器，`MassBulkUtility.MoveSpeedFactor` 在负重比 ≤25% 时为 1。坦克 200 / 960 约 20.8%，步行机 400 / 2000 为 20%，距离该阈值还有 40 和 100 kg。`PawnKindPatcher` 视库存与既有扩展等条件补 2–5 个弹匣的配置，实际重量取决于供弹方案。本轮只读复查时，Arms 已为其中 8 件机载装备写入 Bulk，另 2 件由 UFHICE_NativeArms.xml 提供。十件各匹配一条。

| 机载装备 | 攻击锐穿 / 钝穿 | 韧性 |
|---|---:|---:|
| KT_AG_TANK_Turret、KT_AG_TANK_turret_AAGUN、KT_AG_TANK_turret_Rocket | 0/110 | 90 |
| KT_Main_battlewalker_main_gun、KT_Battle_walker_main_autogun、KT_Battle_walker_main_gatling_gun | 0/110 | 110 |
| KT_Drone_Ghost_gun | 0/45 | 18 |
| KT_BIO_CATGIRL_Machinegun | 普通弧 95/38 | 45 |
| KT_BIO_CATGIRL_Grenadelauncher、KT_BIO_CATGIRL_Railgun | 枪托、枪管各 0/12 | 32 |

## 复核中的数值取舍与缺口

- **韧性和品质**　`StatWorker_WeaponToughness` 取卸除穿戴物与装备后的格挡值 ×5，计品质与耐久，格挡钝击另 ×1.5。保留 12–85 的纯近战基础韧性和对原版 CE 的优势。上游 KT_MeleeWeapon_unmanufacturable → BaseWeapon 没有 CompQuality，`QualityUtility.TryGetQuality` 回落 Normal。巨镰无法直接套用传奇韧性 260 的估算。按裸格挡 0.35、满耐久估算，85 × (0.35 × 5) ≈ 149，格挡钝击约 223。
- **星际卫士与转钝**　保留原生 MeleeDamageFactor +2，常规成年人的倍率为 3。CE 实装 DLL 的近战穿甲为基础穿甲 × 伤害因子^0.75 × (1 + 等级/76) × 武器 MeleePenetrationFactor。忽略其他修正，20 级时约 ×2.88，大师或传奇武器可达 ×3.89 或 ×4.32。大师重锤约 1088 MPa 成立。巨镰用普通品质约 893 锐穿，大弧 / 普通弧钝穿约 389 / 432。重型刃具的转钝用同一 Verb 的钝穿，面对 CE 常规重甲优势明显。保留高科技定位，具体强度交实测。
- **爪刀**　BulletTranquilizer 的 harmsHealth 为 false、无 armorCategory。原版 `Pawn_HealthTracker.PostApplyDamage` 给固定 0.2 / BodySize 麻醉，独立于主刃伤害，主刃弹开后仍可麻醉。保留该原生机制。原版 Anesthetic 的 sedated 阈值为 0.8，持续衰减。工具选择、攻击间隔、命中、格挡和 `Thing.TakeDamage` 的吸收提前返回都会影响倒地时间。
- **外部接口**　Gear DLL 直接引用 SRALib、TurbojetBackpack、Harmony 和 CE。UFHI 的 About 已声明 DiZhuan.SRALib 与 Harmony，当前补丁公共 About 通过 KindSeal.LOL 间接依赖。显式 modDependencies / loadAfter 交公共文件负责人。KT_SPEAR、KT_BIO_CATGIRL_Railgun 上游另有 +100 ShootingAccuracyPawn，属远程武器偏移，交 Arms 核对。单体普通 CE 仍使用 CE 自身的多段结果处理，范围日志修复限于 Gear 范围 Verb。

## 构建与静态核对

当前构建脚本显式编译 Verb_MeleeAreaCE.cs、JetToolDamage.cs、ShieldParry.cs、CompFrameMelee.cs、AreaArmor.cs 和 DragoonSweep.cs。冻结期间使用 `bash modules/Gear/build.sh --check`。省略 --check 的构建会替换 mod/Assemblies/UFHI.Gear.dll。可用 GEAR_CSC、RIMWORLD_WORKSHOP、GEAR_SRA 与 GEAR_HARMONY 指定本地引用。CE 与 SRA 的私有方法名、参数和返回值按本次上游 DLL 核对，升级时需再查。

- 独立编译启用警告作错误。反编译核对 SRA 每次挥击入口、CE 命中与闪避委托、伤害枚举、主击结果、上下文恢复和飞行器工具路径。
- 本体初审使用 5 份 Gear 补丁的 174 个顶层操作，另套用 CE Core/Maneuvers、BasePawn 相关操作。本体基础 / 含可选组分别为 59 / 60 个带工具定义、91 / 93 条原始工具。KTTinyMechanoid 的两条工具分给三个子类，按实体计 95 / 97 条。含 10 条范围工具、5 个被引用的范围动作。穿戴物 15 / 22，纯近战 10，持盾标签 4，显式混合 3，机载装备 10，机械体 7。
- 冻结前收尾执行 `xmllint --noout mod/Patches/Gear/*.xml`、`bash -n modules/Gear/build.sh`、`bash modules/Gear/build.sh`、`ilspycmd --disable-updatecheck -r game -il mod/Assemblies/UFHI.Gear.dll`。核对 SRA.ApplyDamageToPart 的 IL_0058 单处原版护甲调用、CE 返回参数及 Gear 调用链。DLL 无 UFPC、DMS 或 Exosuit 程序集依赖。
- 通过 `python -B -` 内联 ElementTree 与 `xmllint --xpath` 在内存套用 CE Core/Maneuvers、DMS 两项父工具替换及 7 份 Gear 补丁共 177 个 Gear 顶层操作。UFPC、龙骑兵、Anomaly、本体可选组各自开关共 16 组均通过。校验非空选择器、原始字段、双穿唯一性、继承次序、SRA 扩展、PE2 单一绑定组件及 active.csv 的载体、工具序号和容量。UFPC 直接 38 / 40 条，继承后 40 / 42，龙骑兵直接 4 条、继承后 23 条。全开三包直接 137 条，继承后 162 条。215 个 QA 近战 ID 映射成功，其中本体 136、UFPC 56、龙骑兵 23。本体 136 条中有两条 KT_Galo_weapon 使用 UFC_GALO 载体，单开本体可对应 134 条。这些是静态映射数，出手和命中需独立复测。

## full17 优先重测

沿用 full17、开弹、basic、相邻双人靶。每个 ID 独立记录实际 caster、原工具序号、Verb 类型、出手、主副目标伤害、附伤、战报及首栈。主伤致死会中止后续附伤，另用能存活的机械靶核对 EMP。

| 记录 | 精确 ID 前缀 | 末尾工具 |
|---|---|---|
| 范围回归 | ufpc.melee.UFC_BIO_CATGIRL_sword.UFC_BCG_JUMPER | .tool2 |
| 范围回归 | ufpc.melee.UFC_BIO_Mugirl_Heavycannon.UFC_BIO_Mugirl | .tool2 |
| 范围回归 | ufpc.melee.UFC_Shotgunaxe | .tool1、.tool2 |
| 范围回归 | dragoon.melee.KTMD_25MMAC.KTMD_Apparel_25MMAC | .tool4 |
| 范围回归 | dragoon.melee.KTMD_ENERGYSword.KTMD_Apparel_ENERGYSword | .tool4 |
| 普通双败 | ufpc.melee.UFC_Revolver | .tool1 |
| 普通双败 | dragoon.melee.KTMD_25MMAC.KTMD_Apparel_25MMAC | .tool5 |
| 穿戴绑定 | dragoon.melee.KT_Apparel_PE2_Core | .tool1、.tool2、.tool3、.tool4 |

1. 前六条确认每挥一次特效、每靶独立 CE 护甲与主伤日志，后两条普通 Cut 确认单体、格挡及 25MMAC 的 EMP。检查两种 491 行异常均消失。
2. PE2 使用四肢健全驾驶员，确认穿戴后 bound=4，四条均能从实际近战池选取、各自出手。检查脱卸、换人、重新穿戴、旧档缺 tracker、穿戴中存读档，确认没有旧 caster 或重复工具。另用缺手驾驶员检查原生部位限制。
3. 正对照选猫娘剑及 Heavycannon 第一招、雪牛娘头撞、黑斧双 BIG、电击棒盾挡、龙骑兵继承前三招和能源剑第五招。黑斧用不同护甲和承伤倍率交叉验证 CE 只结算一次、SRA 仍忽略减伤倍率。能源剑第五招核对原生眩晕及爆炸，另观察原生 Exosuit 直击被重甲弹开时的 CE 空 Verb 警告和作为反击被选中时的日志。
4. 分别只启本体、加 UFPC、加龙骑兵及双扩展，交叉开关自动适配与 Anomaly。独立夹具用原生 Tool 引用共享范围动作，核对附伤、音效、转钝及前后 tool 引用一致。检查其他 SRA 远程和炮塔仍走各自护甲分支。

## 交独立测试

1. 基础及可选种族分别加载，切换 CE 自动适配。核对所有工具类型、动作及双穿唯一性，重点看可选加特林、Ghost 继承、机载与混合武器。检查 Harmony 四个本体入口、UFPC 可选护甲入口的绑定及其他 SRA 使用者的行为。
2. 四件配饰单穿和叠穿挨锐、钝、热伤。SH-12 对照眼、嘴、四肢与未覆盖的头顶部位，记录前层拦截、转钝、弹开、磨损及脱下后的天然防护。按锐穿 60、90、100、125 和钝穿 280 核对两套重甲。
3. 0、12、20 级角色叠穿制服、动力甲、SAG、戒指和不同涡喷。记录操控、闪避、库存与远行队容量。分别用拳、刀、锤和范围武器冲刺或着陆，确认本体和主武器各一次工具伤害、无重复弧光，核对锐转钝与下一次攻击的 Verb。
4. 七种机械体逐一检查烟雾、库存、战术组件、补弹、无弹与满弹移速、换炮和存读档。加罗卸武器后查容量，猫娘检查空手信息页、持械格挡，Ghost 核对三项本体攻击。
5. 扇区放置友军、无阵营、敌人、建筑和超限目标，核对随机限额与一次特效。分别选上中下段、指定脑，加入倒地、眩晕、远程动作目标。比较主副目标的伤害、EMP、弹开、击杀中止和战报，核对反击为单体。
6. 四把单手武器配 CE 盾，双手武器作对照。重点测盾挡爪刀、单切链锯剑时的附伤处理，普通命中时的麻醉、EMP、Stun。切换链锯剑、巨镰形态，以常规 CE 甲、两款 UFHI 甲和重机对照星际卫士加成前后的穿透与磨损。
