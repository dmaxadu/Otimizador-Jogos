using System.Collections.ObjectModel;
using System.Globalization;

namespace OtimizadorJogos.Core.ViewModels;

public sealed record CategoriaResumo(string Nome, string Texto, bool Completa);

public sealed record ItemAtividade(string Texto, string Quando, bool Positivo);

/// <summary>Um cartão de hardware da tela Início.</summary>
public sealed class CartaoHardware : ObservableObject
{
    private string _nome = "Lendo...";
    private string _detalhe = "";
    private bool _alerta;

    public CartaoHardware(string rotulo)
    {
        Rotulo = rotulo;
    }

    public string Rotulo { get; }

    public string Nome { get => _nome; set => Set(ref _nome, value); }

    public string Detalhe { get => _detalhe; set => Set(ref _detalhe, value); }

    /// <summary>Detalhe em amarelo (ex.: memória abaixo da velocidade dela).</summary>
    public bool Alerta { get => _alerta; set => Set(ref _alerta, value); }
}

public sealed partial class MainViewModel
{
    public CartaoHardware Processador { get; } = new("Processador");

    public CartaoHardware PlacaVideo { get; } = new("Placa de vídeo");

    public CartaoHardware Memoria { get; } = new("Memória");

    public CartaoHardware Monitor { get; } = new("Monitor");

    public ObservableCollection<CategoriaResumo> Categorias { get; } = [];

    public ObservableCollection<ItemAtividade> Atividade { get; } = [];

    /// <summary>De 0 a 1, para o anel da tela Início.</summary>
    public double FracaoAtivos => Ajustes.Count == 0 ? 0 : (double)Ativos / Ajustes.Count;

    public string TextoAnel => $"{Ativos}/{Ajustes.Count}";

    public string Subtitulo
    {
        get
        {
            var inicio = Ativos > 0 ? "Pronto para jogar. " : "";
            var ajustes = Ativos == 0 ? "Nenhum ajuste ativo ainda" : $"{Ativos} de {Ajustes.Count} ajustes ativos";
            if (!HardwareCarregado)
            {
                return $"{inicio}{ajustes}.";
            }

            return BiosParaRevisar switch
            {
                0 => $"{inicio}{ajustes} e nada pendente na BIOS.",
                1 => $"{inicio}{ajustes} e 1 item da BIOS para revisar.",
                var n => $"{inicio}{ajustes} e {n} itens da BIOS para revisar.",
            };
        }
    }

    public bool TemAtividade => Atividade.Count > 0;

    private void AtualizarInicio()
    {
        OnPropertyChanged(nameof(FracaoAtivos));
        OnPropertyChanged(nameof(TextoAnel));
        OnPropertyChanged(nameof(Subtitulo));

        var categorias = Ajustes
            .GroupBy(a => a.Categoria)
            .Select(g => new CategoriaResumo(g.Key, $"{g.Count(a => a.Aplicado)} de {g.Count()}", g.All(a => a.Aplicado)))
            .ToList();
        if (!categorias.SequenceEqual(Categorias))
        {
            Categorias.Clear();
            foreach (var c in categorias)
            {
                Categorias.Add(c);
            }
        }
    }

    private void AtualizarAtividade()
    {
        Atividade.Clear();
        foreach (var (quando, mensagem) in _armazenamento.LerAtividade(5))
        {
            var positivo = !mensagem.StartsWith("ERRO", StringComparison.OrdinalIgnoreCase)
                           && !mensagem.StartsWith("Aviso", StringComparison.OrdinalIgnoreCase);
            Atividade.Add(new ItemAtividade(mensagem, QuandoRelativo(quando), positivo));
        }

        OnPropertyChanged(nameof(TemAtividade));
    }

    private void PreencherHardware(DadosSistema d)
    {
        Processador.Nome = string.IsNullOrWhiteSpace(d.Processador) ? "Não identificado" : d.Processador;
        Processador.Detalhe = d.Nucleos > 0 ? $"{d.Nucleos} núcleos · {d.Threads} threads" : "";

        var placa = d.PlacaPrincipal;
        PlacaVideo.Nome = placa is null ? "Não identificada" : placa.Nome.Replace("NVIDIA ", "", StringComparison.OrdinalIgnoreCase);
        PlacaVideo.Detalhe = placa is { Vram: > 0 } ? $"{Gb(placa.Vram)} de memória de vídeo" : "";

        Memoria.Nome = d.MemoriaTotal > 0 ? Gb(d.MemoriaTotal) + (d.TipoMemoria.Length > 0 ? $" {d.TipoMemoria}" : "") : "Não identificada";
        Memoria.Detalhe = d.MemoriaVelocidadeAtual > 0 ? $"Rodando a {d.MemoriaVelocidadeAtual} MHz" : "";

        var tela = d.PlacaComMonitor;
        Monitor.Nome = tela is null ? "Não identificado" : $"{tela.ResolucaoX} × {tela.ResolucaoY}";
        Monitor.Detalhe = tela is { Hz: > 1 } ? $"{tela.Hz} Hz" : "";
    }

    private static string Gb(ulong bytes)
    {
        var gb = bytes / (1024.0 * 1024 * 1024);
        return gb >= 1 ? $"{Math.Round(gb):0} GB" : $"{bytes / (1024 * 1024)} MB";
    }

    private static string QuandoRelativo(DateTime quando)
    {
        var hoje = DateTime.Today;
        if (quando.Date == hoje)
        {
            return "hoje, " + quando.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        return quando.Date == hoje.AddDays(-1)
            ? "ontem"
            : quando.ToString("dd/MM", CultureInfo.InvariantCulture);
    }
}
