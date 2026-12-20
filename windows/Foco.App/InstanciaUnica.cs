using System.Threading;

namespace Foco.App;

/// <summary>Garante uma única janela do Foco por sessão do Windows; ao abrir de novo, acorda a primeira.</summary>
public sealed class InstanciaUnica : IDisposable
{
    private Mutex? _mutex;
    private EventWaitHandle? _evento;
    private RegisteredWaitHandle? _espera;
    private int _descartado;

    public bool EhPrimeira { get; }

    public InstanciaUnica(string nome, Action aoReabrir)
    {
        var nomeMutex = "Local\\FocoApp-" + nome;
        var nomeEvento = "Local\\FocoApp-Ativar-" + nome;

        bool primeira;
        try
        {
            _mutex = new Mutex(true, nomeMutex, out primeira);
        }
        catch (AbandonedMutexException ex)
        {
            _mutex = ex.Mutex;
            primeira = _mutex is not null;
        }

        if (primeira)
        {
            EhPrimeira = true;
            try
            {
                _evento = new EventWaitHandle(false, EventResetMode.AutoReset, nomeEvento);
                _espera = ThreadPool.RegisterWaitForSingleObject(
                    _evento,
                    (_, _) => { if (Volatile.Read(ref _descartado) == 0) aoReabrir(); },
                    null,
                    -1,
                    false);
            }
            catch
            {
                Dispose();
                throw;
            }
            return;
        }

        EhPrimeira = false;
        _mutex?.Dispose();
        _mutex = null;
        try
        {
            if (EventWaitHandle.TryOpenExisting(nomeEvento, out var ev))
            {
                using (ev) ev.Set();
            }
        }
        catch (WaitHandleCannotBeOpenedException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _descartado, 1) != 0) return;
        _espera?.Unregister(null);
        _espera = null;
        _evento?.Dispose();
        _evento = null;
        if (EhPrimeira && _mutex is not null)
        {
            try { _mutex.ReleaseMutex(); }
            catch (ApplicationException) { /* Dispose chamado em outra thread que não a dona do mutex */ }
        }
        _mutex?.Dispose();
        _mutex = null;
    }
}
