# 联合重工 × CE 1.7 独立回归

**本轮仅离线准备，实机门禁已关闭。** 只有本会话 Lead 在下一轮明确放行的范围可以实测。其他人、开发脚本、定时任务和 CI 均无权代为放行。实机入口 `live.authorize` 当前固定拒绝，命令行、环境变量和文件均无开关。后续由独立测试负责人按获准范围处理放行。运行目录和结果均在 `qa/` 内。

## 入口

在仓库根目录使用 Linux 系统 Python 3。无参数等同于只读进程检查。

| 命令 | 行为 |
| --- | --- |
| `python3 qa/run.py status` | 只读枚举 /proc，输出匹配的 PID、类型和进程名。 |
| `python3 qa/run.py check` | 尝试全机锁并复核现有进程，随后释放。 |
| `python3 qa/run.py selftest` | 离线核对上游 XML 清单、Roslyn 语法、互斥、串行、失败停机和模拟日志。 |
| `python3 -B qa/run.py prepare` | 离线编译加载版、地图版探针。用 SDK 元数据读取器核对两版直接程序集引用的名称、版本和关键反射入口。 |
| `load`、`map`、`map-off` | 封闭。每次只跑一对基线和补丁。load 只加载，map 和 map-off 分别在启用和关闭 CE 弹药时建图，两侧核对实际开关。 |
| `suite` | 封闭。获本会话 Lead 明确放行后，在一次锁和同一份冻结输入内按 load → map → map-off 顺序执行，每阶段先基线再整包。加载、基线或隔离失败均停止。补丁地图行为失败时仅在授权范围内、确认清理完成后可继续关闭弹药诊断，套件仍判失败。 |

退出码 75 为锁占用或发现冲突，1 为未放行、执行失败或断言失败，2 为命令行参数错误。0 的含义由模式和摘要决定。禁止绕过入口直接运行旧脚本。原脚本独立运行时不会取得本锁，外部程序也可以直接启动游戏。互斥保证覆盖共用此锁的入口，对外部启动的防护依靠进程快照。

## 运行边界

- 固定 `/var/tmp/rimworld-ufhi-qa.lock`，与工作副本、UID、当前目录、TMPDIR 无关。非阻塞独占 flock，核对 inode，永久保留零字节锁文件。文件存在与占用是两件事。持有者从准备前持续持锁至子孙进程退出、临时目录清理、摘要落盘。子任务继承描述符，Bubblewrap 通过 `--sync-fd` 保持它。
- 启动前及阶段交界检查进程名、可执行文件和参数中的 RimWorld、旧脚本和 QA 入口。命中即拒绝。仅对本次创建的直接子进程及由 Linux subreaper 接管的后代发信号。退出码、回收状态和进程复查均通过，基线日志断言完成，临时工作目录删除后，才进入补丁阶段。
- CPU 亲和性最多 4 核，nice 增加 10，约每 150 ms 抽查进程树 RSS，超过 5 GiB 停止。RSS 是采样限额。控制器和编译单文件 64 MiB，游戏单文件 512 MiB（含 CLR doublemapper），两份游戏日志各按 64 MiB 采样检查，禁用内核 core，隔离 /tmp 为 256 MiB。编译上限 30 秒，加载每侧 45 秒，建图每侧 90 秒。标记齐全后再采集 3 秒，超时一律失败。中断、异常与超时均走回收，主子进程及接管子进程各有 3 秒 TERM 宽限，随后 KILL 并等待。无法确认退出时持续持锁。
- `prepare` 仅读取指定本机 DLL 与源码。Bubblewrap 逐文件只读挂载引用，工作目录位于本次 qa/runs 内，网络隔离。Roslyn 以警告视为错误编译。仅执行自编 SDK 元数据读取器，使用 PEReader 读取 DLL。核对反射方法名称和参数名、字段名。实际 Harmony 安装和调用留待地图测试。
- 实机隔离沿用原有 Bubblewrap 方案，清空环境、独立 PID 和网络空间、只读游戏及模组、私有 Mods 视图、每侧独立 /work 和临时存档。缺失隔离、依赖或日志时直接失败。加载顺序为 Harmony、Core 和五个 DLC、SRALib、CE、UFHI、仅补丁侧的完整开发快照、测试模组。
- 加载版直接编入 `tools/Probe.cs`、`qa/Coverage.cs` 和 `qa/LoadAudit.cs`。地图版再编入 `tools/MapProbe.cs`、`tools/FamilyProbe.cs` 与 qa 下的 Equipment、Gear、Tool、Shield、Combat、Deflector、Payload、Arms、Dome 探针。对照表取自 `tools/native_arms.py` 的文本清单。实机每对重新编译一次，两侧复用同一份探针。
- 锁内对整包 22 个文件、四个依赖模组和探针输入执行复制前、复制件、复制后三方 SHA-256 比对，保留 `snapshot.json`。每侧前后核验冻结目录、编译产物、游戏程序与 DLL 哈希。加载后核对实际包序、五模块及引擎和探针的 MVID，枚举 Harmony owner、目标、补丁类型与方法。部分挂钩可以在启动异常后留存，结论还须核对日志差分。

## 证据

套件在根目录保存总摘要和冻结指纹，已尝试的每一阶段都有独立子目录和 summary.json。阶段目录内的 baseline.log、patched.log 各自对应独立沙箱。摘要 `required_hooks` 给出 21 条关键 Harmony 注册的命中次数，`hook_targets` 保留全量实测方法与签名。离线 `references.log` 中的 metadata pair 只表示两端方法存在。

地图摘要中 `cases` 记录 19 组开始和成功次数，含两组观察器安装。每组独立捕获异常，其余组继续采集。原工具另有 `tool_map_complete` 和 `rail_armor`。先查 `probe_failures` 中的原始报错与堆栈，再看 `late_cases`、`late_failures`、`assertion`、`runtime_assertion` 和 `delta`。缺失完成标记、缺行、重复计数和探针异常均使该侧失败。原工具内部若提前退出，后续未出现的样本按缺证处理。

离线编译摘要 `package` 记录本机整包、清单和上次批准指纹的比对，`return_api` 记录返射查询方法及两处消费字段是否存在。编译成功仅表示 QA 探针和引用通过离线核验。候选包的实机授权和运行时挂接另行核实。

每次自测或获准回归生成 `qa/runs/<UTC时间>-<模式>-<随机串>/summary.json`。目录时间按 UTC 记录，上海时间加八小时。摘要含输入哈希、限额、PID、耗时、峰值采样、退出码、后代回收和清理状态。失败也保留摘要。实机模式还保留构建日志、两侧 console、Player.log、实际请求包序、探针事件、非 GPU 错误首行多重集、GPU 错误计数及定义差异。运行产物由本目录的 .gitignore 排除。

`OFFLINE_OK` 仅覆盖模拟和静态检查。自测使用 cat 的模拟 argv、隔离 Python、一次性子进程及合成日志，Roslyn 只解析源码语法。`COMPILED_OFFLINE` 记录两版 Check.dll、各自 compile.log、references.log、编译输入与产品 DLL 哈希。两种离线结果均无实机观察值。实机模式即使得到 `AUTOMATED_CHECKS_OK_REVIEW_DELTAS`，仍须复核差异和[矩阵](MATRIX.md)中的待测行为。特别检查自然转钝次数和因死亡缺失的附伤。
