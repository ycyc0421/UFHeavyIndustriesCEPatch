# 五模块实测基线

2026-12-27（北京时间）实测包包含 5 个 DLL、3 个 Def XML、13 个 Patch XML 和 1 个 About XML。整包 `patch_fingerprint` 为 `bba14b5ac6779e33498fabc40889ac459ef10574e1beb6751e4afe38288c1a46`。下表与两次实测的冻结快照逐项一致。

- `20261226T180230Z-suite-6lhaqr_1` 在同一份冻结输入上分别配对比较基线与补丁，覆盖纯加载、开启实物弹地图和关闭实物弹地图。
- `20261226T182046Z-map-o00e5b0q` 是开启实物弹的地图专项，追踪过载子弹穿越步行机区域盾、拦截与停机，并复核个人盾带。

QA 实机门禁已关闭。`qa/snapshot.py` 中的旧批准指纹仅作历史记录。两轮实测共用上述整包，探针和 QA 源码版本有差异。

## 本机清单与证据

在仓库根目录使用 Python 3.10+。新检出且根目录尚无清单时，运行以下命令生成本机清单。已有原件请保留，去掉重定向即可查看当前结果。

```sh
python3 -B tools/integrate.py manifest --full-mod > integration-manifest.json
```

清单的 `source` 记录本机绝对路径，Git 已忽略该文件。整包指纹按 `mod/` 内相对路径到 SHA-256 的映射计算，使用 Python 的 `json.dumps(files, sort_keys=True).encode()` 后再取 SHA-256。

游戏及 DLC、Harmony、SRALib、Combat Extended、联合重工与 CE 源码需在本机准备，路径约定见 [README](../README.md)。指向 `game/`、`upstream/` 或本地实测证据 `qa/runs/` 的链接仅在备有对应内容的机器上有效。

## 逐文件 SHA-256

在仓库根目录运行 `grep -E '^[0-9a-f]{64}  mod/' docs/git-baseline.md | sha256sum -c -`，应有 22 项通过。

```text
c2001971400e8abf61578906fa69dad6e92b4053c629720d757e7333c05015f5  mod/About/About.xml
4b3fd7529cedd63bd7d7d1feaa9e875a30de491ed79fdeb8b793cdcbe98235e1  mod/Assemblies/UFHI.Arms.dll
df2248b686c95b33615b389f576fd3f5f64d9e255bbac4c2840914f47659f21e  mod/Assemblies/UFHI.Gear.dll
5ad6231bcc814df418e9f51c8cdc0cc6ff06c7808c7e4e8dc6e346146a55ee86  mod/Assemblies/UFHI.Shields.dll
b9a17c4d4ad8af1c8b4939e1122fce1591424ae8fe4f88427c9713f67a205b71  mod/Assemblies/UFHI.Turrets.dll
10fe6ee03f97ffab1fb57203764d7e9bf11dad260277f72d39667458d5710120  mod/Assemblies/UFHICE.NativeArms.dll
617f79a51ae3ab117083f676b23a359adc65ba22f04c44eefc1a24886f2cab2a  mod/Defs/Arms/Ammo.xml
6cc2d1753f8edc8df617b23e771cbc9ba52636d76b86150a5bf0835a98be0bdc  mod/Defs/Turrets/AmmoSets.xml
5577de6d513609eaa533cfb046be907a3ff4a28920a0dba76bef371070ecdbc9  mod/Defs/UFHICE_NativeAmmo.xml
bad1cbb56b919f853dd9811c6ee54b56bce5553547eae24c440023b555761ccc  mod/Patches/Arms/Projectiles.xml
fe4a1c702f99faf2377e735eeb319c9aa42850cf224cafa2aedccaa01d06cec2  mod/Patches/Arms/Support.xml
3065e6aaa7f0a04c1d9e433d3a754cd0c1cd99fe26d98e9a4c33cc1a64bedd4e  mod/Patches/Arms/Weapons.xml
92ce441e2da39948c6166c67bcad1a8004bd57e7b5423de38268ff25dd6450c9  mod/Patches/Gear/Apparel.xml
402f5dbbff1f9b7bdad26924e31d101b9f72090faa362bc272f74fd90a9780c6  mod/Patches/Gear/AreaManeuvers.xml
f3fa35774b3aa725ac94f902bd9e2ac642e13043a1f518874fd4b724e1192b3e  mod/Patches/Gear/Mechanoids.xml
707bd5ce09e8539c6c29dccecc06ce6710e4b6e45db5017463eb60fe7e73474d  mod/Patches/Gear/Melee.xml
f96ce33f9987bd4020e01ad9ed873d1b1b017fb572f2fec0269b16b8435a1915  mod/Patches/Gear/WeaponTools.xml
baa878a98f24bee6fb79273179610819d6c6c144112dc73327391701499bed8b  mod/Patches/Laser.xml
f9f19aeddf4a350cee824b9617985894713d467daf6f65bac85c29853068e2a9  mod/Patches/Shields/ATField.xml
160ff0cea05342ff59ea96b194a3099922ce003431006e3779c9d5c792f134d3  mod/Patches/Turrets/Feeds.xml
f70d3f23d9e0761975a75399a40fd5a0ed6cdba9b9caba85c723118e24c25dd5  mod/Patches/Turrets/Projectiles.xml
a546ebbe0f07b0dd4b5404ab076d1dfd7f8bc17514150aa2c41360e719773a58  mod/Patches/UFHICE_NativeArms.xml
```
