using Microsoft.Extensions.Hosting;

namespace Foco.Servico;

/// <summary>Laço principal do serviço: confere hosts/sessão a cada 5 s, processos a cada 1 s e atende o named pipe.</summary>
public sealed class Trabalhador : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan IntervaloProcessos = TimeSpan.FromSeconds(1);
    private readonly MotorServico _motor;
    private readonly ServidorPipe _pipe;
    private readonly LogArquivo _log;

    public Trabalhador(MotorServico motor, ServidorPipe pipe, LogArquivo log) => (_motor, _pipe, _log) = (motor, pipe, log);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _log.Escrever("serviço iniciado.");
        // Recuperar a hora da rede e aplicar o estado antes de aceitar edições.
        try { _motor.Tick(); }
        catch (Exception e) { _log.Escrever("erro no primeiro ciclo: " + e); }
        var servidor = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await _pipe.ExecutarAsync(ct); }
                catch (OperationCanceledException) { break; }
                catch (Exception e) { _log.Escrever("cano caiu: " + e.Message); await Task.Delay(1000, CancellationToken.None); }
            }
        }, CancellationToken.None);

        // Laço independente para monitoramento de processos (<= 3 s) e avanço das cotas (1 s): não trava em chamadas HTTP do Tick().
        var monitor = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { _motor.AvancarCotas(); }
                catch (Exception e) { _log.Escrever("erro ao avançar cotas: " + e.Message); }
                try { _motor.MonitorarProcessos(); }
                catch (Exception e) { _log.Escrever("erro ao monitorar processos: " + e.Message); }
                try { await Task.Delay(IntervaloProcessos, ct); } catch (OperationCanceledException) { break; }
            }
        }, CancellationToken.None);

        while (!ct.IsCancellationRequested)
        {
            try { _motor.Tick(); }
            catch (Exception e) { _log.Escrever("erro no ciclo: " + e); } // um erro nunca derruba o serviço nem solta o bloqueio
            try { await Task.Delay(Intervalo, ct); } catch (OperationCanceledException) { break; }
        }
        // PARAR O SERVIÇO NÃO REMOVE O BLOQUEIO: a sessão continua gravada e o próximo início reaplica.
        try { _motor.GravarCotasAoParar(); } catch (Exception) { }
        _log.Escrever("serviço parando (o bloqueio do hosts fica; a sessão continua gravada).");
        try { await Task.WhenAll(servidor, monitor).WaitAsync(TimeSpan.FromSeconds(2)); } catch (Exception) { }
    }
}
