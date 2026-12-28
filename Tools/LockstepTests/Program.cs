using System;
using System.Collections.Generic;
using System.IO;
using ECSLock.Lockstep;
using ECSLock.Physics;
using Entitas;
using FixMath.NET;

internal static class Program
{
    private const int ShapeIndex = 0;
    private const int PositionIndex = 1;
    private const int RopeIndex = 6;
    private const int CounterIndex = 7;
    private const int PresentationIndex = 8;
    private const int FloatStateIndex = 9;
    private const int ComponentCount = 10;

    private static int _passed;

    private static int Main()
    {
        var tests = new Action[]
        {
            ConfigurationLoadsAndValidates,
            LocalCommandsHonorConfiguredDelay,
            ReflectionRegistrationAndCodecRoundTrip,
            LateCommandRollsBackAndConverges,
            CommandsHaveDeterministicOrder,
            DuplicatePacketsAreIdempotent,
            HashDetectionAndUntaggedState,
            EntityReferencesAndCreationIndicesSurviveRollback,
            HistoryLimitAndCommandLimitAreEnforced,
            InvalidDeterministicFloatIsRejected,
            FixedStepAccumulatorHonorsConfiguration,
            TransportReceivesWithoutEcho,
            FrameHashRecordingSupportsOfflineComparison
        };

        try
        {
            foreach (var test in tests)
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + test.Method.Name);
            }

