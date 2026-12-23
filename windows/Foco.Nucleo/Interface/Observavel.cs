using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Foco.Nucleo;

/// <summary>Base dos ViewModels: avisa a tela quando uma propriedade muda.</summary>
public abstract class Observavel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Notificar([CallerMemberName] string? nome = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nome));

    protected bool Definir<T>(ref T campo, T valor, [CallerMemberName] string? nome = null)
    {
        if (EqualityComparer<T>.Default.Equals(campo, valor)) return false;
        campo = valor;
        Notificar(nome);
        return true;
    }
}

/// <summary>Formatação de durações e horas em português, usada pelas telas.</summary>
public static class Textos
{
    public static string Duracao(TimeSpan d)
    {
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} min";
        var h = (int)d.TotalHours; var m = d.Minutes;
        return m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    public static string Contagem(TimeSpan d)
    {
        if (d < TimeSpan.Zero) d = TimeSpan.Zero;
        return $"{(int)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}";
    }

    public static string Hora(DateTimeOffset momento, TimeZoneInfo fuso) => TimeZoneInfo.ConvertTime(momento, fuso).ToString("HH:mm");

    public static string MensagemDoServico(string? codigo) => codigo switch
    {
        "recuperacao_pendente" => "Aguarde a confirmação da recuperação antes de iniciar uma sessão.",
        "ja_ativa" => "Já existe uma sessão em andamento.",
        "muito_curta" => "A sessão é curta demais para o limite deste aparelho.",
        "muito_longa" => "A sessão é longa demais para o limite deste aparelho.",
        "duracao_invalida" => "Duração inválida.",
        "item_invalido" => "Endereço inválido.",
        "pornografia_proibida" => "Cota diária não é permitida para sites, apps ou filtros relacionados a pornografia.",
        "bloqueio_ativo" => "Cotas só podem ser criadas ou aumentadas fora do bloqueio.",
        "fora_do_bloqueio" => "A cota só pode ser usada durante um bloqueio ativo.",
        "sessao_corrompida" => "Não é possível usar cotas durante a recuperação de sessão.",
        "cota_esgotada" => "Cota diária esgotada. O saldo volta amanhã.",
        "cota_inexistente" => "Não há cota configurada para esse item.",
        "cota_duplicada" => "Já existe uma cota configurada para esse item.",
        "cota_sobreposta" => "Essa cota se sobrepõe a outra cota já configurada.",
        "limite_invalido" => "A cota diária deve ficar entre 1 e 180 minutos.",
        "limite_regras" => "Limite máximo de 64 cotas atingido.",
        "alvo_invalido" => "Alvo de cota inválido.",
        "alvo_protegido" => "Esse site ou aplicativo é essencial ou protegido e não pode usar cota.",
        "grupo_inexistente" => "Grupo não encontrado na lista.",
        "falha_interna" => "O serviço do Foco não conseguiu atender agora. Tente de novo em instantes.",
        null or "" => "O serviço recusou o pedido.",
        var outro => outro, // mensagens já em português vindas do serviço (ex.: "Remoção travada até 08:00")
    };
}
