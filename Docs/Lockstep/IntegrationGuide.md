# 帧同步核心接入与扩展指南

## 1. 先把几个概念说成人话

这套系统把游戏分成两部分：

- **模拟层**：ECS、定点数、游戏规则、命令、快照、哈希和回滚。它不知道 Unity 场景、Transform、动画、声音和 FishNet 的存在。
- **表现层**：读取键盘和手柄、发送命令、把 ECS 位置画到 Transform 上、播放动画和特效。

可以把一帧理解为：

```text
玩家输入 → 生成命令 → 命令进入目标帧 → 执行 ECS 系统 → 自动快照和哈希
                                      ↓
                           Unity 读取结果并渲染
```

如果某个命令来晚了：

```text
收到迟到命令 → 找到目标帧的前一帧快照 → 恢复 → 插入命令 → 重放到当前帧
```

模拟层会立即回到正确轨迹。表现层不需要逐帧“反向播放”，只要在回滚结束后重新读取最新状态即可。

## 2. 代码放在哪里

| 位置 | 用途 |
| --- | --- |
| `Assets/Scripts/Lockstep/Core` | 固定步长、预测、回滚、帧哈希和模拟接口 |
| `Assets/Scripts/Lockstep/Commands` | 命令标签、反射注册、网络包和编解码 |
| `Assets/Scripts/Lockstep/State` | 状态标签、确定序列化、每帧快照和哈希 |
| `Assets/Scripts/Lockstep/Configuration` | JSON 配置读取和校验 |
| `Assets/Scripts/Integration/UnityLockstepClock.cs` | 可选 Unity 时钟适配器，是唯一引用 Unity 的帧同步桥接代码 |
| `Assets/Scripts/Example/Lockstep/CharacterCommands.cs` | 移动、跳跃、绳索命令示例 |
| `Assets/Resources/Lockstep/LockstepConfig.json` | 默认配置，所有核心超参数在这里 |
| `Tools/LockstepTests` | 不依赖 Unity 编辑器的核心测试 |

`Assets/Scripts/Lockstep` 下没有 `UnityEngine` 引用。请勿为了方便把 `Vector3`、`Transform`、`Time` 或 `MonoBehaviour` 引进来。

## 3. Unity 表现层的接入流程

### 第一步：创建世界和系统，再创建引擎

先完成实体初始化和 Entitas Group 创建，再创建 `LockstepEngine`。构造函数会保存第 `-1` 帧的初始快照，`-1` 只表示“第 0 帧之前”。

```csharp
var configuration = UnityLockstepConfigurationLoader.Load(configurationTextAsset);

var registry = new LockstepCommandRegistry();
registry.AutoRegisterLoaded(configuration.CommandAssemblyNames);

var simulation = new DelegateLockstepSimulation(world, frame =>
{
    // 系统顺序属于协议的一部分，所有客户端必须完全一致。
    motorSystem.DeltaTime = frame.DeltaTime;
    ropeSystem.DeltaTime = frame.DeltaTime;
    forceSystem.DeltaTime = frame.DeltaTime;
    movementSystem.DeltaTime = frame.DeltaTime;

    motorSystem.Execute();
    ropeSystem.Execute();
    forceSystem.Execute();
    movementSystem.Execute();
});

var engine = new LockstepEngine(
    configuration,
    simulation,
    registry,
    transport); // 暂时没有网络时传 null。

var clock = gameObject.AddComponent<UnityLockstepClock>();
clock.Initialize(engine);
```

不要在模拟委托里读取 `Time.deltaTime`、Unity 输入、随机数或场景对象。现有物理系统每帧从实体获取组件的写法是正确的；不要长期缓存会被快照替换的组件实例。

### 第二步：把输入变成命令，不要直接改组件

错误做法：

```csharp
// 这只会让本机改变，其他客户端不知道，也无法按帧回滚。
motor.MoveIntent = newMove;
motor.JumpRequested = true;
```

正确做法：

```csharp
uint nextSequence;

void SubmitMove(int playerEntityId, FixedVector3 move)
{
    engine.SubmitLocalCommand(
        localPlayerId,
        nextSequence++,
        new SetMotorMoveCommand
        {
            EntityId = playerEntityId,
            XRaw = move.XRaw,
            YRaw = move.YRaw,
            ZRaw = move.ZRaw
        });
}
```

