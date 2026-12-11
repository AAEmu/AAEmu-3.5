#nullable enable

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Эксклюзивная область сохранения. <see cref="TryEnter"/> не бросает исключение,
/// если сохранение уже идёт в этом потоке: вызывающий просто пропускает запрос.
/// </summary>
internal sealed class PersistenceSaveScope : IDisposable
{
    private readonly bool _ownsGate;
    private bool _disposed;

    private PersistenceSaveScope(bool ownsGate) => _ownsGate = ownsGate;

    public bool OwnsGate => _ownsGate;

    public static PersistenceSaveScope Enter()
    {
        if (PersistenceGate.IsOperationHeld)
            throw new InvalidOperationException("A persistence save cannot start inside a live operation.");
        if (PersistenceGate.IsSaveHeld)
            return new PersistenceSaveScope(false);

        PersistenceGate.EnterSave();
        return new PersistenceSaveScope(true);
    }

    /// <summary>Возвращает null, если в этом потоке идёт money-операция.</summary>
    public static PersistenceSaveScope? TryEnter()
    {
        if (PersistenceGate.IsOperationHeld)
            return null;
        return Enter();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_ownsGate)
            PersistenceGate.ExitSave();
    }
}
