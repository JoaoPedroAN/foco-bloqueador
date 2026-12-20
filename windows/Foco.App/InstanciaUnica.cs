using System.Threading;

namespace Foco.App;

/// <summary>Garante uma única janela do Foco por sessão do Windows; ao abrir de novo, acorda a primeira.</summary>
public sealed class InstanciaUnica : IDisposable
{
    private Mutex? _mutex;
    private EventWaitHandle? _evento;
    private ManualResetEvent? _parar;
    private Thread? _thread;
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
                _parar = new ManualResetEvent(false);
                WaitHandle[] esperas = [_evento, _parar];
                _thread = new Thread(() =>
                {
                    while (Volatile.Read(ref _descartado) == 0)
                    {
                        var idx = WaitHandle.WaitAny(esperas);
                        if (idx == 0 && Volatile.Read(ref _descartado) == 0) aoReabrir();
                        else if (idx == 1) break;
                    }
                })
                {
                    IsBackground = true,
                    Name = "FocoInstanciaUnica"
                };
                _thread.Start();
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
        _parar?.Set();
        var thread = _thread;
        _thread = null;
        var encerrou = thread is null || thread == Thread.CurrentThread || thread.Join(TimeSpan.FromSeconds(1));
        if (encerrou)
        {
            _evento?.Dispose();
            _evento = null;
            _parar?.Dispose();
            _parar = null;
        }
        if (EhPrimeira && _mutex is not null)
        {
            try { _mutex.ReleaseMutex(); }
            catch (ApplicationException) { /* Dispose chamado em outra thread que não a dona do mutex */ }
        }
        _mutex?.Dispose();
        _mutex = null;
    }
}