这个重载自动使用 `engine.LocalTargetFrame`，其值为当前帧加输入延迟再加一。也可以调用带 `targetFrame` 的重载显式指定帧。

建议：

- 每个玩家独立递增 `Sequence`，不要重用。
- 持续移动只在输入发生变化时发命令；跳跃、绳索切换等边沿输入每次发一个命令。
- 手柄模拟量先转成 `Fix64` 或整数，再放进命令，不要把 `float` 输入直接带入模拟。
- 命令只表达“玩家想做什么”，命中、伤害、生成实体等结果由确定性系统计算。

### 第三步：让 Unity 只读模拟结果

时钟推进后，根据 `creationIndex` 找到实体并更新视图：

```csharp
var position = world.FindEntity(entityId)?.GetLockstepComponent<PositionComponent>();
if (position != null)
{
    viewTransform.position = new Vector3(
        (float)position.Value.X,
        (float)position.Value.Y,
        (float)position.Value.Z);
}
```

这里转成 `float` 只是“画出来”，不会回写模拟。Unity 的 Transform、Rigidbody、Animator 碰撞和触发器都不能再决定游戏结果。

建议维护 `Dictionary<int, View>` 作为表现层索引。这个字典不参与模拟，因此不要求确定顺序。

### 第四步：处理回滚事件

```csharp
engine.RollbackStarted += args =>
{
    // 停止或标记可能已失效的预测音效、粒子、镜头震动。
    // 清除缓存的组件引用。
};

engine.RollbackCompleted += args =>
{
    // 按 creationIndex 重建失效视图，并重新获取组件。
    // 从当前 ECS 状态刷新插值起点，避免镜头瞬移。
};

engine.FrameExecuted += args =>
{
    if (args.IsReplay)
    {
        return; // 重放不是新发生的展示事件，不能重复播放音效。
    }

    // 仅处理适合预测表现的普通帧事件。
};
```

`RollbackStarted` 在恢复前触发，`RollbackCompleted` 在重放结束后触发。`FromFrame` 和 `ToFrame` 可用于诊断和清理对应范围的展示事件。

### 第五步：接入网络传输

实现 `ILockstepCommandTransport` 即可接 FishNet，不需要改核心：

```csharp
public interface ILockstepCommandTransport : IDisposable
{
    event Action<LockstepCommandPacket> Received;
    void Send(LockstepCommandPacket packet);
}
```

适配器负责：

1. 把 `ProtocolVersion`、`PlayerId`、`Sequence`、`TargetFrame`、`CommandName`、`Payload` 写入 FishNet 消息。
2. 本地 `Send` 后发给服务器，服务器按原包转发给其他玩家。
3. 收到消息时触发 `Received`，引擎会自动解码、去重并在需要时回滚。
4. 使用可靠有序通道传命令；不要把渲染 Transform 当成同步真相。

引擎不会把远端收到的包再次广播，避免回环。服务器是否需要验证玩家身份、限制发送频率和拒绝非法目标帧，属于网络安全层职责。

## 4. 如何扩展确定性状态

### 新组件只需要一个标签

```csharp
[DeterministicState]
public sealed class HealthComponent : IComponent
{
    public int Current;
    public int Maximum;
    public Fix64 InvulnerabilityRemaining;
}
```

添加到实体后，下一次每帧快照就会自动包含它，不需要登记快照字段，也不需要另外写哈希代码。组件新增、移除、实体创建、实体销毁和 `Entity` 引用都会处理。

应打标签的典型数据：

- 位置、速度、力、形状、角色状态、绳索状态。
- 生命、资源、分数、冷却、Buff 剩余时间、武器弹药。
- 游戏阶段、回合数、胜负状态、输入缓存。
- 随机数生成器的种子和内部状态。
- 会影响后续实体身份的生成计数器。

不要打标签的数据：Transform、GameObject、材质、动画状态、音效句柄、纯UI文本、粒子、镜头和插值缓存。

### 当前自动序列化支持的类型