            Console.WriteLine("All " + _passed + " lockstep core tests passed.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static void ConfigurationLoadsAndValidates()
    {
        var configuration = Configuration();
        Equal(50, configuration.SimulationHz);
        Equal(Fix64.One / (Fix64)50, configuration.DeltaTime);
        Throws<InvalidDataException>(() => LockstepConfiguration.Parse("{\"SimulationHz\":50}"));
        Throws<InvalidDataException>(() => LockstepConfiguration.Parse("{ \"SimulationHz\": 0 }"));
    }

    private static void LocalCommandsHonorConfiguredDelay()
    {
        var configuration = Configuration();
        configuration.InputDelayFrames = 3;
        var engine = CreateCounterEngine(out _, out var counter, configuration: configuration);
        var dispatcher = new DelayedLocalCommandDispatcher(engine, 0);
        var clock = new FixedStepAccumulator(configuration);
        var submissions = 0;
        Equal(3, dispatcher.DelayFrames);
        Equal(3L, dispatcher.NextTargetFrame);

        for (var frame = 0; frame < 3; frame++)
        {
            clock.Advance(engine.DeltaTime, engine, () =>
            {
                Equal(3L + submissions, dispatcher.Submit(new AddCommand { EntityId = 0, Amount = 10 }));
                submissions++;
            });
        }

        Equal(3, submissions);
        Equal(2L, engine.CurrentFrame);
        // The counter simulation adds one per frame; no command has executed yet.
        Equal(3, counter.Value);
        clock.Advance(engine.DeltaTime, engine);
        Equal(3L, engine.CurrentFrame);
        Equal(14, counter.Value);
        Equal(7L, dispatcher.NextTargetFrame);
    }

    private static void ReflectionRegistrationAndCodecRoundTrip()
    {
        var registry = new LockstepCommandRegistry();
        registry.AutoRegister(
            new[] { typeof(Program).Assembly },
            type => !type.Name.StartsWith("DuplicateName", StringComparison.Ordinal));
        Equal(3, registry.CommandNames.Count);
        var codec = new LockstepCommandCodec(registry);
        var command = new VectorCommand
        {
            Value = (Fix64)1.25m,
            Vector = new FixedVector3((Fix64)2, (Fix64)3, (Fix64)4),
            Note = "hello",
            Samples = new[] { 3, 5, 8 }
        };
        var envelope = codec.CreateEnvelope(2, 9, 12, command);
        var decoded = (VectorCommand)codec.Deserialize(envelope.ToPacket(1), 1).Command;
        Equal(command.Value.RawValue, decoded.Value.RawValue);
        Equal(command.Vector, decoded.Vector);
        Equal(command.Note, decoded.Note);
        SequenceEqual(command.Samples, decoded.Samples);
        Throws<InvalidOperationException>(() => codec.Deserialize(envelope.ToPacket(2), 1));

        var duplicates = new LockstepCommandRegistry();
        duplicates.Register<DuplicateNameA>();
        Throws<InvalidOperationException>(() => duplicates.Register<DuplicateNameB>());
    }

    private static void LateCommandRollsBackAndConverges()
    {
        var predicted = CreateCounterEngine(out var predictedWorld, out _);
        var reference = CreateCounterEngine(out _, out var referenceCounter);
        for (var i = 0; i < 5; i++)
        {
            predicted.AdvanceOneFrame();
        }

        reference.SubmitLocalCommand(0, 1, 1, new AddCommand { EntityId = 0, Amount = 10 });
        for (var i = 0; i < 5; i++)
        {
            reference.AdvanceOneFrame();
        }

        var replayedFrames = 0;
        predicted.FrameExecuted += args =>
        {
            if (args.IsReplay)
            {
                replayedFrames++;
            }
        };
        Assert(predicted.SubmitLocalCommand(0, 1, 1, new AddCommand { EntityId = 0, Amount = 10 }));
        Equal(
            referenceCounter.Value,
            predictedWorld.FindEntity(0).GetLockstepComponent<TestCounter>().Value);
        Equal(1, predicted.TotalRollbacks);
        Equal(4L, predicted.LastRollbackFrameCount);
        Equal(4, replayedFrames);
        Equal(4L, predicted.CurrentFrame);
        Equal(HashAt(reference, 4), HashAt(predicted, 4));
        Assert(predictedWorld.FindEntity(0) != null);
    }

    private static void CommandsHaveDeterministicOrder()
    {
        var engine = CreateCounterEngine(out _, out var counter);
        engine.SubmitLocalCommand(0, 2, 0, new AddCommand { EntityId = 0, Amount = 5 });
        engine.SubmitLocalCommand(0, 1, 0, new ScaleCommand { EntityId = 0, Factor = 2 });
        engine.AdvanceOneFrame();
        Equal(6, counter.Value);
    }

    private static void DuplicatePacketsAreIdempotent()
    {
        var engine = CreateCounterEngine(out _, out _);
        engine.AdvanceOneFrame();
        Assert(engine.SubmitLocalCommand(0, 7, 0, new AddCommand { EntityId = 0, Amount = 3 }));
        var rollbacks = engine.TotalRollbacks;
        Assert(!engine.SubmitLocalCommand(0, 7, 0, new AddCommand { EntityId = 0, Amount = 3 }));
        Equal(rollbacks, engine.TotalRollbacks);
        Throws<InvalidOperationException>(() => engine.SubmitLocalCommand(
            0, 7, 0, new AddCommand { EntityId = 0, Amount = 4 }));
    }

    private static void HashDetectionAndUntaggedState()
    {
        var first = CreateCounterEngine(out _, out _);
        var second = CreateCounterEngine(out var secondWorld, out _);
        var presentation = new PresentationComponent { Value = 1.25f };
        secondWorld.FindEntity(0).AddComponent(PresentationIndex, presentation);
        first.AdvanceOneFrame();
        second.AdvanceOneFrame();
        Equal(HashAt(first, 0), HashAt(second, 0));

        var mismatchObserved = false;
        first.DesyncDetected += args =>
        {
            mismatchObserved = true;
            Equal(args.Local.Frame, args.Remote.Frame);
        };
        var remote = HashAt(first, 0);
        Equal(HashVerificationResult.Mismatch, first.VerifyRemoteHash(new FrameHash(0, remote.Value ^ 1UL)));
        Assert(mismatchObserved);
        Equal(HashVerificationResult.Match, first.VerifyRemoteHash(remote));
        Equal(HashVerificationResult.UnknownFrame, first.VerifyRemoteHash(new FrameHash(999, 0)));
        Assert(first.ShouldExchangeHash(0));
        Assert(!first.ShouldExchangeHash(1));
        for (var frame = 0; frame <= first.CurrentFrame; frame++)
        {
            Assert(first.TryGetFrameHash(frame, out _));
        }
    }

    private static void EntityReferencesAndCreationIndicesSurviveRollback()
    {
        var world = new Context<Entity>(ComponentCount, () => new Entity());
        var owner = world.CreateEntity();
        var target = world.CreateEntity();
        var counter = new TestCounter();
        owner.AddComponent(CounterIndex, counter);
        owner.AddComponent(RopeIndex, new RopeComponent { Target = target, IsConnected = true });
        target.AddComponent(PositionIndex, new PositionComponent());
        target.AddComponent(ShapeIndex, new ShapeComponent
        {
            Shapes = new List<FixedShape> { FixedShape.Box(FixedVector3.Zero, FixedVector3.One) }
        });

        var registry = Registry();
        var simulation = new DelegateLockstepSimulation(world, frame =>
        {
            var currentCounter = owner.GetLockstepComponent<TestCounter>();
            currentCounter.Value++;
            if (frame.Frame == 0)
            {
                var temporary = world.CreateEntity();
                temporary.AddComponent(CounterIndex, new TestCounter { Value = 100 });
            }

            var currentTarget = world.FindEntity(1);
            var shape = currentTarget?.GetLockstepComponent<ShapeComponent>();
            if (shape != null)
            {
                shape.Shapes[0].Center += FixedVector3.One;
            }

            if (frame.Frame == 1 && currentCounter.Value == 2 && currentTarget != null)
            {
                currentTarget.Destroy();
                owner.GetLockstepComponent<RopeComponent>().Target = null;
            }
        });
        var engine = new LockstepEngine(Configuration(), simulation, registry);
        engine.AdvanceOneFrame();
        engine.AdvanceOneFrame();
        Assert(!target.isEnabled);

        engine.SubmitLocalCommand(0, 1, 0, new AddCommand { EntityId = 0, Amount = 1 });
        var restoredTarget = world.FindEntity(1);
        Assert(restoredTarget != null && restoredTarget.isEnabled);
        var rope = owner.GetLockstepComponent<RopeComponent>();
        Assert(ReferenceEquals(restoredTarget, rope.Target));
        Equal(1, restoredTarget.creationIndex);
        Equal(2, world.FindEntity(2).creationIndex);
        Equal(3, world.count);
        Equal(FixedVector3.One * (Fix64)2, restoredTarget.GetLockstepComponent<ShapeComponent>().Shapes[0].Center);
        var subsequent = world.CreateEntity();
        Equal(3, subsequent.creationIndex);
    }

    private static void HistoryLimitAndCommandLimitAreEnforced()
    {
        var configuration = Configuration(maxRollbackFrames: 2, maxCommands: 1);
        var world = new Context<Entity>(ComponentCount, () => new Entity());
        var counter = new TestCounter();
        world.CreateEntity().AddComponent(CounterIndex, counter);
        var simulation = new DelegateLockstepSimulation(world, _ => counter.Value++);
        var engine = new LockstepEngine(configuration, simulation, Registry());
        for (var i = 0; i < 5; i++)
        {
            engine.AdvanceOneFrame();
        }

        Throws<InvalidOperationException>(() => engine.SubmitLocalCommand(
            0, 1, 0, new AddCommand { EntityId = 0, Amount = 1 }));
        Throws<InvalidOperationException>(() => engine.SubmitLocalCommand(
            0, 1, 1000, new AddCommand { EntityId = 0, Amount = 1 }));

        engine.SubmitLocalCommand(0, 1, 4, new AddCommand { EntityId = 0, Amount = 1 });
        Throws<InvalidOperationException>(() => engine.SubmitLocalCommand(
            0, 2, 4, new AddCommand { EntityId = 0, Amount = 1 }));
    }

    private static void InvalidDeterministicFloatIsRejected()
    {
        var world = new Context<Entity>(ComponentCount, () => new Entity());
        world.CreateEntity().AddComponent(FloatStateIndex, new FloatState());
        var simulation = new DelegateLockstepSimulation(world, _ => { });
        Throws<NotSupportedException>(() => new LockstepEngine(Configuration(), simulation, Registry()));
    }

    private static void FixedStepAccumulatorHonorsConfiguration()
    {
        var configuration = Configuration();
        configuration.MaxStepsPerAdvance = 2;
        var engine = CreateCounterEngine(out _, out _);
        var accumulator = new FixedStepAccumulator(configuration);
        var steps = accumulator.Advance(engine.DeltaTime * (Fix64)3.5m, engine);
        Equal(2, steps);
        Assert(accumulator.DroppedTime >= engine.DeltaTime);
        Assert(accumulator.AccumulatedTime < engine.DeltaTime);
    }

    private static void TransportReceivesWithoutEcho()
    {
        var transport = new FakeTransport();
        var engine = CreateCounterEngine(out _, out var counter, transport);
        engine.SubmitLocalCommand(0, 1, 0, new AddCommand { EntityId = 0, Amount = 2 });
        Equal(1, transport.Sent.Count);
        transport.Receive(transport.Sent[0]);
        Equal(1, transport.Sent.Count);
        engine.AdvanceOneFrame();
        Equal(3, counter.Value);
    }

    private static void FrameHashRecordingSupportsOfflineComparison()
    {
        var directory = Path.Combine("Temp", "LockstepCoreTests", "HashLogs");
        Directory.CreateDirectory(directory);
        var predictedPath = Path.Combine(directory, "predicted_test.hash.jsonl");
        var referencePath = Path.Combine(directory, "reference_test.hash.jsonl");
        File.Delete(predictedPath);
        File.Delete(referencePath);

        var predicted = CreateCounterEngine(out _, out _);
        var reference = CreateCounterEngine(out _, out _);
        var predictedRecorder = new FrameHashRecorder(
            predicted, "predicted", "test", predictedPath, predicted.Configuration.HashRecording);
        var referenceRecorder = new FrameHashRecorder(
            reference, "reference", "test", referencePath, reference.Configuration.HashRecording);

        reference.SubmitLocalCommand(0, 1, 1, new AddCommand { EntityId = 0, Amount = 10 });
        for (var i = 0; i < 5; i++)
        {
            reference.AdvanceOneFrame();
            predicted.AdvanceOneFrame();
        }

        predicted.SubmitLocalCommand(0, 1, 1, new AddCommand { EntityId = 0, Amount = 10 });
        predictedRecorder.Dispose();
        referenceRecorder.Dispose();

        var predictedLog = FrameHashLogReader.Read(predictedPath);
        var referenceLog = FrameHashLogReader.Read(referencePath);
        var comparison = FrameHashComparer.Compare(predictedLog, referenceLog);
        Assert(comparison.AreEqual);
        Assert(predictedLog.Frames.Count > referenceLog.Frames.Count);
        Equal(-1L, comparison.Frames[0].Frame);

        FrameHashLogFrame corrupted = null;
        foreach (var frame in referenceLog.Frames)
        {
            if (frame.Frame == 1)
            {
                corrupted = frame;
            }
        }

        Assert(corrupted != null);
        corrupted.Hash = corrupted.Hash == "0000000000000000"
            ? "0000000000000001"
            : "0000000000000000";
        comparison = FrameHashComparer.Compare(predictedLog, referenceLog);
        Assert(!comparison.AreEqual);
        Equal(1L, comparison.FirstDivergence.Frame);

        predictedLog.Header.Configuration.SimulationHz++;
        comparison = FrameHashComparer.Compare(predictedLog, referenceLog);
        Assert(comparison.MetadataIssues.Count > 0);
    }

    private static LockstepEngine CreateCounterEngine(
        out Context<Entity> world,
        out TestCounter counter,
        ILockstepCommandTransport transport = null,
        LockstepConfiguration configuration = null)
    {
        world = new Context<Entity>(ComponentCount, () => new Entity());
        counter = new TestCounter();
        world.CreateEntity().AddComponent(CounterIndex, counter);
        var simulationWorld = world;
        var simulation = new DelegateLockstepSimulation(
            simulationWorld,
            _ => simulationWorld.FindEntity(0).GetLockstepComponent<TestCounter>().Value++);
        return new LockstepEngine(configuration ?? Configuration(), simulation, Registry(), transport);
    }

    private static LockstepCommandRegistry Registry()
    {
        var registry = new LockstepCommandRegistry();
        registry.Register<AddCommand>();
        registry.Register<ScaleCommand>();
        return registry;
    }

    private static LockstepConfiguration Configuration(
        int maxRollbackFrames = 120,
        int maxCommands = 16)
    {
        var configuration = LockstepConfiguration.Parse(@"{
  ""SimulationHz"": 50,
  ""InputDelayFrames"": 2,
  ""MaxRollbackFrames"": 120,
  ""MaxCommandsPerFramePerPlayer"": 16,
  ""MaxFutureFrameLead"": 300,
  ""HashIntervalFrames"": 5,
  ""MaxStepsPerAdvance"": 8,
  ""ProtocolVersion"": 1,
  ""CommandAssemblyNames"": [""LockstepTests""],
  ""HashRecording"": {
    ""Enabled"": false,
    ""OutputDirectory"": ""HashLogs"",
    ""FlushIntervalFrames"": 1,
    ""IncludeInitialFrame"": true
  }
}");
        configuration.MaxRollbackFrames = maxRollbackFrames;
        configuration.MaxCommandsPerFramePerPlayer = maxCommands;
        return configuration;
    }

    private static FrameHash HashAt(LockstepEngine engine, long frame)
    {
        Assert(engine.TryGetFrameHash(frame, out var hash));
        return hash;
    }

    private static void Assert(bool condition)
    {
        if (!condition)
        {
            throw new Exception("Assertion failed.");
        }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception("Expected " + expected + ", actual " + actual + ".");
        }
    }

