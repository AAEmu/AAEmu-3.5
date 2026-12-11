#nullable enable

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Не даёт глобальному сохранению снять снимок мира посреди money-операции.
/// Операция держит блокировку чтения на всё время изменений, сохранение — блокировку записи.
/// </summary>
public static class PersistenceGate
{
    private static readonly ReaderWriterLockSlim Gate = new(LockRecursionPolicy.NoRecursion);

    /// <summary>Начало money-операции в текущем потоке; блокируется, пока идёт сохранение.</summary>
    public static void EnterOperation() => Gate.EnterReadLock();

    /// <summary>
    /// Входит в операцию, только если текущий поток ещё не держит её. Возвращает true,
    /// если именно этот вызов взял блокировку — только он должен её освободить.
    /// </summary>
    public static bool TryEnterOperation()
    {
        if (Gate.IsReadLockHeld || Gate.IsWriteLockHeld)
            return false;

        Gate.EnterReadLock();
        return true;
    }

    public static void ExitOperation() => Gate.ExitReadLock();

    /// <summary>Начало снимка; ждёт завершения всех операций.</summary>
    public static void EnterSave() => Gate.EnterWriteLock();

    public static void ExitSave() => Gate.ExitWriteLock();

    public static bool IsOperationHeld => Gate.IsReadLockHeld;

    public static bool IsSaveHeld => Gate.IsWriteLockHeld;
}