- 有符号和无符号整数、`bool`、`char`、枚举、`string`。
- `Fix64`。
- 由上述类型组成的可变 public 字段、嵌套 class/struct。
- 数组和 `List<T>`。
- 快照中的 `Entity` 引用；命令中请保存 `int creationIndex`。

嵌套 class 需要可用的无参构造函数。当前序列化以 public 字段为协议，不读取自动属性或 private 字段。

以下类型会被明确拒绝，而不是静默漏掉：

- `float`、`double`、`decimal`，请改用 `Fix64` 或整数。
- `Dictionary`、`HashSet`、队列及其他未定义顺序的容器，请改用排序后的数组或 `List<T>`。
- 多态字段、Unity 对象、委托和未支持集合。

如果确需字典，可以把键和值分别按确定顺序保存为列表，或者实现一个固定顺序的确定性容器后再扩展序列化器。

### 修改协议时

命令的稳定名称、字段布局、组件字段和系统顺序都会影响兼容性。线上版本发生这些变化时：

1. 修改 `ProtocolVersion`。
2. 不要复用含义已经改变的命令名称。
3. 所有客户端使用相同配置、初始场景和定点数实现。
4. 重新运行双端回滚与哈希测试。

## 5. 帧哈希怎么用

每帧都会生成 `FrameHash`，通过 `TryGetFrameHash` 读取。需要联网交换时：

```csharp
engine.FrameHashComputed += hash =>
{
    if (engine.ShouldExchangeHash(hash.Frame))
    {
        hashChannel.Send(hash.Frame, hash.Value);
    }
};

var result = engine.VerifyRemoteHash(remoteHash);
switch (result)
{
    case HashVerificationResult.Match:
        break;
    case HashVerificationResult.Mismatch:
        // 记录实体编号、最近命令和本地状态，启动重同步策略。
        break;
    case HashVerificationResult.UnknownFrame:
        // 本地尚未模拟到该帧，或该帧已超出回滚历史。
        break;
}
```

当前使用 64 位 FNV-1a，用途是快速发现分叉，不用于防作弊或密码学完整性校验。

**哈希不一致不会自动修复游戏。** 修复必须选择真相来源，例如请求权威快照、重连或由服务器重建。只在双方已经拥有同一组命令的确认帧上比较哈希，否则预测差异可能只是正常等待远端命令。

需要离线定位第一个分叉帧时，使用 `FrameHashRecorder` 记录普通预测和回滚修订哈希，再运行 `python Tools/LockstepHashCompare/compare.py 端A日志 端B日志`。完整启用方法见 `Docs/Lockstep/HashRecording.md`。

## 6. 配置项说明

默认文件：`Assets/Resources/Lockstep/LockstepConfig.json`。

| 配置 | 含义 | 调整时的代价 |
| --- | --- | --- |
| `SimulationHz` | 每秒模拟帧数 | 越高越精细，CPU 和网络命令量通常也越大 |
| `InputDelayFrames` | 本地输入等待帧数 | 越大越容易等到远端命令，但操作反馈更慢 |
| `MaxRollbackFrames` | 最多允许回滚多少帧 | 越大越能容忍延迟，但快照内存和重放 CPU 增加 |
| `MaxCommandsPerFramePerPlayer` | 每玩家每帧命令上限 | 防止异常包撑爆单帧，需覆盖合法复合操作 |
| `MaxFutureFrameLead` | 接受领先当前帧多少帧的命令 | 限制异常未来包和缓冲内存 |
| `HashIntervalFrames` | 每隔多少帧建议交换一次哈希 | 越低越省流量，但发现分叉更慢 |
| `MaxStepsPerAdvance` | 单次 Unity Update 最多追多少帧 | 防止卡顿后螺旋追帧，多余完整步长会计入丢弃时间 |
| `ProtocolVersion` | 命令和状态协议版本 | 不兼容改动必须提升 |
| `CommandAssemblyNames` | 反射扫描的程序集简单名称 | 默认 `Assembly-CSharp`，拆程序集后需同步配置 |
| `HashRecording` | 离线哈希日志开关、目录、刷盘间隔和初始帧设置 | 默认关闭；刷盘越频繁，崩溃时尾部损失越少但磁盘开销越大 |

