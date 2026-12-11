#nullable enable

using AAEmu.Game.Core.Managers;

namespace AAEmu.UnitTests.Game.Core.Managers;

[NotInParallel]
public class PersistenceGateTests
{
    [Test]
    public async Task NestedOperation_DoesNotTakeTheLockTwice()
    {
        var outer = PersistenceOperationScope.Enter();
        var inner = PersistenceOperationScope.Enter();

        await Assert.That(inner.OwnsGate).IsFalse();
        await Assert.That(PersistenceGate.IsOperationHeld).IsTrue();

        inner.Dispose();
        await Assert.That(PersistenceGate.IsOperationHeld).IsTrue();
        outer.Dispose();
        await Assert.That(PersistenceGate.IsOperationHeld).IsFalse();
    }

    [Test]
    public async Task SaveWaitsUntilTheOperationFinishes()
    {
        var operation = PersistenceOperationScope.Enter();
        using var entered = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            PersistenceGate.EnterSave();
            entered.Set();
            PersistenceGate.ExitSave();
        }) { IsBackground = true };

        try
        {
            thread.Start();
            await Assert.That(entered.Wait(150)).IsFalse();

            operation.Dispose();
            await Assert.That(entered.Wait(5000)).IsTrue();
            thread.Join(5000);
        }
        finally
        {
            operation.Dispose();
        }
    }

    [Test]
    public async Task OperationWaitsUntilTheSaveFinishes()
    {
        PersistenceGate.EnterSave();
        using var entered = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            PersistenceGate.EnterOperation();
            entered.Set();
            PersistenceGate.ExitOperation();
        }) { IsBackground = true };

        try
        {
            thread.Start();
            await Assert.That(entered.Wait(150)).IsFalse();

            PersistenceGate.ExitSave();
            await Assert.That(entered.Wait(5000)).IsTrue();
            thread.Join(5000);
        }
        finally
        {
            if (PersistenceGate.IsSaveHeld)
                PersistenceGate.ExitSave();
        }
    }

    [Test]
    public async Task SaveScope_RefusesToStartInsideAnOperation()
    {
        using var operation = PersistenceOperationScope.Enter();

        using var scope = PersistenceSaveScope.TryEnter();

        await Assert.That(scope).IsNull();
    }

    [Test]
    public async Task NestedSaveScope_DoesNotReleaseTheOuterSave()
    {
        using var outer = PersistenceSaveScope.Enter();
        using var nested = PersistenceSaveScope.TryEnter();

        await Assert.That(nested).IsNotNull();
        await Assert.That(nested!.OwnsGate).IsFalse();
        nested.Dispose();
        await Assert.That(PersistenceGate.IsSaveHeld).IsTrue();
    }
}