    private static void SequenceEqual<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual)
    {
        Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Equal(expected[i], actual[i]);
        }
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }

        throw new Exception("Expected exception " + typeof(T).Name + ".");
    }

    [DeterministicState]
    private sealed class TestCounter : IComponent
    {
        public int Value;
    }

    private sealed class PresentationComponent : IComponent
    {
        public float Value;
    }

    [DeterministicState]
    private sealed class FloatState : IComponent
    {
        public float Value = 1f;
    }

    [LockstepCommand("tests.add")]
    public sealed class AddCommand : ILockstepCommand
    {
        public int EntityId;
        public int Amount;

        public void Execute(LockstepCommandContext context)
        {
            context.FindEntity(EntityId).GetLockstepComponent<TestCounter>().Value += Amount;
        }
    }

    [LockstepCommand("tests.scale")]
    public sealed class ScaleCommand : ILockstepCommand
    {
        public int EntityId;
        public int Factor;

        public void Execute(LockstepCommandContext context)
        {
            context.FindEntity(EntityId).GetLockstepComponent<TestCounter>().Value *= Factor;
        }
    }

    [LockstepCommand("tests.vector")]
    public sealed class VectorCommand : ILockstepCommand
    {
        public Fix64 Value;
        public FixedVector3 Vector;
        public string Note;
        public int[] Samples;

        public void Execute(LockstepCommandContext context)
        {
        }
    }

    [LockstepCommand("tests.duplicate")]
    public sealed class DuplicateNameA : ILockstepCommand
    {
        public void Execute(LockstepCommandContext context)
        {
        }
    }

    [LockstepCommand("tests.duplicate")]
    public sealed class DuplicateNameB : ILockstepCommand
    {
        public void Execute(LockstepCommandContext context)
        {
        }
    }

    private sealed class FakeTransport : ILockstepCommandTransport
    {
        public List<LockstepCommandPacket> Sent { get; } = new List<LockstepCommandPacket>();
        public event Action<LockstepCommandPacket> Received;

        public void Send(LockstepCommandPacket packet)
        {
            Sent.Add(packet);
        }

        public void Receive(LockstepCommandPacket packet)
        {
            Received?.Invoke(packet);
        }

        public void Dispose()
        {
        }
    }
}
