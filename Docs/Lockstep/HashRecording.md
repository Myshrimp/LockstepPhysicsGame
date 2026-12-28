# 帧哈希记录与离线比对

## 1. 这个功能解决什么问题

多端出现不同步时，不必先猜原因。让每端各保存一份 `.hash.jsonl` 日志，离线工具会回答：

- 两端最终状态是否一致。
- **第一个不一致的帧号**以及每端哈希值。
- 某一端是否缺少该帧。
- 两端协议版本和模拟配置是否一致。

第一个分叉帧是定位线索。真正原因发生在该帧或更早，例如漏掉命令、系统顺序不同、未打标签的状态或浮点计算。

## 2. 开启记录

默认配置文件：`Assets/Resources/Lockstep/LockstepConfig.json`。

```json
"HashRecording": {
  "Enabled": true,
  "OutputDirectory": "HashLogs",
  "FlushIntervalFrames": 50,
  "IncludeInitialFrame": true
}
```

| 配置 | 含义 |
| --- | --- |
| `Enabled` | Unity 工厂是否创建记录器，默认 `false` |
| `OutputDirectory` | 相对目录基于 `Application.persistentDataPath`；也接受绝对目录 |
| `FlushIntervalFrames` | 每多少条帧记录强制写盘一次；调试崩溃问题时设为 `1` |
| `IncludeInitialFrame` | 是否记录创建记录器时所在帧，便于检查初始状态 |

`FlushIntervalFrames` 越小，崩溃时丢失的尾部日志越少，但磁盘写入更频繁。

## 3. Unity 接入

创建引擎后，为每端提供不同的 `endpoint`，为每次运行提供唯一的 `runId`：

```csharp
using System;
using System.Globalization;
using ECSLock.Integration;

var runId = DateTime.UtcNow.ToString(
    "yyyyMMdd-HHmmss-fff",
    CultureInfo.InvariantCulture);

var recorder = UnityFrameHashRecorderFactory.Create(
    engine,
    endpoint: "client-a",
    runId: runId);
```

- 第二端可使用 `client-b`、`server` 等不同端名。
- 文件名为 `端名_运行ID.hash.jsonl`。
- 记录器使用 `FileMode.CreateNew`，不会静默覆盖旧日志；每次运行请使用新的 `runId`。
- `Enabled` 为 `false` 时工厂返回 `null`，不创建文件。
- 退出游戏或测试结束时调用 `recorder?.Dispose()`，确保尾部日志写盘并释放文件。

也可以不经过 Unity 工厂，直接创建 `FrameHashRecorder` 并传入完整输出路径。直接创建可用于服务器或纯 C# 测试，`Enabled` 只控制 Unity 工厂。

记录器监听 `FrameExecuted`，所以普通预测帧和回滚重算帧都会写入。它只读哈希，不修改模拟状态。

## 4. 离线比对

把多端日志复制到同一台机器，在项目根目录执行：

```bash
python Tools/LockstepHashCompare/compare.py client-a_run.hash.jsonl client-b_run.hash.jsonl
```

保存完整 JSON 报告：

```bash
python Tools/LockstepHashCompare/compare.py client-a_run.hash.jsonl client-b_run.hash.jsonl --output comparison.json
```

支持两份或更多日志，但每份日志的 `Endpoint` 必须不同。

一致时示例：

```text
MATCH: 2 endpoints, 501 frames
Endpoints: client-a, client-b
```

不一致时示例：

```text
MISMATCH: 2 endpoints, 501 frames
First divergent frame: 127
  client-a: 9f0d...
  client-b: 711a...
```

退出码：

| 退出码 | 含义 |
| --- | --- |
| `0` | 配置兼容，所有共有及应有帧的最终哈希一致 |
| `1` | 配置不一致、哈希不一致或帧缺失 |
| `2` | 参数、文件读取或日志格式错误 |

JSON 报告包含所有帧的逐端哈希，不只包含第一个错误，方便后续画图或做二次分析。

## 5. 为什么同一帧会出现多条记录

预测帧可能先写一次，迟到命令触发回滚后再写一次：

```text
ExecutionIndex=10  Frame=80  IsReplay=false  Hash=旧预测值
ExecutionIndex=25  Frame=80  IsReplay=true   Hash=回滚修订值
```

字段含义：

- `ExecutionIndex`：本份日志内严格递增的执行序号。
- `Frame`：模拟帧号。
- `IsReplay`：是否为回滚重放。
- `RollbackIndex`：发生记录前已完成的回滚次数。
- `Hash`：该次执行结束后的 64 位帧哈希，十六进制文本。

离线工具默认取**每帧最后出现的记录**作为最终状态。因此，一端经历“预测→回滚”，另一端提前收到正确命令，只要最终模拟一致，比对结果仍然是 `MATCH`。

若要人工分析预测错误本身，可以直接查看原始 JSON Lines 中同一帧的多条记录。

## 6. 文件头与兼容检查

第一条记录是文件头，保存：

- 日志格式版本。
- `Endpoint` 和 `RunId`。
- UTC 创建时间。
- 完整帧同步配置。

比对时忽略端名、运行 ID、创建时间和 `HashRecording` 自身；其他帧同步配置不同会作为元数据问题报告。物理参数、资源版本和游戏代码版本不在当前核心配置中，实际项目应在启动流程中一并固定或扩展文件头。

## 7. 排查建议

1. 先确认日志来自相同初始场景、相同命令流和兼容版本。
2. 查看第一个分叉帧之前最近的命令，检查是否漏发、重复或目标帧不同。
3. 检查该帧执行的系统是否使用 Unity 时间、随机数、字典顺序或未排序碰撞遍历。
4. 检查新增状态是否打了 `[DeterministicState]`。
5. 若所有最终帧一致但仍想分析回滚次数，比较原始记录中的 `IsReplay` 和 `RollbackIndex`。

## 8. 自动验证

```bash
python Tools/LockstepTests/run.py
```

测试会生成真实预测端和参考端日志，验证回滚后最终状态一致，并自动调用独立 Python 比对工具。测试日志与报告位于 `Temp/LockstepCoreTests/HashLogs`。
