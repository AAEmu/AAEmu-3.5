#nullable enable

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Область money-операции. Вложенные вызовы не берут блокировку повторно:
/// ReaderWriterLockSlim создан без рекурсии.
/// </summary>
internal sealed class PersistenceOperationScope : IDisposable
{
    private readonly bool _ownsGate;
    private bool _disposed;

    private PersistenceOperationScope(bool ownsGate) => _ownsGate = ownsGate;

    public bool OwnsGate => _ownsGate;

    public static PersistenceOperationScope Enter()
    {
        var ownsGate = PersistenceGate.TryEnterOperation();
        return new PersistenceOperationScope(ownsGate);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_ownsGate)
            PersistenceGate.ExitOperation();
    }
}