配置缺失、为零、范围不合法或程序集名为空会在初始化时直接报错。FNV 常量和初始帧 `-1` 是算法定义，不是游戏超参数。

## 7. 不同游戏类型怎么接

### 格斗、平台对战、派对游戏

最适合完整预测回滚。把跳跃、攻击、格挡、绳索等输入按帧发命令；攻击帧、取消窗口、无敌时间、命中停顿都必须是带标签的整数或定点状态。表现层重点处理回滚后的动画重定位、命中特效去重和镜头平滑。

本项目属于这一类。碰撞对和约束求解必须保持固定顺序，不能依赖哈希集合遍历，也不能让 Unity PhysX 决定结果。

### FPS、竞技场射击

移动和视角使用量化命令，射击带序号；散射使用确定性随机数。本地预测移动可以立即显示，但命中和伤害仍应由共同模拟或权威服务器确认。若需要延迟补偿，可单独维护历史命中盒，不要把 Unity 动画骨骼当成命中真相。

### RTS、MOBA、塔防

命令应是“选择单位并移动到这里”“释放技能”“建造”等高层意图，不要为每个单位各发一条输入。寻路网格、占用列表、目标选择和空间索引遍历必须排序。单位很多时，完整每帧快照会成为主要成本，可在保持当前接口的前提下改为差量快照或分块快照。

### 赛车、体育、载具物理

每帧量化油门、刹车和方向，载具速度、悬挂、轮胎状态、碰撞接触缓存都要进入快照。重点做长时间双端哈希测试，因为微小碰撞顺序差异会逐渐积累成明显分叉。

### 卡牌、回合制、自走棋

命令模型很合适，但通常不需要每帧预测。可以等双方命令齐全后执行，随机种子、洗牌状态、牌库顺序和回合计时仍需打标签。表现层只在确认后播放动画，能显著减少回滚特效问题。

### 大地图、生存、刷怪游戏

静态地图和只读配置不必每帧复制，动态实体、生成队列、随机状态和区块状态必须打标签。建议按区块拆分世界或快照，避免整张地图每帧序列化。

## 8. 确定性与工程检查清单

- 所有客户端系统顺序一致，实体和组件遍历顺序明确。
- 游戏逻辑只用整数和 `Fix64`，不在逻辑中使用 `System.Random`、`DateTime` 或 Unity 时间。
- 命令不保存 `Entity` 对象，只保存稳定编号。
- 不把异步任务完成先后、字典顺序或线程调度当作游戏结果。
- 每帧从 ECS 重新获取组件，或在回滚后刷新缓存。
- 重放时不重复播放音效、粒子和日志计费。
- 相同初始状态和命令流重复运行，逐帧哈希必须一致。
- 在目标平台测试 IL2CPP、反射扫描和定点数；发布裁剪配置不能移除命令类型。
- 网络包还要做身份校验和服务端限流，核心反射注册不是安全边界。

## 9. 运行测试

在项目根目录执行：

```bash
python Tools/LockstepTests/run.py
```

脚本使用 Unity 自带的 .NET 运行时和 Roslyn，不需要下载 NuGet 包。若 Unity 安装在其他位置，先设置 `UNITY_EDITOR` 为 `Unity.exe` 的完整路径。

测试覆盖：配置、反射注册、编解码、迟到命令回滚收敛、命令顺序、重复包、哈希检测、实体创建销毁和引用恢复、历史限制、非法浮点状态、固定步长以及传输回环；同时编译 Unity 桥接层和示例命令。

## 10. 当前边界与后续优化

- 当前是全量每帧快照，优先保证正确和易扩展；大型游戏应根据性能测量改为差量或分块快照。
- 核心提供传输接口，不包含具体 FishNet 消息实现，避免把网络库引入确定性模块。
- 核心发现哈希分叉，但不自动选择权威状态；权威快照重同步是独立网络策略。
- 引擎按单线程确定性模拟设计，外部不要让多个线程同时提交命令和推进帧。
- 快照适配器针对当前 Entitas 1.14.1 的创建编号布局；升级 Entitas 后必须运行实体引用回滚测试。
