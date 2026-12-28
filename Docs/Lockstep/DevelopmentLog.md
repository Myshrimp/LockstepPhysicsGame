# 帧同步核心开发日志

## 2026-12-27：现状梳理与边界确定

### 看到了什么

- 工程使用 Entitas 1.14.1 作为 ECS，使用 FixMath.NET 的 `Fix64` 作为定点数。
- 物理模拟本身不依赖 Unity 物理引擎，但示例脚本同时承担输入、固定步长、模拟和 Transform 渲染。
- `RopeComponent` 保存了 `Entity` 引用，因此回滚不能只复制数字字段，还必须处理实体引用和实体生命周期。
- Entitas 的 `creationIndex` 会参与实体身份和排序，创建、销毁实体后必须恢复其分配位置。

### 本次要实现什么

1. 不引用 `UnityEngine` 的帧同步核心。
2. 通过 `[DeterministicState]` 标记会影响游戏流程的组件，每帧自动捕获快照并计算哈希。
3. 通过 `[LockstepCommand]` 和反射自动发现命令，提供稳定命令名与二进制网络包。
4. 接收迟到命令后，自动恢复到目标帧之前，再按确定顺序重放。
5. 用 JSON 初始化模拟频率、输入延迟、回滚窗口、命令限流、未来帧限制、哈希交换间隔、追帧上限和协议版本。
6. 提供传输接口、Unity 接入文档、扩展状态说明和不同游戏类型的接入建议。

### 关键决定

- **快照与表现分离**：只保存带标签的组件。动画、粒子、音效和 Unity 对象不能进入确定性快照。
- **排序优先**：实体按 `creationIndex`，组件按索引，命令按玩家和序号排序；字段按名称排序。
- **失败要明显**：带标签的状态若包含不支持的容器或浮点字段，直接报错，不静默跳过，避免“看起来接了帧同步，实际上漏了状态”。
- **哈希只负责发现分叉**：远端哈希不一致会发出事件，但不会凭空猜测正确状态。恢复需要权威快照或重新同步，这是后续网络层策略。
- **实体引用按编号保存**：恢复快照时先建立实体映射，再还原组件，避免绳索等组件继续指向已销毁对象。

## 2026-12-27：核心实现完成

### 已完成模块

- `LockstepConfiguration`：从 JSON 文件或 Unity `TextAsset` 初始化，缺少字段和非法范围会立即失败。
- `LockstepCommandRegistry` / `LockstepCommandCodec`：反射扫描命令，检查稳定名称、重复名称和无参构造函数，完成确定性二进制编解码与协议版本检查。
- `ILockstepCommandTransport`：核心只依赖传输接口，不依赖 FishNet；本地发送和远端接收分开，避免网络回环。
- `EntitasSnapshotSerializer`：按实体编号和组件索引捕获所有带标签组件；保存列表、数组、定点数和实体引用，并恢复 Entitas 创建编号。
- `FrameHash`：每帧从规范化快照计算 64 位 FNV-1a，支持匹配、分叉和历史未知三种校验结果。
- `LockstepEngine`：预测执行、迟到命令自动回滚、重放、命令去重、确定排序、历史裁剪和每玩家命令限流。
- `FixedStepAccumulator` / `UnityLockstepClock`：Unity 时间只在边界转成 `Fix64`，追帧上限由配置决定。
- 现有 Position、Velocity、Force、Shape、Motor、Rope、Environment 组件均已加上 `[DeterministicState]`。
- 新增 `character.move`、`character.jump`、`character.rope.toggle` 三个示例命令。

### 实现过程中发现的问题

1. **实体引用不能按普通对象复制**：已改为保存 `creationIndex`，恢复快照时先创建完整实体映射，再反序列化组件。
2. **实体分配位置也属于状态**：仅恢复存活实体会让之后的新实体编号不同，因此同时保存并恢复 Entitas 的下一个创建编号。
3. **组件缓存需要明确约束**：回滚会替换组件实例，模拟系统必须每帧从 ECS 获取，表现层需要在回滚事件中刷新缓存。测试最初捕获了组件闭包，已按真实接入约束修正。
4. **非法状态不能静默跳过**：带标签组件遇到 `float`、`double`、`decimal`、无序字典或不支持的集合时直接抛出异常。
5. **Unity 与核心保持隔离**：只有 `UnityLockstepClock` 引用 Unity；核心扫描未发现 `UnityEngine` 依赖。

## 2026-12-27：验证结果

独立测试脚本：`python Tools/LockstepTests/run.py`。

已通过 11 项行为测试：

1. 配置读取和非法配置校验。
2. 反射注册、命令二进制往返和协议不匹配拒绝。
3. 迟到命令回滚后与预先收到命令的参考世界逐帧收敛，最终哈希一致。
4. 不同提交顺序仍按玩家和序号确定执行。
5. 重复命令幂等，同序号不同内容明确报错。
6. 哈希匹配、分叉、未知历史，以及无标签表现状态不参与哈希。
7. 实体创建销毁、Shape 深复制、Rope 实体引用和后续创建编号恢复。
8. 最大回滚窗口、未来帧限制和单玩家命令限流。
9. 带标签浮点状态被明确拒绝。
10. 固定步长追帧上限和超额时间处理。
11. 本地发送、远端接收和不回声传输。

Unity 时钟适配器与示例命令也已通过独立编译检查。

尝试执行完整 Unity 批处理编译时，检测到该项目已在另一个 Unity 实例中打开，Unity 返回退出码 21。没有关闭或干预用户编辑器，因此本次不宣称“完整 Unity 编辑器编译已通过”；回到已打开的编辑器后可由 Unity 自动刷新编译。

## 文档交付

通俗接入、状态扩展、网络哈希和不同游戏类型的建议见 `Docs/Lockstep/IntegrationGuide.md`。

后续可优先考虑：在真实 FishNet 双端环境中联调确认帧哈希交换，再根据大型场景的性能测量决定是否需要差量快照。

## 2026-12-27：提交与帧哈希离线诊断

上一阶段核心首先提交为 `a1f27fa Add deterministic lockstep rollback core`，随后开始独立增加哈希记录功能。

### 新增功能

- `FrameHashRecorder`：以 UTF-8 JSON Lines 记录普通预测帧和回滚重算帧，包含递增执行序号、回滚序号和十六进制哈希。
- 文件头记录端名、运行 ID、UTC 时间和完整帧同步配置；使用 `FileMode.CreateNew` 防止覆盖旧运行日志。
- `FrameHashLogReader` / `FrameHashComparer`：校验日志格式，按每帧最后一次执行结果进行多端比对，报告首个分叉、缺帧和配置差异。
- `UnityFrameHashRecorderFactory`：从配置启用记录，默认写入 `Application.persistentDataPath/HashLogs`。
- `Tools/LockstepHashCompare/compare.py`：不依赖 Unity 的离线命令行工具，支持多端、完整 JSON 报告和脚本退出码。
- 新增 `HashRecording` 配置段，控制启用、输出目录、刷盘间隔和初始帧记录。

### 新验证

- 行为测试增加到 12 项：预测端经历回滚后，与提前收到命令的参考端日志最终帧完全一致；人为修改一个哈希后能定位到对应帧，配置差异也能被报告。
- Python 独立工具已读取 C# 实际生成的日志，输出 `MATCH: 2 endpoints, 6 frames`，完整报告写入测试临时目录。
- 一键测试脚本已同时覆盖 C# 记录器、核心比较器和 Python 离线工具互操作。

详细使用方式见 `Docs/Lockstep/HashRecording.md`。
